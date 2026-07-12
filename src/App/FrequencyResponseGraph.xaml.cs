using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Text;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Auralis.Core;
using Windows.Foundation;
using Windows.UI;

namespace Auralis.App;

public sealed partial class FrequencyResponseGraph : UserControl
{
    private const float Left = 54, Top = 48, Right = 18, Bottom = 38;
    private const double MinDb = -18, MaxDb = 12;
    private static readonly double[] FrequencyTicks = [20, 50, 100, 200, 500, 1000, 2000, 5000, 10000, 20000];
    private static readonly double[] GainTicks = [-18, -12, -6, 0, 6, 12];
    private static readonly (string Name, double Start, double End)[] FrequencyBands =
    [
        ("SUB BASS", 20, 60),
        ("BASS", 60, 250),
        ("LOW MIDS", 250, 500),
        ("MID RANGE", 500, 2000),
        ("UPPER MIDS", 2000, 4000),
        ("HIGHS", 4000, 20000)
    ];
    private readonly DispatcherTimer _animationTimer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private IReadOnlyList<FrequencyResponsePoint> _previous = [];
    private IReadOnlyList<FrequencyResponsePoint> _target = [];
    private DateTimeOffset _animationStart;
    private double? _pointerFrequency;

    public FrequencyResponseGraph()
    {
        InitializeComponent();
        _animationTimer.Tick += (_, _) =>
        {
            if ((DateTimeOffset.UtcNow - _animationStart).TotalMilliseconds >= 560)
                _animationTimer.Stop();
            ChartCanvas.Invalidate();
        };
        Unloaded += (_, _) =>
        {
            _animationTimer.Stop();
            ChartCanvas.RemoveFromVisualTree();
        };
    }

    public void SetProfile(EqualizerApoProfile? profile, bool animate)
    {
        _previous = CurrentPoints();
        _target = profile is null ? [] : FrequencyResponseCalculator.Calculate(profile);
        EmptyState.Visibility = _target.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Tooltip.Visibility = Visibility.Collapsed;
        _pointerFrequency = null;
        if (animate && _target.Count > 0)
        {
            if (_previous.Count != _target.Count)
                _previous = _target.Select(point => new FrequencyResponsePoint(point.FrequencyHz, 0)).ToArray();
            _animationStart = DateTimeOffset.UtcNow;
            _animationTimer.Start();
        }
        else
        {
            _previous = _target;
            _animationTimer.Stop();
        }
        ChartCanvas.Invalidate();
    }

    private IReadOnlyList<FrequencyResponsePoint> CurrentPoints()
    {
        if (!_animationTimer.IsEnabled || _previous.Count != _target.Count) return _target;
        double t = Math.Clamp((DateTimeOffset.UtcNow - _animationStart).TotalMilliseconds / 560, 0, 1);
        t = 1 - Math.Pow(1 - t, 3);
        return _target.Select((point, i) => point with
        { GainDb = _previous[i].GainDb + (point.GainDb - _previous[i].GainDb) * t }).ToArray();
    }

    private void ChartCanvas_Draw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        float width = (float)sender.ActualWidth;
        float height = (float)sender.ActualHeight;
        float plotWidth = Math.Max(1, width - Left - Right);
        float plotHeight = Math.Max(1, height - Top - Bottom);
        CanvasDrawingSession ds = args.DrawingSession;
        Color grid = Color.FromArgb(95, 72, 72, 74);
        Color secondary = Color.FromArgb(255, 148, 148, 148);
        Color bandText = Color.FromArgb(255, 168, 168, 170);
        Color bandAccent = Color.FromArgb(75, 1, 156, 254);
        using var labels = new CanvasTextFormat { FontFamily = "Segoe UI Variable", FontSize = 11 };
        using var bandLabels = new CanvasTextFormat
        {
            FontFamily = "Segoe UI Variable",
            FontSize = 10,
            FontWeight = new() { Weight = 600 },
            HorizontalAlignment = CanvasHorizontalAlignment.Center,
            VerticalAlignment = CanvasVerticalAlignment.Center
        };

        foreach ((string name, double start, double end) in FrequencyBands)
        {
            float startX = FrequencyToX(start, plotWidth);
            float endX = FrequencyToX(end, plotWidth);
            float inset = Math.Min(12, (endX - startX) * 0.18f);
            ds.DrawText(name, new Rect(startX, 7, endX - startX, 22), bandText, bandLabels);
            ds.DrawLine(startX + inset, 34, endX - inset, 34, bandAccent, 1.2f);
            if (start > FrequencyResponseCalculator.MinimumFrequency)
                ds.DrawLine(startX, 40, startX, Top, Color.FromArgb(70, 100, 100, 102), 1);
        }

