namespace MonoAudio.App.Models;

public sealed class AppSettings
{
    public int SchemaVersion { get; set; } = 1;
    public bool FollowDefaultOutput { get; set; } = true;
    public bool StartMinimized { get; set; }
    public bool CloseExits { get; set; }
    public string? SelectedEndpointId { get; set; }
    public Dictionary<string, EndpointPreferences> EndpointPreferences { get; set; } = [];
}

public sealed class EndpointPreferences
{
    public bool MonoEnabled { get; set; }
    public int Balance { get; set; }
}

