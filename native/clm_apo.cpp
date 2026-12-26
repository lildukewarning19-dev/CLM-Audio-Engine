// SPDX-License-Identifier: GPL-3.0-only
// Windows 11 CAPX APO developer build. No game hooks, no virtual endpoint.
// Must be compiled and validated with Windows SDK/WDK before deployment.
#include "clm_capx.hpp"
#include <audioenginebaseapo.h>
#include <audioengineextensionapo.h>
#include <audiomediatype.h>
#include <initguid.h>
#include <ks.h>
#include <ksmedia.h>
#include <new>
#include <mutex>

using namespace clm;
namespace {
std::atomic<long> objects{0},locks{0};
bool get_format(IAudioMediaType* f,UNCOMPRESSEDAUDIOFORMAT& out) noexcept {
    return f&&SUCCEEDED(f->GetUncompressedAudioFormat(&out))&&
      IsEqualGUID(out.guidFormatType,KSDATAFORMAT_SUBTYPE_IEEE_FLOAT)&&
      out.dwBytesPerSampleContainer==4&&out.dwValidBitsPerSample==32&&
      out.dwSamplesPerFrame>=1&&out.dwSamplesPerFrame<=max_channels&&
      out.fFramesPerSecond>=22050&&out.fFramesPerSecond<=192000;
}
bool compatible(const UNCOMPRESSEDAUDIOFORMAT& a,const UNCOMPRESSEDAUDIOFORMAT& b) noexcept {
    return a.dwSamplesPerFrame==b.dwSamplesPerFrame&&a.fFramesPerSecond==b.fFramesPerSecond&&a.dwChannelMask==b.dwChannelMask;
}
class Apo final : public IAudioProcessingObject,public IAudioProcessingObjectRT,public IAudioProcessingObjectConfiguration,
                  public IAudioSystemEffects3,public IAudioProcessingObjectNotifications {
    std::atomic<ULONG> refs_{1};
    std::mutex control_; // exclusively on non-real-time paths
    ComPtr<IMMDevice> endpoint_;
    ComPtr<IPropertyStore> user_,defaults_;
    Snapshot snapshot_;
    Engine engine_;
    Profile profile_{};
    bool initialized_=false,locked_=false,hasContext_=false;
    float rate_=48000;UINT32 channels_=0,limitFrames_=0;
    HANDLE event2_=nullptr,event3_=nullptr;
    ~Apo(){if(event2_)CloseHandle(event2_);if(event3_)CloseHandle(event3_);objects.fetch_sub(1);}
    void update_locked() noexcept {
        Profile p{};
        if(hasContext_){if(!read_profile(user_.Get(),p))read_profile(defaults_.Get(),p);}
        const bool changed=p.enabled!=profile_.enabled;profile_=p;
        snapshot_.publish(compile(profile_,rate_));
        if(changed){if(event2_)SetEvent(event2_);if(event3_)SetEvent(event3_);}
    }
    static void remember_event(HANDLE incoming,HANDLE& saved) noexcept {
        if(saved){CloseHandle(saved);saved=nullptr;}
        if(incoming)DuplicateHandle(GetCurrentProcess(),incoming,GetCurrentProcess(),&saved,EVENT_MODIFY_STATE,FALSE,0);
    }
    HRESULT format_check(IAudioMediaType* opposite,IAudioMediaType* requested,IAudioMediaType** supported) noexcept {
        if(!supported)return E_POINTER;*supported=nullptr;
        UNCOMPRESSEDAUDIOFORMAT a{},b{};
        if(!get_format(requested,a)||(opposite&&(!get_format(opposite,b)||!compatible(a,b))))return APOERR_FORMAT_NOT_SUPPORTED;
        requested->AddRef();*supported=requested;return S_OK;
    }
public:
    Apo(){objects.fetch_add(1);}
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID iid,void** pp) override {
        if(!pp)return E_POINTER;*pp=nullptr;
        if(iid==__uuidof(IUnknown)||iid==__uuidof(IAudioProcessingObject))*pp=static_cast<IAudioProcessingObject*>(this);
        else if(iid==__uuidof(IAudioProcessingObjectRT))*pp=static_cast<IAudioProcessingObjectRT*>(this);
        else if(iid==__uuidof(IAudioProcessingObjectConfiguration))*pp=static_cast<IAudioProcessingObjectConfiguration*>(this);
        else if(iid==__uuidof(IAudioSystemEffects))*pp=static_cast<IAudioSystemEffects*>(this);
        else if(iid==__uuidof(IAudioSystemEffects2))*pp=static_cast<IAudioSystemEffects2*>(this);
        else if(iid==__uuidof(IAudioSystemEffects3))*pp=static_cast<IAudioSystemEffects3*>(this);
        else if(iid==__uuidof(IAudioProcessingObjectNotifications))*pp=static_cast<IAudioProcessingObjectNotifications*>(this);
        else return E_NOINTERFACE;AddRef();return S_OK;
    }
    ULONG STDMETHODCALLTYPE AddRef() override {return ++refs_;}
    ULONG STDMETHODCALLTYPE Release() override {auto n=--refs_;if(!n)delete this;return n;}
    HRESULT STDMETHODCALLTYPE Reset() override {std::lock_guard<std::mutex> guard(control_);if(locked_)return APOERR_APO_LOCKED;engine_.reset(rate_,channels_?channels_:2,compile(profile_,rate_));return S_OK;}
    HRESULT STDMETHODCALLTYPE GetLatency(HNSTIME* value) override {if(!value)return E_POINTER;*value=0;return S_OK;}
    HRESULT STDMETHODCALLTYPE GetRegistrationProperties(APO_REG_PROPERTIES** pp) override {
        if(!pp)return E_POINTER;*pp=nullptr;auto p=static_cast<APO_REG_PROPERTIES*>(CoTaskMemAlloc(sizeof(APO_REG_PROPERTIES)));
        if(!p)return E_OUTOFMEMORY;ZeroMemory(p,sizeof(*p));p->clsid=clsid_apo;
        p->Flags=static_cast<APO_FLAG>(APO_FLAG_DEFAULT|APO_FLAG_INPLACE);
        wcscpy_s(p->szFriendlyName,_countof(p->szFriendlyName),L"CLM Audio Engine");
        wcscpy_s(p->szCopyrightInfo,_countof(p->szCopyrightInfo),L"CLM Audio Engine");
        p->u32MajorVersion=0;p->u32MinorVersion=3;p->u32MinInputConnections=p->u32MaxInputConnections=1;
        p->u32MinOutputConnections=p->u32MaxOutputConnections=1;p->u32MaxInstances=0xffffffff;
        p->u32NumAPOInterfaces=1;p->iidAPOInterfaceList[0]=__uuidof(IAudioProcessingObject);*pp=p;return S_OK;
    }
    HRESULT STDMETHODCALLTYPE Initialize(UINT32 size,BYTE* data) override {
        std::lock_guard<std::mutex> guard(control_);if(initialized_)return APOERR_ALREADY_INITIALIZED;
        if(!data||size!=sizeof(APOInitSystemEffects3))return E_INVALIDARG;
        auto init=reinterpret_cast<APOInitSystemEffects3*>(data);
        if(init->APOInit.cbSize!=size||!IsEqualGUID(init->APOInit.clsid,clsid_apo))return E_INVALIDARG;
        if(!init->pDeviceCollection)return E_INVALIDARG;UINT32 n=0;
        HRESULT hr=init->pDeviceCollection->GetCount(&n);if(FAILED(hr)||!n)return E_INVALIDARG;
        hr=init->pDeviceCollection->Item(n-1,endpoint_.ReleaseAndGetAddressOf());if(FAILED(hr))return hr;
        ComPtr<IAudioSystemEffectsPropertyStore> effects;hr=open_effects(endpoint_.Get(),effects);
        if(SUCCEEDED(hr)&&SUCCEEDED(effects->OpenDefaultPropertyStore(STGM_READ,defaults_.ReleaseAndGetAddressOf()))&&marked(defaults_.Get())&&
           SUCCEEDED(effects->OpenUserPropertyStore(STGM_READ,user_.ReleaseAndGetAddressOf())))hasContext_=true;
        // open_effects rejects capture/unknown direction before accessing CAPX.
        // Missing context or rejected direction means transparent passthrough.
        initialized_=true;update_locked();return S_OK;
    }
    HRESULT STDMETHODCALLTYPE IsInputFormatSupported(IAudioMediaType* opposite,IAudioMediaType* requested,IAudioMediaType** supported) override {return format_check(opposite,requested,supported);}
    HRESULT STDMETHODCALLTYPE IsOutputFormatSupported(IAudioMediaType* opposite,IAudioMediaType* requested,IAudioMediaType** supported) override {return format_check(opposite,requested,supported);}
    HRESULT STDMETHODCALLTYPE GetInputChannelCount(UINT32* value) override {if(!value)return E_POINTER;*value=channels_;return S_OK;}
    HRESULT STDMETHODCALLTYPE LockForProcess(UINT32 inputs,APO_CONNECTION_DESCRIPTOR** in,UINT32 outputs,APO_CONNECTION_DESCRIPTOR** out) override {
        std::lock_guard<std::mutex> guard(control_);
        if(locked_)return APOERR_APO_LOCKED;
        if(!initialized_)return E_UNEXPECTED;
        if(inputs!=1||outputs!=1||!in||!out||!in[0]||!out[0])return E_INVALIDARG;
        UNCOMPRESSEDAUDIOFORMAT a{},b{};
        if(!get_format(in[0]->pFormat,a)||!get_format(out[0]->pFormat,b)||!compatible(a,b))return APOERR_FORMAT_NOT_SUPPORTED;
        channels_=a.dwSamplesPerFrame;rate_=a.fFramesPerSecond;limitFrames_=std::min(in[0]->u32MaxFrameCount,out[0]->u32MaxFrameCount);
        if(!limitFrames_)return E_INVALIDARG;update_locked();engine_.reset(rate_,channels_,compile(profile_,rate_));locked_=true;return S_OK;
    }
    HRESULT STDMETHODCALLTYPE UnlockForProcess() override {
        std::lock_guard<std::mutex> guard(control_);if(!locked_)return APOERR_ALREADY_UNLOCKED;locked_=false;return S_OK;
    }
    // Only this method and the Calc methods run on the real-time audio engine.
    void STDMETHODCALLTYPE APOProcess(UINT32 inputs,APO_CONNECTION_PROPERTY** in,UINT32 outputs,APO_CONNECTION_PROPERTY** out) override {
        if(outputs!=1||!out||!out[0])return;auto o=out[0];
        if(!locked_||inputs!=1||!in||!in[0]||!o->pBuffer){o->u32ValidFrameCount=0;o->u32BufferFlags=BUFFER_INVALID;return;}
        const auto inputFrames=in[0]->u32ValidFrameCount;const auto inputFlags=in[0]->u32BufferFlags;const auto inputBuffer=in[0]->pBuffer;
        o->u32ValidFrameCount=0;o->u32BufferFlags=BUFFER_INVALID;
        if(inputFlags==BUFFER_INVALID||inputFrames>limitFrames_)return;
        bool silent=inputFlags==BUFFER_SILENT;if(!silent&&(!inputBuffer||inputFlags!=BUFFER_VALID))return;
        // No authorized CLM context (including capture): exact transparent bypass.
        // Never send those buffers through the DSP, fades, gain, or limiter.
        if(!hasContext_){
            const size_t bytes=static_cast<size_t>(inputFrames)*channels_*sizeof(float);
            if(silent)std::memset(reinterpret_cast<void*>(o->pBuffer),0,bytes);
            else std::memmove(reinterpret_cast<void*>(o->pBuffer),reinterpret_cast<const void*>(inputBuffer),bytes);
            o->u32ValidFrameCount=inputFrames;o->u32BufferFlags=inputFlags;return;
        }
        engine_.poll(snapshot_);bool active=engine_.process(reinterpret_cast<const float*>(inputBuffer),reinterpret_cast<float*>(o->pBuffer),inputFrames,silent);
        o->u32ValidFrameCount=inputFrames;o->u32BufferFlags=active?BUFFER_VALID:BUFFER_SILENT;
    }
    UINT32 STDMETHODCALLTYPE CalcInputFrames(UINT32 frames) override {return frames;}
    UINT32 STDMETHODCALLTYPE CalcOutputFrames(UINT32 frames) override {return frames;}
    HRESULT STDMETHODCALLTYPE GetEffectsList(LPGUID* effects,UINT* count,HANDLE ev) override {
        if(!effects||!count)return E_POINTER;*effects=nullptr;*count=0;std::lock_guard<std::mutex> guard(control_);remember_event(ev,event2_);
        if(!profile_.enabled)return S_OK;
        auto p=static_cast<GUID*>(CoTaskMemAlloc(sizeof(GUID)));if(!p)return E_OUTOFMEMORY;
        *p=AUDIO_EFFECT_TYPE_EQUALIZER;*effects=p;*count=1;return S_OK;
    }
    HRESULT STDMETHODCALLTYPE GetControllableSystemEffectsList(AUDIO_SYSTEMEFFECT** effects,UINT* count,HANDLE ev) override {
        if(!effects||!count)return E_POINTER;*effects=nullptr;*count=0;std::lock_guard<std::mutex> guard(control_);remember_event(ev,event3_);
        if(!hasContext_)return S_OK;
        auto p=static_cast<AUDIO_SYSTEMEFFECT*>(CoTaskMemAlloc(sizeof(AUDIO_SYSTEMEFFECT)));if(!p)return E_OUTOFMEMORY;
        p->id=AUDIO_EFFECT_TYPE_EQUALIZER;p->canSetState=FALSE;p->state=profile_.enabled?AUDIO_SYSTEMEFFECT_STATE_ON:AUDIO_SYSTEMEFFECT_STATE_OFF;
        *effects=p;*count=1;return S_OK;
    }
    HRESULT STDMETHODCALLTYPE SetAudioSystemEffectState(GUID,AUDIO_SYSTEMEFFECT_STATE) override {return E_NOTIMPL;}
    HRESULT STDMETHODCALLTYPE GetApoNotificationRegistrationInfo(APO_NOTIFICATION_DESCRIPTOR** descriptors,DWORD* count) override {
        if(!descriptors||!count)return E_POINTER;*descriptors=nullptr;*count=0;std::lock_guard<std::mutex> guard(control_);
        if(!hasContext_||!endpoint_)return S_OK;
        auto d=static_cast<APO_NOTIFICATION_DESCRIPTOR*>(CoTaskMemAlloc(sizeof(APO_NOTIFICATION_DESCRIPTOR)));if(!d)return E_OUTOFMEMORY;
        ZeroMemory(d,sizeof(*d));d->type=APO_NOTIFICATION_TYPE_SYSTEM_EFFECTS_PROPERTY_CHANGE;
        d->audioSystemEffectsPropertyChange.device=endpoint_.Get();endpoint_->AddRef();d->audioSystemEffectsPropertyChange.propertyStoreContext=context;
        *descriptors=d;*count=1;return S_OK;
    }
    void STDMETHODCALLTYPE HandleNotification(APO_NOTIFICATION* notification) override {
        if(!notification||notification->type!=APO_NOTIFICATION_TYPE_SYSTEM_EFFECTS_PROPERTY_CHANGE)return;
        auto& n=notification->audioSystemEffectsPropertyChange;
        if(!IsEqualGUID(n.propertyStoreContext,context)||n.propertyStoreType!=AUDIO_SYSTEMEFFECTS_PROPERTYSTORE_TYPE_USER||!IsEqualPropertyKey(n.propertyKey,profile_key))return;
        std::lock_guard<std::mutex> guard(control_);
        if(!locked_||!hasContext_)return;
        // Windows supplies a property store for the changed context. Re-read off the RT thread.
        Profile next{};if(!read_profile(n.propertyStore,next))read_profile(defaults_.Get(),next);
        bool toggled=next.enabled!=profile_.enabled;profile_=next;snapshot_.publish(compile(profile_,rate_));
        if(toggled){if(event2_)SetEvent(event2_);if(event3_)SetEvent(event3_);}
    }
};
class Factory final : public IClassFactory {
    std::atomic<ULONG> refs_{1};
    ~Factory(){objects.fetch_sub(1);}
public:
    Factory(){objects.fetch_add(1);}
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID riid,void** out) override {if(!out)return E_POINTER;*out=nullptr;if(riid!=__uuidof(IUnknown)&&riid!=__uuidof(IClassFactory))return E_NOINTERFACE;*out=static_cast<IClassFactory*>(this);AddRef();return S_OK;}
    ULONG STDMETHODCALLTYPE AddRef() override {return ++refs_;}
    ULONG STDMETHODCALLTYPE Release() override {auto n=--refs_;if(!n)delete this;return n;}
    HRESULT STDMETHODCALLTYPE CreateInstance(IUnknown* outer,REFIID iid,void** out) override {if(!out)return E_POINTER;*out=nullptr;if(outer)return CLASS_E_NOAGGREGATION;auto p=new(std::nothrow) Apo();if(!p)return E_OUTOFMEMORY;auto hr=p->QueryInterface(iid,out);p->Release();return hr;}
    HRESULT STDMETHODCALLTYPE LockServer(BOOL lock) override {if(lock)++locks;else --locks;return S_OK;}
};
}
STDAPI DllGetClassObject(REFCLSID cls,REFIID iid,void** out) {
    if(!out)return E_POINTER;*out=nullptr;if(!IsEqualGUID(cls,clm::clsid_apo))return CLASS_E_CLASSNOTAVAILABLE;
    auto f=new(std::nothrow) Factory();if(!f)return E_OUTOFMEMORY;auto hr=f->QueryInterface(iid,out);f->Release();return hr;
}
STDAPI DllCanUnloadNow(void){return objects.load()==0&&locks.load()==0?S_OK:S_FALSE;}
