using MonoAudio.App.Interop;

namespace MonoAudio.App.Services;

public enum AudioRouterState : uint { Stopped, Starting, Running, Recovering, Error }

public sealed record AudioRouterStatus(
    AudioRouterState State, int LastError, ulong CapturedFrames, ulong RenderedFrames,
    ulong UnderrunFrames, ulong OverrunFrames, uint RingFillFrames, uint SampleRate)
{
    public bool IsRunning => State == AudioRouterState.Running;
}

public sealed class AudioRouterService : IDisposable
{
    public AudioRouterStatus Status
    {
        get
        {
            var value = NativeMethods.RouterGetSnapshot();
            return new((AudioRouterState)value.State, value.LastError, value.CapturedFrames,
                       value.RenderedFrames, value.UnderrunFrames, value.OverrunFrames,
                       value.RingFillFrames, value.SampleRate);
        }
    }

    public async Task<AudioRouterStatus> StartAsync(string sourceEndpointId, string targetEndpointId,
                                                    CancellationToken cancellationToken = default)
    {
        Stop();
        int result = NativeMethods.RouterStart(sourceEndpointId, targetEndpointId);
        if (result < 0) return new(AudioRouterState.Error, result, 0, 0, 0, 0, 0, 48_000);
        for (int attempt = 0; attempt < 40; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var status = Status;
            if (status.State is AudioRouterState.Running or AudioRouterState.Error) return status;
            await Task.Delay(50, cancellationToken);
        }
        return Status;
    }

    public void SetParameters(bool monoEnabled, int balance) =>
        NativeMethods.RouterSetParameters(monoEnabled ? 1U : 0U, Math.Clamp(balance, -100, 100) / 100.0F);

    public void Stop() => NativeMethods.RouterStop();
    public void Dispose() { Stop(); GC.SuppressFinalize(this); }
}
