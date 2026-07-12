using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using MonoAudio.App.Interop;

namespace MonoAudio.App.Services;

public enum TrayCommand : uint
{
    Open = 1,
    CenterBalance = 2,
    Settings = 3,
    Exit = 4,
    ToggleProcessing = 5
}

public sealed unsafe class TrayIconService : IDisposable
{
    private readonly DispatcherQueue _dispatcher;
    private GCHandle _selfHandle;
    private bool _disposed;

    public TrayIconService(DispatcherQueue dispatcher)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        try
        {
            _selfHandle = GCHandle.Alloc(this);
            delegate* unmanaged[Stdcall]<uint, nint, void> callback = &OnNativeCommand;
            int result = NativeMethods.CreateTrayIcon("Mono Audio", (nint)callback, GCHandle.ToIntPtr(_selfHandle));
            IsAvailable = result >= 0;
            if (!IsAvailable) _selfHandle.Free();
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            if (_selfHandle.IsAllocated) _selfHandle.Free();
        }
    }

    public bool IsAvailable { get; }
    public event EventHandler<TrayCommand>? CommandInvoked;

    public void Update(string endpointName, int balance, bool isProcessingEnabled, bool isMonoEnabled)
    {
        if (!IsAvailable || _disposed) return;
        string tooltip = !isProcessingEnabled
            ? "Mono Audio — Audio processing disabled"
            : isMonoEnabled
                ? $"Mono Audio — {endpointName} — Mono"
            : balance == 0
                ? $"Mono Audio — {endpointName} — Ready"
                : $"Mono Audio — {endpointName} — {balance:+#;-#;0}%";
        if (tooltip.Length > 120) tooltip = tooltip[..120];
        _ = NativeMethods.UpdateTrayIcon(tooltip,
                                         isProcessingEnabled && (isMonoEnabled || balance != 0) ? 1U : 0U,
                                         isProcessingEnabled ? 1U : 0U);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static void OnNativeCommand(uint command, nint context)
    {
        try
        {
            var handle = GCHandle.FromIntPtr(context);
            if (handle.Target is not TrayIconService service || service._disposed ||
                !Enum.IsDefined(typeof(TrayCommand), command)) return;
            var value = (TrayCommand)command;
            _ = service._dispatcher.TryEnqueue(() =>
            {
                if (!service._disposed) service.CommandInvoked?.Invoke(service, value);
            });
        }
        catch (Exception) { /* Exceptions must never cross the unmanaged callback boundary. */ }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (IsAvailable) NativeMethods.DestroyTrayIcon();
        if (_selfHandle.IsAllocated) _selfHandle.Free();
    }
}
