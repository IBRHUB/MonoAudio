using System.Globalization;

namespace Auralis.Core;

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

    public static (double LeftDb, double RightDb) GetEffectiveChannelGains(
        int balance, bool advancedEnabled, int leftLevelPercent, int rightLevelPercent)
    {
        var (left, right) = GetChannelGains(balance);
        if (!advancedEnabled) return (left, right);
        return (Combine(left, PercentToDb(leftLevelPercent)),
                Combine(right, PercentToDb(rightLevelPercent)));
    }

    public static string Render(string endpointId, int balance, bool monoEnabled = false,
                                string? eqProfileContent = null, bool eqProfileEnabled = false,
                                bool advancedEnabled = false, int leftLevelPercent = 100,
                                int rightLevelPercent = 100)
    {
        Guid endpointGuid = AudioEndpointIdentity.GetEndpointGuid(endpointId);
        var (left, right) = GetEffectiveChannelGains(
            balance, advancedEnabled, leftLevelPercent, rightLevelPercent);
        var lines = new List<string>
        {
            "# Managed by Auralis · Manual edits are overwritten",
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
            lines.Add("# Imported EQ profile normalized by Auralis");
            lines.AddRange(eqProfileContent.Replace("\r\n", "\n", StringComparison.Ordinal)
                                           .Replace('\r', '\n').Trim().Split('\n'));
        }
        lines.Add(string.Empty);
        return string.Join('\n', lines);
    }

    private static string FormatDb(double value) =>
        value.ToString("0.###", CultureInfo.InvariantCulture);

    private static double PercentToDb(int percent)
    {
        percent = Math.Clamp(percent, 0, 200);
        return percent == 0 ? SilenceDb : 20.0 * Math.Log10(percent / 100.0);
    }

    private static double Combine(double first, double second) =>
        first <= SilenceDb || second <= SilenceDb ? SilenceDb : first + second;
}
