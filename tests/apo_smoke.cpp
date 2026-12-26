// SPDX-License-Identifier: GPL-3.0-only
// Windows-only smoke test; loads the DLL in this test process, never registers it.
#include "../native/clm_capx.hpp"
#include <audioenginebaseapo.h>
#include <audioengineextensionapo.h>
#include <iostream>
#include <audiomediatype.h>
#include <initguid.h>
#include <ks.h>
#include <ksmedia.h>
#include <cstring>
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
class TestCollection final : public IMMDeviceCollection {
    ULONG refs_=1; IMMDevice* dev_;
public:
    explicit TestCollection(IMMDevice* d):dev_(d){}
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID iid,void** out) override {
        if(!out)return E_POINTER;*out=nullptr;
        if(iid!=__uuidof(IUnknown)&&iid!=__uuidof(IMMDeviceCollection))return E_NOINTERFACE;
        *out=static_cast<IMMDeviceCollection*>(this);AddRef();return S_OK;
    }
    ULONG STDMETHODCALLTYPE AddRef() override {return ++refs_;}
    ULONG STDMETHODCALLTYPE Release() override {return --refs_;}
    HRESULT STDMETHODCALLTYPE GetCount(UINT* n) override {if(!n)return E_POINTER;*n=1;return S_OK;}
    HRESULT STDMETHODCALLTYPE Item(UINT n,IMMDevice** d) override {
        if(!d)return E_POINTER;*d=nullptr;if(n)return E_INVALIDARG;
        *d=dev_;dev_->AddRef();return S_OK;
    }
};
class TestMedia final : public IAudioMediaType {
    ULONG refs_=1;
    WAVEFORMATEX wave_{};
    UNCOMPRESSEDAUDIOFORMAT f_{};
public:
    explicit TestMedia(float rate=48000,UINT32 channels=2) {
        wave_.wFormatTag=WAVE_FORMAT_IEEE_FLOAT;wave_.nChannels=static_cast<WORD>(channels);
        wave_.nSamplesPerSec=static_cast<DWORD>(rate);wave_.wBitsPerSample=32;
        wave_.nBlockAlign=static_cast<WORD>(channels*4);wave_.nAvgBytesPerSec=wave_.nSamplesPerSec*wave_.nBlockAlign;
        f_.guidFormatType=KSDATAFORMAT_SUBTYPE_IEEE_FLOAT;f_.dwSamplesPerFrame=channels;
        f_.dwBytesPerSampleContainer=4;f_.dwValidBitsPerSample=32;
        f_.fFramesPerSecond=rate;f_.dwChannelMask=channels==2?3:0;
    }
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID iid,void** out) override {
        if(!out)return E_POINTER;*out=nullptr;
        if(iid!=__uuidof(IUnknown)&&iid!=__uuidof(IAudioMediaType))return E_NOINTERFACE;
        *out=static_cast<IAudioMediaType*>(this);AddRef();return S_OK;
    }
    ULONG STDMETHODCALLTYPE AddRef() override {return ++refs_;}
    ULONG STDMETHODCALLTYPE Release() override {return --refs_;}
    HRESULT STDMETHODCALLTYPE IsCompressedFormat(BOOL* b) override {if(!b)return E_POINTER;*b=FALSE;return S_OK;}
    HRESULT STDMETHODCALLTYPE IsEqual(IAudioMediaType*,DWORD*) override {return E_NOTIMPL;}
    const WAVEFORMATEX* STDMETHODCALLTYPE GetAudioFormat() override {return &wave_;}
    HRESULT STDMETHODCALLTYPE GetUncompressedAudioFormat(UNCOMPRESSEDAUDIOFORMAT* f) override {if(!f)return E_POINTER;*f=f_;return S_OK;}
};
static bool initialized_bypass(IClassFactory* factory,EDataFlow flow,bool expose,bool fail,unsigned activations) {
    // Instances remain alive until the DLL releases its references.
    TestEndpoint endpoint(flow,expose,fail);TestCollection collection(&endpoint);
    clm::ComPtr<IAudioProcessingObject> apo;
    if(FAILED(factory->CreateInstance(nullptr,__uuidof(IAudioProcessingObject),reinterpret_cast<void**>(apo.GetAddressOf()))))return false;
    clm::ComPtr<IAudioProcessingObjectRT> rt;clm::ComPtr<IAudioProcessingObjectConfiguration> cfg;
    clm::ComPtr<IAudioSystemEffects3> fx;clm::ComPtr<IAudioProcessingObjectNotifications> notify;
    if(FAILED(apo.As(&rt))||FAILED(apo.As(&cfg))||FAILED(apo.As(&fx))||FAILED(apo.As(&notify)))return false;
    APOInitSystemEffects3 init{};init.APOInit.cbSize=sizeof(init);init.APOInit.clsid=clm::clsid_apo;
    init.pDeviceCollection=&collection;
    auto invalid=init;invalid.APOInit.clsid={};
    if(SUCCEEDED(apo->Initialize(sizeof(invalid),reinterpret_cast<BYTE*>(&invalid))))return false;
    if(FAILED(apo->Initialize(sizeof(init),reinterpret_cast<BYTE*>(&init)))||endpoint.activations!=activations)return false;
    LPGUID list=nullptr;UINT count=99;
    HRESULT hr=fx->GetEffectsList(&list,&count,nullptr);bool noFx=SUCCEEDED(hr)&&!list&&count==0;CoTaskMemFree(list);
    AUDIO_SYSTEMEFFECT* controls=nullptr;count=99;
    hr=fx->GetControllableSystemEffectsList(&controls,&count,nullptr);noFx=noFx&&SUCCEEDED(hr)&&!controls&&count==0;CoTaskMemFree(controls);
    APO_NOTIFICATION_DESCRIPTOR* desc=nullptr;DWORD n=99;hr=notify->GetApoNotificationRegistrationInfo(&desc,&n);
    noFx=noFx&&SUCCEEDED(hr)&&!desc&&n==0;
    if(desc){for(DWORD i=0;i<n;++i)if(desc[i].type==APO_NOTIFICATION_TYPE_SYSTEM_EFFECTS_PROPERTY_CHANGE&&desc[i].audioSystemEffectsPropertyChange.device)desc[i].audioSystemEffectsPropertyChange.device->Release();CoTaskMemFree(desc);}
    if(!noFx)return false;
    TestMedia fmt;
    float input[8]={0.0f,-0.0f,0.125f,-0.35f,0.95f,-0.95f,0.2f,0.6f};
    float output[8]={};
    APO_CONNECTION_DESCRIPTOR a{},b{};
    a.pBuffer=reinterpret_cast<UINT_PTR>(input);b.pBuffer=reinterpret_cast<UINT_PTR>(output);
    a.u32MaxFrameCount=b.u32MaxFrameCount=4;a.pFormat=b.pFormat=&fmt;
    APO_CONNECTION_DESCRIPTOR* inDesc[]={&a};APO_CONNECTION_DESCRIPTOR* outDesc[]={&b};
    if(FAILED(cfg->LockForProcess(1,inDesc,1,outDesc)))return false;
    APO_CONNECTION_PROPERTY i{},o{};
    i.pBuffer=reinterpret_cast<UINT_PTR>(input);i.u32ValidFrameCount=4;i.u32BufferFlags=BUFFER_VALID;
    o.pBuffer=reinterpret_cast<UINT_PTR>(output);o.u32BufferFlags=BUFFER_INVALID;
    APO_CONNECTION_PROPERTY* ins[]={&i};APO_CONNECTION_PROPERTY* outs[]={&o};
    rt->APOProcess(1,ins,1,outs);
    bool exact=o.u32ValidFrameCount==4&&o.u32BufferFlags==BUFFER_VALID&&!std::memcmp(input,output,sizeof(input));
    i.u32BufferFlags=BUFFER_SILENT;i.pBuffer=0;rt->APOProcess(1,ins,1,outs);
    exact=exact&&o.u32ValidFrameCount==4&&o.u32BufferFlags==BUFFER_SILENT;
    for(float sample:output)exact=exact&&sample==0.0f;
    exact=exact&&SUCCEEDED(cfg->UnlockForProcess());
    return exact;
}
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
                if(!result&&(!initialized_bypass(factory.Get(),eCapture,true,false,0)||
                            !initialized_bypass(factory.Get(),eAll,true,false,0)||
                            !initialized_bypass(factory.Get(),eRender,false,false,0)||
                            !initialized_bypass(factory.Get(),eRender,true,true,0)||
                            !initialized_bypass(factory.Get(),eRender,true,false,1)))result=12;
                if(!result)std::cout<<"PASS: DLL Initialize, no effects/notifications, exact float bypass and silent buffers for capture/unknown/unmarked render\n";
            }
        }
    }
    FreeLibrary(dll);CoUninitialize();
    std::cout<<(result?"FAIL: ":"PASS: ")<<"COM factory and APO interface checks (no endpoint installation), code "<<result<<"\n";return result;
}
