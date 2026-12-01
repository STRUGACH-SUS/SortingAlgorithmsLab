using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using SortingLab.App.Visualization;

namespace SortingLab.App.Views.Charts;

/// <summary>
/// Универсальный график временной сложности: время от размера входа,
/// несколько серий и подписи с асимптотикой.
/// </summary>
public sealed class ComplexityChartControl : Control
{
    public static readonly StyledProperty<IEnumerable<ComplexitySeries>?> SeriesProperty =
        AvaloniaProperty.Register<ComplexityChartControl, IEnumerable<ComplexitySeries>?>(nameof(Series));

    public static readonly StyledProperty<int> RevisionProperty =
        AvaloniaProperty.Register<ComplexityChartControl, int>(nameof(Revision));

    public static readonly StyledProperty<string> XAxisTitleProperty =
        AvaloniaProperty.Register<ComplexityChartControl, string>(nameof(XAxisTitle), "Размер входа");

    public static readonly StyledProperty<string> YAxisTitleProperty =
        AvaloniaProperty.Register<ComplexityChartControl, string>(nameof(YAxisTitle), "Время, мс");

    public static readonly StyledProperty<string> EmptyTextProperty =
        AvaloniaProperty.Register<ComplexityChartControl, string>(
            nameof(EmptyText),
            "Запустите эксперименты, чтобы построить график");

    static ComplexityChartControl()
    {
        AffectsRender<ComplexityChartControl>(
            SeriesProperty,
            RevisionProperty,
            XAxisTitleProperty,
            YAxisTitleProperty,
            EmptyTextProperty);
    }

    public IEnumerable<ComplexitySeries>? Series
    {
        get => GetValue(SeriesProperty);
        set => SetValue(SeriesProperty, value);
    }

    public int Revision
    {
        get => GetValue(RevisionProperty);
        set => SetValue(RevisionProperty, value);
    }

    public string XAxisTitle
    {
        get => GetValue(XAxisTitleProperty);
        set => SetValue(XAxisTitleProperty, value);
    }

    public string YAxisTitle
    {
        get => GetValue(YAxisTitleProperty);
        set => SetValue(YAxisTitleProperty, value);
    }

