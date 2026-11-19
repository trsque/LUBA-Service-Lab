using System.Globalization;
using System.Windows;
using System.Windows.Media;
using LubaLinkInspector.Models;
using Brush = System.Windows.Media.Brush;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;

namespace LubaLinkInspector.Controls;

/// <summary>Two SOC plots on the same elapsed-time and 0–100% scales.</summary>
public sealed class BatteryDischargeComparison : FrameworkElement
{
    private static readonly Brush GridBrush = Brush("#29435D");
    private static readonly Brush LabelBrush = Brush("#B4CCDC");
    private static readonly Pen ReferencePen = new(Brush("#80B5FF"), 2);
    private static readonly Pen ActualPen = new(Brush("#45D49D"), 2.5);
    private IReadOnlyList<BatteryReferencePoint> _reference = [];
    private IReadOnlyList<(double Seconds, double Soc)> _actual = [];

    public void SetData(BatteryReferenceCurve? reference, IReadOnlyList<DiagnosticPowerSample> samples)
    {
        _reference = reference?.Points ?? [];
        _actual = samples.Count == 0 ? [] : samples
            .Select(sample => (Seconds: (sample.Time - samples[0].Time).TotalSeconds,
                               Soc: sample.StateOfCharge))
            .Where(point => point.Seconds >= 0 && double.IsFinite(point.Soc) &&
                            point.Soc is >= 0 and <= 100)
            .ToArray();
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        dc.DrawRectangle(Brush("#0D2032"), null, new Rect(0, 0, ActualWidth, ActualHeight));
        if (ActualWidth < 200 || ActualHeight < 100) return;
        var gap = 22d;
        var half = (ActualWidth - gap) / 2d;
        var maxSeconds = Math.Max(60,
            Math.Max(_reference.Count > 0 ? _reference[^1].RawX : 0,
                     _actual.Count > 0 ? _actual[^1].Seconds : 0));
        DrawPlot(dc, new Rect(0, 0, half, ActualHeight), "СПРАВОЧНАЯ", _reference
            .Select(point => ((double)point.RawX, (double)point.SocPercent)).ToArray(),
            ReferencePen, maxSeconds);
        DrawPlot(dc, new Rect(half + gap, 0, half, ActualHeight), "ФАКТ СЕАНСА", _actual,
            ActualPen, maxSeconds);
    }

    private void DrawPlot(DrawingContext dc, Rect panel, string title,
        IReadOnlyList<(double Seconds, double Soc)> points, Pen pen, double maxSeconds)
    {
        var plot = new Rect(panel.Left + 36, panel.Top + 33,
            Math.Max(1, panel.Width - 49), Math.Max(1, panel.Height - 63));
        DrawText(dc, title, panel.Left + 12, panel.Top + 7, pen.Brush);
        foreach (var level in new[] { 0, 25, 50, 75, 100 })
        {
            var y = plot.Bottom - level / 100d * plot.Height;
            dc.DrawLine(new Pen(GridBrush, 1), new Point(plot.Left, y), new Point(plot.Right, y));
            DrawText(dc, level.ToString(CultureInfo.InvariantCulture), panel.Left + 4, y - 8, LabelBrush);
        }
        DrawText(dc, $"0–{TimeSpan.FromSeconds(maxSeconds):h\\:mm\\:ss}  ·  SOC %",
            plot.Left, plot.Bottom + 7, LabelBrush);
        if (points.Count == 0)
        {
            DrawText(dc, "НЕТ ДАННЫХ", plot.Left + 10, plot.Top + plot.Height / 2, LabelBrush);
            return;
        }
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            var first = true;
            // At most one point per horizontal pixel. Keep the final point.
            var stride = Math.Max(1, points.Count / Math.Max(1, (int)plot.Width));
            for (var i = 0; i < points.Count; i += stride)
            {
                var p = points[i];
                var projected = new Point(plot.Left + Math.Clamp(p.Seconds / maxSeconds, 0, 1) * plot.Width,
                    plot.Bottom - Math.Clamp(p.Soc, 0, 100) / 100d * plot.Height);
                if (first) { context.BeginFigure(projected, false, false); first = false; }
                else context.LineTo(projected, true, false);
            }
            var last = points[^1];
            context.LineTo(new Point(plot.Left + Math.Clamp(last.Seconds / maxSeconds, 0, 1) * plot.Width,
                plot.Bottom - Math.Clamp(last.Soc, 0, 100) / 100d * plot.Height), true, false);
        }
        geometry.Freeze();
        dc.DrawGeometry(null, pen, geometry);
    }

    private void DrawText(DrawingContext dc, string value, double x, double y, Brush brush)
    {
        var text = new FormattedText(value, CultureInfo.CurrentCulture, System.Windows.FlowDirection.LeftToRight,
            new Typeface("Segoe UI"), 11, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(text, new Point(x, y));
    }

    private static Brush Brush(string color)
    {
        var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(color)!;
        brush.Freeze();
        return brush;
    }
}
