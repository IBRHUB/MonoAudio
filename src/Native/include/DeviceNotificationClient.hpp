#pragma once

#include "NativeExports.h"

#include <mmdeviceapi.h>
#include <atomic>

namespace monoaudio::native {

class DeviceNotificationClient final : public IMMNotificationClient {
public:
    DeviceNotificationClient(MonoAudioDeviceChangedCallback callback, void* context) noexcept;

    ULONG STDMETHODCALLTYPE AddRef() noexcept override;
    ULONG STDMETHODCALLTYPE Release() noexcept override;
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID iid, void** object) noexcept override;
    HRESULT STDMETHODCALLTYPE OnDefaultDeviceChanged(EDataFlow flow, ERole role,
                                                     LPCWSTR deviceId) noexcept override;
    HRESULT STDMETHODCALLTYPE OnDeviceAdded(LPCWSTR deviceId) noexcept override;
    HRESULT STDMETHODCALLTYPE OnDeviceRemoved(LPCWSTR deviceId) noexcept override;
    HRESULT STDMETHODCALLTYPE OnDeviceStateChanged(LPCWSTR deviceId, DWORD newState) noexcept override;
    HRESULT STDMETHODCALLTYPE OnPropertyValueChanged(LPCWSTR deviceId,
                                                     const PROPERTYKEY key) noexcept override;

private:
    void Notify(MonoAudioDeviceEvent eventType, LPCWSTR deviceId) const noexcept;

    std::atomic<ULONG> references_{1};
    MonoAudioDeviceChangedCallback callback_{};
    void* context_{};
};

} // namespace monoaudio::native

