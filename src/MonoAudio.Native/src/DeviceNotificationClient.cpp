#include "DeviceNotificationClient.hpp"

namespace monoaudio::native {

DeviceNotificationClient::DeviceNotificationClient(MonoAudioDeviceChangedCallback callback,
                                                   void* context) noexcept
    : callback_(callback), context_(context) {}

ULONG DeviceNotificationClient::AddRef() noexcept { return ++references_; }

ULONG DeviceNotificationClient::Release() noexcept {
    const auto remaining = --references_;
    if (remaining == 0) delete this;
    return remaining;
}

HRESULT DeviceNotificationClient::QueryInterface(REFIID iid, void** object) noexcept {
    if (object == nullptr) return E_POINTER;
    *object = nullptr;
    if (iid == __uuidof(IUnknown) || iid == __uuidof(IMMNotificationClient)) {
        *object = static_cast<IMMNotificationClient*>(this);
        AddRef();
        return S_OK;
    }
    return E_NOINTERFACE;
}

void DeviceNotificationClient::Notify(MonoAudioDeviceEvent eventType,
                                      LPCWSTR deviceId) const noexcept {
    if (callback_ != nullptr) callback_(eventType, deviceId, context_);
}

HRESULT DeviceNotificationClient::OnDefaultDeviceChanged(EDataFlow flow, ERole,
                                                         LPCWSTR deviceId) noexcept {
    if (flow == eRender) Notify(MonoAudioDevice_DefaultChanged, deviceId);
    return S_OK;
}
HRESULT DeviceNotificationClient::OnDeviceAdded(LPCWSTR deviceId) noexcept {
    Notify(MonoAudioDevice_Added, deviceId); return S_OK;
}
HRESULT DeviceNotificationClient::OnDeviceRemoved(LPCWSTR deviceId) noexcept {
    Notify(MonoAudioDevice_Removed, deviceId); return S_OK;
}
HRESULT DeviceNotificationClient::OnDeviceStateChanged(LPCWSTR deviceId, DWORD) noexcept {
    Notify(MonoAudioDevice_StateChanged, deviceId); return S_OK;
}
HRESULT DeviceNotificationClient::OnPropertyValueChanged(LPCWSTR deviceId,
                                                         const PROPERTYKEY) noexcept {
    Notify(MonoAudioDevice_PropertyChanged, deviceId); return S_OK;
}

} // namespace monoaudio::native