        foreach (double gain in GainTicks)
        {
            float y = GainToY(gain, plotHeight);
            ds.DrawLine(Left, y, Left + plotWidth, y, gain == 0 ? Color.FromArgb(180, 110, 110, 112) : grid,
                        gain == 0 ? 1.2f : 0.7f);
            ds.DrawText($"{gain:+0;-0;0}", 4, y - 8, secondary, labels);
        }
        foreach (double frequency in FrequencyTicks)
        {
            float x = FrequencyToX(frequency, plotWidth);
            ds.DrawLine(x, Top, x, Top + plotHeight, grid, 0.7f);
            string label = frequency >= 1000 ? $"{frequency / 1000:0.#}k" : $"{frequency:0}";
            ds.DrawText(label, x - 10, Top + plotHeight + 9, secondary, labels);
        }

        IReadOnlyList<FrequencyResponsePoint> points = CurrentPoints();
        if (points.Count > 1)
        {
            for (int index = 1; index < points.Count; index++)
            {
                Vector2 a = new(FrequencyToX(points[index - 1].FrequencyHz, plotWidth), GainToY(points[index - 1].GainDb, plotHeight));
                Vector2 b = new(FrequencyToX(points[index].FrequencyHz, plotWidth), GainToY(points[index].GainDb, plotHeight));
                ds.DrawLine(a, b, Color.FromArgb(52, 1, 156, 254), 7);
                ds.DrawLine(a, b, Color.FromArgb(255, 1, 156, 254), 2.4f);
            }
        }

        if (_pointerFrequency is double pointer && points.Count > 0)
        {
            float x = FrequencyToX(pointer, plotWidth);
            double gain = Interpolate(points, pointer);
            float y = GainToY(gain, plotHeight);
            ds.DrawLine(x, Top, x, Top + plotHeight, Color.FromArgb(150, 229, 229, 229), 1);
            ds.FillCircle(x, y, 5, Color.FromArgb(255, 229, 229, 229));
            ds.FillCircle(x, y, 2.5f, Color.FromArgb(255, 1, 156, 254));
        }
    }

    private void ChartCanvas_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        Point point = e.GetCurrentPoint(ChartCanvas).Position;
        double plotWidth = ChartCanvas.ActualWidth - Left - Right;
        if (_target.Count == 0 || point.X < Left || point.X > Left + plotWidth)
        { ChartCanvas_PointerExited(sender, e); return; }
        double normalized = (point.X - Left) / plotWidth;
        _pointerFrequency = 20 * Math.Pow(1000, normalized);
        double gain = Interpolate(CurrentPoints(), _pointerFrequency.Value);
        TooltipText.Text = $"{FormatFrequency(_pointerFrequency.Value)}   {gain:+0.0;-0.0;0.0} dB";
        Tooltip.Visibility = Visibility.Visible;
        Tooltip.Margin = new Thickness(Math.Clamp(point.X + 14, 0, Math.Max(0, ActualWidth - 145)),
                                       Math.Clamp(point.Y - 42, 0, Math.Max(0, ActualHeight - 45)), 0, 0);
        ChartCanvas.Invalidate();
    }

    private void ChartCanvas_PointerExited(object sender, PointerRoutedEventArgs e)
    { _pointerFrequency = null; Tooltip.Visibility = Visibility.Collapsed; ChartCanvas.Invalidate(); }
    private void ChartCanvas_SizeChanged(object sender, SizeChangedEventArgs e) => ChartCanvas.Invalidate();
    private static float FrequencyToX(double frequency, float width) =>
        Left + (float)(Math.Log10(frequency / 20) / 3 * width);
    private static float GainToY(double gain, float height) =>
        Top + (float)((MaxDb - Math.Clamp(gain, MinDb, MaxDb)) / (MaxDb - MinDb) * height);
    private static double Interpolate(IReadOnlyList<FrequencyResponsePoint> points, double frequency)
    {
        int upper = 1;
        while (upper < points.Count && points[upper].FrequencyHz < frequency) upper++;
        if (upper >= points.Count) return points[^1].GainDb;
        double a = Math.Log10(points[upper - 1].FrequencyHz), b = Math.Log10(points[upper].FrequencyHz);
        double t = (Math.Log10(frequency) - a) / (b - a);
        return points[upper - 1].GainDb + (points[upper].GainDb - points[upper - 1].GainDb) * t;
    }
    private static string FormatFrequency(double value) => value >= 1000 ? $"{value / 1000:0.##} kHz" : $"{value:0} Hz";
}
