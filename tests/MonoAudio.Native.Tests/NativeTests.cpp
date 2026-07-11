#include "NativeExports.h"

#include <Windows.h>
#include <cstdint>
#include <iostream>

namespace {
void __stdcall OnDeviceChanged(MonoAudioDeviceEvent, const wchar_t*, void*) {}
}

int wmain() {
    const HRESULT initialized = MonoAudio_Initialize(OnDeviceChanged, nullptr);
    if (FAILED(initialized)) {
        std::wcerr << L"FAIL: initialization HRESULT=0x" << std::hex << initialized << L'\n';
        return 1;
    }

    MonoAudioEndpointInfo* endpoints{};
    std::uint32_t count{};
    const HRESULT enumerated = MonoAudio_EnumerateRenderEndpoints(&endpoints, &count);
    if (FAILED(enumerated)) {
        std::wcerr << L"FAIL: enumeration HRESULT=0x" << std::hex << enumerated << L'\n';
        MonoAudio_Shutdown();
        return 1;
    }

    std::wcout << L"Active render endpoints: " << count << L'\n';
    for (std::uint32_t index = 0; index < count; ++index) {
        const auto& endpoint = endpoints[index];
        const auto expected = endpoint.channelCount == 0
            ? MonoAudioSupport_Unknown : MonoAudioSupport_Supported;
        if (!endpoint.id || !*endpoint.id || !endpoint.friendlyName || !*endpoint.friendlyName ||
            endpoint.supportStatus != expected) {
            std::wcerr << L"FAIL: invalid endpoint record\n";
            MonoAudio_FreeEndpointInfos(endpoints, count);
            MonoAudio_Shutdown();
            return 1;
        }
        std::wcout << L"- " << endpoint.friendlyName << L" | " << endpoint.channelCount
                   << L" ch @ " << endpoint.sampleRate
                   << (endpoint.isDefaultMultimedia ? L" | default" : L"") << L'\n';
    }
    MonoAudio_FreeEndpointInfos(endpoints, count);
    MonoAudio_Shutdown();
    std::wcout << L"PASS: endpoint enumeration and ownership\n";
    return 0;
}
