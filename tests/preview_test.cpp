// SPDX-License-Identifier: GPL-3.0-only
#include "../native/clm_preview.hpp"
#include <vector>
#include <iostream>
#include <cmath>
int main(){
    clm::Profile p{};p.gain[2]=-6;p.gain[6]=6;p.compression=45;
    std::vector<float> original(clm::preview_frames*2),wet(original.size()),again(original.size());
    if(!clm::preview_render(p,false,original.data(),clm::preview_frames)||
       !clm::preview_render(p,true,wet.data(),clm::preview_frames)||
       !clm::preview_render(p,false,again.data(),clm::preview_frames))return 1;
    double difference=0,l=0,r=0;
    for(unsigned i=0;i<original.size();++i){
      if(wet[i]!=wet[i]||std::abs(wet[i])>.160001||original[i]!=again[i])return 2;
      difference+=std::abs(wet[i]-original[i]);
      if(i<clm::preview_rate*2*1.5){if(i%2)r+=original[i]*original[i];else l+=original[i]*original[i];}
    }
    if(difference<1||l<=r||clm::preview_render(p,true,wet.data(),clm::preview_frames-1))return 3;
    std::cout<<"PASS: deterministic quiet stereo test, native profile effect, level cap, invalid size rejected\n";
}
