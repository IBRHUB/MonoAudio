#pragma once

#include "ParameterRamp.hpp"
#include "ProcessingState.hpp"

#include <cstddef>
#include <cstdint>

namespace monoaudio::dsp {

enum class ProcessResult : std::uint8_t {
    Processed,
    BypassedMono,
    BypassedUnsupported,
    InvalidBuffer
};

class MonoProcessor final {
public:
    [[nodiscard]] bool Prepare(std::uint32_t sampleRate, ProcessingState initialState,
                               float rampMilliseconds = 5.0F) noexcept;
    [[nodiscard]] ProcessResult Process(const float* input, float* output,
                                        std::size_t frameCount, std::uint32_t channelCount,
                                        std::uint64_t packedState) noexcept;
    [[nodiscard]] std::uint64_t FailureCount() const noexcept { return failureCount_; }
    [[nodiscard]] std::uint32_t SampleRate() const noexcept { return sampleRate_; }

private:
    void ApplyTarget(std::uint64_t packedState) noexcept;
    static void Copy(const float* input, float* output, std::size_t samples) noexcept;

    std::uint32_t sampleRate_{0};
    float rampMilliseconds_{5.0F};
    std::uint64_t lastState_{0};
    ParameterRamp monoRamp_{};
    ParameterRamp leftRamp_{};
    ParameterRamp rightRamp_{};
    std::uint64_t failureCount_{0};
};

} // namespace monoaudio::dsp

