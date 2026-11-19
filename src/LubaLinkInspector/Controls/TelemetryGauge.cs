using System.Globalization;
using System.Windows;
using System.Windows.Media;
using MediaColor = System.Windows.Media.Color;
using MediaBrushes = System.Windows.Media.Brushes;
using WpfFlowDirection = System.Windows.FlowDirection;
using WpfPen = System.Windows.Media.Pen;
using WpfPoint = System.Windows.Point;

namespace LubaLinkInspector.Controls;

public enum TelemetryGaugeKind
{
    Battery,
    VoltageBolt,
    Wheel,
    Cutter,
    Lift,
    Temperature
}

/// <summary>
/// Shared animated diagnostic visual.  The same drawing and colour rules are used by
/// charge/discharge, wheel, cutter, lift and complex-test screens.
/// </summary>
public sealed class TelemetryGauge : FrameworkElement
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
        nameof(Kind), typeof(TelemetryGaugeKind), typeof(TelemetryGauge),
        new FrameworkPropertyMetadata(TelemetryGaugeKind.Battery, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(TelemetryGauge),
        new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty SecondaryValueProperty = DependencyProperty.Register(
        nameof(SecondaryValue), typeof(double), typeof(TelemetryGauge),
        new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty MinimumProperty = DependencyProperty.Register(
        nameof(Minimum), typeof(double), typeof(TelemetryGauge),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(double), typeof(TelemetryGauge),
        new FrameworkPropertyMetadata(100d, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty IsActiveProperty = DependencyProperty.Register(
        nameof(IsActive), typeof(bool), typeof(TelemetryGauge),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty DirectionProperty = DependencyProperty.Register(
        nameof(Direction), typeof(double), typeof(TelemetryGauge),
        new FrameworkPropertyMetadata(1d, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty DisplayTextProperty = DependencyProperty.Register(
        nameof(DisplayText), typeof(string), typeof(TelemetryGauge),
        new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.AffectsRender));

    private readonly Typeface _typeface = new("Segoe UI");
    private double _phase;
    private TimeSpan _lastFrame;

    public TelemetryGaugeKind Kind { get => (TelemetryGaugeKind)GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public double SecondaryValue { get => (double)GetValue(SecondaryValueProperty); set => SetValue(SecondaryValueProperty, value); }
    public double Minimum { get => (double)GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
    public double Maximum { get => (double)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public bool IsActive { get => (bool)GetValue(IsActiveProperty); set => SetValue(IsActiveProperty, value); }
    public double Direction { get => (double)GetValue(DirectionProperty); set => SetValue(DirectionProperty, value); }
    public string DisplayText { get => (string)GetValue(DisplayTextProperty); set => SetValue(DisplayTextProperty, value); }
    public MediaColor DisplayColor => GaugeColor();

    public TelemetryGauge()
    {
        MinWidth = 58;
        MinHeight = 58;
        Loaded += (_, _) => CompositionTarget.Rendering += OnRendering;
        Unloaded += (_, _) => CompositionTarget.Rendering -= OnRendering;
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        if (!IsActive || Kind is TelemetryGaugeKind.Battery or TelemetryGaugeKind.VoltageBolt or
            TelemetryGaugeKind.Temperature) return;
        var now = TimeSpan.FromTicks(DateTime.UtcNow.Ticks);
        // Decorative motion is intentionally capped at ~12.5 FPS. Telemetry values may
        // update faster, but visual wheel/cutter rotation must not consume a render per
        // display frame on Mini-class service laptops.
        if (_lastFrame != TimeSpan.Zero && now - _lastFrame < TimeSpan.FromMilliseconds(80)) return;
        var seconds = _lastFrame == TimeSpan.Zero ? 0 : Math.Clamp((now - _lastFrame).TotalSeconds, 0, 0.12);
        _lastFrame = now;
        var speed = Math.Max(0.01, Math.Abs(Value));
        var range = Math.Max(0.01, Maximum - Minimum);
        var normalized = Math.Clamp((speed - Minimum) / range, 0, 1);
        _phase = (_phase + seconds * (80 + normalized * 520) * Math.Sign(Direction == 0 ? 1 : Direction)) % 360;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        var bounds = new Rect(1, 1, Math.Max(1, ActualWidth - 2), Math.Max(1, ActualHeight - 2));
        switch (Kind)
        {
            case TelemetryGaugeKind.Battery: DrawBattery(dc, bounds); break;
            case TelemetryGaugeKind.VoltageBolt: DrawBolt(dc, bounds); break;
            case TelemetryGaugeKind.Wheel: DrawWheel(dc, bounds); break;
            case TelemetryGaugeKind.Cutter: DrawCutter(dc, bounds); break;
            case TelemetryGaugeKind.Lift: DrawLift(dc, bounds); break;
            default: DrawTemperature(dc, bounds); break;
        }
    }

    private double Ratio => !double.IsFinite(Value) || Maximum <= Minimum
        ? 0 : Math.Clamp((Value - Minimum) / (Maximum - Minimum), 0, 1);

    private MediaColor GaugeColor()
    {
        if (!double.IsFinite(Value)) return MediaColor.FromRgb(83, 100, 122);
        if (Kind == TelemetryGaugeKind.VoltageBolt)
        {
            // Keep the bolt and the numeric voltage on the exact same application-wide
            // policy used by NodesWindow.VoltageBrush.
            if (Value < 18 || Value > 29) return MediaColor.FromRgb(255, 74, 91);
            if (Value < 20 || Value > 27) return MediaColor.FromRgb(255, 138, 61);
            return MediaColor.FromRgb(69, 212, 157);
        }
        if (Kind == TelemetryGaugeKind.Battery)
            return HeatGradient(1d - Ratio);
        if (Kind == TelemetryGaugeKind.Temperature)
            return HeatGradient(Math.Clamp((Value - 25d) / 35d, 0, 1));
        if (!IsActive) return MediaColor.FromRgb(83, 100, 122);
        var stress = double.IsFinite(SecondaryValue) ? Math.Clamp(SecondaryValue / 100d, 0, 1) : 0;
        return HeatGradient(stress);
    }

    private static MediaColor HeatGradient(double ratio)
    {
        ratio = Math.Clamp(ratio, 0, 1);
        var green = MediaColor.FromRgb(69, 212, 157);
        var yellow = MediaColor.FromRgb(242, 210, 72);
        var orange = MediaColor.FromRgb(255, 151, 55);
        var red = MediaColor.FromRgb(255, 74, 91);
        return ratio switch
        {
            <= 0.45 => Blend(green, yellow, ratio / 0.45),
            <= 0.72 => Blend(yellow, orange, (ratio - 0.45) / 0.27),
            _ => Blend(orange, red, (ratio - 0.72) / 0.28)
        };
    }

    private static MediaColor Blend(MediaColor from, MediaColor to, double ratio)
    {
        ratio = Math.Clamp(ratio, 0, 1);
        byte Channel(byte left, byte right) => (byte)Math.Round(left + (right - left) * ratio);
        return MediaColor.FromRgb(Channel(from.R, to.R), Channel(from.G, to.G), Channel(from.B, to.B));
    }

    private void DrawBattery(DrawingContext dc, Rect bounds)
    {
        var body = new Rect(bounds.Left + 3, bounds.Top + 8, bounds.Width - 12, bounds.Height - 16);
        var outline = new WpfPen(new SolidColorBrush(MediaColor.FromRgb(220, 233, 248)), 2);
        dc.DrawRoundedRectangle(new SolidColorBrush(MediaColor.FromRgb(16, 31, 51)), outline, body, 7, 7);
        dc.DrawRoundedRectangle(new SolidColorBrush(MediaColor.FromRgb(220, 233, 248)), null,
            new Rect(body.Right + 2, body.Top + body.Height * 0.31, 6, body.Height * 0.38), 2, 2);
        var inner = new Rect(body.Left + 4, body.Top + 4, Math.Max(1, (body.Width - 8) * Ratio), body.Height - 8);
        dc.DrawRoundedRectangle(new SolidColorBrush(GaugeColor()), null, inner, 4, 4);
        DrawCenteredText(dc, string.IsNullOrWhiteSpace(DisplayText) ?
            (double.IsFinite(Value) ? $"{Value:0.0}%" : "—") : DisplayText, bounds, 13, emphasize: true);
    }

    private void DrawBolt(DrawingContext dc, Rect bounds)
    {
        // Geometry.Parse may return a frozen Freezable. Clone it before assigning a
        // per-frame transform; otherwise WPF throws "object is in a read-only state"
        // during the first arrange/render pass of a voltage card.
        var geometry = Geometry.Parse("M 35,2 L 12,34 L 28,34 L 20,62 L 51,25 L 34,25 Z").Clone();
        var transform = new TransformGroup();
        transform.Children.Add(new ScaleTransform(bounds.Width / 64d, bounds.Height / 64d));
        transform.Children.Add(new TranslateTransform(bounds.Left, bounds.Top));
        geometry.Transform = transform;
        dc.DrawGeometry(new SolidColorBrush(MediaColor.FromRgb(36, 54, 78)),
            new WpfPen(new SolidColorBrush(MediaColor.FromRgb(220, 233, 248)), 1.5), geometry);
        dc.PushClip(new RectangleGeometry(new Rect(bounds.Left, bounds.Bottom - bounds.Height * Ratio,
            bounds.Width, bounds.Height * Ratio)));
        dc.DrawGeometry(new SolidColorBrush(GaugeColor()), null, geometry);
        dc.Pop();
    }

    private void DrawWheel(DrawingContext dc, Rect bounds)
    {
        var center = new WpfPoint(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);
        var radius = Math.Max(12, Math.Min(bounds.Width, bounds.Height) * 0.39);
        dc.DrawEllipse(new SolidColorBrush(MediaColor.FromRgb(10, 20, 36)),
            new WpfPen(new SolidColorBrush(MediaColor.FromRgb(80, 111, 143)), 2), center, radius + 3, radius + 3);
        dc.PushTransform(new RotateTransform(_phase, center.X, center.Y));
        dc.DrawEllipse(new SolidColorBrush(GaugeColor()), new WpfPen(MediaBrushes.White, 1.5), center, radius, radius);
        var treadPen = new WpfPen(new SolidColorBrush(MediaColor.FromArgb(210, 10, 20, 36)), 2.2);
        for (var index = 0; index < 6; index++)
        {
            var angle = index * Math.PI / 3;
            dc.DrawLine(treadPen, center, new WpfPoint(center.X + Math.Cos(angle) * radius * 0.82,
                center.Y + Math.Sin(angle) * radius * 0.82));
        }
        dc.DrawEllipse(new SolidColorBrush(MediaColor.FromRgb(220, 233, 248)), null, center, radius * 0.18, radius * 0.18);
        dc.Pop();
    }

    private void DrawCutter(DrawingContext dc, Rect bounds)
    {
        var center = new WpfPoint(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);
        var radius = Math.Max(16, Math.Min(bounds.Width, bounds.Height) * 0.41);

        // The cutter is deliberately rendered as the real rotating disc rather than
        // an abstract three-arm icon. The fixed outer halo makes a stopped disc easy
        // to distinguish, while slots and bolts make rotation visible at low RPM.
        dc.DrawEllipse(new SolidColorBrush(MediaColor.FromRgb(10, 20, 36)),
            new WpfPen(new SolidColorBrush(MediaColor.FromRgb(67, 89, 116)), 2.5),
            center, radius + 5, radius + 5);
        dc.PushTransform(new RotateTransform(_phase, center.X, center.Y));

        var discColor = GaugeColor();
        dc.DrawEllipse(new SolidColorBrush(discColor),
            new WpfPen(new SolidColorBrush(MediaColor.FromRgb(220, 233, 248)), 1.8),
            center, radius, radius);
        dc.DrawEllipse(new SolidColorBrush(MediaColor.FromArgb(70, 10, 20, 36)),
            new WpfPen(new SolidColorBrush(MediaColor.FromArgb(150, 10, 20, 36)), 1.2),
            center, radius * 0.64, radius * 0.64);

        var slotBrush = new SolidColorBrush(MediaColor.FromRgb(10, 20, 36));
        for (var index = 0; index < 6; index++)
        {
            var angle = index * Math.PI / 3;
            var slotCenter = new WpfPoint(center.X + Math.Cos(angle) * radius * 0.76,
                center.Y + Math.Sin(angle) * radius * 0.76);
            dc.DrawEllipse(slotBrush, null, slotCenter, Math.Max(2.5, radius * 0.075),
                Math.Max(2.5, radius * 0.075));
        }
        var bladePen = new WpfPen(new SolidColorBrush(MediaColor.FromArgb(210, 220, 233, 248)),
            Math.Max(2, radius * 0.055));
        dc.DrawLine(bladePen, new WpfPoint(center.X - radius * 0.52, center.Y),
            new WpfPoint(center.X + radius * 0.52, center.Y));
        dc.DrawEllipse(new SolidColorBrush(MediaColor.FromRgb(220, 233, 248)),
            new WpfPen(slotBrush, 1), center, Math.Max(5, radius * 0.14), Math.Max(5, radius * 0.14));
        dc.Pop();
    }

    private void DrawLift(DrawingContext dc, Rect bounds)
    {
        var railPen = new WpfPen(new SolidColorBrush(MediaColor.FromRgb(92, 116, 145)), 3);
        dc.DrawLine(railPen, new WpfPoint(bounds.Left + bounds.Width * 0.28, bounds.Top + 5),
            new WpfPoint(bounds.Left + bounds.Width * 0.28, bounds.Bottom - 5));
        dc.DrawLine(railPen, new WpfPoint(bounds.Right - bounds.Width * 0.28, bounds.Top + 5),
            new WpfPoint(bounds.Right - bounds.Width * 0.28, bounds.Bottom - 5));
        var y = bounds.Bottom - 10 - Ratio * Math.Max(1, bounds.Height - 20);
        dc.DrawRoundedRectangle(new SolidColorBrush(GaugeColor()), new WpfPen(MediaBrushes.White, 1),
            new Rect(bounds.Left + 5, y - 5, bounds.Width - 10, 10), 4, 4);
        DrawCenteredText(dc, string.IsNullOrWhiteSpace(DisplayText) ?
            (double.IsFinite(Value) ? $"{Value:0.0} мм" : "—") : DisplayText,
            new Rect(bounds.Left, bounds.Bottom - 20, bounds.Width, 18), 10);
    }

    private void DrawTemperature(DrawingContext dc, Rect bounds)
    {
        // Thermometer silhouette adapted from Lucide's Thermometer icon (ISC License):
        // https://lucide.dev/icons/thermometer. The fill and animated diagnostic colour are ours.
        var centerX = bounds.Left + bounds.Width * 0.46;
        var bulbRadius = Math.Max(7, Math.Min(bounds.Width, bounds.Height) * 0.17);
        var stemTop = bounds.Top + 5;
        var bulbY = bounds.Bottom - bulbRadius - 4;
        var stemWidth = Math.Max(10, bulbRadius * 0.92);
        var stem = new Rect(centerX - stemWidth / 2, stemTop, stemWidth,
            Math.Max(12, bulbY - stemTop + 1));
        var outline = new WpfPen(new SolidColorBrush(MediaColor.FromRgb(220, 233, 248)), 2.1)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        var background = new SolidColorBrush(MediaColor.FromRgb(10, 20, 36));
        dc.DrawRoundedRectangle(background, outline, stem, stemWidth / 2, stemWidth / 2);
        dc.DrawEllipse(background, outline, new WpfPoint(centerX, bulbY), bulbRadius, bulbRadius);

        var color = new SolidColorBrush(GaugeColor());
        var innerStem = new Rect(stem.Left + 3.5, stem.Top + 4, Math.Max(2, stem.Width - 7),
            Math.Max(2, stem.Height - 4));
        var fillHeight = innerStem.Height * Ratio;
        if (fillHeight > 0.5)
            dc.DrawRoundedRectangle(color, null,
                new Rect(innerStem.Left, innerStem.Bottom - fillHeight, innerStem.Width, fillHeight),
                innerStem.Width / 2, innerStem.Width / 2);
        dc.DrawEllipse(color, null, new WpfPoint(centerX, bulbY), bulbRadius - 3.2, bulbRadius - 3.2);

        // Compact scale ticks make the symbol readable as a measurement, not decoration.
        var tickPen = new WpfPen(new SolidColorBrush(MediaColor.FromRgb(156, 176, 201)), 1.2)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round
        };
        for (var index = 0; index < 4; index++)
        {
            var y = stem.Top + 7 + index * Math.Max(5, (stem.Height - 15) / 3);
            dc.DrawLine(tickPen, new WpfPoint(stem.Right + 5, y),
                new WpfPoint(stem.Right + 11 + (index % 2 == 0 ? 3 : 0), y));
        }
    }

    private void DrawCenteredText(DrawingContext dc, string text, Rect bounds, double size, bool emphasize = false)
    {
        var formatted = new FormattedText(text, CultureInfo.CurrentUICulture, WpfFlowDirection.LeftToRight,
            _typeface, size, MediaBrushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        if (emphasize)
            formatted.SetFontWeight(FontWeights.Bold);
        var left = bounds.Left + (bounds.Width - formatted.Width) / 2;
        var top = bounds.Top + (bounds.Height - formatted.Height) / 2;
        if (emphasize)
            dc.DrawRoundedRectangle(new SolidColorBrush(MediaColor.FromArgb(155, 8, 20, 35)), null,
                new Rect(left - 6, top - 2, formatted.Width + 12, formatted.Height + 4), 4, 4);
        dc.DrawText(formatted, new WpfPoint(left, top));
    }
}
