#pragma once

#include <algorithm>
#include <cstdint>
#include <cstring>
#include <fstream>
#include <limits>
#include <stdexcept>
#include <string>
#include <vector>

namespace monoaudio::testhost {

struct WaveData final {
    std::uint32_t sampleRate{};
    std::uint16_t channels{};
    std::vector<float> samples;
};

class WavFile final {
public:
    static WaveData Read(const std::string& path) {
        std::ifstream stream(path, std::ios::binary);
        if (!stream) {
            throw std::runtime_error("Cannot open input WAV: " + path);
        }
        char riff[4]{};
        std::uint32_t riffSize{};
        char wave[4]{};
        ReadExact(stream, riff, sizeof(riff));
        ReadValue(stream, riffSize);
        ReadExact(stream, wave, sizeof(wave));
        (void)riffSize;
        if (std::memcmp(riff, "RIFF", 4) != 0 || std::memcmp(wave, "WAVE", 4) != 0) {
            throw std::runtime_error("Input is not a RIFF/WAVE file");
        }

        std::uint16_t formatTag{};
        std::uint16_t channels{};
        std::uint32_t sampleRate{};
        std::uint16_t bitsPerSample{};
        std::vector<std::uint8_t> audioBytes;
        bool haveFormat = false;

        while (stream && !stream.eof()) {
            char id[4]{};
            std::uint32_t size{};
            stream.read(id, 4);
            if (stream.gcount() == 0) {
                break;
            }
            if (stream.gcount() != 4) {
                throw std::runtime_error("Truncated WAV chunk identifier");
            }
            ReadValue(stream, size);
            if (std::memcmp(id, "fmt ", 4) == 0) {
                if (size < 16) {
                    throw std::runtime_error("Invalid WAV fmt chunk");
                }
                std::uint32_t byteRate{};
                std::uint16_t blockAlign{};
                ReadValue(stream, formatTag);
                ReadValue(stream, channels);
                ReadValue(stream, sampleRate);
                ReadValue(stream, byteRate);
                ReadValue(stream, blockAlign);
                ReadValue(stream, bitsPerSample);
                (void)byteRate;
                (void)blockAlign;
                Skip(stream, size - 16);
                haveFormat = true;
            } else if (std::memcmp(id, "data", 4) == 0) {
                audioBytes.resize(size);
                if (size != 0) {
                    ReadExact(stream, reinterpret_cast<char*>(audioBytes.data()), size);
                }
            } else {
                Skip(stream, size);
            }
            if ((size & 1U) != 0) {
                Skip(stream, 1);
            }
        }

        if (!haveFormat || channels == 0 || sampleRate == 0 || audioBytes.empty()) {
            throw std::runtime_error("WAV is missing a valid fmt or data chunk");
        }

        WaveData result{sampleRate, channels, {}};
        if (formatTag == 3 && bitsPerSample == 32) {
            if ((audioBytes.size() % sizeof(float)) != 0) {
                throw std::runtime_error("Misaligned 32-bit float WAV data");
            }
            result.samples.resize(audioBytes.size() / sizeof(float));
            std::memcpy(result.samples.data(), audioBytes.data(), audioBytes.size());
        } else if (formatTag == 1 && bitsPerSample == 16) {
            if ((audioBytes.size() % sizeof(std::int16_t)) != 0) {
                throw std::runtime_error("Misaligned 16-bit PCM WAV data");
            }
            const auto count = audioBytes.size() / sizeof(std::int16_t);
            result.samples.resize(count);
            for (std::size_t index = 0; index < count; ++index) {
                std::int16_t sample{};
                std::memcpy(&sample, audioBytes.data() + index * sizeof(sample), sizeof(sample));
                result.samples[index] = static_cast<float>(sample) / 32768.0F;
            }
        } else {
            throw std::runtime_error("Only PCM16 and IEEE float32 WAV files are supported");
        }
        if ((result.samples.size() % channels) != 0) {
            throw std::runtime_error("WAV contains an incomplete audio frame");
        }
        return result;
    }

    static void WriteFloat32(const std::string& path, const WaveData& wave) {
        if (wave.channels == 0 || wave.sampleRate == 0 || wave.samples.empty() ||
            (wave.samples.size() % wave.channels) != 0) {
            throw std::runtime_error("Cannot write invalid wave data");
        }
        const auto dataBytes64 = wave.samples.size() * sizeof(float);
        if (dataBytes64 > std::numeric_limits<std::uint32_t>::max() - 36ULL) {
            throw std::runtime_error("WAV data is too large for RIFF");
        }
        const auto dataBytes = static_cast<std::uint32_t>(dataBytes64);
        const std::uint32_t riffSize = 36U + dataBytes;
        const std::uint32_t byteRate = wave.sampleRate * wave.channels * sizeof(float);
        const std::uint16_t blockAlign = static_cast<std::uint16_t>(wave.channels * sizeof(float));
        const std::uint16_t formatTag = 3;
        const std::uint16_t bitsPerSample = 32;
        const std::uint32_t fmtSize = 16;

        std::ofstream stream(path, std::ios::binary | std::ios::trunc);
        if (!stream) {
            throw std::runtime_error("Cannot create output WAV: " + path);
        }
        stream.write("RIFF", 4); WriteValue(stream, riffSize); stream.write("WAVE", 4);
        stream.write("fmt ", 4); WriteValue(stream, fmtSize); WriteValue(stream, formatTag);
        WriteValue(stream, wave.channels); WriteValue(stream, wave.sampleRate);
        WriteValue(stream, byteRate); WriteValue(stream, blockAlign); WriteValue(stream, bitsPerSample);
        stream.write("data", 4); WriteValue(stream, dataBytes);
        stream.write(reinterpret_cast<const char*>(wave.samples.data()), dataBytes);
        if (!stream) {
            throw std::runtime_error("Failed while writing output WAV");
        }
    }

private:
    template <typename T>
    static void ReadValue(std::istream& stream, T& value) {
        ReadExact(stream, reinterpret_cast<char*>(&value), sizeof(T));
    }
    template <typename T>
    static void WriteValue(std::ostream& stream, const T& value) {
        stream.write(reinterpret_cast<const char*>(&value), sizeof(T));
    }
    static void ReadExact(std::istream& stream, char* buffer, std::size_t size) {
        stream.read(buffer, static_cast<std::streamsize>(size));
        if (stream.gcount() != static_cast<std::streamsize>(size)) {
            throw std::runtime_error("Unexpected end of WAV file");
        }
    }
    static void Skip(std::istream& stream, std::uint32_t size) {
        stream.seekg(static_cast<std::streamoff>(size), std::ios::cur);
        if (!stream) {
            throw std::runtime_error("Invalid WAV chunk size");
        }
    }
};

} // namespace monoaudio::testhost

