#include "AudioDeviceManager.hpp"
#include "AudioRouter.hpp"
#include "NativeExports.h"

#include <memory>
#include <mutex>
#include <new>

namespace {
std::mutex managerMutex;
std::unique_ptr<monoaudio::native::AudioDeviceManager> manager;
monoaudio::native::AudioRouter audioRouter;
}

HRESULT __stdcall MonoAudio_Initialize(MonoAudioDeviceChangedCallback callback,
                                       void* context) noexcept {
    std::scoped_lock lock(managerMutex);
    if (manager) return HRESULT_FROM_WIN32(ERROR_ALREADY_INITIALIZED);
    std::unique_ptr<monoaudio::native::AudioDeviceManager> candidate(
        new (std::nothrow) monoaudio::native::AudioDeviceManager());
    if (!candidate) return E_OUTOFMEMORY;
    const HRESULT result = candidate->Initialize(callback, context);
    if (FAILED(result)) return result;
    manager = std::move(candidate);
    return S_OK;
}

void __stdcall MonoAudio_Shutdown() noexcept {
    std::scoped_lock lock(managerMutex);
    audioRouter.Stop();
    manager.reset();
}

HRESULT __stdcall MonoAudio_EnumerateRenderEndpoints(MonoAudioEndpointInfo** endpoints,
                                                     std::uint32_t* count) noexcept {
    std::scoped_lock lock(managerMutex);
    return manager ? manager->Enumerate(endpoints, count) : CO_E_NOTINITIALIZED;
}

void __stdcall MonoAudio_FreeEndpointInfos(MonoAudioEndpointInfo* endpoints,
                                           std::uint32_t count) noexcept {
    if (!endpoints) return;
    for (std::uint32_t index = 0; index < count; ++index) {
        delete[] endpoints[index].id;
        delete[] endpoints[index].friendlyName;
    }
    delete[] endpoints;
}

HRESULT __stdcall MonoAudio_GetDefaultRenderEndpointId(wchar_t** endpointId) noexcept {
    std::scoped_lock lock(managerMutex);
    return manager ? manager->GetDefaultId(endpointId) : CO_E_NOTINITIALIZED;
}

void __stdcall MonoAudio_FreeString(wchar_t* value) noexcept { delete[] value; }

HRESULT __stdcall MonoAudio_RouterStart(const wchar_t* sourceEndpointId,
                                        const wchar_t* targetEndpointId) noexcept {
    return audioRouter.Start(sourceEndpointId, targetEndpointId);
}

void __stdcall MonoAudio_RouterStop() noexcept { audioRouter.Stop(); }

void __stdcall MonoAudio_RouterSetParameters(std::uint32_t monoEnabled, float balance) noexcept {
    audioRouter.SetParameters(monoEnabled != 0, balance);
}

MonoAudioRouterSnapshot __stdcall MonoAudio_RouterGetSnapshot() noexcept {
    const auto value = audioRouter.Snapshot();
    return {static_cast<MonoAudioRouterState>(value.state), value.lastError,
            value.capturedFrames, value.renderedFrames, value.underrunFrames,
            value.overrunFrames, value.ringFillFrames, value.sampleRate};
}
