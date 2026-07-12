using System.Numerics;

namespace MonoAudio.Core;

public sealed record FrequencyResponsePoint(double FrequencyHz, double GainDb);

public static class FrequencyResponseCalculator
{
    public const double MinimumFrequency = 20;
    public const double MaximumFrequency = 20000;
    public const double SampleRate = 48000;

    public static IReadOnlyList<FrequencyResponsePoint> Calculate(
        EqualizerApoProfile profile, int pointCount = 512)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (pointCount < 2) throw new ArgumentOutOfRangeException(nameof(pointCount));

        var result = new FrequencyResponsePoint[pointCount];
        double span = Math.Log10(MaximumFrequency / MinimumFrequency);
        for (int index = 0; index < pointCount; index++)
        {
            double frequency = MinimumFrequency * Math.Pow(10, span * index / (pointCount - 1));
            Complex response = Complex.One;
            foreach (ParametricEqFilter filter in profile.Filters)
                response *= Response(filter, frequency);
            double gain = profile.PreampDb + 20 * Math.Log10(Math.Max(response.Magnitude, 1e-12));
            result[index] = new(frequency, gain);
        }
        return result;
    }

    private static Complex Response(ParametricEqFilter filter, double frequency)
    {
        double w0 = 2 * Math.PI * Math.Min(filter.FrequencyHz, SampleRate * 0.499) / SampleRate;
        double cos = Math.Cos(w0);
        double sin = Math.Sin(w0);
        double a = Math.Pow(10, filter.GainDb / 40);
        double alpha = sin / (2 * filter.Q);
        double b0, b1, b2, a0, a1, a2;

        switch (filter.Type.ToUpperInvariant())
        {
            case "LS":
            case "LSC":
            {
                double root = 2 * Math.Sqrt(a) * alpha;
                b0 = a * ((a + 1) - (a - 1) * cos + root);
                b1 = 2 * a * ((a - 1) - (a + 1) * cos);
                b2 = a * ((a + 1) - (a - 1) * cos - root);
                a0 = (a + 1) + (a - 1) * cos + root;
                a1 = -2 * ((a - 1) + (a + 1) * cos);
                a2 = (a + 1) + (a - 1) * cos - root;
                break;
            }
            case "HS":
            case "HSC":
            {
                double root = 2 * Math.Sqrt(a) * alpha;
                b0 = a * ((a + 1) + (a - 1) * cos + root);
                b1 = -2 * a * ((a - 1) + (a + 1) * cos);
                b2 = a * ((a + 1) + (a - 1) * cos - root);
                a0 = (a + 1) - (a - 1) * cos + root;
                a1 = 2 * ((a - 1) - (a + 1) * cos);
                a2 = (a + 1) - (a - 1) * cos - root;
                break;
            }
            default:
                b0 = 1 + alpha * a;
                b1 = -2 * cos;
                b2 = 1 - alpha * a;
                a0 = 1 + alpha / a;
                a1 = -2 * cos;
                a2 = 1 - alpha / a;
                break;
        }

        double w = 2 * Math.PI * frequency / SampleRate;
        Complex z1 = Complex.FromPolarCoordinates(1, -w);
        Complex z2 = z1 * z1;
        return (b0 + b1 * z1 + b2 * z2) / (a0 + a1 * z1 + a2 * z2);
    }
}
