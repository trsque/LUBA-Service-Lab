using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using UserControl = System.Windows.Controls.UserControl;
using Brush = System.Windows.Media.Brush;

namespace LubaLinkInspector.Controls;

/// <summary>Read-only workshop display. Unknown telemetry stays unknown; it never drives actuators.</summary>
public sealed class BenchStressOverview : UserControl
{
    public sealed record Snapshot(DateTimeOffset Timestamp, string Stage, double ProgressPercent,
        TimeSpan Elapsed, TimeSpan Total, double LoadIndex, int AnomalyCount,
        IReadOnlyDictionary<string, double> Wheels, IReadOnlyDictionary<string, double> Cutting,
        IReadOnlyDictionary<string, double> DirectMotorCurrentsAmps,
        double? LeftKnifeRpm, double? RightKnifeRpm, double? LiftHeightMm,
        double? LiftDirectAmps, bool LiftMoving, double? LiftRawCurrent,
        bool WheelTelemetryFresh, bool CuttingTelemetryFresh, bool UseChassisSpeed,
        double? CpuTemp, double? ImuTemp,
        double? BatteryTemp, double? BqTemp, double? MosTemp, double? CellT1, double? CellT2,
        double? BatteryCurrent, double? BatteryVoltage, string? GroupStatus, double WheelCommandPercent, bool CuttingCommandOn);

    private static readonly Brush TextBrush = Brush("#EAF5FF");
    private static readonly Brush Dim = Brush("#95B3CB");
    private static readonly Brush Green = Brush("#3EE0A3");
    private static readonly Brush Amber = Brush("#FFC35A");
    private static readonly Brush Red = Brush("#FF697B");
    private readonly Dictionary<string, MotorCard> _wheels = new();
    private readonly Dictionary<string, MotorCard> _cutters = new();
    private readonly Dictionary<string, (TextBlock Label, TelemetryProgressBar Bar)> _temps = new();
    private readonly TextBlock _liftValue = Label("— мм", 16, TextBrush, true);
    private readonly TextBlock _liftCurrent = Label("Ток — A", 13, Dim);
    private readonly Dictionary<TextBlock, (double Peak, bool Phase)> _currentPeaks = new();
    private readonly TextBlock _totalPower = Label("ОБЩАЯ МОЩНОСТЬ — W", 16, TextBrush, true);
    private readonly TextBlock _powerNotice = Label("", 11, Amber);
    private readonly TextBlock _otherSegmentLabel = new()
    {
        Foreground = System.Windows.Media.Brushes.White,
        FontWeight = FontWeights.Bold,
        FontSize = 9,
        HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
        VerticalAlignment = System.Windows.VerticalAlignment.Center,
        TextTrimming = System.Windows.TextTrimming.CharacterEllipsis,
        TextWrapping = System.Windows.TextWrapping.NoWrap,
        Margin = new Thickness(2, 0, 2, 0),
        Visibility = System.Windows.Visibility.Collapsed,
        IsHitTestVisible = false
    };
    private readonly Grid _distributionSegments = new() { Height = 22, ClipToBounds = true };
    private readonly ColumnDefinition _wheelSegmentColumn = new() { Width = new GridLength(0, GridUnitType.Star) };
    private readonly ColumnDefinition _cuttingSegmentColumn = new() { Width = new GridLength(0, GridUnitType.Star) };
    private readonly ColumnDefinition _otherSegmentColumn = new() { Width = new GridLength(100, GridUnitType.Star) };
    private readonly ColumnDefinition _liftSegmentColumn = new() { Width = new GridLength(0, GridUnitType.Star) };
    private readonly TextBlock _liftSegmentLabel = Label("", 9, System.Windows.Media.Brushes.Black, true);
    private readonly Border _liftSegment = new() { Background = Brush("#FFBA75") };
    private readonly Border _otherSegment = new() { Background = Brush("#263B51") };
    // High-contrast dark labels live directly ON the wheel/knife colour segments.
    // Hide them when the rendered segment is too narrow; no external labels are added.
    private readonly TextBlock _wheelSegmentLabel = new()
    {
        Foreground = System.Windows.Media.Brushes.Black,
        FontWeight = FontWeights.Bold,
        FontSize = 9,
        HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
        VerticalAlignment = System.Windows.VerticalAlignment.Center,
        TextTrimming = System.Windows.TextTrimming.CharacterEllipsis,
        TextWrapping = System.Windows.TextWrapping.NoWrap,
        Margin = new Thickness(2, 0, 2, 0),
        Visibility = System.Windows.Visibility.Collapsed,
        IsHitTestVisible = false
    };
    private readonly TextBlock _cuttingSegmentLabel = new()
    {
        Foreground = System.Windows.Media.Brushes.Black,
        FontWeight = FontWeights.Bold,
        FontSize = 9,
        HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
        VerticalAlignment = System.Windows.VerticalAlignment.Center,
        TextTrimming = System.Windows.TextTrimming.CharacterEllipsis,
        TextWrapping = System.Windows.TextWrapping.NoWrap,
        Margin = new Thickness(4, 0, 4, 0),
        Visibility = System.Windows.Visibility.Collapsed,
        IsHitTestVisible = false
    };
    private readonly Border _wheelSegment = new() { Background = Brush("#52CFFF") };
    private readonly Border _cuttingSegment = new() { Background = Brush("#B9A1FF") };
    private readonly TelemetryProgressBar _liftBar = NewBar();
    private LubaLinkInspector.Services.BenchCurrentEstimator? _calibration;
    private readonly RealtimeChart _currentChart = new();
    private readonly RealtimeChart _temperatureChart = new();
    private DateTimeOffset _lastChartAt = DateTimeOffset.MinValue;

