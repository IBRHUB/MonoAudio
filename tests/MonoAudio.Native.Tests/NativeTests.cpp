#include "NativeExports.h"
#include "AudioRingBuffer.hpp"

#include <Windows.h>
#include <cstdint>
#include <iostream>
#include <array>

bool TestRingBuffer() {
    monoaudio::native::AudioRingBuffer ring(4, 2);
    const std::array<float, 6> first{1, 2, 3, 4, 5, 6};
    std::array<float, 8> output{};
    if (ring.Write(first.data(), 3) != 3 || ring.AvailableFrames() != 3) return false;
    if (ring.Read(output.data(), 2) != 2 || output[0] != 1 || output[3] != 4) return false;
    const std::array<float, 6> second{7, 8, 9, 10, 11, 12};
    if (ring.Write(second.data(), 3) != 3 || ring.AvailableFrames() != 4) return false;
    output.fill(0);
    if (ring.Read(output.data(), 4) != 4) return false;
    const std::array<float, 8> expected{5, 6, 7, 8, 9, 10, 11, 12};
    if (output != expected || ring.AvailableFrames() != 0) return false;
    return ring.Write(expected.data(), 8) == 4;
}

namespace {
void __stdcall OnDeviceChanged(MonoAudioDeviceEvent, const wchar_t*, void*) {
}
}

int wmain() {
    if (!TestRingBuffer()) {
        std::wcerr << L"FAIL: SPSC audio ring buffer\n";
        return 1;
    }
    if (MonoAudio_RouterStart(L"same", L"same") != E_INVALIDARG) {
        std::wcerr << L"FAIL: router accepted identical source and target\n";
        return 1;
    }
    MonoAudio_RouterSetParameters(1, 0.5F);
    const auto router = MonoAudio_RouterGetSnapshot();
    if (router.state != MonoAudioRouter_Stopped || router.sampleRate != 48'000) {
        std::wcerr << L"FAIL: router snapshot defaults\n";
        return 1;
    }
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
        const auto expectedSupport = endpoint.channelCount == 0
            ? MonoAudioSupport_Unknown : MonoAudioSupport_Supported;
        if (endpoint.id == nullptr || endpoint.friendlyName == nullptr ||
            endpoint.supportStatus != expectedSupport) {
            std::wcerr << L"FAIL: invalid or dishonest endpoint record\n";
            MonoAudio_FreeEndpointInfos(endpoints, count);
            MonoAudio_Shutdown();
            return 1;
        }
        std::wcout << L"- " << endpoint.friendlyName << L" | channels=" << endpoint.channelCount
                   << L" rate=" << endpoint.sampleRate
                   << (endpoint.isDefaultMultimedia ? L" | default" : L"")
                   << (endpoint.supportStatus == MonoAudioSupport_Supported
                           ? L" | router target\n" : L" | format unknown\n");
    }
    MonoAudio_FreeEndpointInfos(endpoints, count);

    wchar_t* defaultId{};
    const HRESULT defaultResult = MonoAudio_GetDefaultRenderEndpointId(&defaultId);
    if (SUCCEEDED(defaultResult)) {
        if (defaultId == nullptr || *defaultId == L'\0') {
            std::wcerr << L"FAIL: default endpoint ID is empty\n";
            MonoAudio_FreeString(defaultId);
            MonoAudio_Shutdown();
            return 1;
        }
        MonoAudio_FreeString(defaultId);
    } else if (defaultResult != HRESULT_FROM_WIN32(ERROR_NOT_FOUND)) {
        std::wcerr << L"FAIL: default endpoint HRESULT=0x" << std::hex << defaultResult << L'\n';
        MonoAudio_Shutdown();
        return 1;
    }

    MonoAudio_Shutdown();
    std::wcout << L"PASS: ring buffer, router guard, native enumeration, ownership, default lookup, and support status\n";
    return 0;
}
