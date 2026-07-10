#pragma once

#include <algorithm>
#include <cmath>
#include <cstdint>

namespace monoaudio::dsp {

class ParameterRamp final {
public:
    void Reset(float value) noexcept {
        current_ = value;
        target_ = value;
        step_ = 0.0F;
        remaining_ = 0;
    }

    void SetTarget(float target, std::uint32_t sampleRate, float milliseconds) noexcept {
        if (!std::isfinite(target) || sampleRate == 0) {
            return;
        }
        milliseconds = std::clamp(milliseconds, 3.0F, 10.0F);
        const auto frames = std::max<std::uint32_t>(
            1, static_cast<std::uint32_t>(std::lround(sampleRate * milliseconds / 1000.0F)));
        target_ = target;
        remaining_ = frames;
        step_ = (target_ - current_) / static_cast<float>(frames);
    }

    [[nodiscard]] float Next() noexcept {
        if (remaining_ == 0) {
            return current_;
        }
        current_ += step_;
        if (--remaining_ == 0) {
            current_ = target_;
        }
        return current_;
    }

    [[nodiscard]] float Current() const noexcept { return current_; }
    [[nodiscard]] float Target() const noexcept { return target_; }
    [[nodiscard]] std::uint32_t Remaining() const noexcept { return remaining_; }

private:
    float current_{0.0F};
    float target_{0.0F};
    float step_{0.0F};
    std::uint32_t remaining_{0};
};

} // namespace monoaudio::dsp

