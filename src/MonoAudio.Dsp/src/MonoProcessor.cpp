#include "MonoProcessor.hpp"

#include <algorithm>
#include <cmath>
#include <cstring>

namespace monoaudio::dsp {

bool MonoProcessor::Prepare(std::uint32_t sampleRate, ProcessingState initialState,
                            float rampMilliseconds) noexcept {
    if (sampleRate == 0 || !std::isfinite(rampMilliseconds)) {
        ++failureCount_;
        return false;
    }
    sampleRate_ = sampleRate;
    rampMilliseconds_ = std::clamp(rampMilliseconds, 3.0F, 10.0F);
    lastState_ = PackedProcessingState::Pack(initialState);
    const auto state = PackedProcessingState::Unpack(lastState_);
    monoRamp_.Reset(state.monoAmount);
    leftRamp_.Reset(state.leftGain);
    rightRamp_.Reset(state.rightGain);
    return true;
}

void MonoProcessor::ApplyTarget(std::uint64_t packedState) noexcept {
    if (packedState == lastState_) {
        return;
    }
    const auto state = PackedProcessingState::Unpack(packedState);
    monoRamp_.SetTarget(state.monoAmount, sampleRate_, rampMilliseconds_);
    leftRamp_.SetTarget(state.leftGain, sampleRate_, rampMilliseconds_);
    rightRamp_.SetTarget(state.rightGain, sampleRate_, rampMilliseconds_);
    lastState_ = packedState;
}

ProcessResult MonoProcessor::Process(const float* input, float* output,
                                     std::size_t frameCount, std::uint32_t channelCount,
                                     std::uint64_t packedState) noexcept {
    if (frameCount == 0) {
        return ProcessResult::Processed;
    }
    if (input == nullptr || output == nullptr || sampleRate_ == 0 || channelCount == 0) {
        ++failureCount_;
        return ProcessResult::InvalidBuffer;
    }
    if (channelCount == 1) {
        Copy(input, output, frameCount);
        return ProcessResult::BypassedMono;
    }
    if (channelCount != 2) {
        Copy(input, output, frameCount * channelCount);
        ++failureCount_;
        return ProcessResult::BypassedUnsupported;
    }

    ApplyTarget(packedState);
    for (std::size_t frame = 0; frame < frameCount; ++frame) {
        const auto offset = frame * 2;
        const float left = input[offset];
        const float right = input[offset + 1];
        if (!std::isfinite(left) || !std::isfinite(right)) {
            output[offset] = left;
            output[offset + 1] = right;
            continue;
        }
        const float monoAmount = monoRamp_.Next();
        const float leftGain = leftRamp_.Next();
        const float rightGain = rightRamp_.Next();
        const float mono = 0.5F * (left + right);
        const float mixedLeft = left + (mono - left) * monoAmount;
        const float mixedRight = right + (mono - right) * monoAmount;
        output[offset] = mixedLeft * leftGain;
        output[offset + 1] = mixedRight * rightGain;
    }
    return ProcessResult::Processed;
}

void MonoProcessor::Copy(const float* input, float* output, std::size_t samples) noexcept {
    if (input != output) {
        std::memcpy(output, input, samples * sizeof(float));
    }
}

} // namespace monoaudio::dsp

