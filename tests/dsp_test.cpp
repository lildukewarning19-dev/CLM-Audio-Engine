// SPDX-License-Identifier: GPL-3.0-only
#include "../native/clm_dsp.hpp"
#include <cassert>
#include <iostream>
#include <vector>
#include <thread>
using namespace clm;
int main(){
    Profile p;
    assert(parse(L"CLM3|1|0|55|-3|1700|3|10|-6|-7|-6|-4|-1|2|4|4|1|-1",p));
    assert(!parse(L"CLM3|1|0|1000000|-3|1700|3|10|-6|-7|-6|-4|-1|2|4|4|1|-1",p));
    assert(!parse(L"CLM3|1",p));
    auto c=compile(p,48000);Engine engine;engine.reset(48000,2,c);
    std::vector<float> input(1024),output(1024);
    for(unsigned n=0;n<512;++n){input[2*n]=.5f*std::sin(2*pi*1700*n/48000);input[2*n+1]=0;}
    for(int i=0;i<100;++i){engine.process(input.data(),output.data(),512);for(unsigned n=0;n<512;++n){assert(std::abs(output[2*n+1])<1e-8);assert(std::abs(output[2*n])<=ceiling+1e-6);}}
    engine.reset(48000,2,c);
    for(unsigned n=0;n<512;++n){input[2*n]=4*std::sin(2*pi*500*n/48000);input[2*n+1]=-input[2*n];}
    for(int i=0;i<30;++i){engine.process(input.data(),output.data(),512);for(unsigned n=0;n<512;++n){assert(std::abs(output[2*n]+output[2*n+1])<1e-5);assert(std::abs(output[2*n])<=ceiling+1e-6);}}
    Profile disabled{};engine.reset(48000,2,compile(disabled,48000));engine.process(input.data(),output.data(),512);assert(input==output);
    Snapshot snap;snap.publish(c);engine.poll(snap);for(int i=0;i<5;++i)engine.process(input.data(),output.data(),512);for(float x:output)assert(std::isfinite(x)&&std::abs(x)<=ceiling+1e-6);
    std::atomic<bool> finished{false};std::thread writer([&]{for(int i=0;i<500;++i){auto a=c;a.preamp=float(i+1);a.threshold=float(i+1);snap.publish(a);}finished.store(true);});
    std::uint32_t version=0;Compiled v;while(!finished.load())if(snap.read(v,version)&&v.preamp>1)assert(v.preamp==v.threshold);writer.join();
    Profile test;test.enabled=1;test.compression=0;test.attenuation=0;test.gain[6]=6;Compiled q=compile(test,48000);assert(response(q.filters[6],2*pi*2000/48000)>5.9);
    engine.reset(48000,2,q);std::vector<float> inPlace(1024,.12f);assert(engine.process(inPlace.data(),inPlace.data(),512));for(float x:inPlace)assert(std::isfinite(x));
    engine.process(nullptr,output.data(),512,true);for(float x:output)assert(std::isfinite(x));
    std::cout<<"PASS: profile validation, 2kHz filter, stereo isolation/polarity, -3 dBFS enabled ceiling, passthrough, live crossfade, snapshot, in-place/silence.\n";
}
