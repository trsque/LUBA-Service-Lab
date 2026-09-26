using System.Windows;
using System.Windows.Media;

namespace LubaLinkInspector.Controls;

/// <summary>
/// Small deterministic progress bar used for live telemetry. It does not depend on the
/// Windows ProgressBar template (which changes between Win32/WPF themes and could render
/// PART_Indicator with zero width in the mixed WPF/WinForms application).
/// </summary>
public sealed class TelemetryProgressBar : FrameworkElement
{
    public static readonly DependencyProperty MinimumProperty = DependencyProperty.Register(
        nameof(Minimum), typeof(double), typeof(TelemetryProgressBar),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(double), typeof(TelemetryProgressBar),
        new FrameworkPropertyMetadata(100d, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(TelemetryProgressBar),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(System.Windows.Media.Brush), typeof(TelemetryProgressBar),
        new FrameworkPropertyMetadata(new SolidColorBrush(System.Windows.Media.Color.FromRgb(69, 212, 157)),
            FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TrackBrushProperty = DependencyProperty.Register(
        nameof(TrackBrush), typeof(System.Windows.Media.Brush), typeof(TelemetryProgressBar),
        new FrameworkPropertyMetadata(new SolidColorBrush(System.Windows.Media.Color.FromRgb(20, 34, 56)),
            FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
        nameof(Stroke), typeof(System.Windows.Media.Brush), typeof(TelemetryProgressBar),
        new FrameworkPropertyMetadata(new SolidColorBrush(System.Windows.Media.Color.FromRgb(59, 85, 118)),
            FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeThicknessProperty = DependencyProperty.Register(
        nameof(StrokeThickness), typeof(double), typeof(TelemetryProgressBar),
        new FrameworkPropertyMetadata(1d, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Minimum { get => (double)GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
    public double Maximum { get => (double)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public System.Windows.Media.Brush Fill { get => (System.Windows.Media.Brush)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public System.Windows.Media.Brush TrackBrush { get => (System.Windows.Media.Brush)GetValue(TrackBrushProperty); set => SetValue(TrackBrushProperty, value); }
    public System.Windows.Media.Brush Stroke { get => (System.Windows.Media.Brush)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    public double StrokeThickness { get => (double)GetValue(StrokeThicknessProperty); set => SetValue(StrokeThicknessProperty, value); }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        if (ActualWidth <= 0 || ActualHeight <= 0) return;

        var thickness = Math.Max(0, StrokeThickness);
        var outer = new Rect(thickness / 2, thickness / 2,
            Math.Max(0, ActualWidth - thickness), Math.Max(0, ActualHeight - thickness));
        var radius = Math.Min(5d, outer.Height / 2d);
        drawingContext.DrawRoundedRectangle(TrackBrush, new System.Windows.Media.Pen(Stroke, thickness), outer, radius, radius);

        var span = Maximum - Minimum;
        var ratio = span <= 0 || double.IsNaN(Value) || double.IsInfinity(Value)
            ? 0d
            : Math.Clamp((Value - Minimum) / span, 0d, 1d);
        var inset = Math.Max(1d, thickness + 1d);
        var usableWidth = Math.Max(0, ActualWidth - inset * 2);
        var usableHeight = Math.Max(0, ActualHeight - inset * 2);
        var fillWidth = usableWidth * ratio;
        if (fillWidth <= 0 || usableHeight <= 0) return;

        var fillRect = new Rect(inset, inset, fillWidth, usableHeight);
        var fillRadius = Math.Min(4d, usableHeight / 2d);
        drawingContext.DrawRoundedRectangle(Fill, null, fillRect, fillRadius, fillRadius);
    }
}
