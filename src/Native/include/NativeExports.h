#pragma once

#include <Windows.h>
#include <cstdint>

#ifdef AURALIS_NATIVE_EXPORTS
#define AURALIS_API extern "C" __declspec(dllexport)
#else
#define AURALIS_API extern "C" __declspec(dllimport)
#endif

enum AuralisSupportStatus : std::uint32_t {
    AuralisSupport_Unknown = 0,
    AuralisSupport_Supported = 1,
    AuralisSupport_NotSupported = 2
};

enum AuralisDeviceEvent : std::uint32_t {
    AuralisDevice_Added = 1,
    AuralisDevice_Removed = 2,
    AuralisDevice_StateChanged = 3,
    AuralisDevice_DefaultChanged = 4,
    AuralisDevice_PropertyChanged = 5
};

struct AuralisEndpointInfo final {
    wchar_t* id;
    wchar_t* friendlyName;
    std::uint32_t state;
    std::uint32_t channelCount;
    std::uint32_t sampleRate;
    std::uint32_t isDefaultMultimedia;
    std::uint32_t isDefaultCommunications;
    AuralisSupportStatus supportStatus;
};

using AuralisDeviceChangedCallback = void(__stdcall*)(AuralisDeviceEvent, const wchar_t*, void*);

enum AuralisTrayCommand : std::uint32_t {
    AuralisTray_Open = 1,
    AuralisTray_CenterBalance = 2,
    AuralisTray_Settings = 3,
    AuralisTray_Exit = 4,
    AuralisTray_ToggleProcessing = 5
};
using AuralisTrayCommandCallback = void(__stdcall*)(AuralisTrayCommand, void*);

AURALIS_API HRESULT __stdcall Auralis_Initialize(AuralisDeviceChangedCallback, void*) noexcept;
AURALIS_API void __stdcall Auralis_Shutdown() noexcept;
AURALIS_API HRESULT __stdcall Auralis_EnumerateRenderEndpoints(AuralisEndpointInfo**, std::uint32_t*) noexcept;
AURALIS_API void __stdcall Auralis_FreeEndpointInfos(AuralisEndpointInfo*, std::uint32_t) noexcept;
AURALIS_API HRESULT __stdcall Auralis_CreateTrayIcon(const wchar_t*, AuralisTrayCommandCallback, void*) noexcept;
AURALIS_API HRESULT __stdcall Auralis_UpdateTrayIcon(const wchar_t*, std::uint32_t, std::uint32_t) noexcept;
AURALIS_API void __stdcall Auralis_DestroyTrayIcon() noexcept;
