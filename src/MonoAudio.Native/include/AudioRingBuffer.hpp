#pragma once

#include <algorithm>
#include <atomic>
#include <cstddef>
#include <cstdint>
#include <cstring>
#include <vector>

namespace monoaudio::native {

class AudioRingBuffer final {
public:
    explicit AudioRingBuffer(std::size_t capacityFrames, std::uint32_t channels)
        : storage_(capacityFrames * channels), capacityFrames_(capacityFrames), channels_(channels) {}

    AudioRingBuffer(const AudioRingBuffer&) = delete;
    AudioRingBuffer& operator=(const AudioRingBuffer&) = delete;

    void Reset() noexcept {
        readFrame_.store(0, std::memory_order_relaxed);
        writeFrame_.store(0, std::memory_order_relaxed);
    }

    [[nodiscard]] std::size_t Write(const float* source, std::size_t frames) noexcept {
        if (!source || frames == 0) return 0;
        const auto write = writeFrame_.load(std::memory_order_relaxed);
        const auto read = readFrame_.load(std::memory_order_acquire);
        const auto used = static_cast<std::size_t>(write - read);
        const auto writable = (std::min)(frames, capacityFrames_ - (std::min)(used, capacityFrames_));
        CopyInto(source, write, writable);
        writeFrame_.store(write + writable, std::memory_order_release);
        return writable;
    }

    [[nodiscard]] std::size_t Read(float* destination, std::size_t frames) noexcept {
        if (!destination || frames == 0) return 0;
        const auto read = readFrame_.load(std::memory_order_relaxed);
        const auto write = writeFrame_.load(std::memory_order_acquire);
        const auto readable = (std::min)(frames, static_cast<std::size_t>(write - read));
        CopyOut(destination, read, readable);
        readFrame_.store(read + readable, std::memory_order_release);
        return readable;
    }

    [[nodiscard]] std::size_t AvailableFrames() const noexcept {
        const auto write = writeFrame_.load(std::memory_order_acquire);
        const auto read = readFrame_.load(std::memory_order_acquire);
        return (std::min)(static_cast<std::size_t>(write - read), capacityFrames_);
    }
    [[nodiscard]] std::size_t CapacityFrames() const noexcept { return capacityFrames_; }

private:
    void CopyInto(const float* source, std::uint64_t frameOffset, std::size_t frames) noexcept {
        const auto start = static_cast<std::size_t>(frameOffset % capacityFrames_);
        const auto first = (std::min)(frames, capacityFrames_ - start);
        std::memcpy(storage_.data() + start * channels_, source,
                    first * channels_ * sizeof(float));
        if (first < frames) {
            std::memcpy(storage_.data(), source + first * channels_,
                        (frames - first) * channels_ * sizeof(float));
        }
    }
    void CopyOut(float* destination, std::uint64_t frameOffset, std::size_t frames) noexcept {
        const auto start = static_cast<std::size_t>(frameOffset % capacityFrames_);
        const auto first = (std::min)(frames, capacityFrames_ - start);
        std::memcpy(destination, storage_.data() + start * channels_,
                    first * channels_ * sizeof(float));
        if (first < frames) {
            std::memcpy(destination + first * channels_, storage_.data(),
                        (frames - first) * channels_ * sizeof(float));
        }
    }

    std::vector<float> storage_;
    std::size_t capacityFrames_;
    std::uint32_t channels_;
    std::atomic<std::uint64_t> readFrame_{0};
    std::atomic<std::uint64_t> writeFrame_{0};
};

} // namespace monoaudio::native