    private sealed record MotorCard(TextBlock Speed, TextBlock Current, TextBlock Temp,
        TelemetryProgressBar SpeedBar);

    public BenchStressOverview()
    {
        var root = new StackPanel();
        var columns = new Grid();
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.18, GridUnitType.Star) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.02, GridUnitType.Star) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(.96, GridUnitType.Star) });

        var wheelColumn = new StackPanel();
        wheelColumn.Children.Add(Label("◉  КОЛЁСНЫЕ МОТОРЫ", 12, Brush("#52CFFF"), true));
        var wheelGrid = new UniformGrid { Columns = 2 };
        AddMotor(wheelGrid, _wheels, "lf", "ПЕРЕДНЕЕ ЛЕВОЕ", false);
        AddMotor(wheelGrid, _wheels, "rf", "ПЕРЕДНЕЕ ПРАВОЕ", false);
        AddMotor(wheelGrid, _wheels, "lb", "ЗАДНЕЕ ЛЕВОЕ", false);
        AddMotor(wheelGrid, _wheels, "rb", "ЗАДНЕЕ ПРАВОЕ", false);
        wheelColumn.Children.Add(wheelGrid);
        Put(columns, Tile(wheelColumn), 0);

        var cutters = new StackPanel();
        cutters.Children.Add(Label("✦  НОЖЕВЫЕ МОТОРЫ", 12, Brush("#B9A1FF"), true));
        var cutterGrid = new UniformGrid { Columns = 2 };
        AddMotor(cutterGrid, _cutters, "l", "ЛЕВЫЙ НОЖ", true);
        AddMotor(cutterGrid, _cutters, "r", "ПРАВЫЙ НОЖ", true);
        cutters.Children.Add(cutterGrid);

        // Lift is back directly under the cutter cards, keeping all three main blocks
        // in one compact row without increasing the temperature column height.
        var lift = new StackPanel();
        var liftHeader = new Grid();
        liftHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        liftHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        liftHeader.Children.Add(Label("↕  ПОДЪЁМ", 11, Amber, true));
        Grid.SetColumn(_liftValue, 1);
        liftHeader.Children.Add(_liftValue);
        lift.Children.Add(liftHeader);
        lift.Children.Add(_liftCurrent);
        _liftBar.Height = 8;
        _liftBar.Margin = new Thickness(0, 3, 0, 1);
        lift.Children.Add(_liftBar);
        var liftLimits = new Grid();
        liftLimits.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        liftLimits.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        liftLimits.Children.Add(Label("25 мм", 9, Dim));
        var maxHeight = Label("70 мм", 9, Dim);
        Grid.SetColumn(maxHeight, 1);
        liftLimits.Children.Add(maxHeight);
        lift.Children.Add(liftLimits);
        var liftTile = Tile(lift);
        liftTile.Padding = new Thickness(6, 4, 6, 4);
        liftTile.Margin = new Thickness(2, 4, 2, 0);
        cutters.Children.Add(liftTile);
        Put(columns, Tile(cutters), 1);

        var temperatures = new StackPanel();
        temperatures.Children.Add(Label("♨  ТЕМПЕРАТУРЫ", 12, Brush("#FFB76A"), true));
        var temperatureGrid = new UniformGrid { Columns = 2 };
        foreach (var (key, name) in new[] { ("cpu", "CPU"), ("imu", "IMU"),
                     ("battery", "БАТАРЕЯ"), ("bq", "BQ"), ("mos", "MOS"),
                     ("cell1", "CELL T1"), ("cell2", "CELL T2") })
        {
            var item = new StackPanel { Margin = new Thickness(2, 2, 2, 0) };
            var line = new Grid();
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.Children.Add(Label(name, 12, Dim, true));
            var value = Label("— °C", 13, TextBrush, true);
            Grid.SetColumn(value, 1);
            line.Children.Add(value);
            item.Children.Add(line);
            var bar = NewBar(); bar.Height = 5;
            item.Children.Add(bar);
            temperatureGrid.Children.Add(item);
            _temps[key] = (value, bar);
        }
        temperatures.Children.Add(temperatureGrid);
        Put(columns, Tile(temperatures), 2);
        root.Children.Add(columns);

        // One cumulative BMS bar. All labels live inside their own coloured segments.
        _distributionSegments.Height = 26;
        _distributionSegments.ColumnDefinitions.Add(_wheelSegmentColumn);
        _distributionSegments.ColumnDefinitions.Add(_cuttingSegmentColumn);
        _distributionSegments.ColumnDefinitions.Add(_liftSegmentColumn);
        _distributionSegments.ColumnDefinitions.Add(_otherSegmentColumn);
        _wheelSegment.Child = _wheelSegmentLabel;
        _cuttingSegment.Child = _cuttingSegmentLabel;
        _otherSegment.Child = _otherSegmentLabel;
        _wheelSegment.SizeChanged += (_, _) => UpdateSegmentLabelVisibility();
        _cuttingSegment.SizeChanged += (_, _) => UpdateSegmentLabelVisibility();
        _otherSegment.SizeChanged += (_, _) => UpdateSegmentLabelVisibility();
        Grid.SetColumn(_wheelSegment, 0);
        Grid.SetColumn(_cuttingSegment, 1);
        Grid.SetColumn(_liftSegment, 2);
        Grid.SetColumn(_otherSegment, 3);
        _liftSegment.Child = _liftSegmentLabel;
        _liftSegmentLabel.HorizontalAlignment = System.Windows.HorizontalAlignment.Center;
        _liftSegmentLabel.VerticalAlignment = System.Windows.VerticalAlignment.Center;
        _liftSegment.SizeChanged += (_, _) => UpdateSegmentLabelVisibility();
        _distributionSegments.Children.Add(_wheelSegment);
        _distributionSegments.Children.Add(_cuttingSegment);
        _distributionSegments.Children.Add(_liftSegment);
        _distributionSegments.Children.Add(_otherSegment);

        var distribution = new Grid();
        distribution.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4, GridUnitType.Star) });
        distribution.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var segmentFrame = new Border {
            Child = _distributionSegments, Height = 26, Background = Brush("#263B51"),
            BorderBrush = Brush("#385975"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5), ClipToBounds = true
        };
        distribution.Children.Add(segmentFrame);
        var powerInfo = new StackPanel { Margin = new Thickness(12, 0, 0, 0) };
        powerInfo.Children.Add(_totalPower);
        powerInfo.Children.Add(_powerNotice);
        Grid.SetColumn(powerInfo, 1);
        distribution.Children.Add(powerInfo);
        var distributionTile = Tile(distribution);
        distributionTile.Padding = new Thickness(6, 5, 6, 5);
        distributionTile.Margin = new Thickness(2, 6, 2, 0);
        root.Children.Add(distributionTile);

        var graphs = new Grid { Margin = new Thickness(0, 6, 0, 0) };
        graphs.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        graphs.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        SetupChart(_currentChart, "A", new[] {
            Series("bms", "BMS", "#FFFFFF", "A"),
            Series("lf", "LF", "#52CFFF", "A"), Series("rf", "RF", "#3EE0A3", "A"),
            Series("lb", "LR", "#FFC35A", "A"), Series("rb", "RR", "#FF9670", "A"),
            Series("knife_l", "Нож L", "#AF95FF", "A"), Series("knife_r", "Нож R", "#F276BA", "A"),
            Series("lift", "Подъём", "#FFBA75", "A"),
            new("raw_lf", "LF", ColorOf("#52CFFF"), "A*"),
            new("raw_rf", "RF", ColorOf("#3EE0A3"), "A*"),
            new("raw_lb", "LR", ColorOf("#FFC35A"), "A*"),
            new("raw_rb", "RR", ColorOf("#FF9670"), "A*"),
            new("raw_knife_l", "Нож L", ColorOf("#AF95FF"), "A*"),
            new("raw_knife_r", "Нож R", ColorOf("#F276BA"), "A*"),
            new("raw_lift", "Подъём", ColorOf("#FFBA75"), "A*") });
        _currentChart.ToolTip = "A* — фазовое значение контроллера; единицы приняты условно, не ток потребления BMS.";
        foreach (var key in new[] { "lf", "rf", "lb", "rb", "knife_l", "knife_r", "lift" })
            _currentChart.SetSeriesVisible("raw_" + key, false);
        SetupChart(_temperatureChart, "°C", new[] {
            Series("cpu", "CPU", "#52CFFF"), Series("imu", "IMU", "#AF95FF"),
            Series("battery", "Батарея", "#3EE0A3"), Series("bq", "BQ", "#FFC35A"),
            Series("mos", "MOS", "#FF9670"), Series("cell1", "T1", "#F276BA"),
            Series("cell2", "T2", "#FFFFFF"),
            Series("wheel_lf", "Колесо LF", "#52CFFF"), Series("wheel_rf", "Колесо RF", "#3EE0A3"),
            Series("wheel_lr", "Колесо LR", "#FFC35A"), Series("wheel_rr", "Колесо RR", "#FF9670"),
            Series("cutter_l", "Нож L", "#AF95FF"), Series("cutter_r", "Нож R", "#F276BA") });
        _temperatureChart.MinimumSpan = 5;
        Put(graphs, ChartTile("ТОК · A", _currentChart), 0);
        Put(graphs, ChartTile("ТЕМПЕРАТУРЫ · °C", _temperatureChart), 1);
        root.Children.Add(graphs);
        Content = root;
    }

    private static RealtimeSeriesDefinition Series(string key, string name, string color, string? unit = null) =>
        new(key, name, ColorOf(color), unit);
    private static void SetupChart(RealtimeChart chart, string unit, RealtimeSeriesDefinition[] series)
    {
        chart.Unit = unit; chart.CompactMode = false; chart.ShowStatistics = false;
        chart.ShowLatestValueLabels = false; chart.ShowHiddenSeriesInLegend = false;
        chart.LegendAtSide = true;
        chart.HoverOnlyControls = true;
        chart.AlwaysShowLegend = true;
        chart.FixedSeriesColors = true;
        chart.UseSustainedScale = true;
        chart.DisplayDecimalPlaces = 2;
        chart.HideScaleBoundaryLabels = true;
        chart.PreferredStandardHeight = 255; chart.MinHeight = 255; chart.Configure(series);
    }
    private static Border ChartTile(string title, RealtimeChart chart)
    {
        var panel = new DockPanel();
        var heading = Label(title, 15, TextBrush, true);
        DockPanel.SetDock(heading, Dock.Top);
        panel.Children.Add(heading);
        panel.Children.Add(chart);
        return Tile(panel);
    }
    private static void AddMotor(System.Windows.Controls.Panel parent, Dictionary<string, MotorCard> store,
        string key, string name, bool cutter)
    {
        var stack = new StackPanel();
        stack.Children.Add(Label(name, 12, Brush(key switch
        {
            "lf" => "#52CFFF", "rf" => "#3EE0A3", "lb" => "#FFC35A",
            "rb" => "#FF9670", "l" => "#AF95FF", "r" => "#F276BA", _ => "#52CFFF"
        }), true));
        var speed = Label(cutter ? "RPM —" : "— м/с", 17, TextBrush, true);
        var speedBar = NewBar(); speedBar.Height = 7;
        stack.Children.Add(speed);
        stack.Children.Add(speedBar);
        var current = Label("Ток —", 13, Dim);
        current.TextWrapping = TextWrapping.Wrap;
        stack.Children.Add(current);
        var temp = Label("T — °C", 12, Dim);
        stack.Children.Add(temp);
        var card = Tile(stack); card.Padding = new Thickness(5, 2, 5, 2);
        card.Margin = new Thickness(2, 2, 2, 0);
        parent.Children.Add(card);
        store[key] = new MotorCard(speed, current, temp, speedBar);
    }
    private static StackPanel LegendItem(TextBlock value, Brush color)
    {
        var line = new StackPanel {
            Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(2, 2, 22, 3)
        };
        line.Children.Add(new Border {
            Width = 10, Height = 10, Background = color,
            CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 2, 5, 0)
        });
        line.Children.Add(value);
        return line;
    }
    private static Border Tile(UIElement child) => new() {
        Child = child, Background = Brush("#132A41"), BorderBrush = Brush("#315A77"),
        BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(9),
        Padding = new Thickness(6), Margin = new Thickness(2, 0, 2, 0) };
    private static void Put(Grid grid, UIElement child, int col) { Grid.SetColumn(child, col); grid.Children.Add(child); }
    private static TextBlock Label(string text, double size, Brush foreground, bool bold = false) => new() {
        Text = text, FontSize = size, Foreground = foreground,
        FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap };
    private static TelemetryProgressBar NewBar() => new() {
        Height = 11, Minimum = 0, Maximum = 100, Value = 0,
        Fill = Green, TrackBrush = Brush("#263B51"), Margin = new Thickness(0, 2, 0, 1) };
    private static System.Windows.Media.Color ColorOf(string value) =>
        (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(value)!;
    private static Brush Brush(string value) => new SolidColorBrush(ColorOf(value));
    private static double? Find(IReadOnlyDictionary<string, double> values, string key) =>
        values.TryGetValue(key, out var n) && double.IsFinite(n) ? n : null;
    private static string Fmt(double? value, string format) => value is { } n && double.IsFinite(n)
        ? n.ToString(format, CultureInfo.InvariantCulture) : "—";
    private static Brush Ramp(double? value, double min, double max) => value is null ? Dim :
        value >= min + .8 * (max - min) ? Red : value >= min + .55 * (max - min) ? Amber : Green;
    private static void Animate(TelemetryProgressBar bar, double? value, double min, double max)
    {
        var pct = value is { } n ? Math.Clamp((n - min) / (max - min) * 100, 0, 100) : 0;
        if (Math.Abs(bar.Value - pct) < .2) return;
        bar.BeginAnimation(TelemetryProgressBar.ValueProperty,
            new DoubleAnimation(pct, TimeSpan.FromMilliseconds(220)) { FillBehavior = FillBehavior.Stop });
        bar.Value = pct;
        bar.Fill = Ramp(value, min, max);
    }
    private void Motor(MotorCard card, double? speed,
        LubaLinkInspector.Services.BenchCurrentEstimator.MotorCurrentValue? current,
        double? temp, bool cutter, double? rawCurrent = null)
    {
        card.Speed.Text = cutter ? $"{Fmt(speed, "0")} RPM" : $"{Fmt(speed, "0.00")} м/с";
        UpdateCurrent(card.Current, current, rawCurrent);
        card.Temp.Text = $"T {Fmt(temp, "0.0")} °C";
        Animate(card.SpeedBar, speed is null ? null : Math.Abs(speed.Value), 0, cutter ? 4000 : 1.2);
        card.Temp.Foreground = Ramp(temp, 0, 50);
    }

    private void UpdateCurrent(TextBlock display,
        LubaLinkInspector.Services.BenchCurrentEstimator.MotorCurrentValue? current, double? rawCurrent = null)
    {
        var currentText = current is { } reading
            ? $"{(reading.IsDirect ? "" : "≈ ")}Ток {(Math.Abs(reading.Amps) < 0.005 ? 0 : -Math.Abs(reading.Amps)):0.00} A"
            : "Ток — A";
        var useRaw = rawCurrent is { } raw && double.IsFinite(raw) && (current is null || raw > 0.05) &&
            current is not { IsDirect: true };
        if (useRaw)
            currentText = $"Ток {-Math.Abs(rawCurrent!.Value):0.00} A*";
        display.ToolTip = useRaw ? "A* — фазовое значение контроллера, единицы приняты условно." : null;
        var point = useRaw ? rawCurrent : current?.Amps;
        if (point is { } measured && double.IsFinite(measured))
        {
            if (!_currentPeaks.TryGetValue(display, out var previous) || previous.Phase != useRaw)
                previous = (0, useRaw);
            _currentPeaks[display] = (Math.Max(previous.Peak, Math.Abs(measured)), useRaw);
        }
        var peakText = _currentPeaks.TryGetValue(display, out var peak)
            ? $" ({-peak.Peak:0.00} {(peak.Phase ? "A*" : "A")})" : "";
        if (display.Text != currentText + peakText)
        {
            display.Inlines.Clear();
            display.Inlines.Add(new System.Windows.Documents.Run(currentText));
            display.Inlines.Add(new System.Windows.Documents.Run(peakText)
            { Foreground = Red, FontWeight = FontWeights.Bold });
            display.BeginAnimation(UIElement.OpacityProperty, current is null && rawCurrent is null ? null :
                new DoubleAnimation(0.65, 1, new Duration(TimeSpan.FromMilliseconds(180)))
                { FillBehavior = FillBehavior.Stop });
        }
        display.Foreground = useRaw ? Brush("#46DFAD") : current is { } source
            ? Brush(source.IsDirect ? "#46DFAD" : "#FF7783")
            : Dim;
    }

    private void UpdateSegmentLabelVisibility()
    {
        // Labels are shown ONLY inside their own segment; narrow segments remain unlabelled.
        _wheelSegmentLabel.Visibility =
            !string.IsNullOrEmpty(_wheelSegmentLabel.Text) && _wheelSegment.ActualWidth >= 118
                ? Visibility.Visible : Visibility.Collapsed;
        _cuttingSegmentLabel.Visibility =
            !string.IsNullOrEmpty(_cuttingSegmentLabel.Text) && _cuttingSegment.ActualWidth >= 112
                ? Visibility.Visible : Visibility.Collapsed;
        _otherSegmentLabel.Visibility =
            !string.IsNullOrEmpty(_otherSegmentLabel.Text) && _otherSegment.ActualWidth >= 112
                ? Visibility.Visible : Visibility.Collapsed;
        _liftSegmentLabel.Visibility = _liftSegment.ActualWidth >= 100 && !string.IsNullOrEmpty(_liftSegmentLabel.Text)
            ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateDistribution(double? signedCurrent, double? wheelAmps, double? cutterAmps,
        double? liftAmps = null, double? batteryVoltage = null, bool phaseEstimate = false)
    {
        var voltage = batteryVoltage is { } volts && double.IsFinite(volts) && volts > 0 ? volts : 0;
        _totalPower.Text = voltage > 0 && signedCurrent is { } amps && double.IsFinite(amps)
            ? $"ОБЩАЯ МОЩНОСТЬ {Math.Abs(amps * voltage):0.0} W" : "ОБЩАЯ МОЩНОСТЬ — W";
        _powerNotice.Text = "";
        var budget = LubaLinkInspector.Services.BenchCurrentEstimator.Distribute(
            wheelAmps, cutterAmps, signedCurrent);

        if (budget is not { } distribution || voltage <= 0)
        {
            _wheelSegmentColumn.Width = new GridLength(0, GridUnitType.Star);
            _cuttingSegmentColumn.Width = new GridLength(0, GridUnitType.Star);
            _otherSegmentColumn.Width = new GridLength(100, GridUnitType.Star);
            _otherSegment.Background = Brush("#263B51");
            _wheelSegmentLabel.Text = "";
            _cuttingSegmentLabel.Text = "";
            _otherSegmentLabel.Text = "";
            _liftSegmentColumn.Width = new GridLength(0, GridUnitType.Star);
            _liftSegmentLabel.Text = "";
            UpdateSegmentLabelVisibility();
            return;
        }

        _wheelSegmentColumn.Width = new GridLength(distribution.VisibleWheelsPercent, GridUnitType.Star);
        _cuttingSegmentColumn.Width = new GridLength(distribution.VisibleCuttingPercent, GridUnitType.Star);
        var liftPercent = Math.Min(distribution.VisibleRemainderPercent,
            100 * Math.Max(0, liftAmps ?? 0) / distribution.TotalAmps);
        _liftSegmentColumn.Width = new GridLength(liftPercent, GridUnitType.Star);
        _liftSegmentLabel.Text = liftPercent >= 1 ? $"ПОДЪЁМ {liftPercent:0}% · ≈ {distribution.TotalAmps * liftPercent / 100 * voltage:0.0} W" : "";
        var remainingPercent = Math.Max(0, distribution.VisibleRemainderPercent - liftPercent);
        _otherSegmentColumn.Width = new GridLength(remainingPercent, GridUnitType.Star);
        _otherSegment.Background = Brush("#64748B");
        _wheelSegmentLabel.Text = distribution.WheelsAmps is { } wheels && distribution.VisibleWheelsPercent >= 1
            ? $"КОЛЁСА {distribution.WheelsPercent:0}% · ≈ {Math.Abs(wheels) * voltage:0.0} W"
            : "";
        _cuttingSegmentLabel.Text = distribution.CuttingAmps is { } cutters && distribution.VisibleCuttingPercent >= 1
            ? $"НОЖИ {distribution.CuttingPercent:0}% · ≈ {Math.Abs(cutters) * voltage:0.0} W"
            : "";
        var remainingAmps = distribution.TotalAmps * remainingPercent / 100d;
        _otherSegmentLabel.Text = remainingPercent >= 1
            ? $"ОСТАТОК {remainingPercent:0}% · {remainingAmps * voltage:0.0} W"
            : "";
        var sum = (wheelAmps ?? 0) + (cutterAmps ?? 0) + (liftAmps ?? 0);
        _powerNotice.Text = sum > distribution.TotalAmps + 0.01
            ? $"Оценка выше BMS на {(sum - distribution.TotalAmps) * voltage:0.0} W"
            : phaseEstimate ? "Доли ориентировочные · фазовый ток" : "Доли рассчитаны по BMS";
        UpdateSegmentLabelVisibility();
    }

    private void Temperature(string key, double? value)
    {
        var display = _temps[key];
        display.Label.Text = $"{Fmt(value, "0.0")} °C";
        display.Label.Foreground = Ramp(value, 0, 50);
        Animate(display.Bar, value, 0, 50);
    }

    private void UpdateMotorPowerDistribution(double? batteryVoltage, double? wheelCurrent,
        double? cutterCurrent, double? liftCurrent, bool complete)
    {
        var voltage = batteryVoltage is { } volts && double.IsFinite(volts) && volts > 0 ? volts : 0;
        var sum = Math.Abs(wheelCurrent ?? 0) + Math.Abs(cutterCurrent ?? 0) + Math.Abs(liftCurrent ?? 0);
        if (voltage <= 0 || (wheelCurrent is null && cutterCurrent is null && liftCurrent is null))
        {
            UpdateDistribution(null, null, null);
            _totalPower.Text = "МОЩНОСТЬ МОТОРОВ — W";
            _powerNotice.Text = "Нет свежих данных";
            return;
        }
        _totalPower.Text = $"МОЩНОСТЬ МОТОРОВ ≈ {sum * voltage:0.0} W";
        _powerNotice.Text = complete ? "Оценка по токам приводов" : "Частичная оценка · нет всех токов";
        void Segment(ColumnDefinition column, TextBlock label, string name, double? current)
        {
            var value = Math.Abs(current ?? 0);
            var percent = sum > 0 ? value / sum * 100 : 0;
            column.Width = new GridLength(percent, GridUnitType.Star);
            label.Text = percent >= 1 ? $"{name} {percent:0}% · ≈ {value * voltage:0.0} W" : "";
        }
        Segment(_wheelSegmentColumn, _wheelSegmentLabel, "КОЛЁСА", wheelCurrent);
        Segment(_cuttingSegmentColumn, _cuttingSegmentLabel, "НОЖИ", cutterCurrent);
        Segment(_liftSegmentColumn, _liftSegmentLabel, "ПОДЪЁМ", liftCurrent);
        _otherSegmentColumn.Width = new GridLength(sum > 0 ? 0 : 100, GridUnitType.Star);
        _otherSegmentLabel.Text = "";
        _otherSegment.Background = Brush("#263B51");
        UpdateSegmentLabelVisibility();
    }
    public void SetCalibration(LubaLinkInspector.Services.BenchCurrentEstimator? model)
    {
        _calibration = model;
        // Distribution displays unknown groups explicitly until calibration completes.
    }

    public void Reset()
    {
        _currentPeaks.Clear();
        UpdateDistribution(null, null, null);
        _liftBar.Value = 0;
        foreach (var card in _wheels.Values.Concat(_cutters.Values))
        {
            var cutter = _cutters.Values.Contains(card);
            Motor(card, 0, null, null, cutter);
        }
        _liftValue.Text = "— мм";
        UpdateCurrent(_liftCurrent, null);
        _calibration = null;
        foreach (var key in _temps.Keys) Temperature(key, null);
        _currentChart.Clear();
        _temperatureChart.Clear();
        _lastChartAt = DateTimeOffset.MinValue;
    }
    public void Refresh(Snapshot s)
    {
        var commandSpeed = Math.Abs(s.WheelCommandPercent) / 100d * 1.2;
        var directWheelLeft = Find(s.DirectMotorCurrentsAmps, "wheel_left");
        var directWheelRight = Find(s.DirectMotorCurrentsAmps, "wheel_right");
        var directKnifeLeft = Find(s.DirectMotorCurrentsAmps, "knife_left");
        var directKnifeRight = Find(s.DirectMotorCurrentsAmps, "knife_right");
        var calibrating = string.Equals(s.Stage, "CALIBRATION", StringComparison.OrdinalIgnoreCase);
        var previewDelta = calibrating && _calibration?.IdleDischargeAmps is { } idle &&
            LubaLinkInspector.Services.BenchCurrentEstimator.DischargeAmps(s.BatteryCurrent) is { } live
            ? Math.Max(0, live - idle) : (double?)null;

        bool UsesRaw(string key) => _calibration?.UsesRawSource(key) == true;

        var wheelCurrents = new Dictionary<string,
            LubaLinkInspector.Services.BenchCurrentEstimator.MotorCurrentValue?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, card) in _wheels)
        {
            var speed = s.WheelTelemetryFresh
                ? Find(s.Wheels, s.UseChassisSpeed ? "WLine" : key + "WMSpe") : null;
            card.Speed.ToolTip = s.UseChassisSpeed ? "WLine — общая скорость робота, не индивидуальная скорость колеса." : null;
            var current = _calibration?.WheelMotorCurrent(
                key, commandSpeed, directWheelLeft, directWheelRight);
            if (calibrating && commandSpeed >= 0.05 && !s.CuttingCommandOn &&
                current is null && previewDelta is { } wheelDelta)
            {
                var otherSide = key is "lf" or "lb" ? directWheelRight : directWheelLeft;
                var knownSide = otherSide is { } side && Math.Abs(side) >= 0.05 ? Math.Abs(side) : 0;
                current = new(Math.Max(0, wheelDelta - knownSide) / (knownSide > 0 ? 2 : 4), false);
            }
            var rawWheel = s.WheelTelemetryFresh ? Find(s.Wheels, key + "WMCur") : null;
            wheelCurrents[key] = UsesRaw(key) ? null : current;
            Motor(card, speed, wheelCurrents[key], Find(s.Wheels, key + "WMTemp"), false,
                UsesRaw(key) || calibrating ? rawWheel : null);
            if (s.UseChassisSpeed && speed is not null) card.Speed.Text += " · WLine";
        }

        var leftCurrent = !s.CuttingCommandOn
            ? null
            : _calibration?.CuttingMotorCurrent(true, directKnifeLeft, directKnifeRight);
        var rightCurrent = !s.CuttingCommandOn
            ? null
            : _calibration?.CuttingMotorCurrent(false, directKnifeLeft, directKnifeRight);
        if (s.CuttingCommandOn && commandSpeed < 0.05 && previewDelta is { } knifeDelta)
        {
            if (leftCurrent is null)
                leftCurrent = new(rightCurrent is { IsDirect: true } rightReading
                    ? Math.Max(0, knifeDelta - rightReading.Amps) : knifeDelta / 2, false);
            if (rightCurrent is null)
                rightCurrent = new(leftCurrent is { IsDirect: true } leftReading
                    ? Math.Max(0, knifeDelta - leftReading.Amps) : knifeDelta / 2, false);
        }
        if (UsesRaw("knife_l")) leftCurrent = null;
        if (UsesRaw("knife_r")) rightCurrent = null;
        Motor(_cutters["l"], s.LeftKnifeRpm, leftCurrent, Find(s.Cutting, "lKMTemp"), true,
            s.CuttingTelemetryFresh && (UsesRaw("knife_l") || calibrating) ? Find(s.Cutting, "lKMCur") : null);
        Motor(_cutters["r"], s.RightKnifeRpm, rightCurrent, Find(s.Cutting, "rKMTemp"), true,
            s.CuttingTelemetryFresh && (UsesRaw("knife_r") || calibrating) ? Find(s.Cutting, "rKMCur") : null);

        _liftValue.Text = $"{Fmt(s.LiftHeightMm, "0.0")} мм";
        var liftCurrent = _calibration?.LiftMotorCurrent(s.LiftDirectAmps, s.LiftMoving);
        if (liftCurrent is null && s.LiftMoving && commandSpeed < 0.05 &&
            !s.CuttingCommandOn && previewDelta is { } liftDelta)
            liftCurrent = new(liftDelta, false);
        if (UsesRaw("lift")) liftCurrent = null;
        UpdateCurrent(_liftCurrent, liftCurrent, UsesRaw("lift") || calibrating ? s.LiftRawCurrent : null);
        double? SumKnown(IEnumerable<double?> readings)
        {
            var known = readings.Where(x => x.HasValue && double.IsFinite(x.Value)).Select(x => Math.Abs(x!.Value)).ToArray();
            return known.Length == 0 ? null : known.Sum();
        }
        double? ForBudget(string key, double? measured, double? phase, bool phaseOnly) =>
            phaseOnly ? UsesRaw(key) ? phase : null : UsesRaw(key) ? null : measured;
        double? Wheels(bool phaseOnly) => SumKnown(wheelCurrents.Select(entry => ForBudget(entry.Key, entry.Value?.Amps,
            s.WheelTelemetryFresh ? Find(s.Wheels, entry.Key + "WMCur") : null, phaseOnly)));
        double? Cutters(bool phaseOnly) => SumKnown(new[] {
            ForBudget("knife_l", leftCurrent?.Amps, s.CuttingTelemetryFresh ? Find(s.Cutting, "lKMCur") : null, phaseOnly),
            ForBudget("knife_r", rightCurrent?.Amps, s.CuttingTelemetryFresh ? Find(s.Cutting, "rKMCur") : null, phaseOnly) });
        var measuredWheels = Wheels(false);
        var measuredCutters = Cutters(false);
        var measuredLift = ForBudget("lift", liftCurrent?.Amps, s.LiftRawCurrent, false);
        var weightWheels = Wheels(true);
        var weightCutters = Cutters(true);
        var weightLift = ForBudget("lift", liftCurrent?.Amps, s.LiftRawCurrent, true);
        var totalWeight = (weightWheels ?? 0) + (weightCutters ?? 0) + Math.Abs(weightLift ?? 0);
        var measuredTotal = (measuredWheels ?? 0) + (measuredCutters ?? 0) + (measuredLift ?? 0);
        var available = Math.Max(0, (LubaLinkInspector.Services.BenchCurrentEstimator.DischargeAmps(s.BatteryCurrent) ?? 0)
            - measuredTotal - (_calibration?.IdleDischargeAmps ?? 0));
        double? Allocate(double? measured, double? weight) => weight is { } w && totalWeight > 0
            ? (measured ?? 0) + available * Math.Abs(w) / totalWeight : measured;
        if (s.UseChassisSpeed)
        {
            double? WheelPhase(string key) => s.WheelTelemetryFresh ? Find(s.Wheels, key + "WMCur") : null;
            double? Side(string front, string rear, double? direct)
            {
                if (direct is { } side && double.IsFinite(side) && Math.Abs(side) > 0.05)
                    return Math.Abs(side);
                var first = WheelPhase(front);
                var second = WheelPhase(rear);
                return first.HasValue && second.HasValue ? Math.Abs(first.Value) + Math.Abs(second.Value) : null;
            }
            double? DirectOrPhase(double? direct, double? phase) =>
                direct is { } amps && double.IsFinite(amps) && Math.Abs(amps) > 0.05 ? Math.Abs(amps) : phase;
            var leftSide = Side("lf", "lb", directWheelLeft);
            var rightSide = Side("rf", "rb", directWheelRight);
            var leftKnife = DirectOrPhase(directKnifeLeft, s.CuttingTelemetryFresh ? Find(s.Cutting, "lKMCur") : null);
            var rightKnife = DirectOrPhase(directKnifeRight, s.CuttingTelemetryFresh ? Find(s.Cutting, "rKMCur") : null);
            var liftMotor = DirectOrPhase(s.LiftDirectAmps, s.LiftRawCurrent);
            UpdateMotorPowerDistribution(s.BatteryVoltage, SumKnown(new[] { leftSide, rightSide }),
                SumKnown(new[] { leftKnife, rightKnife }), liftMotor,
                leftSide.HasValue && rightSide.HasValue && leftKnife.HasValue &&
                rightKnife.HasValue && liftMotor.HasValue);
        }
        else
            UpdateDistribution(s.BatteryCurrent, Allocate(measuredWheels, weightWheels),
                Allocate(measuredCutters, weightCutters), Allocate(measuredLift, weightLift), s.BatteryVoltage,
                new[] { "lf", "rf", "lb", "rb", "knife_l", "knife_r", "lift" }.Any(UsesRaw));
        Animate(_liftBar, s.LiftHeightMm, 25, 70);
        Temperature("cpu", s.CpuTemp); Temperature("imu", s.ImuTemp);
        Temperature("battery", s.BatteryTemp); Temperature("bq", s.BqTemp);
        Temperature("mos", s.MosTemp); Temperature("cell1", s.CellT1); Temperature("cell2", s.CellT2);
        if (s.Timestamp - _lastChartAt < TimeSpan.FromMilliseconds(200)) return;
        _lastChartAt = s.Timestamp;

        var currents = new Dictionary<string, double>();
        if (s.BatteryCurrent is { } bms && bms < -0.01) currents["bms"] = -Math.Abs(bms);
        foreach (var (key, value) in wheelCurrents)
            if (value is { } motorCurrent) currents[key] = -Math.Abs(motorCurrent.Amps);
        if (leftCurrent is { } left)
            currents["knife_l"] = -Math.Abs(left.Amps);
        if (rightCurrent is { } right)
            currents["knife_r"] = -Math.Abs(right.Amps);
        if (liftCurrent is { } lift)
            currents["lift"] = -Math.Abs(lift.Amps);
        foreach (var (key, raw) in new[] {
            ("lf", s.WheelTelemetryFresh ? Find(s.Wheels, "lfWMCur") : null),
            ("rf", s.WheelTelemetryFresh ? Find(s.Wheels, "rfWMCur") : null),
            ("lb", s.WheelTelemetryFresh ? Find(s.Wheels, "lbWMCur") : null),
            ("rb", s.WheelTelemetryFresh ? Find(s.Wheels, "rbWMCur") : null),
            ("knife_l", s.CuttingTelemetryFresh ? Find(s.Cutting, "lKMCur") : null),
            ("knife_r", s.CuttingTelemetryFresh ? Find(s.Cutting, "rKMCur") : null),
            ("lift", s.LiftRawCurrent) })
        {
            var selected = UsesRaw(key);
            if (_currentChart.IsSeriesVisible("raw_" + key) != selected)
                _currentChart.SetSeriesVisible("raw_" + key, selected);
            if (_currentChart.IsSeriesVisible(key) == selected)
                _currentChart.SetSeriesVisible(key, !selected);
            if (selected && raw is { } value && double.IsFinite(value))
                currents["raw_" + key] = -Math.Abs(value);
        }
        if (currents.Count > 0) _currentChart.AddSample(s.Timestamp, currents);

        var temps = new Dictionary<string, double>();
        foreach (var (key, value) in new[] { ("cpu", s.CpuTemp), ("imu", s.ImuTemp),
            ("battery", s.BatteryTemp), ("bq", s.BqTemp), ("mos", s.MosTemp),
            ("cell1", s.CellT1), ("cell2", s.CellT2),
            ("wheel_lf", Find(s.Wheels, "lfWMTemp")), ("wheel_rf", Find(s.Wheels, "rfWMTemp")),
            ("wheel_lr", Find(s.Wheels, "lbWMTemp")), ("wheel_rr", Find(s.Wheels, "rbWMTemp")),
            ("cutter_l", Find(s.Cutting, "lKMTemp")), ("cutter_r", Find(s.Cutting, "rKMTemp")) })
            if (value is { } n) temps[key] = n;
        if (temps.Count > 0) _temperatureChart.AddSample(s.Timestamp, temps);
    }
}
