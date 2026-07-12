using System.Globalization;

namespace MonoAudio.Core;

public static class BalanceProfile
{
    public const double SilenceDb = -100.0;

    public static (double LeftDb, double RightDb) GetChannelGains(int balance)
    {
        balance = Math.Clamp(balance, -100, 100);
        if (balance == 0) return (0.0, 0.0);
        double gain = 1.0 - Math.Abs(balance) / 100.0;
        double attenuation = gain <= 0.0 ? SilenceDb : 20.0 * Math.Log10(gain);
        return balance > 0 ? (attenuation, 0.0) : (0.0, attenuation);
    }

    public static string Render(string endpointId, int balance, bool monoEnabled = false,
                                string? eqProfileContent = null, bool eqProfileEnabled = false)
    {
        Guid endpointGuid = AudioEndpointIdentity.GetEndpointGuid(endpointId);
        var (left, right) = GetChannelGains(balance);
        var lines = new List<string>
        {
            "# Managed by Mono Audio. Manual edits are overwritten.",
            $"Device: {{{endpointGuid:D}}}"
        };
        if (monoEnabled)
            lines.Add("Copy: L=0.5*L+0.5*R R=0.5*L+0.5*R");
        lines.AddRange([
            "Channel: L",
            $"Preamp: {FormatDb(left)} dB",
            "Channel: R",
            $"Preamp: {FormatDb(right)} dB",
            "Channel: all"
        ]);
        if (eqProfileEnabled && !string.IsNullOrWhiteSpace(eqProfileContent))
        {
            lines.Add("# Imported EQ profile normalized by Mono Audio.");
            lines.AddRange(eqProfileContent.Replace("\r\n", "\n", StringComparison.Ordinal)
                                           .Replace('\r', '\n').Trim().Split('\n'));
        }
        lines.Add(string.Empty);
        return string.Join('\n', lines);
    }

    private static string FormatDb(double value) =>
        value.ToString("0.###", CultureInfo.InvariantCulture);
}
