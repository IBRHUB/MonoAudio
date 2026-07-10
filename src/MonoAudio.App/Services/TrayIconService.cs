using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MonoAudio.App.Interop;

namespace MonoAudio.App.Services;

public enum TrayCommand : uint
{
    Open = 1,
    ToggleMono = 2,
    CenterBalance = 3,
    Settings = 4,
    Exit = 5
}

public sealed unsafe class TrayIconService : IDisposable
{
    private readonly SynchronizationContext? _synchronizationContext = SynchronizationContext.Current;
    private GCHandle _selfHandle;
    private bool _disposed;

    public TrayIconService()
    {
        try
        {
            _selfHandle = GCHandle.Alloc(this);
            delegate* unmanaged[Stdcall]<uint, nint, void> callback = &OnNativeCommand;
            int result = NativeMethods.CreateTrayIcon("Mono Audio", (nint)callback,
                                                      GCHandle.ToIntPtr(_selfHandle));
            if (result < 0)
            {
                Error = $"Tray icon creation failed (0x{result:X8})";
                _selfHandle.Free();
                return;
            }
            IsAvailable = true;
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            Error = exception.Message;
            if (_selfHandle.IsAllocated) _selfHandle.Free();
        }
    }

    public bool IsAvailable { get; }
    public string? Error { get; }
    public event EventHandler<TrayCommand>? CommandInvoked;

    public void Update(string endpointName, bool monoEnabled, bool followDefault)
    {
        if (!IsAvailable || _disposed) return;
        string tooltip = $"Mono Audio — {endpointName}";
        if (tooltip.Length > 120) tooltip = tooltip[..120];
        _ = NativeMethods.UpdateTrayIcon(tooltip, monoEnabled ? 1U : 0U, followDefault ? 1U : 0U);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static void OnNativeCommand(uint command, nint context)
    {
        var handle = GCHandle.FromIntPtr(context);
        if (handle.Target is not TrayIconService service || service._disposed ||
            !Enum.IsDefined(typeof(TrayCommand), command)) return;
        var value = (TrayCommand)command;
        if (service._synchronizationContext is { } synchronizationContext)
            synchronizationContext.Post(static state =>
            {
                var (sender, trayCommand) = ((TrayIconService, TrayCommand))state!;
                sender.CommandInvoked?.Invoke(sender, trayCommand);
            }, (service, value));
        else
            service.CommandInvoked?.Invoke(service, value);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (IsAvailable) NativeMethods.DestroyTrayIcon();
        if (_selfHandle.IsAllocated) _selfHandle.Free();
        GC.SuppressFinalize(this);
    }
}
