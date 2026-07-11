using System.Text;

namespace MonoAudio.Core;

public sealed class ManagedConfigFile
{
    public const string BeginMarker = "# BEGIN Mono Audio managed include";
    public const string EndMarker = "# END Mono Audio managed include";
    public const string IncludeLine = "Include: MonoAudio\\balance.txt";

    private readonly string _configDirectory;
    public ManagedConfigFile(string configDirectory) =>
        _configDirectory = Path.GetFullPath(configDirectory ?? throw new ArgumentNullException(nameof(configDirectory)));

    public string RootConfigPath => Path.Combine(_configDirectory, "config.txt");
    public string BalanceConfigPath => Path.Combine(_configDirectory, "MonoAudio", "balance.txt");

    public void EnsureInclude()
    {
        if (!File.Exists(RootConfigPath)) throw new FileNotFoundException("Equalizer APO config.txt was not found.", RootConfigPath);
        string content = File.ReadAllText(RootConfigPath);
        if (content.Contains(BeginMarker, StringComparison.Ordinal)) return;
        string separator = content.Length == 0 || content.EndsWith('\n') ? string.Empty : Environment.NewLine;
        string block = string.Join(Environment.NewLine, BeginMarker, IncludeLine, EndMarker, string.Empty);
        WriteAtomic(RootConfigPath, content + separator + block);
    }

    public void WriteBalance(string endpointId, int balance)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(BalanceConfigPath)!);
        WriteAtomic(BalanceConfigPath, BalanceProfile.Render(endpointId, balance));
    }

    private static void WriteAtomic(string path, string content)
    {
        string temporary = path + $".{Environment.ProcessId}.tmp";
        try
        {
            File.WriteAllText(temporary, content, new UTF8Encoding(false));
            File.Move(temporary, path, true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
