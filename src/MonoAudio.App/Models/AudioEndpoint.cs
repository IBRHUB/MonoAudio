namespace MonoAudio.App.Models;

public enum EndpointSupportStatus
{
    Unknown,
    Supported,
    NotSupported,
    ConfigurationError
}

public sealed record AudioEndpoint(
    string Id,
    string FriendlyName,
    uint State,
    uint ChannelCount,
    uint SampleRate,
    bool IsDefaultMultimedia,
    bool IsDefaultCommunications,
    EndpointSupportStatus SupportStatus)
{
    public bool IsMonoAudioVirtual => FriendlyName.Equals("Mono Audio", StringComparison.OrdinalIgnoreCase) ||
                                      FriendlyName.StartsWith("Mono Audio ", StringComparison.OrdinalIgnoreCase);

    // VB-CABLE is accepted only as a signed integration-test transport. Sonar and other
    // virtual mixers are deliberately excluded because they may also render to the chosen
    // physical target and create a duplicated dry signal.
    public bool IsRouterSource => IsMonoAudioVirtual ||
        FriendlyName.StartsWith("CABLE Input", StringComparison.OrdinalIgnoreCase);
    public string FormatSummary => ChannelCount == 0 || SampleRate == 0
        ? "Format unavailable"
        : $"{ChannelCount} ch · {SampleRate / 1000.0:0.#} kHz";

    public string SupportSummary => SupportStatus switch
    {
        EndpointSupportStatus.Supported => "Ready",
        EndpointSupportStatus.NotSupported when ChannelCount > 2 =>
            $"{ChannelCount}-channel output is not supported; choose a stereo (2 ch) output",
        EndpointSupportStatus.NotSupported when ChannelCount == 1 =>
            "This is a one-channel output; Mono and balance are unavailable",
        EndpointSupportStatus.NotSupported => "This output format is not supported",
        EndpointSupportStatus.ConfigurationError => "Output configuration error",
        _ => "Checking support"
    };
}
