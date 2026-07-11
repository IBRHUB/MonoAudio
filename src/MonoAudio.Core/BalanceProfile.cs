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

    public static string Render(string endpointId, int balance)
    {
        Guid endpointGuid = AudioEndpointIdentity.GetEndpointGuid(endpointId);
        var (left, right) = GetChannelGains(balance);
        return string.Join('\n',
            "# Managed by Mono Audio. Manual edits are overwritten.",
            $"Device: {{{endpointGuid:D}}}",
            "Channel: L",
            $"Preamp: {FormatDb(left)} dB",
            "Channel: R",
            $"Preamp: {FormatDb(right)} dB",
            "Channel: all",
            string.Empty);
    }

    private static string FormatDb(double value) =>
        value.ToString("0.###", CultureInfo.InvariantCulture);
}
