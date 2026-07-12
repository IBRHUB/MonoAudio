using System.Diagnostics;
using Microsoft.Win32;

namespace Auralis.Core;

public enum EqualizerApoState { NotInstalled, DeviceNotConfigured, Ready, Error }

public sealed record EqualizerApoStatus(EqualizerApoState State, string Message)
{
    public bool IsReady => State == EqualizerApoState.Ready;
}

public sealed class EqualizerApoService
{
    private readonly string _installDirectory;
    private readonly ManagedConfigFile _config;

    public EqualizerApoService(string? installDirectory = null)
    {
        _installDirectory = installDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "EqualizerAPO");
        _config = new ManagedConfigFile(Path.Combine(_installDirectory, "config"));
    }

    public EqualizerApoStatus GetStatus(string endpointId)
    {
        try
        {
            if (!File.Exists(Path.Combine(_installDirectory, "EqualizerAPO.dll")) ||
                !File.Exists(Path.Combine(_installDirectory, "DeviceSelector.exe")))
                return new(EqualizerApoState.NotInstalled, "Equalizer APO is not installed");
            Guid id = AudioEndpointIdentity.GetEndpointGuid(endpointId);
            using RegistryKey? key = Registry.LocalMachine.OpenSubKey(
                $@"SOFTWARE\EqualizerAPO\Child APOs\{{{id:D}}}");
            return key is null
                ? new(EqualizerApoState.DeviceNotConfigured, "Open Device Selector and enable this output")
                : new(EqualizerApoState.Ready, "Equalizer APO is ready");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or FormatException)
        {
            return new(EqualizerApoState.Error, exception.Message);
        }
    }

    public void Apply(string endpointId, int balance, bool monoEnabled = false,
                      string? eqProfileContent = null, bool eqProfileEnabled = false,
                      bool advancedEnabled = false, int leftLevelPercent = 100,
                      int rightLevelPercent = 100)
    {
        EqualizerApoStatus status = GetStatus(endpointId);
        if (!status.IsReady) throw new InvalidOperationException(status.Message);
        _config.EnsureInclude();
        _config.WriteState(endpointId, balance, monoEnabled, eqProfileContent, eqProfileEnabled,
                           advancedEnabled, leftLevelPercent, rightLevelPercent);
    }

    public void Reset(string endpointId) => Apply(endpointId, 0);

    public void CleanupManagedConfiguration() => _config.Cleanup();

    public void OpenDeviceSelector()
    {
        string selector = Path.GetFullPath(Path.Combine(_installDirectory, "DeviceSelector.exe"));
        if (!File.Exists(selector))
            throw new FileNotFoundException("Equalizer APO Device Selector is not installed", selector);
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = selector,
                WorkingDirectory = Path.GetDirectoryName(selector)!,
                UseShellExecute = true
            });
        }
        catch (System.ComponentModel.Win32Exception exception)
        {
            throw new IOException("Equalizer APO Device Selector could not be opened", exception);
        }
    }
}
