#include "AudioDeviceManager.hpp"

#include <audioclient.h>
#include <functiondiscoverykeys_devpkey.h>
#include <algorithm>
#include <cwchar>
#include <new>
#include <propvarutil.h>
#include <string>
#include <vector>

namespace monoaudio::native {
namespace {
using Microsoft::WRL::ComPtr;

wchar_t* Duplicate(const wchar_t* value) {
    const wchar_t* source = value != nullptr ? value : L"";
    const std::size_t length = std::wcslen(source);
    auto copy = new wchar_t[length + 1];
    std::wmemcpy(copy, source, length + 1);
    return copy;
}

std::wstring DeviceId(IMMDevice* device) {
    LPWSTR value{};
    const HRESULT result = device->GetId(&value);
    if (FAILED(result)) throw result;
    std::wstring id(value);
    CoTaskMemFree(value);
    return id;
}

std::wstring FriendlyName(IMMDevice* device) {
    ComPtr<IPropertyStore> store;
    if (FAILED(device->OpenPropertyStore(STGM_READ, &store))) return L"Unknown output";
    PROPVARIANT value;
    PropVariantInit(&value);
    const HRESULT result = store->GetValue(PKEY_Device_FriendlyName, &value);
    std::wstring name = SUCCEEDED(result) && value.vt == VT_LPWSTR && value.pwszVal != nullptr
                            ? value.pwszVal : L"Unknown output";
    PropVariantClear(&value);
    return name;
}

void MixFormat(IMMDevice* device, std::uint32_t& channels, std::uint32_t& sampleRate) noexcept {
    ComPtr<IAudioClient> client;
    if (FAILED(device->Activate(__uuidof(IAudioClient), CLSCTX_INPROC_SERVER, nullptr, &client))) return;
    WAVEFORMATEX* format{};
    if (SUCCEEDED(client->GetMixFormat(&format)) && format != nullptr) {
        channels = format->nChannels;
        sampleRate = format->nSamplesPerSec;
        CoTaskMemFree(format);
    }
}

std::wstring DefaultId(IMMDeviceEnumerator* enumerator, ERole role) {
    ComPtr<IMMDevice> device;
    if (FAILED(enumerator->GetDefaultAudioEndpoint(eRender, role, &device))) return {};
    return DeviceId(device.Get());
}
} // namespace

AudioDeviceManager::~AudioDeviceManager() {
    if (enumerator_ && notificationClient_) {
        enumerator_->UnregisterEndpointNotificationCallback(notificationClient_);
    }
    if (notificationClient_) notificationClient_->Release();
    enumerator_.Reset();
    if (ownsComInitialization_) CoUninitialize();
}

HRESULT AudioDeviceManager::Initialize(MonoAudioDeviceChangedCallback callback,
                                       void* context) noexcept {
    const HRESULT comResult = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
    if (SUCCEEDED(comResult)) ownsComInitialization_ = true;
    else if (comResult != RPC_E_CHANGED_MODE) return comResult;

    HRESULT result = CoCreateInstance(__uuidof(MMDeviceEnumerator), nullptr, CLSCTX_INPROC_SERVER,
                                      IID_PPV_ARGS(&enumerator_));
    if (FAILED(result)) return result;
    notificationClient_ = new (std::nothrow) DeviceNotificationClient(callback, context);
    if (!notificationClient_) return E_OUTOFMEMORY;
    result = enumerator_->RegisterEndpointNotificationCallback(notificationClient_);
    return result;
}

HRESULT AudioDeviceManager::Enumerate(MonoAudioEndpointInfo** endpoints,
                                      std::uint32_t* count) noexcept {
    if (endpoints == nullptr || count == nullptr) return E_POINTER;
    *endpoints = nullptr; *count = 0;
    if (!enumerator_) return CO_E_NOTINITIALIZED;
    try {
        ComPtr<IMMDeviceCollection> collection;
        HRESULT result = enumerator_->EnumAudioEndpoints(eRender, DEVICE_STATE_ACTIVE, &collection);
        if (FAILED(result)) return result;
        UINT deviceCount{};
        result = collection->GetCount(&deviceCount);
        if (FAILED(result)) return result;
        const auto defaultMultimedia = DefaultId(enumerator_.Get(), eMultimedia);
        const auto defaultCommunications = DefaultId(enumerator_.Get(), eCommunications);
        struct EndpointValue final {
            std::wstring id;
            std::wstring name;
            std::uint32_t state;
            std::uint32_t channels;
            std::uint32_t sampleRate;
            bool isDefaultMultimedia;
            bool isDefaultCommunications;
        };
        std::vector<EndpointValue> values;
        values.reserve(deviceCount);
        for (UINT index = 0; index < deviceCount; ++index) {
            ComPtr<IMMDevice> device;
            if (FAILED(collection->Item(index, &device))) continue;
            const auto id = DeviceId(device.Get());
            const auto name = FriendlyName(device.Get());
            DWORD state{};
            if (FAILED(device->GetState(&state))) state = DEVICE_STATE_NOTPRESENT;
            std::uint32_t channels{};
            std::uint32_t sampleRate{};
            MixFormat(device.Get(), channels, sampleRate);
            values.push_back({id, name, state, channels, sampleRate,
                              id == defaultMultimedia, id == defaultCommunications});
        }
        if (values.empty()) return S_OK;
        auto resultArray = new MonoAudioEndpointInfo[values.size()]{};
        try {
            for (std::size_t index = 0; index < values.size(); ++index) {
                const auto& value = values[index];
                const auto supportStatus = value.channels == 0
                    ? MonoAudioSupport_Unknown : MonoAudioSupport_Supported;
                resultArray[index] = {Duplicate(value.id.c_str()), Duplicate(value.name.c_str()),
                                      value.state, value.channels, value.sampleRate,
                                      value.isDefaultMultimedia, value.isDefaultCommunications,
                                      supportStatus};
            }
        } catch (...) {
            for (std::size_t index = 0; index < values.size(); ++index) {
                delete[] resultArray[index].id;
                delete[] resultArray[index].friendlyName;
            }
            delete[] resultArray;
            throw;
        }
        *endpoints = resultArray;
        *count = static_cast<std::uint32_t>(values.size());
        return S_OK;
    } catch (HRESULT result) {
        return result;
    } catch (const std::bad_alloc&) {
        return E_OUTOFMEMORY;
    } catch (...) {
        return E_FAIL;
    }
}

HRESULT AudioDeviceManager::GetDefaultId(wchar_t** endpointId) noexcept {
    if (endpointId == nullptr) return E_POINTER;
    *endpointId = nullptr;
    if (!enumerator_) return CO_E_NOTINITIALIZED;
    try {
        const auto id = DefaultId(enumerator_.Get(), eMultimedia);
        if (id.empty()) return E_NOTFOUND;
        *endpointId = Duplicate(id.c_str());
        return S_OK;
    } catch (HRESULT result) {
        return result;
    } catch (const std::bad_alloc&) {
        return E_OUTOFMEMORY;
    } catch (...) {
        return E_FAIL;
    }
}

} // namespace monoaudio::native
