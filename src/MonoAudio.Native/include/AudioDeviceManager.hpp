#pragma once

#include "DeviceNotificationClient.hpp"
#include "NativeExports.h"

#include <mmdeviceapi.h>
#include <wrl/client.h>

namespace monoaudio::native {

class AudioDeviceManager final {
public:
    AudioDeviceManager() = default;
    ~AudioDeviceManager();
    AudioDeviceManager(const AudioDeviceManager&) = delete;
    AudioDeviceManager& operator=(const AudioDeviceManager&) = delete;

    HRESULT Initialize(MonoAudioDeviceChangedCallback callback, void* context) noexcept;
    HRESULT Enumerate(MonoAudioEndpointInfo** endpoints, std::uint32_t* count) noexcept;
    HRESULT GetDefaultId(wchar_t** endpointId) noexcept;

private:
    Microsoft::WRL::ComPtr<IMMDeviceEnumerator> enumerator_;
    DeviceNotificationClient* notificationClient_{};
    bool ownsComInitialization_{};
};

} // namespace monoaudio::native

