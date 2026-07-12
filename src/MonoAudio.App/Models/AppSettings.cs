namespace MonoAudio.App.Models;

public sealed class AppSettings
{
    public int SchemaVersion { get; set; } = 2;
    public bool LaunchAtStartup { get; set; }
    public bool IsProcessingEnabled { get; set; } = true;
    public bool IsMonoEnabled { get; set; }
    public string? SelectedEndpointId { get; set; }
    public Dictionary<string, EndpointPreferences> EndpointPreferences { get; set; } = [];
}

public sealed class EndpointPreferences
{
    public int Balance { get; set; }
}
