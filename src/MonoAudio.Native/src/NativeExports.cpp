#include "AudioDeviceManager.hpp"
#include "NativeExports.h"

#include <memory>
#include <mutex>
#include <new>

namespace {
std::mutex managerMutex;
std::unique_ptr<monoaudio::native::AudioDeviceManager> manager;
}

HRESULT __stdcall MonoAudio_Initialize(MonoAudioDeviceChangedCallback callback, void* context) noexcept {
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
