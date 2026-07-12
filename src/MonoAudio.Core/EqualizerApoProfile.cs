using System.Globalization;
using System.Text.RegularExpressions;

namespace MonoAudio.Core;

public sealed record EqualizerApoProfile(double PreampDb, IReadOnlyList<ParametricEqFilter> Filters)
{
    private const string NumberPattern = @"[+-]?(?:\d+(?:\.\d*)?|\.\d+)";
    private static readonly Regex PreampPattern = new(
        $@"^Preamp\s*:\s*(?<value>{NumberPattern})\s*dB\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex FilterPattern = new(
        $@"^Filter(?:\s+\d+)?\s*:\s*(?<state>ON|OFF)\s+(?<type>\S+)\s+Fc\s+(?<frequency>{NumberPattern})\s+Hz\s+Gain\s+(?<gain>{NumberPattern})\s+dB\s+Q\s+(?<q>{NumberPattern})\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly HashSet<string> AllowedTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "PK", "LS", "HS", "LSC", "HSC"
    };

    public string Summary => $"{Filters.Count} active filters · Preamp {Format(PreampDb)} dB";

    public string Render()
    {
        var lines = new List<string>
        {
            "# Imported and validated by Mono Audio.",
            $"Preamp: {Format(PreampDb)} dB"
        };
        lines.AddRange(Filters.Select((filter, index) =>
            $"Filter {index + 1}: ON {filter.Type} Fc {Format(filter.FrequencyHz)} Hz " +
            $"Gain {Format(filter.GainDb)} dB Q {Format(filter.Q)}"));
        lines.Add(string.Empty);
        return string.Join('\n', lines);
    }

    public static EqualizerApoProfile Parse(string content)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (content.Length > 256 * 1024)
            throw new FormatException("The EQ profile is too large.");

        double? preamp = null;
        var filters = new List<ParametricEqFilter>();
        string[] lines = content.Replace("\r\n", "\n", StringComparison.Ordinal)
                                .Replace('\r', '\n').Split('\n');
        for (int index = 0; index < lines.Length; index++)
        {
            string line = lines[index].TrimStart('\uFEFF').Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;

            Match preampMatch = PreampPattern.Match(line);
            if (preampMatch.Success)
            {
                if (preamp is not null)
                    throw InvalidLine(index, "Only one Preamp line is allowed.");
                preamp = ParseNumber(preampMatch.Groups["value"].Value, index);
                if (preamp is < -100 or > 0)
                    throw InvalidLine(index, "Preamp must be between -100 and 0 dB.");
                continue;
            }

            Match filterMatch = FilterPattern.Match(line);
            if (!filterMatch.Success)
                throw InvalidLine(index, "Only Squiglink Preamp and parametric Filter lines are supported.");
            if (filterMatch.Groups["state"].Value.Equals("OFF", StringComparison.OrdinalIgnoreCase))
                continue;

            string type = filterMatch.Groups["type"].Value.ToUpperInvariant();
            if (!AllowedTypes.Contains(type))
                throw InvalidLine(index, $"Filter type {type} is not supported.");
            double frequency = ParseNumber(filterMatch.Groups["frequency"].Value, index);
            double gain = ParseNumber(filterMatch.Groups["gain"].Value, index);
            double q = ParseNumber(filterMatch.Groups["q"].Value, index);
            if (frequency is <= 0 or > 100000)
                throw InvalidLine(index, "Filter frequency must be greater than 0 Hz.");
            if (gain is < -100 or > 100)
                throw InvalidLine(index, "Filter gain must be between -100 and 100 dB.");
            if (q is <= 0 or > 1000)
                throw InvalidLine(index, "Filter Q must be greater than 0.");
            filters.Add(new(type, frequency, gain, q));
        }

        if (filters.Count == 0) throw new FormatException("The EQ profile has no active filters.");
        return new(preamp ?? 0, filters);
    }

    private static double ParseNumber(string value, int lineIndex)
    {
        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double result) ||
            !double.IsFinite(result))
            throw InvalidLine(lineIndex, "A numeric value is invalid.");
        return result;
    }

    private static FormatException InvalidLine(int lineIndex, string message) =>
        new($"Line {lineIndex + 1}: {message}");

    private static string Format(double value) =>
        value.ToString("0.###", CultureInfo.InvariantCulture);
}

public sealed record ParametricEqFilter(string Type, double FrequencyHz, double GainDb, double Q);
