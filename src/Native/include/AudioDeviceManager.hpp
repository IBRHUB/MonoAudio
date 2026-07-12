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

    HRESULT Initialize(AuralisDeviceChangedCallback callback, void* context) noexcept;
    HRESULT Enumerate(AuralisEndpointInfo** endpoints, std::uint32_t* count) noexcept;
private:
    Microsoft::WRL::ComPtr<IMMDeviceEnumerator> enumerator_;
    DeviceNotificationClient* notificationClient_{};
    bool ownsComInitialization_{};
};

} // namespace monoaudio::native
