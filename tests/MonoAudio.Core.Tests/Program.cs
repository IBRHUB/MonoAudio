using MonoAudio.Core;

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
string monoProfile = BalanceProfile.Render(endpoint, 0, true);
Check(monoProfile.Contains("Copy: L=0.5*L+0.5*R R=0.5*L+0.5*R", StringComparison.Ordinal),
      "mono channel mix");
Check(!BalanceProfile.Render(endpoint, 0).Contains("Copy:", StringComparison.Ordinal),
      "stereo omits channel mix");

string directory = Path.Combine(Path.GetTempPath(), $"MonoAudio-Core-{Guid.NewGuid():N}");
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

    config.Cleanup();
    root = File.ReadAllText(config.RootConfigPath);
    Check(!root.Contains(ManagedConfigFile.BeginMarker, StringComparison.Ordinal), "cleanup include block");
    Check(root.Contains("Preamp: -1 dB", StringComparison.Ordinal), "cleanup preserves config");
    Check(!File.Exists(config.BalanceConfigPath), "cleanup balance profile");

    File.AppendAllText(config.RootConfigPath, ManagedConfigFile.BeginMarker + Environment.NewLine + "broken");
    config.EnsureInclude();
    root = File.ReadAllText(config.RootConfigPath);
    Check(root.Split(ManagedConfigFile.BeginMarker).Length == 2, "repair partial include block");
    Check(root.Contains(ManagedConfigFile.EndMarker, StringComparison.Ordinal), "repair include end marker");
}
finally { Directory.Delete(directory, true); }

Console.WriteLine($"PASS: {checks} MonoAudio.Core checks");
