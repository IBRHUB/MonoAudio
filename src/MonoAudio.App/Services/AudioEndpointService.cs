using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MonoAudio.App.Interop;
using MonoAudio.App.Models;

namespace MonoAudio.App.Services;

public sealed unsafe class AudioEndpointService : IDisposable
{
    private readonly SynchronizationContext? _synchronizationContext = SynchronizationContext.Current;
    private GCHandle _selfHandle;
    private bool _initialized;
    private bool _disposed;

    public event EventHandler? EndpointsChanged;
    public string? InitializationError { get; private set; }

    public AudioEndpointService()
    {
        try
        {
            _selfHandle = GCHandle.Alloc(this);
            delegate* unmanaged[Stdcall]<uint, nint, nint, void> callback = &OnNativeDeviceChanged;
            int result = NativeMethods.Initialize((nint)callback, GCHandle.ToIntPtr(_selfHandle));
            if (result < 0)
            {
                InitializationError = $"Native audio initialization failed (0x{result:X8})";
                _selfHandle.Free();
                return;
            }
            _initialized = true;
        }
        catch (DllNotFoundException)
        {
            InitializationError = "MonoAudio.Native.dll is unavailable";
            if (_selfHandle.IsAllocated) _selfHandle.Free();
        }
        catch (BadImageFormatException)
        {
            InitializationError = "The native audio component has the wrong architecture";
            if (_selfHandle.IsAllocated) _selfHandle.Free();
        }
    }

    public Task<IReadOnlyList<AudioEndpoint>> GetActiveRenderEndpointsAsync(CancellationToken cancellationToken = default) =>
        Task.Run<IReadOnlyList<AudioEndpoint>>(() => Enumerate(), cancellationToken);

    private IReadOnlyList<AudioEndpoint> Enumerate()
    {
        if (!_initialized) return [];
        int result = NativeMethods.EnumerateRenderEndpoints(out nint pointer, out uint count);
        if (result < 0) throw new COMException("Audio endpoint enumeration failed", result);
        try
        {
            var endpoints = new List<AudioEndpoint>(checked((int)count));
            int size = Marshal.SizeOf<NativeMethods.EndpointInfo>();
            for (uint index = 0; index < count; index++)
            {
                var native = Marshal.PtrToStructure<NativeMethods.EndpointInfo>(pointer + checked((int)index * size));
                endpoints.Add(new AudioEndpoint(
                    Marshal.PtrToStringUni(native.Id) ?? string.Empty,
                    Marshal.PtrToStringUni(native.FriendlyName) ?? "Unknown output",
                    native.State,
                    native.ChannelCount,
                    native.SampleRate,
                    native.IsDefaultMultimedia != 0,
                    native.IsDefaultCommunications != 0,
                    Enum.IsDefined(typeof(EndpointSupportStatus), (int)native.SupportStatus)
                        ? (EndpointSupportStatus)native.SupportStatus
                        : EndpointSupportStatus.Unknown));
            }
            return endpoints;
        }
        finally
        {
            NativeMethods.FreeEndpointInfos(pointer, count);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static void OnNativeDeviceChanged(uint eventType, nint endpointId, nint context)
    {
        _ = endpointId;
        // Per-channel endpoint-volume writes can surface as property notifications.
        // Re-enumerating in response would end and restore the active balance session.
        if (eventType == 5) return; // MonoAudioDevice_PropertyChanged
        var handle = GCHandle.FromIntPtr(context);
        if (handle.Target is not AudioEndpointService service || service._disposed) return;
        if (service._synchronizationContext is { } synchronizationContext)
            synchronizationContext.Post(static state => ((AudioEndpointService)state!).EndpointsChanged?.Invoke(state, EventArgs.Empty), service);
        else
            service.EndpointsChanged?.Invoke(service, EventArgs.Empty);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_initialized) NativeMethods.Shutdown();
        if (_selfHandle.IsAllocated) _selfHandle.Free();
        GC.SuppressFinalize(this);
    }
}
