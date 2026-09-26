using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace LubaLinkInspector.Controls;

public sealed class ErrorBarView : FrameworkElement
{
    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(nameof(Label), typeof(string), typeof(ErrorBarView), new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty CountProperty = DependencyProperty.Register(nameof(Count), typeof(int), typeof(ErrorBarView), new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty PercentProperty = DependencyProperty.Register(nameof(Percent), typeof(double), typeof(ErrorBarView), new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty BarBrushProperty = DependencyProperty.Register(nameof(BarBrush), typeof(System.Windows.Media.Brush), typeof(ErrorBarView), new FrameworkPropertyMetadata(System.Windows.Media.Brushes.SteelBlue, FrameworkPropertyMetadataOptions.AffectsRender));
    private bool _hover;
    private readonly Typeface _typeface = new("Segoe UI");

    public string Label { get => (string)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    public int Count { get => (int)GetValue(CountProperty); set => SetValue(CountProperty, value); }
    public double Percent { get => (double)GetValue(PercentProperty); set => SetValue(PercentProperty, value); }
    public System.Windows.Media.Brush BarBrush { get => (System.Windows.Media.Brush)GetValue(BarBrushProperty); set => SetValue(BarBrushProperty, value); }

    public ErrorBarView()
    {
        MinHeight = 52;
        Margin = new Thickness(0, 5, 0, 5);
        Cursor = System.Windows.Input.Cursors.Hand;
        MouseEnter += (_, _) => { _hover = true; InvalidateVisual(); };
        MouseLeave += (_, _) => { _hover = false; InvalidateVisual(); };
    }

    protected override System.Windows.Size MeasureOverride(System.Windows.Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 420 : Math.Max(1, availableSize.Width), 52);

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        var full = new Rect(0, 0, Math.Max(0, ActualWidth), Math.Max(0, ActualHeight));
        dc.DrawRoundedRectangle(new SolidColorBrush(System.Windows.Media.Color.FromRgb(_hover ? (byte)29 : (byte)16, _hover ? (byte)47 : (byte)31, _hover ? (byte)70 : (byte)53)), null, full, 8, 8);
        var width = Math.Max(2, full.Width * Math.Clamp(Percent, 0, 100) / 100d);
        var barRect = new Rect(0, 0, width, full.Height);
        var brush = BarBrush.Clone();
        if (_hover) brush.Opacity = .92;
        dc.DrawRoundedRectangle(brush, null, barRect, 8, 8);

        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var label = new FormattedText(Label ?? string.Empty, CultureInfo.CurrentCulture, System.Windows.FlowDirection.LeftToRight,
            _typeface, 14, System.Windows.Media.Brushes.White, dpi) { Trimming = TextTrimming.CharacterEllipsis };
        var count = new FormattedText(Count.ToString(CultureInfo.InvariantCulture), CultureInfo.CurrentCulture,
            System.Windows.FlowDirection.LeftToRight, new Typeface("Segoe UI Semibold"), 14, System.Windows.Media.Brushes.White, dpi);
        const double pad = 12;
        var countWidth = count.Width + 16;
        // The fill remains proportional, but the label belongs to the full interactive row.
        // This keeps short error bars readable instead of turning them into anonymous blocks.
        label.MaxTextWidth = Math.Max(1, full.Width - pad * 2 - countWidth - 10);
        label.MaxTextHeight = Math.Max(1, full.Height - 12);
        dc.DrawText(label, new System.Windows.Point(pad, Math.Max(4, (full.Height - label.Height) / 2)));
        dc.DrawRoundedRectangle(new SolidColorBrush(System.Windows.Media.Color.FromArgb(155, 5, 17, 31)), null,
            new Rect(Math.Max(pad, full.Width - countWidth - 8), (full.Height - 28) / 2, countWidth, 28), 10, 10);
        dc.DrawText(count, new System.Windows.Point(Math.Max(pad + 7, full.Width - count.Width - 16),
            (full.Height - count.Height) / 2));
        ToolTip = $"{Label}\nСобытий: {Count}\n{Percent:0.0}% от максимума в группе";
    }
}
