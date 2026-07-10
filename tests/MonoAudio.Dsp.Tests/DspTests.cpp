#include "BalanceProcessor.hpp"
#include "MonoProcessor.hpp"
#include "ParameterRamp.hpp"
#include "ProcessingState.hpp"

#include <array>
#include <chrono>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <iostream>
#include <limits>
#include <string_view>
#include <vector>

namespace {
using namespace monoaudio::dsp;

int failures = 0;
int checks = 0;

void Check(bool condition, std::string_view message) {
    ++checks;
    if (!condition) {
        ++failures;
        std::cerr << "FAIL: " << message << '\n';
    }
}

void Near(float actual, float expected, std::string_view message, float tolerance = 0.0011F) {
    Check(std::isfinite(actual) && std::fabs(actual - expected) <= tolerance, message);
}

ProcessingState State(bool mono, float balance = 0.0F, std::uint8_t revision = 1) {
    ProcessingState state{};
    state.effectEnabled = true;
    state.monoEnabled = mono;
    state.monoAmount = mono ? 1.0F : 0.0F;
    state.balance = balance;
    state.revision = revision;
    return state;
}

std::array<float, 2> ProcessSteady(float left, float right, bool mono, float balance = 0.0F) {
    const auto state = State(mono, balance);
    MonoProcessor processor;
    Check(processor.Prepare(48'000, state), "processor prepares");
    std::array<float, 2> input{left, right};
    std::array<float, 2> output{};
    Check(processor.Process(input.data(), output.data(), 1, 2, PackedProcessingState::Pack(state)) ==
              ProcessResult::Processed,
          "steady frame processes");
    return output;
}

void CoreSemantics() {
    auto out = ProcessSteady(0.25F, 0.75F, false);
    Near(out[0], 0.25F, "mono off left passthrough");
    Near(out[1], 0.75F, "mono off right passthrough");

    out = ProcessSteady(1.0F, 0.0F, true);
    Near(out[0], 0.5F, "left-only mono left");
    Near(out[1], 0.5F, "left-only mono right");

    out = ProcessSteady(0.0F, 1.0F, true);
    Near(out[0], 0.5F, "right-only mono left");
    Near(out[1], 0.5F, "right-only mono right");

    out = ProcessSteady(1.0F, 1.0F, true);
    Near(out[0], 1.0F, "correlated full scale remains unity left");
    Near(out[1], 1.0F, "correlated full scale remains unity right");

    out = ProcessSteady(1.0F, -1.0F, true);
    Near(out[0], 0.0F, "anti-phase cancels left");
    Near(out[1], 0.0F, "anti-phase cancels right");

    out = ProcessSteady(1.0F, 0.0F, true, 0.5F);
    Near(out[0], 0.25F, "mono then balance left");
    Near(out[1], 0.5F, "mono then balance right");
}

void BalanceCases() {
    auto gains = BalanceProcessor::Gains(0.0F);
    Near(gains.left, 1.0F, "center left gain"); Near(gains.right, 1.0F, "center right gain");
    gains = BalanceProcessor::Gains(-1.0F);
    Near(gains.left, 1.0F, "full left left gain"); Near(gains.right, 0.0F, "full left right gain");
    gains = BalanceProcessor::Gains(1.0F);
    Near(gains.left, 0.0F, "full right left gain"); Near(gains.right, 1.0F, "full right right gain");
    gains = BalanceProcessor::Gains(-0.5F);
    Near(gains.left, 1.0F, "half left left gain"); Near(gains.right, 0.5F, "half left right gain");
    gains = BalanceProcessor::Gains(0.5F);
    Near(gains.left, 0.5F, "half right left gain"); Near(gains.right, 1.0F, "half right right gain");
}

void RampCases() {
    ParameterRamp ramp;
    ramp.Reset(0.0F);
    ramp.SetTarget(1.0F, 48'000, 5.0F);
    Check(ramp.Remaining() == 240, "5 ms at 48 kHz is 240 frames");
    float previous = 0.0F;
    for (int index = 0; index < 240; ++index) {
        const float value = ramp.Next();
        Check(value >= previous && value - previous <= (1.0F / 240.0F) + 0.00001F,
              "ramp has bounded monotonic step");
        previous = value;
    }
    Near(ramp.Current(), 1.0F, "ramp reaches target", 0.00001F);
    Check(ramp.Remaining() == 0, "ramp buffers no extra frames");

    ramp.Reset(0.0F);
    ramp.SetTarget(1.0F, 48'000, 1.0F);
    Check(ramp.Remaining() == 144, "ramp duration clamps to 3 ms minimum");
    ramp.Reset(0.0F);
    ramp.SetTarget(1.0F, 48'000, 20.0F);
    Check(ramp.Remaining() == 480, "ramp duration clamps to 10 ms maximum");
}

void BufferAndDefenseCases() {
    auto state = State(false);
    MonoProcessor processor;
    Check(processor.Prepare(48'000, state), "defense processor prepares");
    std::array<float, 8> data{0.25F, 0.75F, 0.0F, 0.0F, 1.0F, -1.0F, 0.1F, 0.2F};
    Check(processor.Process(data.data(), data.data(), 4, 2, PackedProcessingState::Pack(state)) ==
              ProcessResult::Processed,
          "in-place processing succeeds");
    Near(data[0], 0.25F, "in-place left preserved");
    Near(data[1], 0.75F, "in-place right preserved");

    std::array<float, 1> monoIn{0.4F};
    std::array<float, 1> monoOut{};
    Check(processor.Process(monoIn.data(), monoOut.data(), 1, 1,
                            PackedProcessingState::Pack(State(true))) == ProcessResult::BypassedMono,
          "one-channel buffer bypasses");
    Near(monoOut[0], 0.4F, "one-channel sample preserved");

    std::array<float, 4> surroundIn{1.0F, 2.0F, 3.0F, 4.0F};
    std::array<float, 4> surroundOut{};
    Check(processor.Process(surroundIn.data(), surroundOut.data(), 1, 4,
                            PackedProcessingState::Pack(State(true))) == ProcessResult::BypassedUnsupported,
          "unsupported channel count bypasses");
    Check(surroundIn == surroundOut, "unsupported layout is copied unchanged");

    Check(processor.Process(nullptr, data.data(), 1, 2, PackedProcessingState::Pack(state)) ==
              ProcessResult::InvalidBuffer,
          "null input rejected");
    Check(processor.Process(data.data(), nullptr, 1, 2, PackedProcessingState::Pack(state)) ==
              ProcessResult::InvalidBuffer,
          "null output rejected");
    Check(processor.Process(nullptr, nullptr, 0, 2, PackedProcessingState::Pack(state)) ==
              ProcessResult::Processed,
          "zero frames require no buffers");

    const float nan = std::numeric_limits<float>::quiet_NaN();
    const float infinity = std::numeric_limits<float>::infinity();
    std::array<float, 4> special{nan, 0.25F, infinity, -infinity};
    std::array<float, 4> specialOut{};
    Check(processor.Process(special.data(), specialOut.data(), 2, 2,
                            PackedProcessingState::Pack(State(true))) == ProcessResult::Processed,
          "non-finite buffer is handled without failing the callback");
    Check(std::isnan(specialOut[0]) && specialOut[1] == 0.25F,
          "non-finite frame passes through unchanged");
    Check(std::isinf(specialOut[2]) && std::isinf(specialOut[3]),
          "infinities do not poison processor state");

    std::array<float, 2> tiny{std::numeric_limits<float>::denorm_min(), 0.0F};
    std::array<float, 2> tinyOut{};
    Check(processor.Process(tiny.data(), tinyOut.data(), 1, 2,
                            PackedProcessingState::Pack(state)) == ProcessResult::Processed,
          "denormal buffer processes");
    Check(tinyOut[0] == tiny[0], "denormal passes through when effect is off");
}

void StateCases() {
    ProcessingState corrupt = State(true);
    corrupt.balance = std::numeric_limits<float>::quiet_NaN();
    corrupt.monoAmount = std::numeric_limits<float>::infinity();
    const auto clean = PackedProcessingState::Unpack(PackedProcessingState::Pack(corrupt));
    Near(clean.balance, 0.0F, "NaN balance becomes center");
    Near(clean.monoAmount, 1.0F, "mono flag determines sanitized mono target");

    AtomicProcessingState atomic(State(true, -0.25F));
    Check(atomic.IsLockFree(), "64-bit state publication is lock-free on x64");
    auto loaded = atomic.Load();
    Check(loaded.effectEnabled && loaded.monoEnabled, "atomic flags round-trip");
    Near(loaded.balance, -0.25F, "atomic balance round-trip", 0.0011F);

    MonoProcessor processor;
    auto off = State(false, 0.0F, 1);
    Check(processor.Prepare(48'000, off), "state-change processor prepares");
    std::array<float, 960> signal{};
    for (std::size_t index = 0; index < signal.size(); index += 2) {
        signal[index] = 1.0F;
    }
    std::array<float, 960> output{};
    for (std::uint8_t revision = 2; revision < 40; ++revision) {
        auto next = State((revision % 2) == 0, (revision % 3 == 0) ? -0.5F : 0.5F, revision);
        Check(processor.Process(signal.data(), output.data(), signal.size() / 2, 2,
                                PackedProcessingState::Pack(next)) == ProcessResult::Processed,
              "state change buffer processes");
    }
    Check(processor.FailureCount() == 0, "repeated valid state changes remain healthy");
}

void PerformanceSmoke() {
    auto state = State(true, 0.2F);
    MonoProcessor processor;
    Check(processor.Prepare(48'000, state), "benchmark processor prepares");
    constexpr std::size_t frameCount = 480;
    std::array<float, frameCount * 2> input{};
    std::array<float, frameCount * 2> output{};
    std::vector<double> timings;
    timings.reserve(2'000);
    for (int run = 0; run < 2'000; ++run) {
        const auto start = std::chrono::steady_clock::now();
        Check(processor.Process(input.data(), output.data(), frameCount, 2,
                                PackedProcessingState::Pack(state)) == ProcessResult::Processed,
              "benchmark buffer processes");
        const auto end = std::chrono::steady_clock::now();
        timings.push_back(std::chrono::duration<double, std::micro>(end - start).count());
    }
    std::sort(timings.begin(), timings.end());
    const auto percentile = [&timings](double p) { return timings[static_cast<std::size_t>(p * (timings.size() - 1))]; };
    std::cout << "PERF 480 frames (us): median=" << percentile(0.50)
              << " p95=" << percentile(0.95) << " p99=" << percentile(0.99)
              << " worst=" << timings.back() << '\n';
    Check(percentile(0.99) < 10'000.0, "processing p99 remains below a 10 ms buffer period");
}
} // namespace

int main() {
    CoreSemantics();
    BalanceCases();
    RampCases();
    BufferAndDefenseCases();
    StateCases();
    PerformanceSmoke();
    if (failures == 0) {
        std::cout << "PASS: " << checks << " checks\n";
        return 0;
    }
    std::cerr << "FAILED: " << failures << " of " << checks << " checks\n";
    return 1;
}
