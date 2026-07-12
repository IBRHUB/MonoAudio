using System.Text;

namespace Auralis.Core;

public sealed class ManagedConfigFile
{
    public const string BeginMarker = "# BEGIN Auralis managed include";
    public const string EndMarker = "# END Auralis managed include";
    public const string IncludeLine = "Include: Auralis\\balance.txt";
    private const string LegacyBeginMarker = "# BEGIN Mono Audio managed include";
    private const string LegacyEndMarker = "# END Mono Audio managed include";

    private readonly string _configDirectory;
    public ManagedConfigFile(string configDirectory) =>
        _configDirectory = Path.GetFullPath(configDirectory ?? throw new ArgumentNullException(nameof(configDirectory)));

    public string RootConfigPath => Path.Combine(_configDirectory, "config.txt");
    public string BalanceConfigPath => Path.Combine(_configDirectory, "Auralis", "balance.txt");
    public string EqProfileConfigPath => Path.Combine(_configDirectory, "Auralis", "eq-profile.txt");
    private string LegacyDirectory => Path.Combine(_configDirectory, "MonoAudio");
    private static string ManagedBlock =>
        string.Join(Environment.NewLine, BeginMarker, IncludeLine, EndMarker, string.Empty);

    public void EnsureInclude()
    {
        if (!File.Exists(RootConfigPath)) throw new FileNotFoundException("Equalizer APO config.txt was not found", RootConfigPath);
        string content = File.ReadAllText(RootConfigPath);
        if (content.Contains(ManagedBlock, StringComparison.Ordinal))
        {
            CleanupLegacyFiles();
            return;
        }
        content = RemoveManagedBlocks(content);
        string separator = content.Length == 0 || content.EndsWith('\n') ? string.Empty : Environment.NewLine;
        WriteAtomic(RootConfigPath, content + separator + ManagedBlock);
        CleanupLegacyFiles();
    }

    public void WriteState(string endpointId, int balance, bool monoEnabled = false,
                           string? eqProfileContent = null, bool eqProfileEnabled = false)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(BalanceConfigPath)!);
        // Older builds wrote a second included file. Keep cleanup here so upgrading also
        // removes that stale file; the validated commands now live directly in balance.txt.
        if (File.Exists(EqProfileConfigPath)) File.Delete(EqProfileConfigPath);
        CleanupLegacyFiles();
        WriteAtomic(BalanceConfigPath, BalanceProfile.Render(
            endpointId, balance, monoEnabled, eqProfileContent, eqProfileEnabled));
    }

    public void WriteBalance(string endpointId, int balance, bool monoEnabled = false) =>
        WriteState(endpointId, balance, monoEnabled);

    public void Cleanup()
    {
        if (File.Exists(RootConfigPath))
        {
            string content = File.ReadAllText(RootConfigPath);
            string cleaned = RemoveManagedBlocks(content);
            if (!string.Equals(content, cleaned, StringComparison.Ordinal))
                WriteAtomic(RootConfigPath, cleaned);
        }

        if (File.Exists(BalanceConfigPath)) File.Delete(BalanceConfigPath);
        if (File.Exists(EqProfileConfigPath)) File.Delete(EqProfileConfigPath);
        string? ownedDirectory = Path.GetDirectoryName(BalanceConfigPath);
        if (ownedDirectory is not null && Directory.Exists(ownedDirectory) &&
            !Directory.EnumerateFileSystemEntries(ownedDirectory).Any())
            Directory.Delete(ownedDirectory);
        CleanupLegacyFiles();
    }

    private static string RemoveManagedBlocks(string content)
    {
        content = RemoveManagedBlock(content, BeginMarker, EndMarker);
        return RemoveManagedBlock(content, LegacyBeginMarker, LegacyEndMarker);
    }

    private static string RemoveManagedBlock(string content, string beginMarker, string endMarker)
    {
        while (true)
        {
            int begin = content.IndexOf(beginMarker, StringComparison.Ordinal);
            if (begin < 0) return content;
            int end = content.IndexOf(endMarker, begin + beginMarker.Length, StringComparison.Ordinal);
            if (end < 0) return content[..begin].TrimEnd('\r', '\n') + Environment.NewLine;
            end += endMarker.Length;
            if (end < content.Length && content[end] == '\r') end++;
            if (end < content.Length && content[end] == '\n') end++;
            content = content.Remove(begin, end - begin);
        }
    }

    private void CleanupLegacyFiles()
    {
        if (!Directory.Exists(LegacyDirectory)) return;
        foreach (string name in new[] { "balance.txt", "eq-profile.txt" })
        {
            string path = Path.Combine(LegacyDirectory, name);
            if (File.Exists(path)) File.Delete(path);
        }
        if (!Directory.EnumerateFileSystemEntries(LegacyDirectory).Any()) Directory.Delete(LegacyDirectory);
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
