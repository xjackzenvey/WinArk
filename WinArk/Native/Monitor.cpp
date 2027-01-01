#include <windows.h>
#include <initguid.h>
#include <dxcore.h>
#include <d3dkmthk.h>
#include <wrl/client.h>
#include <algorithm>

using Microsoft::WRL::ComPtr;
using Report = void (CALLBACK *)(LUID, const char*, ULONG, ULONG, const LONGLONG*);

namespace {
ULONG temperature(LUID id) {
    D3DKMT_OPENADAPTERFROMLUID open{};
    open.AdapterLuid = id;
    if (D3DKMTOpenAdapterFromLuid(&open) < 0) return 0;
    D3DKMT_ADAPTER_PERFDATA data{};
    D3DKMT_QUERYADAPTERINFO info{open.hAdapter, KMTQAITYPE_ADAPTERPERFDATA, &data, sizeof(data)};
    const auto result = D3DKMTQueryAdapterInfo(&info);
    D3DKMT_CLOSEADAPTER close{open.hAdapter};
    (void)D3DKMTCloseAdapter(&close);
    return result >= 0 ? data.Temperature : 0; // tenths of a degree Celsius
}

ULONG runningTimes(LUID id, LONGLONG (&times)[64]) {
    D3DKMT_QUERYSTATISTICS query{};
    query.AdapterLuid = id;
    query.Type = D3DKMT_QUERYSTATISTICS_ADAPTER;
    if (D3DKMTQueryStatistics(&query) < 0) return 0;
    const auto count = std::min<ULONG>(query.QueryResult.AdapterInformation.NodeCount, 64);
    query.Type = D3DKMT_QUERYSTATISTICS_NODE;
    for (ULONG i = 0; i < count; ++i) {
        query.QueryNode.NodeId = i;
        times[i] = D3DKMTQueryStatistics(&query) >= 0
            ? query.QueryResult.NodeInformation.GlobalInformation.RunningTime.QuadPart : -1;
    }
    return count;
}
}

// Enumerate physical graphics adapters only. No rendering device, vendor driver API,
// or permanent handles are needed. Each callback completes before this call returns.
extern "C" __declspec(dllexport) HRESULT ReadGraphics(Report report) noexcept {
    ComPtr<IDXCoreAdapterFactory> factory;
    ComPtr<IDXCoreAdapterList> list;
    auto hr = DXCoreCreateAdapterFactory(factory.GetAddressOf());
    if (FAILED(hr)) return hr;
    hr = factory->CreateAdapterList(1, &DXCORE_ADAPTER_ATTRIBUTE_D3D11_GRAPHICS, list.GetAddressOf());
    if (FAILED(hr)) return hr;
    for (UINT i = 0; i < list->GetAdapterCount(); ++i) {
        ComPtr<IDXCoreAdapter> adapter;
        bool hardware{}, integrated{};
        LUID id{};
        if (FAILED(list->GetAdapter(i, adapter.GetAddressOf())) ||
            FAILED(adapter->GetProperty(DXCoreAdapterProperty::IsHardware, &hardware)) || !hardware ||
            FAILED(adapter->GetProperty(DXCoreAdapterProperty::IsIntegrated, &integrated)) || integrated ||
            FAILED(adapter->GetProperty(DXCoreAdapterProperty::InstanceLuid, &id))) continue;
        char name[512]{};
        if (FAILED(adapter->GetProperty(DXCoreAdapterProperty::DriverDescription, sizeof(name) - 1, name)))
            name[0] = 0;
        LONGLONG times[64]{};
        const auto count = runningTimes(id, times);
        report(id, name, temperature(id), count, times);
    }
    return S_OK;
}
