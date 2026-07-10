#pragma once

#include "BalanceProcessor.hpp"

#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstdint>

namespace monoaudio::dsp {

struct ProcessingState final {
    std::uint8_t schemaVersion{1};
    std::uint8_t revision{0};
    bool effectEnabled{false};
    bool monoEnabled{false};
    float monoAmount{0.0F};
    float balance{0.0F};
    float leftGain{1.0F};
    float rightGain{1.0F};
};

class PackedProcessingState final {
public:
    // One 64-bit word makes publication lock-free on supported x64 targets.
    [[nodiscard]] static std::uint64_t Pack(ProcessingState state) noexcept {
        state.monoAmount = FiniteClamp(state.monoAmount, 0.0F, 1.0F, 0.0F);
        state.balance = FiniteClamp(state.balance, -1.0F, 1.0F, 0.0F);
        const auto gains = BalanceProcessor::Gains(state.balance);
        state.leftGain = state.effectEnabled ? gains.left : 1.0F;
        state.rightGain = state.effectEnabled ? gains.right : 1.0F;
        if (!state.effectEnabled) {
            state.monoAmount = 0.0F;
            state.monoEnabled = false;
        } else {
            state.monoAmount = state.monoEnabled ? 1.0F : 0.0F;
        }

        std::uint64_t word = state.schemaVersion & 0x0FU;
        word |= static_cast<std::uint64_t>(state.revision) << 4U;
        word |= static_cast<std::uint64_t>(state.effectEnabled) << 12U;
        word |= static_cast<std::uint64_t>(state.monoEnabled) << 13U;
        word |= QuantizeUnit(state.monoAmount) << 14U;
        word |= QuantizeBalance(state.balance) << 24U;
        word |= QuantizeUnit(state.leftGain) << 35U;
        word |= QuantizeUnit(state.rightGain) << 45U;
        return word;
    }

    [[nodiscard]] static ProcessingState Unpack(std::uint64_t word) noexcept {
        ProcessingState state{};
        state.schemaVersion = static_cast<std::uint8_t>(word & 0x0FU);
        state.revision = static_cast<std::uint8_t>((word >> 4U) & 0xFFU);
        state.effectEnabled = ((word >> 12U) & 1U) != 0;
        state.monoEnabled = ((word >> 13U) & 1U) != 0;
        state.monoAmount = DequantizeUnit((word >> 14U) & 0x3FFU);
        state.balance = DequantizeBalance((word >> 24U) & 0x7FFU);
        state.leftGain = DequantizeUnit((word >> 35U) & 0x3FFU);
        state.rightGain = DequantizeUnit((word >> 45U) & 0x3FFU);
        return state;
    }

private:
    [[nodiscard]] static float FiniteClamp(float value, float low, float high, float fallback) noexcept {
        return std::isfinite(value) ? std::clamp(value, low, high) : fallback;
    }
    [[nodiscard]] static std::uint64_t QuantizeUnit(float value) noexcept {
        return static_cast<std::uint64_t>(std::lround(std::clamp(value, 0.0F, 1.0F) * 1023.0F));
    }
    [[nodiscard]] static float DequantizeUnit(std::uint64_t value) noexcept {
        return static_cast<float>(value) / 1023.0F;
    }
    [[nodiscard]] static std::uint64_t QuantizeBalance(float value) noexcept {
        return static_cast<std::uint64_t>(std::lround((std::clamp(value, -1.0F, 1.0F) + 1.0F) * 1023.5F));
    }
    [[nodiscard]] static float DequantizeBalance(std::uint64_t value) noexcept {
        return static_cast<float>(value) / 1023.5F - 1.0F;
    }
};

class AtomicProcessingState final {
public:
    AtomicProcessingState() noexcept : value_(PackedProcessingState::Pack({})) {}
    explicit AtomicProcessingState(ProcessingState state) noexcept : value_(PackedProcessingState::Pack(state)) {}

    void Store(ProcessingState state) noexcept {
        value_.store(PackedProcessingState::Pack(state), std::memory_order_release);
    }
    [[nodiscard]] std::uint64_t LoadPacked() const noexcept {
        return value_.load(std::memory_order_acquire);
    }
    [[nodiscard]] ProcessingState Load() const noexcept {
        return PackedProcessingState::Unpack(LoadPacked());
    }
    [[nodiscard]] bool IsLockFree() const noexcept { return value_.is_lock_free(); }

private:
    std::atomic<std::uint64_t> value_;
};

} // namespace monoaudio::dsp