    public string EmptyText
    {
        get => GetValue(EmptyTextProperty);
        set => SetValue(EmptyTextProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var series = Series?
            .Where(item => item.Points.Count > 0)
            .ToArray() ?? Array.Empty<ComplexitySeries>();
        if (series.Length == 0)
        {
            DrawCenteredText(context, EmptyText, 12, ChartPalette.TextMuted);
            return;
        }

        var sizes = series
            .SelectMany(item => item.Points.Select(point => point.Size))
            .Distinct()
            .OrderBy(size => size)
            .ToArray();
        if (sizes.Length == 0)
        {
            DrawCenteredText(context, EmptyText, 12, ChartPalette.TextMuted);
            return;
        }

        const double left = 66;
        const double right = 18;
        const double top = 54;
        const double bottom = 46;
        var plot = new Rect(
            left,
            top,
            Math.Max(1, Bounds.Width - left - right),
            Math.Max(1, Bounds.Height - top - bottom));

        var values = series
            .SelectMany(item => item.Points.Select(point => point.ValueMs))
            .Where(value => value >= 0)
            .ToArray();
        var maxValue = Math.Max(0.0001, values.Max());
        var positive = values.Where(value => value > 0).ToArray();
        var minPositive = positive.Length > 0 ? positive.Min() : 0;
        var useLog = positive.Length >= 2 && maxValue / Math.Max(0.0001, minPositive) > 20;

        double Transform(double value) => useLog ? Math.Log10(value + 1) : value;
        var maxTransformed = Math.Max(0.0001, Transform(maxValue));
        const int tickCount = 4;

        var gridPen = new Pen(ChartPalette.Grid, 1);
        for (var tick = 0; tick <= tickCount; tick++)
        {
            var ratio = tick / (double)tickCount;
            var transformed = maxTransformed * ratio;
            var value = useLog ? Math.Pow(10, transformed) - 1 : transformed;
            var y = plot.Bottom - ratio * plot.Height;
            context.DrawLine(gridPen, new Point(plot.Left, y), new Point(plot.Right, y));
            var label = CreateText(FormatValue(value), 10, ChartPalette.TextMuted);
            context.DrawText(label, new Point(plot.Left - label.Width - 8, y - label.Height / 2));
        }

        context.DrawLine(
            new Pen(ChartPalette.Axis, 1),
            new Point(plot.Left, plot.Top),
            new Point(plot.Left, plot.Bottom));
        context.DrawLine(
            new Pen(ChartPalette.Axis, 1),
            new Point(plot.Left, plot.Bottom),
            new Point(plot.Right, plot.Bottom));

        var xStep = sizes.Length > 1 ? plot.Width / (sizes.Length - 1) : 0;
        var xPositions = new double[sizes.Length];
        for (var index = 0; index < sizes.Length; index++)
        {
            xPositions[index] = sizes.Length > 1
                ? plot.Left + xStep * index
                : plot.Left + plot.Width / 2;
        }

        var labelStride = Math.Max(1, (int)Math.Ceiling(sizes.Length / 7.0));
        for (var index = 0; index < sizes.Length; index++)
        {
            if (index % labelStride != 0 && index != sizes.Length - 1)
            {
                continue;
            }

            var label = CreateText(sizes[index].ToString("N0", CultureInfo.InvariantCulture), 10, ChartPalette.TextMuted);
            var x = Math.Clamp(xPositions[index] - label.Width / 2, plot.Left, plot.Right - label.Width);
            context.DrawText(label, new Point(x, plot.Bottom + 8));
        }

        for (var index = 0; index < series.Length; index++)
        {
            var item = series[index];
            DrawSeries(
                context,
                item,
                sizes,
                xPositions,
                plot,
                useLog,
                maxTransformed,
                ChartPalette.ForSeries(item.ColorIndex));
        }

        DrawLegend(context, series, plot);

        var axisTitle = CreateText(YAxisTitle, 10, ChartPalette.TextMuted);
        context.DrawText(axisTitle, new Point(12, 10));
        var xTitle = CreateText(XAxisTitle, 10, ChartPalette.TextMuted);
        context.DrawText(
            xTitle,
            new Point(plot.Left + (plot.Width - xTitle.Width) / 2, Bounds.Height - xTitle.Height - 2));

        if (useLog)
        {
            var note = CreateText("логарифмическая шкала времени", 9, ChartPalette.TextMuted);
            context.DrawText(note, new Point(plot.Right - note.Width, Bounds.Height - note.Height - 2));
        }
    }

    private static void DrawSeries(
        DrawingContext context,
        ComplexitySeries series,
        IReadOnlyList<double> sizes,
        IReadOnlyList<double> xPositions,
        Rect plot,
        bool useLog,
        double maxTransformed,
        IBrush brush)
    {
        double YOf(double value)
        {
            var transformed = useLog ? Math.Log10(value + 1) : value;
            return plot.Bottom - transformed / maxTransformed * plot.Height;
        }

        var valuesBySize = series.Points
            .GroupBy(point => point.Size)
            .ToDictionary(group => group.Key, group => group.Last().ValueMs);
        var pen = new Pen(brush, 2.2);
        Point? previous = null;
        for (var index = 0; index < sizes.Count; index++)
        {
            if (!valuesBySize.TryGetValue(sizes[index], out var value))
            {
                previous = null;
                continue;
            }

            var current = new Point(xPositions[index], YOf(value));
            if (previous is { } from)
            {
                context.DrawLine(pen, from, current);
            }

            context.DrawEllipse(Brushes.White, new Pen(brush, 2), current, 4.5, 4.5);
            previous = current;
        }
    }

    private void DrawLegend(
        DrawingContext context,
        IReadOnlyList<ComplexitySeries> series,
        Rect plot)
    {
        var x = plot.Left;
        var y = 8.0;
        foreach (var item in series)
        {
            var brush = ChartPalette.ForSeries(item.ColorIndex);
            var label = CreateText(item.LegendText, 10, ChartPalette.TextSecondary);
            var width = 24 + label.Width;
            if (x + width > plot.Right && x > plot.Left)
            {
                x = plot.Left;
                y += 18;
            }

            context.DrawLine(new Pen(brush, 2.4), new Point(x, y + 7), new Point(x + 16, y + 7));
            context.DrawEllipse(Brushes.White, new Pen(brush, 2), new Point(x + 8, y + 7), 3.5, 3.5);
            context.DrawText(label, new Point(x + 21, y));
            x += width + 16;
        }
    }

    private static string FormatValue(double value) => value switch
    {
        >= 1000 => $"{value:0}",
        >= 100 => $"{value:0.0}",
        >= 1 => $"{value:0.00}",
        > 0 => $"{value:0.000}",
        _ => "0"
    };

    private void DrawCenteredText(DrawingContext context, string value, double size, IBrush brush)
    {
        var text = CreateText(value, size, brush);
        context.DrawText(
            text,
            new Point(
                Math.Max(0, (Bounds.Width - text.Width) / 2),
                Math.Max(0, (Bounds.Height - text.Height) / 2)));
    }

    private static FormattedText CreateText(
        string text,
        double size,
        IBrush brush,
        FontWeight weight = FontWeight.Normal) =>
        new(
            text,
            CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyle.Normal, weight),
            size,
            brush);
}
