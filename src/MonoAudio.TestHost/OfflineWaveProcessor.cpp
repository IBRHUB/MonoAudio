#include "MonoProcessor.hpp"
#include "ProcessingState.hpp"
#include "WavFile.hpp"

#include <algorithm>
#include <charconv>
#include <chrono>
#include <cmath>
#include <cstdint>
#include <filesystem>
#include <iostream>
#include <stdexcept>
#include <string>
#include <string_view>
#include <vector>

namespace monoaudio::testhost {
WaveData GenerateTone(std::string_view kind, double seconds, std::uint32_t sampleRate);
}

namespace {
using namespace monoaudio::dsp;
using namespace monoaudio::testhost;

double Number(std::string_view value, std::string_view name) {
    double number{};
    const auto result = std::from_chars(value.data(), value.data() + value.size(), number);
    if (result.ec != std::errc{} || result.ptr != value.data() + value.size()) {
        throw std::runtime_error("Invalid " + std::string(name));
    }
    return number;
}

void Usage() {
    std::cout << "MonoAudio.TestHost\n"
              << "  generate <left|right|correlated|antiphase> <output.wav> [seconds] [sampleRate]\n"
              << "  process <input.wav> <output.wav> <mono:on|off> <balance:-100..100>\n"
              << "  selftest [output-directory]\n";
}

int Generate(int argc, char** argv) {
    if (argc < 4 || argc > 6) {
        Usage(); return 2;
    }
    const double seconds = argc >= 5 ? Number(argv[4], "seconds") : 1.0;
    const auto rateNumber = argc >= 6 ? Number(argv[5], "sample rate") : 48'000.0;
    if (rateNumber < 0.0 || rateNumber > static_cast<double>(UINT32_MAX)) {
        throw std::runtime_error("Sample rate is out of range");
    }
    auto wave = GenerateTone(argv[2], seconds, static_cast<std::uint32_t>(rateNumber));
    WavFile::WriteFloat32(argv[3], wave);
    std::cout << "Wrote " << wave.samples.size() / wave.channels << " frames to " << argv[3] << '\n';
    return 0;
}

int Process(int argc, char** argv) {
    if (argc != 6) {
        Usage(); return 2;
    }
    const std::string_view monoArgument = argv[4];
    if (monoArgument != "on" && monoArgument != "off") {
        throw std::runtime_error("Mono argument must be on or off");
    }
    const auto balancePercent = Number(argv[5], "balance");
    if (balancePercent < -100.0 || balancePercent > 100.0) {
        throw std::runtime_error("Balance must be between -100 and 100");
    }
    auto input = WavFile::Read(argv[2]);
    WaveData output{input.sampleRate, input.channels, std::vector<float>(input.samples.size())};
    ProcessingState state{};
    state.effectEnabled = true;
    state.monoEnabled = monoArgument == "on";
    state.balance = static_cast<float>(balancePercent / 100.0);
    state.revision = 1;
    MonoProcessor processor;
    if (!processor.Prepare(input.sampleRate, state)) {
        throw std::runtime_error("DSP rejected the input sample rate");
    }
    const auto start = std::chrono::steady_clock::now();
    const auto result = processor.Process(input.samples.data(), output.samples.data(),
                                          input.samples.size() / input.channels, input.channels,
                                          PackedProcessingState::Pack(state));
    const auto elapsed = std::chrono::duration<double, std::milli>(
        std::chrono::steady_clock::now() - start).count();
    if (result == ProcessResult::InvalidBuffer) {
        throw std::runtime_error("DSP rejected the WAV buffer");
    }
    WavFile::WriteFloat32(argv[3], output);
    std::cout << "Processed " << output.samples.size() / output.channels << " frames in "
              << elapsed << " ms; result=" << static_cast<int>(result) << '\n';
    return 0;
}

int SelfTest(int argc, char** argv) {
    if (argc > 3) {
        Usage(); return 2;
    }
    const auto directory = argc == 3 ? std::filesystem::path(argv[2])
                                     : std::filesystem::temp_directory_path() / "MonoAudio-TestHost";
    std::filesystem::create_directories(directory);
    const auto inputPath = directory / "left-reference.wav";
    const auto outputPath = directory / "left-reference-mono.wav";
    const auto generated = GenerateTone("left", 0.1, 48'000);
    WavFile::WriteFloat32(inputPath.string(), generated);
    const auto input = WavFile::Read(inputPath.string());

    ProcessingState state{};
    state.effectEnabled = true;
    state.monoEnabled = true;
    state.revision = 1;
    MonoProcessor processor;
    if (!processor.Prepare(input.sampleRate, state)) {
        throw std::runtime_error("Self-test processor preparation failed");
    }
    WaveData output{input.sampleRate, input.channels, std::vector<float>(input.samples.size())};
    const auto result = processor.Process(input.samples.data(), output.samples.data(),
                                          input.samples.size() / input.channels, input.channels,
                                          PackedProcessingState::Pack(state));
    if (result != ProcessResult::Processed) {
        throw std::runtime_error("Self-test processing failed");
    }
    for (std::size_t frame = 0; frame < input.samples.size() / 2; ++frame) {
        const float expected = input.samples[frame * 2] * 0.5F;
        if (std::abs(output.samples[frame * 2] - expected) > 0.000001F ||
            std::abs(output.samples[frame * 2 + 1] - expected) > 0.000001F) {
            throw std::runtime_error("Self-test sample comparison failed");
        }
    }
    WavFile::WriteFloat32(outputPath.string(), output);
    const auto roundTrip = WavFile::Read(outputPath.string());
    if (roundTrip.sampleRate != output.sampleRate || roundTrip.channels != output.channels ||
        roundTrip.samples != output.samples) {
        throw std::runtime_error("Self-test WAV round-trip failed");
    }
    std::cout << "PASS: WAV generation, processing, reference comparison, and round-trip ("
              << output.samples.size() / output.channels << " frames)\n";
    return 0;
}
} // namespace

int main(int argc, char** argv) {
    try {
        if (argc < 2) {
            Usage(); return 2;
        }
        const std::string_view command = argv[1];
        if (command == "generate") return Generate(argc, argv);
        if (command == "process") return Process(argc, argv);
        if (command == "selftest") return SelfTest(argc, argv);
        Usage(); return 2;
    } catch (const std::exception& exception) {
        std::cerr << "Error: " << exception.what() << '\n';
        return 1;
    }
}
