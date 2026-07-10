#include "WavFile.hpp"

#include <cmath>
#include <numbers>
#include <stdexcept>
#include <string_view>

namespace monoaudio::testhost {

WaveData GenerateTone(std::string_view kind, double seconds, std::uint32_t sampleRate) {
    if (!(seconds > 0.0 && seconds <= 60.0) || sampleRate < 8'000 || sampleRate > 384'000) {
        throw std::runtime_error("Invalid tone duration or sample rate");
    }
    WaveData wave{sampleRate, 2, {}};
    const auto frames = static_cast<std::size_t>(seconds * sampleRate);
    wave.samples.resize(frames * 2);
    constexpr double frequency = 440.0;
    for (std::size_t frame = 0; frame < frames; ++frame) {
        const auto phase = 2.0 * std::numbers::pi * frequency * static_cast<double>(frame) /
                           static_cast<double>(sampleRate);
        const float sample = static_cast<float>(0.5 * std::sin(phase));
        if (kind == "left") {
            wave.samples[frame * 2] = sample;
        } else if (kind == "right") {
            wave.samples[frame * 2 + 1] = sample;
        } else if (kind == "correlated") {
            wave.samples[frame * 2] = sample;
            wave.samples[frame * 2 + 1] = sample;
        } else if (kind == "antiphase") {
            wave.samples[frame * 2] = sample;
            wave.samples[frame * 2 + 1] = -sample;
        } else {
            throw std::runtime_error("Tone must be left, right, correlated, or antiphase");
        }
    }
    return wave;
}

} // namespace monoaudio::testhost

