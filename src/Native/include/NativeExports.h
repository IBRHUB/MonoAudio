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
    MonoAudioSupport_NotSupported = 2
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

using MonoAudioDeviceChangedCallback = void(__stdcall*)(MonoAudioDeviceEvent, const wchar_t*, void*);

enum MonoAudioTrayCommand : std::uint32_t {
    MonoAudioTray_Open = 1,
    MonoAudioTray_CenterBalance = 2,
    MonoAudioTray_Settings = 3,
    MonoAudioTray_Exit = 4,
    MonoAudioTray_ToggleProcessing = 5
};
using MonoAudioTrayCommandCallback = void(__stdcall*)(MonoAudioTrayCommand, void*);

MONOAUDIO_API HRESULT __stdcall MonoAudio_Initialize(MonoAudioDeviceChangedCallback, void*) noexcept;
MONOAUDIO_API void __stdcall MonoAudio_Shutdown() noexcept;
MONOAUDIO_API HRESULT __stdcall MonoAudio_EnumerateRenderEndpoints(MonoAudioEndpointInfo**, std::uint32_t*) noexcept;
MONOAUDIO_API void __stdcall MonoAudio_FreeEndpointInfos(MonoAudioEndpointInfo*, std::uint32_t) noexcept;
MONOAUDIO_API HRESULT __stdcall MonoAudio_CreateTrayIcon(const wchar_t*, MonoAudioTrayCommandCallback, void*) noexcept;
MONOAUDIO_API HRESULT __stdcall MonoAudio_UpdateTrayIcon(const wchar_t*, std::uint32_t, std::uint32_t) noexcept;
MONOAUDIO_API void __stdcall MonoAudio_DestroyTrayIcon() noexcept;
