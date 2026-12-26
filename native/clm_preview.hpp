// SPDX-License-Identifier: GPL-3.0-only
// Synthetic, non-musical calibration signal. No game audio or capture.
// Signal contains quiet left/right step-like noise bursts and low rumble.
#pragma once
#include "clm_dsp.hpp"
#include <cstdint>
#include <cmath>
namespace clm {
constexpr unsigned preview_rate=48000, preview_channels=2, preview_frames=preview_rate*5;
inline void preview_signal(float* output,unsigned n) noexcept {
    std::uint32_t state=0x19ed433au;float lp=0,slow=0;
    for(unsigned i=0;i<n;++i){
        const double t=double(i)/preview_rate;
        state^=state<<13;state^=state>>17;state^=state<<5;
        const float white=float(double(state)/2147483648.0-1.0);
        lp+=.24f*(white-lp);slow+=.022f*(white-slow);
        const float mid=lp-slow;
        // Four sections, first two steps left, then right, then center.
        const double at=t-.35;
        const int step=at>=0?int(at/.48):-1;
        const double local=step>=0?at-step*.48:0;
        const float env=step>=0&&step<9&&local<.24
            ?float(std::min(1.,local/.008)*std::exp(-local*18.0)):0.f;
        const float bass=env*.025f*float(std::sin(2*pi*80*t));
        const float foot=env*(.13f*mid+bass);
        const float fade=float(std::max(0.,std::min({1.,t/.08,(5.0-t)/.12})));
        const float rumble=.016f*float(std::sin(2*pi*65*t))+.012f*slow;
        const float l=step<3?1.f:step<6?.22f:.78f;
        const float r=step<3?.22f:step<6?1.f:.78f;
        output[i*2]=fade*(rumble+foot*l);
        output[i*2+1]=fade*(rumble+foot*r);
    }
}
inline bool preview_render(const Profile& profile,bool processed,float* buffer,unsigned frames) noexcept {
    if(!buffer||frames!=preview_frames||!valid(profile))return false;
    preview_signal(buffer,frames);
    if(processed){
        Profile p=profile;p.enabled=1;
        Engine dsp;dsp.reset(preview_rate,preview_channels,compile(p,preview_rate));
        dsp.process(buffer,buffer,frames);
    }
    // Fixed conservative cap, applied equally to both options.
    for(unsigned i=0;i<frames*preview_channels;++i)
        buffer[i]=std::isfinite(buffer[i])?std::clamp(buffer[i],-.16f,.16f):0.f;
    return true;
}
}
