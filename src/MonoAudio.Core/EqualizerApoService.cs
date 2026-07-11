using System.Diagnostics;
using Microsoft.Win32;

namespace MonoAudio.Core;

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

    public void Apply(string endpointId, int balance)
    {
        EqualizerApoStatus status = GetStatus(endpointId);
        if (!status.IsReady) throw new InvalidOperationException(status.Message);
        _config.EnsureInclude();
        _config.WriteBalance(endpointId, balance);
    }

    public void Reset(string endpointId) => Apply(endpointId, 0);

    public void OpenDeviceSelector() => Process.Start(new ProcessStartInfo
    {
        FileName = Path.Combine(_installDirectory, "DeviceSelector.exe"),
        UseShellExecute = true
    });
}
