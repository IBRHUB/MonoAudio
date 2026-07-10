#pragma once

#include <Windows.h>
#include <cstdint>

#ifdef MONOAUDIO_NATIVE_EXPORTS
#define MONOAUDIO_API extern "C" __declspec(dllexport)
#else
#define MONOAUDIO_API extern "C" __declspec(dllimport)
#endif

enum MonoAudioSupportStatus : std::uint32_t {
    MonoAudioSupport_Unknown = 0,
    MonoAudioSupport_Supported = 1,
    MonoAudioSupport_NotSupported = 2,
    MonoAudioSupport_ConfigurationError = 3
};

enum MonoAudioDeviceEvent : std::uint32_t {
    MonoAudioDevice_Added = 1,
    MonoAudioDevice_Removed = 2,
    MonoAudioDevice_StateChanged = 3,
    MonoAudioDevice_DefaultChanged = 4,
    MonoAudioDevice_PropertyChanged = 5
};

struct MonoAudioEndpointInfo final {
    wchar_t* id;
    wchar_t* friendlyName;
    std::uint32_t state;
    std::uint32_t channelCount;
    std::uint32_t sampleRate;
    std::uint32_t isDefaultMultimedia;
    std::uint32_t isDefaultCommunications;
    MonoAudioSupportStatus supportStatus;
};

using MonoAudioDeviceChangedCallback = void(__stdcall*)(MonoAudioDeviceEvent eventType,
                                                        const wchar_t* endpointId,
                                                        void* context);

enum MonoAudioTrayCommand : std::uint32_t {
    MonoAudioTray_Open = 1,
    MonoAudioTray_ToggleMono = 2,
    MonoAudioTray_CenterBalance = 3,
    MonoAudioTray_Settings = 4,
    MonoAudioTray_Exit = 5
};
using MonoAudioTrayCommandCallback = void(__stdcall*)(MonoAudioTrayCommand command, void* context);

MONOAUDIO_API HRESULT __stdcall MonoAudio_Initialize(
    MonoAudioDeviceChangedCallback callback, void* context) noexcept;
MONOAUDIO_API void __stdcall MonoAudio_Shutdown() noexcept;
MONOAUDIO_API HRESULT __stdcall MonoAudio_EnumerateRenderEndpoints(
    MonoAudioEndpointInfo** endpoints, std::uint32_t* count) noexcept;
MONOAUDIO_API void __stdcall MonoAudio_FreeEndpointInfos(
    MonoAudioEndpointInfo* endpoints, std::uint32_t count) noexcept;
MONOAUDIO_API HRESULT __stdcall MonoAudio_GetDefaultRenderEndpointId(
    wchar_t** endpointId) noexcept;
MONOAUDIO_API void __stdcall MonoAudio_FreeString(wchar_t* value) noexcept;
MONOAUDIO_API HRESULT __stdcall MonoAudio_CreateTrayIcon(
    const wchar_t* tooltip, MonoAudioTrayCommandCallback callback, void* context) noexcept;
MONOAUDIO_API HRESULT __stdcall MonoAudio_UpdateTrayIcon(
    const wchar_t* tooltip, std::uint32_t monoEnabled, std::uint32_t followDefault) noexcept;
MONOAUDIO_API void __stdcall MonoAudio_DestroyTrayIcon() noexcept;

enum MonoAudioRouterState : std::uint32_t {
    MonoAudioRouter_Stopped = 0,
    MonoAudioRouter_Starting = 1,
    MonoAudioRouter_Running = 2,
    MonoAudioRouter_Recovering = 3,
    MonoAudioRouter_Error = 4
};
struct MonoAudioRouterSnapshot final {
    MonoAudioRouterState state;
    HRESULT lastError;
    std::uint64_t capturedFrames;
    std::uint64_t renderedFrames;
    std::uint64_t underrunFrames;
    std::uint64_t overrunFrames;
    std::uint32_t ringFillFrames;
    std::uint32_t sampleRate;
};
MONOAUDIO_API HRESULT __stdcall MonoAudio_RouterStart(
    const wchar_t* sourceEndpointId, const wchar_t* targetEndpointId) noexcept;
MONOAUDIO_API void __stdcall MonoAudio_RouterStop() noexcept;
MONOAUDIO_API void __stdcall MonoAudio_RouterSetParameters(
    std::uint32_t monoEnabled, float balance) noexcept;
MONOAUDIO_API MonoAudioRouterSnapshot __stdcall MonoAudio_RouterGetSnapshot() noexcept;
