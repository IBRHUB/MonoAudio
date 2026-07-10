#include "AudioRouter.hpp"

#include <audioclient.h>
#include <avrt.h>
#include <ksmedia.h>
#include <mmdeviceapi.h>
#include <wrl/client.h>
#include <algorithm>
#include <cmath>
#include <cstring>
#include <cwchar>
#include <new>

namespace monoaudio::native {
namespace {
using Microsoft::WRL::ComPtr;
constexpr std::uint32_t kSampleRate = 48'000;
constexpr std::uint32_t kChannels = 2;
constexpr std::size_t kScratchFrames = 4'096;

WAVEFORMATEXTENSIBLE StereoFloatFormat() noexcept {
    WAVEFORMATEXTENSIBLE format{};
    format.Format.wFormatTag = WAVE_FORMAT_EXTENSIBLE;
    format.Format.nChannels = kChannels;
    format.Format.nSamplesPerSec = kSampleRate;
    format.Format.wBitsPerSample = 32;
    format.Format.nBlockAlign = kChannels * sizeof(float);
    format.Format.nAvgBytesPerSec = format.Format.nSamplesPerSec * format.Format.nBlockAlign;
    format.Format.cbSize = sizeof(WAVEFORMATEXTENSIBLE) - sizeof(WAVEFORMATEX);
    format.Samples.wValidBitsPerSample = 32;
    format.dwChannelMask = SPEAKER_FRONT_LEFT | SPEAKER_FRONT_RIGHT;
    format.SubFormat = KSDATAFORMAT_SUBTYPE_IEEE_FLOAT;
    return format;
}
}

AudioRouter::AudioRouter() {
    stopEvent_ = CreateEventW(nullptr, TRUE, FALSE, nullptr);
    SetParameters(false, 0.0F);
}

AudioRouter::~AudioRouter() {
    Stop();
    if (stopEvent_) CloseHandle(stopEvent_);
}

HRESULT AudioRouter::Start(const wchar_t* sourceEndpointId,
                           const wchar_t* targetEndpointId) noexcept {
    if (!sourceEndpointId || !*sourceEndpointId || !targetEndpointId || !*targetEndpointId)
        return E_INVALIDARG;
    if (std::wcscmp(sourceEndpointId, targetEndpointId) == 0) return E_INVALIDARG;
    std::scoped_lock lock(lifecycleMutex_);
    if (worker_.joinable()) return HRESULT_FROM_WIN32(ERROR_ALREADY_INITIALIZED);
    try {
        sourceEndpointId_ = sourceEndpointId;
        targetEndpointId_ = targetEndpointId;
        ring_.Reset();
        capturedFrames_ = renderedFrames_ = underrunFrames_ = overrunFrames_ = 0;
        lastError_ = S_OK;
        state_ = RouterState::Starting;
        ResetEvent(stopEvent_);
        worker_ = std::thread(&AudioRouter::Worker, this);
        return S_OK;
    } catch (const std::bad_alloc&) {
        state_ = RouterState::Error;
        lastError_ = E_OUTOFMEMORY;
        return E_OUTOFMEMORY;
    } catch (...) {
        state_ = RouterState::Error;
        lastError_ = E_FAIL;
        return E_FAIL;
    }
}

void AudioRouter::Stop() noexcept {
    std::thread worker;
    {
        std::scoped_lock lock(lifecycleMutex_);
        if (!worker_.joinable()) { state_ = RouterState::Stopped; return; }
        SetEvent(stopEvent_);
        worker = std::move(worker_);
    }
    worker.join();
    ring_.Reset();
    state_ = RouterState::Stopped;
}

void AudioRouter::SetParameters(bool monoEnabled, float balance) noexcept {
    monoaudio::dsp::ProcessingState state{};
    state.effectEnabled = true;
    state.monoEnabled = monoEnabled;
    state.balance = std::isfinite(balance) ? std::clamp(balance, -1.0F, 1.0F) : 0.0F;
    state.revision = revision_.fetch_add(1, std::memory_order_relaxed);
    parameters_.Store(state);
}

RouterSnapshot AudioRouter::Snapshot() const noexcept {
    return {state_.load(), lastError_.load(), capturedFrames_.load(), renderedFrames_.load(),
            underrunFrames_.load(), overrunFrames_.load(),
            static_cast<std::uint32_t>(ring_.AvailableFrames()), kSampleRate};
}

void AudioRouter::Worker() noexcept {
    const HRESULT result = Run();
    if (FAILED(result) && WaitForSingleObject(stopEvent_, 0) != WAIT_OBJECT_0) {
        lastError_ = result;
        state_ = RouterState::Error;
    }
}

HRESULT AudioRouter::Run() noexcept {
    HRESULT result = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
    const bool uninitialize = SUCCEEDED(result);
    if (FAILED(result) && result != RPC_E_CHANGED_MODE) return result;
    DWORD mmcssTaskIndex{};
    HANDLE mmcss = AvSetMmThreadCharacteristicsW(L"Pro Audio", &mmcssTaskIndex);
    HANDLE captureEvent = CreateEventW(nullptr, FALSE, FALSE, nullptr);
    HANDLE renderEvent = CreateEventW(nullptr, FALSE, FALSE, nullptr);
    if (!captureEvent || !renderEvent) {
        result = HRESULT_FROM_WIN32(GetLastError());
        goto cleanup;
    }

    {
        ComPtr<IMMDeviceEnumerator> enumerator;
        ComPtr<IMMDevice> sourceDevice, targetDevice;
        ComPtr<IAudioClient> captureClient, renderClient;
        ComPtr<IAudioCaptureClient> captureService;
        ComPtr<IAudioRenderClient> renderService;
        result = CoCreateInstance(__uuidof(MMDeviceEnumerator), nullptr, CLSCTX_INPROC_SERVER,
                                  IID_PPV_ARGS(&enumerator));
        if (FAILED(result)) goto cleanup;
        result = enumerator->GetDevice(sourceEndpointId_.c_str(), &sourceDevice);
        if (FAILED(result)) goto cleanup;
        result = enumerator->GetDevice(targetEndpointId_.c_str(), &targetDevice);
        if (FAILED(result)) goto cleanup;
        result = sourceDevice->Activate(__uuidof(IAudioClient), CLSCTX_INPROC_SERVER, nullptr,
                                        &captureClient);
        if (FAILED(result)) goto cleanup;
        result = targetDevice->Activate(__uuidof(IAudioClient), CLSCTX_INPROC_SERVER, nullptr,
                                        &renderClient);
        if (FAILED(result)) goto cleanup;

        auto format = StereoFloatFormat();
        constexpr DWORD conversionFlags = AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM |
                                          AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY;
        result = captureClient->Initialize(AUDCLNT_SHAREMODE_SHARED,
            AUDCLNT_STREAMFLAGS_LOOPBACK | AUDCLNT_STREAMFLAGS_EVENTCALLBACK | conversionFlags,
            200'000, 0, &format.Format, nullptr);
        if (FAILED(result)) goto cleanup;
        result = renderClient->Initialize(AUDCLNT_SHAREMODE_SHARED,
            AUDCLNT_STREAMFLAGS_EVENTCALLBACK | conversionFlags, 200'000, 0,
            &format.Format, nullptr);
        if (FAILED(result)) goto cleanup;
        result = captureClient->SetEventHandle(captureEvent);
        if (FAILED(result)) goto cleanup;
        result = renderClient->SetEventHandle(renderEvent);
        if (FAILED(result)) goto cleanup;
        result = captureClient->GetService(IID_PPV_ARGS(&captureService));
        if (FAILED(result)) goto cleanup;
        result = renderClient->GetService(IID_PPV_ARGS(&renderService));
        if (FAILED(result)) goto cleanup;

        monoaudio::dsp::MonoProcessor processor;
        if (!processor.Prepare(kSampleRate, parameters_.Load())) { result = E_FAIL; goto cleanup; }
        std::array<float, kScratchFrames * kChannels> scratch{};
        result = renderClient->Start();
        if (FAILED(result)) goto cleanup;
        result = captureClient->Start();
        if (FAILED(result)) { renderClient->Stop(); goto cleanup; }
        state_ = RouterState::Running;
        HANDLE events[]{stopEvent_, captureEvent, renderEvent};

        bool running = true;
        while (running) {
            const DWORD wait = WaitForMultipleObjects(ARRAYSIZE(events), events, FALSE, INFINITE);
            if (wait == WAIT_OBJECT_0) break;
            if (wait == WAIT_OBJECT_0 + 1) {
                UINT32 packetFrames{};
                while (SUCCEEDED(captureService->GetNextPacketSize(&packetFrames)) && packetFrames > 0) {
                    BYTE* bytes{}; DWORD flags{}; UINT64 devicePosition{}, qpcPosition{};
                    result = captureService->GetBuffer(&bytes, &packetFrames, &flags,
                                                       &devicePosition, &qpcPosition);
                    if (FAILED(result)) { running = false; break; }
                    std::size_t offset{};
                    while (offset < packetFrames) {
                        const auto chunk = std::min<std::size_t>(kScratchFrames, packetFrames - offset);
                        const float* input = reinterpret_cast<const float*>(bytes) + offset * kChannels;
                        if ((flags & AUDCLNT_BUFFERFLAGS_SILENT) != 0) {
                            std::fill_n(scratch.data(), chunk * kChannels, 0.0F);
                        } else {
                            const auto processResult = processor.Process(
                                input, scratch.data(), chunk, kChannels, parameters_.LoadPacked());
                            if (processResult == monoaudio::dsp::ProcessResult::InvalidBuffer) {
                                std::memcpy(scratch.data(), input, chunk * kChannels * sizeof(float));
                            }
                        }
                        const auto written = ring_.Write(scratch.data(), chunk);
                        if (written < chunk) overrunFrames_ += chunk - written;
                        offset += chunk;
                    }
                    capturedFrames_ += packetFrames;
                    captureService->ReleaseBuffer(packetFrames);
                }
            } else if (wait == WAIT_OBJECT_0 + 2) {
                UINT32 bufferFrames{}, padding{};
                result = renderClient->GetBufferSize(&bufferFrames);
                if (FAILED(result)) { running = false; break; }
                result = renderClient->GetCurrentPadding(&padding);
                if (FAILED(result)) { running = false; break; }
                const UINT32 available = bufferFrames - padding;
                if (available == 0) continue;
                BYTE* bytes{};
                result = renderService->GetBuffer(available, &bytes);
                if (FAILED(result)) { running = false; break; }
                auto* output = reinterpret_cast<float*>(bytes);
                const auto read = ring_.Read(output, available);
                if (read < available) {
                    std::fill(output + read * kChannels, output + available * kChannels, 0.0F);
                    underrunFrames_ += available - read;
                }
                renderedFrames_ += available;
                renderService->ReleaseBuffer(available, 0);
            } else {
                result = HRESULT_FROM_WIN32(GetLastError());
                break;
            }
        }
        captureClient->Stop();
        renderClient->Stop();
    }

cleanup:
    if (captureEvent) CloseHandle(captureEvent);
    if (renderEvent) CloseHandle(renderEvent);
    if (mmcss) AvRevertMmThreadCharacteristics(mmcss);
    if (uninitialize) CoUninitialize();
    return result;
}

} // namespace monoaudio::native
