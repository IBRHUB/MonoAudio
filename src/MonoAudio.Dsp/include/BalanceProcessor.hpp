#pragma once

#include <algorithm>
#include <cmath>

namespace monoaudio::dsp {

struct StereoGains final {
    float left;
    float right;
};

class BalanceProcessor final {
public:
    [[nodiscard]] static constexpr StereoGains Gains(float balance) noexcept {
        balance = std::clamp(balance, -1.0F, 1.0F);
        if (balance <= 0.0F) {
            return {1.0F, 1.0F + balance};
        }
        return {1.0F - balance, 1.0F};
    }
};

} // namespace monoaudio::dsp

