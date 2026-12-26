// SPDX-License-Identifier: GPL-3.0-only
// Windows-only smoke test; loads the DLL in this test process, never registers it.
#include "../native/clm_capx.hpp"
#include <audioenginebaseapo.h>
#include <audioengineextensionapo.h>
#include <iostream>
// Synthetic endpoint: ensure capture and unknown directions cannot reach CAPX.
class TestEndpoint final : public IMMDevice, public IMMEndpoint {
    ULONG refs_=1; EDataFlow flow_; bool expose_, fail_;
public:
    unsigned activations=0;
    TestEndpoint(EDataFlow flow,bool expose=true,bool fail=false):flow_(flow),expose_(expose),fail_(fail){}
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID iid,void** out) override {
        if(!out)return E_POINTER; *out=nullptr;
        if(iid==__uuidof(IUnknown)||iid==__uuidof(IMMDevice))*out=static_cast<IMMDevice*>(this);
        else if(expose_&&iid==__uuidof(IMMEndpoint))*out=static_cast<IMMEndpoint*>(this);
        else return E_NOINTERFACE;
        AddRef();return S_OK;
    }
    ULONG STDMETHODCALLTYPE AddRef() override {return ++refs_;}
    ULONG STDMETHODCALLTYPE Release() override {return --refs_;} // stack-owned test double
    HRESULT STDMETHODCALLTYPE Activate(REFIID,DWORD,PROPVARIANT*,void** out) override {
        ++activations;if(out)*out=nullptr;return E_NOTIMPL;
    }
    HRESULT STDMETHODCALLTYPE OpenPropertyStore(DWORD,IPropertyStore**) override {return E_NOTIMPL;}
    HRESULT STDMETHODCALLTYPE GetId(LPWSTR*) override {return E_NOTIMPL;}
    HRESULT STDMETHODCALLTYPE GetState(DWORD*) override {return E_NOTIMPL;}
    HRESULT STDMETHODCALLTYPE GetDataFlow(EDataFlow* out) override {
        if(!out)return E_POINTER;if(fail_)return E_FAIL;*out=flow_;return S_OK;
    }
};
static bool direction_gate(){
    TestEndpoint render(eRender),capture(eCapture),unknown(eAll),missing(eRender,false),failed(eRender,true,true);
    clm::ComPtr<IAudioSystemEffectsPropertyStore> effects;
    if(clm::open_effects(&render,effects)!=E_NOTIMPL||render.activations!=1)return false;
    for(auto d:{&capture,&unknown,&missing,&failed}){
        if(clm::open_effects(d,effects)!=E_ACCESSDENIED||d->activations!=0)return false;
    }
    return true;
}
int wmain(int argc,wchar_t** argv){
    if(argc!=2)return 1;
    if(!direction_gate()){std::cerr<<"FAIL: render-only direction gate\n";return 11;}
    std::cout<<"PASS: render accepted; capture, ambiguous and failed queries denied before CAPX activation\n";
    HRESULT hr=CoInitializeEx(nullptr,COINIT_MULTITHREADED);
    if(FAILED(hr))return 2;
    HMODULE dll=LoadLibraryW(argv[1]);if(!dll){CoUninitialize();return 3;}
    using Entry=HRESULT(STDAPICALLTYPE*)(REFCLSID,REFIID,void**);
    auto get=reinterpret_cast<Entry>(GetProcAddress(dll,"DllGetClassObject"));
    int result=0;
    if(!get)result=4;
    else{
        clm::ComPtr<IClassFactory> factory;
        hr=get(clm::clsid_apo,__uuidof(IClassFactory),reinterpret_cast<void**>(factory.GetAddressOf()));
        if(FAILED(hr))result=5;
        else{
            clm::ComPtr<IAudioProcessingObject> apo;
            hr=factory->CreateInstance(nullptr,__uuidof(IAudioProcessingObject),reinterpret_cast<void**>(apo.GetAddressOf()));
            if(FAILED(hr))result=6;
            else{
                clm::ComPtr<IAudioProcessingObjectRT> rt;clm::ComPtr<IAudioProcessingObjectConfiguration> cfg;
                clm::ComPtr<IAudioSystemEffects3> fx;clm::ComPtr<IAudioProcessingObjectNotifications> notify;
                if(FAILED(apo.As(&rt))||FAILED(apo.As(&cfg))||FAILED(apo.As(&fx))||FAILED(apo.As(&notify)))result=7;
                APO_REG_PROPERTIES* props=nullptr;
                if(!result&&(FAILED(apo->GetRegistrationProperties(&props))||!props||!IsEqualGUID(props->clsid,clm::clsid_apo)))result=8;
                if(props)CoTaskMemFree(props);
                if(!result&&(rt->CalcInputFrames(128)!=128||rt->CalcOutputFrames(128)!=128))result=9;
                if(!result&&SUCCEEDED(apo->Initialize(0,nullptr)))result=10;
            }
        }
    }
    FreeLibrary(dll);CoUninitialize();
    std::cout<<(result?"FAIL: ":"PASS: ")<<"COM factory and APO interface checks (no endpoint installation), code "<<result<<"\n";return result;
}
