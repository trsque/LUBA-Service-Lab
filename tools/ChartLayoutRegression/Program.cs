using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LubaLinkInspector.Controls;

namespace ChartLayoutRegression;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        // Reproduces v0.61.13: WPF mini chart was ~124 DIP wide and
        // the 98 DIP axis origin exceeded the available label bound.
        RenderChart(124.07666666666667, 105, compact: true);
        RenderChart(124.07666666666667, 105, compact: false);
        RenderChart(80, 72, compact: true);
        RenderChart(160, 105, compact: true);
        RenderChart(720, 250, compact: false, legendAtBottom: true);
        Console.WriteLine("PASS: narrow dashboard charts and bottom-legend stress chart render with actual RX samples.");
    }

    private static void RenderChart(double width, double height, bool compact, bool legendAtBottom = false)
    {
        var chart = new RealtimeChart
        {
            CompactMode = compact,
            Width = width,
            Height = height,
            ShowStatistics = false,
            ShowPointValueLabels = !compact,
            ShowLatestValueLabels = false,
            ShowPeakValueLabels = false,
            ShowHiddenSeriesInLegend = false,
            LegendAtBottom = legendAtBottom,
        };
        chart.Configure(new RealtimeSeriesDefinition(
            "dashboard_bms_voltage", "BMS V", Color.FromRgb(69, 212, 157), "V"));
        chart.MinHeight = 0;

        var start = DateTimeOffset.Now.AddMinutes(-3);
        for (var index = 0; index < 12; index++)
        {
            chart.AddSample(start.AddSeconds(15 * index),
                new Dictionary<string, double> {
                    ["dashboard_bms_voltage"] = 20.6 + (index % 4) * 0.1,
                });
        }

        chart.Measure(new Size(width, height));
        chart.Arrange(new Rect(0, 0, width, height));
        chart.UpdateLayout();

        var bitmap = new RenderTargetBitmap(
            (int)Math.Ceiling(width), (int)Math.Ceiling(height),
            96, 96, PixelFormats.Pbgra32);
        bitmap.Render(chart);
    }
}
