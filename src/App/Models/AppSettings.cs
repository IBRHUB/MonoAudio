namespace Auralis.App.Models;

public sealed class AppSettings
{
    public int SchemaVersion { get; set; } = 4;
    public bool LaunchAtStartup { get; set; }
    public bool IsProcessingEnabled { get; set; } = true;
    public bool IsMonoEnabled { get; set; }
    public bool IsAdvancedEnabled { get; set; }
    public string? SelectedEndpointId { get; set; }
    public Dictionary<string, EndpointPreferences> EndpointPreferences { get; set; } = [];
}

public sealed class EndpointPreferences
{
    public int Balance { get; set; }
    public int LeftLevelPercent { get; set; } = 100;
    public int RightLevelPercent { get; set; } = 100;
    public bool IsEqProfileEnabled { get; set; }
    public string? EqProfileName { get; set; }
    public string? EqProfileSummary { get; set; }
    public string? EqProfileContent { get; set; }
}
