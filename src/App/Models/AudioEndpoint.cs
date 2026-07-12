namespace Auralis.App.Models;

public enum EndpointSupportStatus { Unknown, Supported, NotSupported }

public sealed record AudioEndpoint(
    string Id,
    string FriendlyName,
    uint State,
    uint ChannelCount,
    uint SampleRate,
    bool IsDefaultMultimedia,
    bool IsDefaultCommunications,
    EndpointSupportStatus SupportStatus,
    bool IsEqualizerApoEnabled = false)
{
    public string FormatSummary => ChannelCount == 0 || SampleRate == 0
        ? "Format unavailable"
        : $"{ChannelCount} ch · {SampleRate / 1000.0:0.#} kHz";
}
