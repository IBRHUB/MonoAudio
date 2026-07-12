using Auralis.Core;

int checks = 0;
void Check(bool condition, string message)
{
    checks++;
    if (!condition) throw new InvalidOperationException(message);
}

Guid expected = Guid.Parse("c82e083c-0464-480d-a7a7-0ab6655a8a81");
string endpoint = "{0.0.0.00000000}.{C82E083C-0464-480D-A7A7-0AB6655A8A81}";
Check(AudioEndpointIdentity.GetEndpointGuid(endpoint) == expected, "endpoint GUID");

Check(BalanceProfile.GetChannelGains(0) == (0.0, 0.0), "center");
var right = BalanceProfile.GetChannelGains(50);
Check(Math.Abs(right.LeftDb + 6.0206) < 0.001 && right.RightDb == 0.0, "right 50");
var left = BalanceProfile.GetChannelGains(-100);
Check(left.LeftDb == 0.0 && left.RightDb == BalanceProfile.SilenceDb, "full left");
var advancedRight = BalanceProfile.GetEffectiveChannelGains(0, true, 100, 150);
Check(advancedRight.LeftDb == 0.0 && Math.Abs(advancedRight.RightDb - 3.5218) < 0.001,
      "independent right boost");
var advancedDisabled = BalanceProfile.GetEffectiveChannelGains(0, false, 50, 200);
Check(advancedDisabled == (0.0, 0.0), "disabled advanced levels are retained but not applied");
string monoProfile = BalanceProfile.Render(endpoint, 0, true);
Check(monoProfile.Contains("Copy: L=0.5*L+0.5*R R=0.5*L+0.5*R", StringComparison.Ordinal),
      "mono channel mix");
Check(!BalanceProfile.Render(endpoint, 0).Contains("Copy:", StringComparison.Ordinal),
      "stereo omits channel mix");

const string squiglinkProfile = """
    Preamp: -4.7 dB
    Filter 1: ON PK Fc 190 Hz Gain -4.7 dB Q 0.700
    Filter 2: ON PK Fc 830 Hz Gain 1.0 dB Q 2.000
    Filter 3: ON PK Fc 1800 Hz Gain -2.2 dB Q 1.200
    Filter 4: ON PK Fc 3200 Hz Gain 2.0 dB Q 2.000
    Filter 5: ON PK Fc 5100 Hz Gain 4.1 dB Q 0.700
    Filter 6: ON PK Fc 6900 Hz Gain 3.8 dB Q 2.000
    Filter 7: ON PK Fc 9300 Hz Gain 3.5 dB Q 1.600
    Filter 8: ON PK Fc 15000 Hz Gain -11.0 dB Q 0.500
    Filter 9: OFF PK Fc 0 Hz Gain 0.0 dB Q 0.000
    Filter 10: OFF PK Fc 0 Hz Gain 0.0 dB Q 0.000
    """;
EqualizerApoProfile parsedProfile = EqualizerApoProfile.Parse(squiglinkProfile);
Check(parsedProfile.PreampDb == -4.7, "profile preamp");
Check(parsedProfile.Filters.Count == 8, "disabled profile filters omitted");
IReadOnlyList<FrequencyResponsePoint> response = FrequencyResponseCalculator.Calculate(parsedProfile);
Check(response.Count == 512 && response.All(point => double.IsFinite(point.GainDb)), "finite EQ response");
Check(Math.Abs(response[0].FrequencyHz - 20) < 0.001 &&
      Math.Abs(response[^1].FrequencyHz - 20000) < 0.001, "log response range");
Check(parsedProfile.Render().Contains("Filter 8: ON PK Fc 15000 Hz Gain -11 dB Q 0.5",
                                      StringComparison.Ordinal), "normalized profile output");
try
{
    EqualizerApoProfile.Parse("Include: unsafe.txt\nFilter 1: ON PK Fc 100 Hz Gain 1 dB Q 1");
    Check(false, "unsafe profile command rejected");
}
catch (FormatException) { Check(true, "unsafe profile command rejected"); }

string directory = Path.Combine(Path.GetTempPath(), $"Auralis-Core-{Guid.NewGuid():N}");
Directory.CreateDirectory(directory);
try
{
    File.WriteAllText(Path.Combine(directory, "config.txt"), "Preamp: -1 dB\n");
    var config = new ManagedConfigFile(directory);
    config.EnsureInclude();
    config.EnsureInclude();
    string root = File.ReadAllText(config.RootConfigPath);
    Check(root.Split(ManagedConfigFile.BeginMarker).Length == 2, "one include block");
    Check(root.Contains("Preamp: -1 dB", StringComparison.Ordinal), "preserve existing config");
    config.WriteBalance(endpoint, 50);
    string profile = File.ReadAllText(config.BalanceConfigPath);
    Check(profile.Contains("Device: {c82e083c-0464-480d-a7a7-0ab6655a8a81}", StringComparison.Ordinal), "device scope");
    Check(profile.Contains("Preamp: -6.021 dB", StringComparison.Ordinal), "gain output");

    config.WriteState(endpoint, 0, false, null, false, true, 100, 150);
    profile = File.ReadAllText(config.BalanceConfigPath);
    Check(profile.Contains("Preamp: 3.522 dB", StringComparison.Ordinal), "right channel boost output");

    config.WriteState(endpoint, 0, false, parsedProfile.Render(), true);
    profile = File.ReadAllText(config.BalanceConfigPath);
    Check(profile.Contains("Preamp: -4.7 dB", StringComparison.Ordinal) &&
          profile.Contains("Filter 8: ON PK Fc 15000 Hz Gain -11 dB Q 0.5", StringComparison.Ordinal),
          "enabled EQ profile is normalized inline");
    Check(!profile.Contains("Include:", StringComparison.Ordinal), "EQ profile does not use a nested include");
    Check(!File.Exists(config.EqProfileConfigPath), "legacy EQ profile file removed");
    config.WriteState(endpoint, 0, false, parsedProfile.Render(), false);
    Check(!File.ReadAllText(config.BalanceConfigPath).Contains("Preamp: -4.7 dB", StringComparison.Ordinal),
          "disabled EQ profile omitted");

    config.Cleanup();
    root = File.ReadAllText(config.RootConfigPath);
    Check(!root.Contains(ManagedConfigFile.BeginMarker, StringComparison.Ordinal), "cleanup include block");
    Check(root.Contains("Preamp: -1 dB", StringComparison.Ordinal), "cleanup preserves config");
    Check(!File.Exists(config.BalanceConfigPath), "cleanup balance profile");
    Check(!File.Exists(config.EqProfileConfigPath), "cleanup EQ profile");

    File.AppendAllText(config.RootConfigPath, ManagedConfigFile.BeginMarker + Environment.NewLine + "broken");
    config.EnsureInclude();
    root = File.ReadAllText(config.RootConfigPath);
    Check(root.Split(ManagedConfigFile.BeginMarker).Length == 2, "repair partial include block");
    Check(root.Contains(ManagedConfigFile.EndMarker, StringComparison.Ordinal), "repair include end marker");
}
finally { Directory.Delete(directory, true); }

Console.WriteLine($"PASS: {checks} Auralis.Core checks");
