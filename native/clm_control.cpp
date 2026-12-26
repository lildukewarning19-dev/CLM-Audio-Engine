// SPDX-License-Identifier: GPL-3.0-only
// Small native bridge for the existing WinForms CLM control panel.
// Uses the supported Windows 11 CAPX settings interface, never edits registry or audio drivers.
#include "clm_capx.hpp"
#include "clm_preview.hpp"
#include <functiondiscoverykeys_devpkey.h>
#include <string>
#include <new>
using namespace clm;
namespace {
struct Apartment {
    HRESULT result=CoInitializeEx(nullptr,COINIT_APARTMENTTHREADED);
    ~Apartment(){if(SUCCEEDED(result))CoUninitialize();}
    bool ok() const{return SUCCEEDED(result)||result==RPC_E_CHANGED_MODE;}
};
HRESULT get_device(const wchar_t* id,ComPtr<IMMDevice>& device){
    if(!id||!*id)return E_INVALIDARG;ComPtr<IMMDeviceEnumerator> e;
    HRESULT hr=CoCreateInstance(__uuidof(MMDeviceEnumerator),nullptr,CLSCTX_INPROC_SERVER,IID_PPV_ARGS(e.GetAddressOf()));
    if(FAILED(hr))return hr;return e->GetDevice(id,device.GetAddressOf());
}
HRESULT store_for(const wchar_t* id,DWORD access,ComPtr<IPropertyStore>& user,ComPtr<IPropertyStore>& def){
    ComPtr<IMMDevice> device;HRESULT hr=get_device(id,device);if(FAILED(hr))return hr;
    ComPtr<IAudioSystemEffectsPropertyStore> effects;hr=open_effects(device.Get(),effects);if(FAILED(hr))return hr;
    hr=effects->OpenDefaultPropertyStore(STGM_READ,def.GetAddressOf());if(FAILED(hr))return hr;
    if(!marked(def.Get()))return HRESULT_FROM_WIN32(ERROR_NOT_FOUND);
    return effects->OpenUserPropertyStore(access,user.GetAddressOf());
}
std::wstring clean(std::wstring t){for(auto& c:t)if(c==L'\n'||c==L'\r'||c==L'\t')c=L' ';return t;}
HRESULT copy_to(const std::wstring& s,wchar_t* output,int capacity){
    if(!output||capacity<1)return E_INVALIDARG;
    if(s.size()+1>static_cast<size_t>(capacity))return HRESULT_FROM_WIN32(ERROR_INSUFFICIENT_BUFFER);
    wcscpy_s(output,capacity,s.c_str());return S_OK;
}
std::wstring encode(const Profile& p){
    std::wstring str=L"CLM3";
    for(int v:{p.enabled,p.compare,p.compression,p.attenuation,p.customHz,p.customGain,p.customQ10})str+=L"|"+std::to_wstring(v);
    for(int v:p.gain)str+=L"|"+std::to_wstring(v);return str;
}
}
extern "C" __declspec(dllexport) HRESULT WINAPI ClmListEndpoints(wchar_t* buffer,int capacity){
    Apartment apt;if(!apt.ok())return apt.result;
    try{
        ComPtr<IMMDeviceEnumerator> e;HRESULT hr=CoCreateInstance(__uuidof(MMDeviceEnumerator),nullptr,CLSCTX_INPROC_SERVER,IID_PPV_ARGS(e.GetAddressOf()));if(FAILED(hr))return hr;
        ComPtr<IMMDeviceCollection> devices;hr=e->EnumAudioEndpoints(eRender,DEVICE_STATE_ACTIVE,devices.GetAddressOf());if(FAILED(hr))return hr;
        UINT n=0;hr=devices->GetCount(&n);if(FAILED(hr))return hr;std::wstring list;
        for(UINT i=0;i<n;++i){ComPtr<IMMDevice> d;if(FAILED(devices->Item(i,d.GetAddressOf())))continue;
            LPWSTR rawId=nullptr;if(FAILED(d->GetId(&rawId)))continue;
            std::wstring id(rawId);CoTaskMemFree(rawId);std::wstring name=id;
            ComPtr<IPropertyStore> props;if(SUCCEEDED(d->OpenPropertyStore(STGM_READ,props.GetAddressOf()))){
                PROPVARIANT v;PropVariantInit(&v);if(SUCCEEDED(props->GetValue(PKEY_Device_FriendlyName,&v))&&v.vt==VT_LPWSTR&&v.pwszVal)name=v.pwszVal;PropVariantClear(&v);
            }
            list+=clean(id)+L"\t"+clean(name)+L"\n";
        }
        return copy_to(list,buffer,capacity);
    }catch(const std::bad_alloc&){return E_OUTOFMEMORY;}catch(...){return E_FAIL;}
}
extern "C" __declspec(dllexport) HRESULT WINAPI ClmGetProfile(const wchar_t* id,wchar_t* buffer,int capacity){
    Apartment apt;if(!apt.ok())return apt.result;
    try{
        ComPtr<IPropertyStore> user,def;HRESULT hr=store_for(id,STGM_READ,user,def);if(FAILED(hr))return hr;
        Profile p;if(!read_profile(user.Get(),p))read_profile(def.Get(),p);return copy_to(encode(p),buffer,capacity);
    }catch(...){return E_FAIL;}
}
extern "C" __declspec(dllexport) HRESULT WINAPI ClmSetProfile(const wchar_t* id,const wchar_t* value){
    Profile p;if(!parse(value,p))return E_INVALIDARG;
    Apartment apt;if(!apt.ok())return apt.result;
    ComPtr<IPropertyStore> user,def;HRESULT hr=store_for(id,STGM_READWRITE,user,def);if(FAILED(hr))return hr;
    PROPVARIANT v;PropVariantInit(&v);hr=InitPropVariantFromString(value,&v);
    if(SUCCEEDED(hr))hr=user->SetValue(profile_key,v);if(SUCCEEDED(hr))hr=user->Commit();PropVariantClear(&v);return hr;
}

// User-mode A/B preview only; never an endpoint APO registration or system-audio effect.
extern "C" __declspec(dllexport) HRESULT WINAPI ClmRenderPreview(const wchar_t* value, BOOL processed, float* buffer, UINT32 frames){
    Profile p;if(!parse(value,p))return E_INVALIDARG;
    return preview_render(p,processed!=FALSE,buffer,frames)?S_OK:E_INVALIDARG;
}
