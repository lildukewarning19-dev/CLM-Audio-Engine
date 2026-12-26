// SPDX-License-Identifier: GPL-3.0-only
#pragma once
#define NOMINMAX
#include <windows.h>
#include <mmdeviceapi.h>
#include <propsys.h>
#include <propvarutil.h>
#include <wrl/client.h>
#include "clm_dsp.hpp"

namespace clm {
using Microsoft::WRL::ComPtr;
// Stable project-specific identifiers, used identically by the APO, control bridge, and INF.
inline constexpr GUID clsid_apo={0x4f5b84d4,0x4420,0x4dcc,{0xac,0x67,0x6f,0x52,0x47,0x8a,0x34,0xa1}};
inline constexpr GUID context={0x73c6f06b,0x7447,0x4edb,{0x8e,0x0d,0x9f,0x40,0x5f,0x14,0x25,0x60}};
inline constexpr PROPERTYKEY profile_key={{0x8e91c99d,0x1711,0x4c7b,{0xb7,0x3a,0x8e,0x8d,0x40,0x42,0x99,0x17}},2};
inline constexpr PROPERTYKEY marker_key={{0x8e91c99d,0x1711,0x4c7b,{0xb7,0x3a,0x8e,0x8d,0x40,0x42,0x99,0x17}},3};
// Reject capture, unknown directions and failed queries before opening any settings.
inline bool is_render_endpoint(IMMDevice* device) noexcept {
    if(!device)return false;
    ComPtr<IMMEndpoint> endpoint;
    EDataFlow direction=eAll;
    return SUCCEEDED(device->QueryInterface(IID_PPV_ARGS(endpoint.GetAddressOf()))) &&
        endpoint && SUCCEEDED(endpoint->GetDataFlow(&direction)) && direction==eRender;
}
inline HRESULT open_effects(IMMDevice* device,ComPtr<IAudioSystemEffectsPropertyStore>& store) noexcept {
    if(!device)return E_POINTER;
    if(!is_render_endpoint(device))return E_ACCESSDENIED;
    PROPVARIANT param;PropVariantInit(&param);
    HRESULT hr=InitPropVariantFromCLSID(context,&param);
    if(SUCCEEDED(hr))hr=device->Activate(__uuidof(IAudioSystemEffectsPropertyStore),CLSCTX_INPROC_SERVER,&param,reinterpret_cast<void**>(store.ReleaseAndGetAddressOf()));
    PropVariantClear(&param);return hr;
}
inline bool read_profile(IPropertyStore* store,Profile& p) noexcept {
    if(!store)return false;
    PROPVARIANT v;PropVariantInit(&v);HRESULT hr=store->GetValue(profile_key,&v);
    bool result=SUCCEEDED(hr)&&v.vt==VT_LPWSTR&&parse(v.pwszVal,p);
    PropVariantClear(&v);return result;
}
inline bool marked(IPropertyStore* store) noexcept {
    if(!store)return false;PROPVARIANT v;PropVariantInit(&v);
    HRESULT hr=store->GetValue(marker_key,&v);
    bool ok=SUCCEEDED(hr)&&v.vt==VT_LPWSTR&&v.pwszVal&&std::wcscmp(v.pwszVal,L"CLM3")==0;
    PropVariantClear(&v);return ok;
}
}
