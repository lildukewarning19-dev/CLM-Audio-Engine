// SPDX-License-Identifier: GPL-3.0-only
#pragma once
#include <algorithm>
#include <array>
#include <atomic>
#include <cmath>
#include <cstdint>
#include <cstring>
#include <cwchar>
#include <type_traits>

namespace clm {
constexpr unsigned bands=11, max_channels=8;
constexpr double pi=3.14159265358979323846;
constexpr float ceiling=0.7079457844f; // -3 dBFS sample peak while enabled.
constexpr std::array<int,10> frequencies{{31,63,125,250,500,1000,2000,4000,8000,16000}};
struct Profile {
    int enabled=0, compare=0, compression=45, attenuation=-3, customHz=1700, customGain=0, customQ10=10;
    std::array<int,10> gain{};
};
inline bool valid(const Profile& p) noexcept {
    if(p.enabled<0||p.enabled>1||p.compare<0||p.compare>1||p.compression<0||p.compression>100||
       p.attenuation< -24||p.attenuation>0||p.customHz<40||p.customHz>16000||p.customGain< -12||p.customGain>12||p.customQ10<3||p.customQ10>100)return false;
    for(auto n:p.gain)if(n< -12||n>12)return false;return true;
}
// A single profile value in the per-endpoint CAPX property store. No audio or user information.
inline bool parse(const wchar_t* text,Profile& out) noexcept {
    if(!text||std::wcsncmp(text,L"CLM3|",5)!=0)return false;
    int values[17]{};auto ptr=text+5;
    for(unsigned i=0;i<17;++i){
        bool neg=false;if(*ptr==L'-'){neg=true;++ptr;}
        if(*ptr<L'0'||*ptr>L'9')return false;
        int n=0;unsigned digits=0;
        while(*ptr>=L'0'&&*ptr<=L'9'){if(++digits>6)return false;n=n*10+(*ptr-L'0');++ptr;}
        values[i]=neg?-n:n;
        if(i<16){if(*ptr!=L'|')return false;++ptr;}else if(*ptr!=L'\0')return false;
    }
    Profile p;p.enabled=values[0];p.compare=values[1];p.compression=values[2];p.attenuation=values[3];p.customHz=values[4];p.customGain=values[5];p.customQ10=values[6];
    for(unsigned i=0;i<10;++i)p.gain[i]=values[7+i];if(!valid(p))return false;out=p;return true;
}
struct Coeff {float b0=1,b1=0,b2=0,a1=0,a2=0;};
inline Coeff peak(float rate,float hz,float q,float db) noexcept {
    if(db==0||hz>=rate*.475f)return {};
    const double a=std::pow(10.,db/40.),w=2*pi*hz/rate,al=std::sin(w)/(2*q),c=std::cos(w),d=1+al/a;
    return {float((1+al*a)/d),float(-2*c/d),float((1-al*a)/d),float(-2*c/d),float((1-al/a)/d)};
}
inline double response(const Coeff& c,double w) noexcept {
    const double r=std::cos(w),i=std::sin(w),r2=std::cos(2*w),i2=std::sin(2*w);
    const double nr=c.b0+c.b1*r+c.b2*r2,ni=c.b1*i+c.b2*i2,dr=1+c.a1*r+c.a2*r2,di=c.a1*i+c.a2*i2;
    return 10*std::log10(std::max(1e-30,(nr*nr+ni*ni)/(dr*dr+di*di)));
}
struct Compiled {
    std::uint32_t enabled=0, compare=0;
    std::array<Coeff,bands> filters{};
    float preamp=1, threshold=1, ratio=1, attack=0, release=0, limitRelease=0;
};
static_assert(std::is_trivially_copyable_v<Compiled> && sizeof(Compiled)%4==0);
inline Compiled compile(const Profile& p,float rate) noexcept {
    Compiled c{};if(!valid(p)||rate<22050||rate>192000)return c;
    c.enabled=p.enabled;c.compare=p.compare;
    for(unsigned i=0;i<10;++i)c.filters[i]=peak(rate,float(frequencies[i]),1.4f,float(p.gain[i]));
    c.filters[10]=peak(rate,float(p.customHz),p.customQ10/10.f,float(p.customGain));
    // Non-RT: actual steady-state peak estimate, with a conservative extra margin.
    double maximum=0;
    for(unsigned i=0;i<=512;++i) {
        double hz=20*std::pow(std::min(20000.,double(rate)*.475)/20.,i/512.);
        double db=0;for(const auto& f:c.filters)db+=response(f,2*pi*hz/rate);maximum=std::max(maximum,db);
    }
    c.preamp=float(std::pow(10.,(-3-std::ceil(maximum+.5)+p.attenuation)/20.));
    float amount=p.compression/100.f;c.threshold=float(std::pow(10.,(-8-16*amount)/20.));c.ratio=1+3*amount;
    c.attack=std::exp(-1/(rate*.004f));c.release=std::exp(-1/(rate*.12f));c.limitRelease=std::exp(-1/(rate*.08f));
    return c;
}
// Single writer under a non-RT mutex; all reads in the render callback are bounded and lock-free.
class Snapshot {
    static constexpr unsigned words=sizeof(Compiled)/sizeof(std::uint32_t);
    std::atomic<std::uint32_t> version_{0};
    std::array<std::atomic<std::uint32_t>,words> data_{};
public:
    Snapshot() noexcept {publish(Compiled{});}
    void publish(const Compiled& c) noexcept {
        std::uint32_t raw[words]{};std::memcpy(raw,&c,sizeof(c));
        version_.fetch_add(1,std::memory_order_seq_cst);
        for(unsigned i=0;i<words;++i)data_[i].store(raw[i],std::memory_order_seq_cst);
        version_.fetch_add(1,std::memory_order_seq_cst);
    }
    bool read(Compiled& out,std::uint32_t& generation) const noexcept {
        auto a=version_.load(std::memory_order_seq_cst);if((a&1)||a==generation)return false;
        std::uint32_t raw[words]{};
        for(unsigned i=0;i<words;++i)raw[i]=data_[i].load(std::memory_order_seq_cst);
        if(version_.load(std::memory_order_seq_cst)!=a)return false;
        std::memcpy(&out,raw,sizeof(out));generation=a;return true;
    }
};
static_assert(std::atomic<std::uint32_t>::is_always_lock_free);
struct FilterState {
    float z1=0,z2=0;
    float tick(float x,const Coeff& c) noexcept {
        float y=c.b0*x+z1;z1=c.b1*x-c.a1*y+z2;z2=c.b2*x-c.a2*y;
        if(std::fabs(z1)<1e-20f)z1=0;if(std::fabs(z2)<1e-20f)z2=0;
        if(!std::isfinite(y)||!std::isfinite(z1)||!std::isfinite(z2)){z1=z2=0;return 0;}return y;
    }
};
struct Bank {
    Compiled c{};
    std::array<std::array<FilterState,bands>,max_channels> delay{};
    float envelope=0,gain=1,limiter=1;
    void configure(const Compiled& settings) noexcept { c=settings;delay={};envelope=0;gain=limiter=1; }
    void sample(const float* input,float* output,unsigned channels) noexcept {
        if(!c.enabled){for(unsigned ch=0;ch<channels;++ch)output[ch]=input[ch];return;}
        float p=0;
        for(unsigned ch=0;ch<channels;++ch){
            float v=std::isfinite(input[ch])?std::clamp(input[ch],-8.f,8.f):0;
            if(!c.compare)for(unsigned i=0;i<bands;++i)v=delay[ch][i].tick(v,c.filters[i]);
            output[ch]=v;p=std::max(p,std::fabs(v));
        }
        float coeff=p>envelope?c.attack:c.release;envelope=coeff*envelope+(1-coeff)*p;
        float target=1;
        if(!c.compare&&envelope>c.threshold)target=(c.threshold+(envelope-c.threshold)/c.ratio)/envelope;
        float gc=target<gain?c.attack:c.release;gain=gc*gain+(1-gc)*target;
        p=0;for(unsigned ch=0;ch<channels;++ch){output[ch]*=gain*c.preamp;p=std::max(p,std::fabs(output[ch]));}
        const float safe=p>ceiling?ceiling/p:1.f;
        limiter=safe<limiter?safe:std::min(safe,c.limitRelease*limiter+(1-c.limitRelease));
        for(unsigned ch=0;ch<channels;++ch)output[ch]=std::clamp(output[ch]*limiter,-ceiling,ceiling);
    }
};
class Engine {
    Bank current_{},next_{};
    unsigned channels_=2,fadeTotal_=480,fadeLeft_=0;
    std::uint32_t generation_=0;
public:
    void reset(float rate,unsigned channels,const Compiled& c={}) noexcept {
        channels_=std::clamp(channels,1u,max_channels);fadeTotal_=std::max(1u,unsigned(rate*.02f));fadeLeft_=0;generation_=0;
        current_.configure(c);next_.configure(c);
    }
    void poll(const Snapshot& source) noexcept {
        if(fadeLeft_)return;Compiled c{};if(!source.read(c,generation_))return;
        // Crossfade old and new independent filter states; no abrupt coefficient jumps.
        next_.configure(c);fadeLeft_=fadeTotal_;
    }
    bool process(const float* input,float* output,unsigned frames,bool silent=false) noexcept {
        bool nonzero=false;
        for(unsigned n=0;n<frames;++n){
            float frame[max_channels]{},old[max_channels]{},fresh[max_channels]{};
            if(!silent)for(unsigned ch=0;ch<channels_;++ch)frame[ch]=input[n*channels_+ch];
            current_.sample(frame,old,channels_);
            if(fadeLeft_){
                next_.sample(frame,fresh,channels_);float wet=1.f-float(fadeLeft_-1)/fadeTotal_;
                for(unsigned ch=0;ch<channels_;++ch)old[ch]=old[ch]+(fresh[ch]-old[ch])*wet;
                if(--fadeLeft_==0)current_=next_;
            }
            for(unsigned ch=0;ch<channels_;++ch){output[n*channels_+ch]=old[ch];nonzero|=old[ch]!=0;}
        }
        return nonzero;
    }
};
}
