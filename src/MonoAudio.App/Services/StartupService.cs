using Microsoft.Win32;

namespace MonoAudio.App.Services;

public static class StartupService
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Auralis";
    private const string LegacyValueName = "Mono Audio";

    public static void SetEnabled(bool enabled)
    {
        using RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey, true);
        key.DeleteValue(LegacyValueName, false);
        if (enabled)
            key.SetValue(ValueName, $"\"{Environment.ProcessPath}\" --background", RegistryValueKind.String);
        else
            key.DeleteValue(ValueName, false);
    }
}
