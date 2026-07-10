#pragma once

#include "AudioRingBuffer.hpp"
#include "MonoProcessor.hpp"
#include "ProcessingState.hpp"

#include <Windows.h>
#include <array>
#include <atomic>
#include <cstdint>
#include <mutex>
#include <string>
#include <thread>

namespace monoaudio::native {

enum class RouterState : std::uint32_t { Stopped, Starting, Running, Recovering, Error };

struct RouterSnapshot final {
    RouterState state;
    HRESULT lastError;
    std::uint64_t capturedFrames;
    std::uint64_t renderedFrames;
    std::uint64_t underrunFrames;
    std::uint64_t overrunFrames;
    std::uint32_t ringFillFrames;
    std::uint32_t sampleRate;
};

class AudioRouter final {
public:
    AudioRouter();
    ~AudioRouter();
    AudioRouter(const AudioRouter&) = delete;
    AudioRouter& operator=(const AudioRouter&) = delete;

    HRESULT Start(const wchar_t* sourceEndpointId, const wchar_t* targetEndpointId) noexcept;
    void Stop() noexcept;
    void SetParameters(bool monoEnabled, float balance) noexcept;
    [[nodiscard]] RouterSnapshot Snapshot() const noexcept;

private:
    void Worker() noexcept;
    HRESULT Run() noexcept;

    mutable std::mutex lifecycleMutex_;
    std::wstring sourceEndpointId_;
    std::wstring targetEndpointId_;
    HANDLE stopEvent_{};
    std::thread worker_;
    AudioRingBuffer ring_{16'384, 2};
    monoaudio::dsp::AtomicProcessingState parameters_{};
    std::atomic<std::uint8_t> revision_{1};
    std::atomic<RouterState> state_{RouterState::Stopped};
    std::atomic<HRESULT> lastError_{S_OK};
    std::atomic<std::uint64_t> capturedFrames_{0};
    std::atomic<std::uint64_t> renderedFrames_{0};
    std::atomic<std::uint64_t> underrunFrames_{0};
    std::atomic<std::uint64_t> overrunFrames_{0};
};

} // namespace monoaudio::native

