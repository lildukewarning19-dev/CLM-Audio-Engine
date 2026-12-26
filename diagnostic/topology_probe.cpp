// SPDX-License-Identifier: GPL-3.0-only
// Read-only native DeviceTopology qualification probe. No audio capture, registry edits or driver install.
// No endpoint names, instance identifiers, serial numbers or symbolic paths are printed.
#include "../native/clm_capx.hpp"
#include <devicetopology.h>
#include <cwctype>
#include <iostream>
#include <string>
using namespace clm;
namespace {
std::wstring guid(GUID g){wchar_t s[40]{};StringFromGUID2(g,s,40);return s;}
bool hs80_id(const wchar_t* id){
    if(!id)return false;std::wstring s(id);for(auto& c:s)c=static_cast<wchar_t>(std::towupper(c));
    const auto i=s.find(L"VID_1B1C&PID_0A88&MI_00");
    if(i==std::wstring::npos)return false;
    const auto end=i+std::wstring(L"VID_1B1C&PID_0A88&MI_00").size();
    return end==s.size()||s[end]==L'#'||s[end]==L'\\'||s[end]==L'&';
}
bool model_match(IConnector* c){
    LPWSTR id=nullptr;
    HRESULT hr=c->GetDeviceIdConnectedTo(&id);
    bool match=SUCCEEDED(hr)&&hs80_id(id);CoTaskMemFree(id);return match;
}
void inspect(IMMDevice* d,UINT index,EDataFlow expected){
    std::wcout<<(expected==eRender?L"RENDER":L"CAPTURE")<<L" #"<<index+1<<L" | render gate "<<(is_render_endpoint(d)?L"PASS":L"DENY")<<L"\n";
    ComPtr<IDeviceTopology> topology;
    HRESULT hr=d->Activate(__uuidof(IDeviceTopology),CLSCTX_ALL,nullptr,reinterpret_cast<void**>(topology.GetAddressOf()));
    if(FAILED(hr)){std::wcout<<L"  Topology unavailable\n";return;}
    UINT n=0;if(FAILED(topology->GetConnectorCount(&n)))return;
    for(UINT j=0;j<n;++j){
        ComPtr<IConnector> conn,other;ComPtr<IPart> part,otherPart;
        if(FAILED(topology->GetConnector(j,conn.GetAddressOf())))continue;
        GUID category{};bool cat=SUCCEEDED(conn.As(&part))&&SUCCEEDED(part->GetSubType(&category));
        std::wcout<<L"  Endpoint connector "<<j<<L" category "<<(cat?guid(category):L"unknown")<<L" | HS80 topology ID match "<<(model_match(conn.Get())?L"YES":L"NO/UNKNOWN")<<L"\n";
        if(FAILED(conn->GetConnectedTo(other.GetAddressOf()))||FAILED(other.As(&otherPart)))continue;
        GUID hardwareCategory{};bool hw=SUCCEEDED(otherPart->GetSubType(&hardwareCategory));
        // Only report the actual connected connector category, not an inferred hardware-pin association.
        std::wcout<<L"  Connected adapter connector category "<<(hw?guid(hardwareCategory):L"unknown")<<L"\n";
        ComPtr<IDeviceTopology> adapter;
        if(FAILED(otherPart->GetTopologyObject(adapter.GetAddressOf())))continue;
        LPWSTR adapterId=nullptr;bool matched=SUCCEEDED(adapter->GetDeviceId(&adapterId))&&hs80_id(adapterId);CoTaskMemFree(adapterId);
        std::wcout<<L"  Adapter topology HS80 hardware-ID match "<<(matched?L"YES":L"NO/UNKNOWN")<<L"\n";
        UINT m=0;if(FAILED(adapter->GetConnectorCount(&m)))continue;
        for(UINT k=0;k<m;++k){
            ComPtr<IConnector> a;ComPtr<IPart> ap;GUID g{};ConnectorType type{};DataFlow flow{};
            if(FAILED(adapter->GetConnector(k,a.GetAddressOf()))||FAILED(a.As(&ap)))continue;
            if(FAILED(ap->GetSubType(&g))||FAILED(a->GetType(&type))||FAILED(a->GetDataFlow(&flow)))continue;
            std::wcout<<L"    Adapter connector "<<k<<L" type "<<int(type)<<L" dataflow "<<int(flow)<<L" pin category "<<guid(g)<<L"\n";
        }
    }
}
int run(){
    ComPtr<IMMDeviceEnumerator> e;HRESULT hr=CoCreateInstance(__uuidof(MMDeviceEnumerator),nullptr,CLSCTX_INPROC_SERVER,IID_PPV_ARGS(e.GetAddressOf()));
    if(FAILED(hr))return 2;
    for(auto direction:{eRender,eCapture}){
        ComPtr<IMMDeviceCollection> ds;hr=e->EnumAudioEndpoints(direction,DEVICE_STATE_ACTIVE,ds.GetAddressOf());
        if(FAILED(hr)){std::wcout<<L"Enumeration failed\n";continue;}
        UINT n=0;if(FAILED(ds->GetCount(&n)))continue;
        std::wcout<<L"Active "<<(direction==eRender?L"render":L"capture")<<L" endpoints: "<<n<<L"\n";
        for(UINT i=0;i<n;++i){ComPtr<IMMDevice> d;if(SUCCEEDED(ds->Item(i,d.GetAddressOf())))inspect(d.Get(),i,direction);}
    }
    std::wcout<<L"No settings changed. Connector findings are evidence, not qualification.\n";return 0;
}
}
int wmain(){
    std::wcout<<L"CLM 0.3.4 - DeviceTopology read-only probe\n";
    HRESULT hr=CoInitializeEx(nullptr,COINIT_MULTITHREADED);if(FAILED(hr))return 1;
    int result=run();CoUninitialize();return result;
}
