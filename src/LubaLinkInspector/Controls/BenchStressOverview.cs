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
        double? LeftKnifeRpm, double? RightKnifeRpm, double? LeftKnifeCurrentRaw,
        double? RightKnifeCurrentRaw, double? LiftHeightMm, double? CpuTemp, double? ImuTemp,
        double? BatteryTemp, double? BqTemp, double? MosTemp, double? CellT1, double? CellT2,
        double? BatteryCurrent, string? GroupStatus, double WheelCommandPercent, bool CuttingCommandOn);

    private static readonly Brush TextBrush = Brush("#EAF5FF");
    private static readonly Brush Dim = Brush("#95B3CB");
    private static readonly Brush Green = Brush("#3EE0A3");
    private static readonly Brush Amber = Brush("#FFC35A");
    private static readonly Brush Red = Brush("#FF697B");
    private readonly Dictionary<string, MotorCard> _wheels = new();
    private readonly Dictionary<string, MotorCard> _cutters = new();
    private readonly Dictionary<string, (TextBlock Label, TelemetryProgressBar Bar)> _temps = new();
    private readonly TextBlock _liftValue = Label("— мм", 16, TextBrush, true);
    private readonly TextBlock _distributionTotal = Label("BMS — А", 16, TextBrush, true);
    private readonly TextBlock _distributionWheels = Label("Колёса —", 11, Brush("#52CFFF"), true);
    private readonly TextBlock _distributionCutting = Label("Ножи —", 11, Brush("#B9A1FF"), true);
    private readonly TextBlock _distributionOther = Label("Нераспределено —", 11, Dim, true);
    private readonly TextBlock _distributionNotice = Label("Ожидание BMS и калибровки групп", 10, Dim);
    private readonly Grid _distributionSegments = new() { Height = 22, ClipToBounds = true };
    private readonly ColumnDefinition _wheelSegmentColumn = new() { Width = new GridLength(0, GridUnitType.Star) };
    private readonly ColumnDefinition _cuttingSegmentColumn = new() { Width = new GridLength(0, GridUnitType.Star) };
    private readonly ColumnDefinition _otherSegmentColumn = new() { Width = new GridLength(100, GridUnitType.Star) };
    private readonly Border _otherSegment = new() { Background = Brush("#263B51") };
    // High-contrast dark labels live directly ON the wheel/knife colour segments.
    // Hide them when the rendered segment is too narrow; the legend still has details.
    private readonly TextBlock _wheelSegmentLabel = new()
    {
        Foreground = System.Windows.Media.Brushes.Black,
        FontWeight = FontWeights.Bold,
        FontSize = 11,
        HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
        VerticalAlignment = System.Windows.VerticalAlignment.Center,
        TextTrimming = System.Windows.TextTrimming.CharacterEllipsis,
        TextWrapping = System.Windows.TextWrapping.NoWrap,
        Margin = new Thickness(4, 0, 4, 0),
        Visibility = System.Windows.Visibility.Collapsed,
        IsHitTestVisible = false
    };
    private readonly TextBlock _cuttingSegmentLabel = new()
    {
        Foreground = System.Windows.Media.Brushes.Black,
        FontWeight = FontWeights.Bold,
        FontSize = 11,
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
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.22, GridUnitType.Star) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.05, GridUnitType.Star) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(.94, GridUnitType.Star) });

        var wheelColumn = new StackPanel();
        wheelColumn.Children.Add(Label("◉  КОЛЁСНЫЕ МОТОРЫ", 14, Brush("#52CFFF"), true));
        var wheelGrid = new UniformGrid { Columns = 2 };
        AddMotor(wheelGrid, _wheels, "lf", "ПЕРЕДНЕЕ ЛЕВОЕ", false);
        AddMotor(wheelGrid, _wheels, "rf", "ПЕРЕДНЕЕ ПРАВОЕ", false);
        AddMotor(wheelGrid, _wheels, "lb", "ЗАДНЕЕ ЛЕВОЕ", false);
        AddMotor(wheelGrid, _wheels, "rb", "ЗАДНЕЕ ПРАВОЕ", false);
        wheelColumn.Children.Add(wheelGrid);
        Put(columns, Tile(wheelColumn), 0);

        var cutters = new StackPanel();
        cutters.Children.Add(Label("✦  НОЖЕВЫЕ МОТОРЫ", 14, Brush("#B9A1FF"), true));
        var cutterGrid = new UniformGrid { Columns = 2 };
        AddMotor(cutterGrid, _cutters, "l", "ЛЕВЫЙ НОЖ", true);
        AddMotor(cutterGrid, _cutters, "r", "ПРАВЫЙ НОЖ", true);
        cutters.Children.Add(cutterGrid);
        Put(columns, Tile(cutters), 1);

        // Two-column temperature mini-cards save vertical room. The lift tile is
        // immediately BELOW temperatures in the right-hand column.
        var rightColumn = new StackPanel();
        var temperatures = new StackPanel();
        temperatures.Children.Add(Label("♨  ТЕМПЕРАТУРЫ", 14, Brush("#FFB76A"), true));
        var temperatureGrid = new UniformGrid { Columns = 2 };
        foreach (var (key, name) in new[] { ("cpu", "CPU"), ("imu", "IMU"),
                     ("battery", "БАТАРЕЯ"), ("bq", "BQ"), ("mos", "MOS"),
                     ("cell1", "CELL T1"), ("cell2", "CELL T2") })
        {
            var item = new StackPanel { Margin = new Thickness(3, 4, 3, 1) };
            var line = new Grid();
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.Children.Add(Label(name, 10, Dim, true));
            var value = Label("— °C", 10, TextBrush, true);
            Grid.SetColumn(value, 1);
            line.Children.Add(value);
            item.Children.Add(line);
            var bar = NewBar(); bar.Height = 7;
            item.Children.Add(bar);
            temperatureGrid.Children.Add(item);
            _temps[key] = (value, bar);
        }
        temperatures.Children.Add(temperatureGrid);
        rightColumn.Children.Add(Tile(temperatures));

        var lift = new StackPanel();
        var liftHeader = new Grid();
        liftHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        liftHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        liftHeader.Children.Add(Label("↕  ПОДЪЁМ · ФАКТ", 12, Amber, true));
        Grid.SetColumn(_liftValue, 1);
        liftHeader.Children.Add(_liftValue);
        lift.Children.Add(liftHeader);
        _liftBar.Height = 11;
        _liftBar.Margin = new Thickness(0, 5, 0, 2);
        lift.Children.Add(_liftBar);
        var liftLimits = new Grid();
        liftLimits.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        liftLimits.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        liftLimits.Children.Add(Label("25 мм", 10, Dim));
        var maxHeight = Label("70 мм", 10, Dim);
        Grid.SetColumn(maxHeight, 1);
        liftLimits.Children.Add(maxHeight);
        lift.Children.Add(liftLimits);
        var liftTile = Tile(lift);
        liftTile.Margin = new Thickness(2, 6, 2, 0);
        rightColumn.Children.Add(liftTile);
        Put(columns, rightColumn, 2);
        root.Children.Add(columns);

        // A single full-width stacked 100% BMS strip, not three separate bars.
        _distributionSegments.ColumnDefinitions.Add(_wheelSegmentColumn);
        _distributionSegments.ColumnDefinitions.Add(_cuttingSegmentColumn);
        _distributionSegments.ColumnDefinitions.Add(_otherSegmentColumn);
        _wheelSegment.Child = _wheelSegmentLabel;
        _cuttingSegment.Child = _cuttingSegmentLabel;
        _wheelSegment.SizeChanged += (_, _) => UpdateSegmentLabelVisibility();
        _cuttingSegment.SizeChanged += (_, _) => UpdateSegmentLabelVisibility();
        Grid.SetColumn(_wheelSegment, 0);
        Grid.SetColumn(_cuttingSegment, 1);
        Grid.SetColumn(_otherSegment, 2);
        _distributionSegments.Children.Add(_wheelSegment);
        _distributionSegments.Children.Add(_cuttingSegment);
        _distributionSegments.Children.Add(_otherSegment);

        var distribution = new StackPanel();
        var distributionHeading = new Grid();
        distributionHeading.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        distributionHeading.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        distributionHeading.Children.Add(Label("РАСПРЕДЕЛЕНИЕ ТОКА BMS · 100% = ТЕКУЩИЙ РАЗРЯД", 13, TextBrush, true));
        Grid.SetColumn(_distributionTotal, 1);
        distributionHeading.Children.Add(_distributionTotal);
        distribution.Children.Add(distributionHeading);
        var segmentFrame = new Border {
            Child = _distributionSegments, Height = 22, Background = Brush("#263B51"),
            BorderBrush = Brush("#385975"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5), ClipToBounds = true,
            Margin = new Thickness(0, 7, 0, 5)
        };
        distribution.Children.Add(segmentFrame);
        var legend = new WrapPanel();
        legend.Children.Add(LegendItem(_distributionWheels, Brush("#52CFFF")));
        legend.Children.Add(LegendItem(_distributionCutting, Brush("#B9A1FF")));
        legend.Children.Add(LegendItem(_distributionOther, Brush("#64748B")));
        distribution.Children.Add(legend);
        distribution.Children.Add(_distributionNotice);
        var distributionTile = Tile(distribution);
        distributionTile.Margin = new Thickness(2, 7, 2, 0);
        root.Children.Add(distributionTile);

        var graphs = new Grid { Margin = new Thickness(0, 7, 0, 0) };
        graphs.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        graphs.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        SetupChart(_currentChart, "A / RAW", new[] {
            Series("bms", "BMS · A", "#FFFFFF"), Series("lf", "LF · RAW", "#52CFFF"),
            Series("rf", "RF · RAW", "#3EE0A3"), Series("lb", "LR · RAW", "#FFC35A"),
            Series("rb", "RR · RAW", "#FF9670"), Series("knife_l", "Нож L · RAW", "#AF95FF"),
            Series("knife_r", "Нож R · RAW", "#F276BA") });
        SetupChart(_temperatureChart, "°C", new[] {
            Series("cpu", "CPU", "#52CFFF"), Series("imu", "IMU", "#AF95FF"),
            Series("battery", "Батарея", "#3EE0A3"), Series("bq", "BQ", "#FFC35A"),
            Series("mos", "MOS", "#FF9670"), Series("cell1", "T1", "#F276BA"),
            Series("cell2", "T2", "#FFFFFF") });
        _temperatureChart.FixedMinimum = 0;
        _temperatureChart.FixedMaximum = 50;
        Put(graphs, ChartTile("ТОКИ · BMS A / МОТОРЫ RAW", _currentChart), 0);
        Put(graphs, ChartTile("ТЕМПЕРАТУРЫ · °C", _temperatureChart), 1);
        root.Children.Add(graphs);
        Content = root;
    }

    private static RealtimeSeriesDefinition Series(string key, string name, string color) =>
        new(key, name, ColorOf(color));
    private static void SetupChart(RealtimeChart chart, string unit, RealtimeSeriesDefinition[] series)
    {
        chart.Unit = unit; chart.CompactMode = false; chart.ShowStatistics = false;
        chart.ShowLatestValueLabels = false; chart.ShowHiddenSeriesInLegend = false;
        chart.PreferredStandardHeight = 205; chart.Height = 205; chart.Configure(series);
    }
    private static Border ChartTile(string title, RealtimeChart chart)
    {
        var stack = new StackPanel(); stack.Children.Add(Label(title, 13, TextBrush, true));
        stack.Children.Add(chart); return Tile(stack);
    }
    private static void AddMotor(System.Windows.Controls.Panel parent, Dictionary<string, MotorCard> store,
        string key, string name, bool cutter)
    {
        var stack = new StackPanel();
        stack.Children.Add(Label(name, 10, cutter ? Brush("#B9A1FF") : Brush("#52CFFF"), true));
        var speed = Label(cutter ? "RPM —" : "— м/с", 13, TextBrush, true);
        var speedBar = NewBar(); speedBar.Height = 7;
        stack.Children.Add(speed);
        stack.Children.Add(speedBar);
        var current = Label("Фаза — RAW", 10, Dim);
        stack.Children.Add(current);
        var temp = Label("T — °C", 10, Dim);
        stack.Children.Add(temp);
        var card = Tile(stack); card.Padding = new Thickness(6, 3, 6, 3);
        card.Margin = new Thickness(2, 3, 2, 0);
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
        Padding = new Thickness(9), Margin = new Thickness(2, 0, 2, 0) };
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
    private static void Motor(MotorCard card, double? speed, double? current, double? temp, bool cutter)
    {
        card.Speed.Text = cutter ? $"{Fmt(speed, "0")} RPM" : $"{Fmt(speed, "0.00")} м/с";
        card.Current.Text = $"Фаза {Fmt(current, "0.000")} RAW";
        card.Temp.Text = $"T {Fmt(temp, "0.0")} °C";
        Animate(card.SpeedBar, speed is null ? null : Math.Abs(speed.Value), 0, cutter ? 4000 : 1.2);
        card.Temp.Foreground = Ramp(temp, 0, 50);
    }

    private void UpdateSegmentLabelVisibility()
    {
        // A relative percentage alone cannot guarantee legibility in a small window.
        // Use actual rendered pixel width and preserve the full labels in the legend.
        _wheelSegmentLabel.Visibility =
            !string.IsNullOrEmpty(_wheelSegmentLabel.Text) && _wheelSegment.ActualWidth >= 100
                ? Visibility.Visible : Visibility.Collapsed;
        _cuttingSegmentLabel.Visibility =
            !string.IsNullOrEmpty(_cuttingSegmentLabel.Text) && _cuttingSegment.ActualWidth >= 95
                ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateDistribution(double? signedCurrent, double? wheelAmps, double? cutterAmps)
    {
        var budget = LubaLinkInspector.Services.BenchCurrentEstimator.Distribute(
            wheelAmps, cutterAmps, signedCurrent);

        if (budget is not { } distribution)
        {
            _distributionTotal.Text = "BMS — A";
            _wheelSegmentColumn.Width = new GridLength(0, GridUnitType.Star);
            _cuttingSegmentColumn.Width = new GridLength(0, GridUnitType.Star);
            _otherSegmentColumn.Width = new GridLength(100, GridUnitType.Star);
            _otherSegment.Background = Brush("#263B51");
            _wheelSegmentLabel.Text = "";
            _cuttingSegmentLabel.Text = "";
            UpdateSegmentLabelVisibility();
            _distributionWheels.Text = "Колёса —";
            _distributionCutting.Text = "Ножи —";
            _distributionOther.Text = "Нет BMS разряда";
            _distributionNotice.Text = "Для распределения нужен свежий BMS-ток разряда и результаты калибровки";
            _distributionNotice.Foreground = Dim;
            return;
        }

        _distributionTotal.Text = $"{distribution.TotalAmps:0.00} A BMS";
        _wheelSegmentColumn.Width = new GridLength(distribution.VisibleWheelsPercent, GridUnitType.Star);
        _cuttingSegmentColumn.Width = new GridLength(distribution.VisibleCuttingPercent, GridUnitType.Star);
        _otherSegmentColumn.Width = new GridLength(distribution.VisibleRemainderPercent, GridUnitType.Star);
        _otherSegment.Background = Brush("#64748B");
        _wheelSegmentLabel.Text = distribution.WheelsAmps is not null && distribution.VisibleWheelsPercent >= 1
            ? $"КОЛЁСА {distribution.WheelsPercent:0}%"
            : "";
        _cuttingSegmentLabel.Text = distribution.CuttingAmps is not null && distribution.VisibleCuttingPercent >= 1
            ? $"НОЖИ {distribution.CuttingPercent:0}%"
            : "";
        UpdateSegmentLabelVisibility();
        _distributionWheels.Text = distribution.WheelsAmps is { } w
            ? $"Колёса ≈{w:0.00} A · {distribution.WheelsPercent:0.0}%"
            : "Колёса — нет калибровки";
        _distributionCutting.Text = distribution.CuttingAmps is { } c
            ? $"Ножи ≈{c:0.00} A · {distribution.CuttingPercent:0.0}%"
            : "Ножи — нет калибровки";
        _distributionOther.Text = distribution.MissingCalibration
            ? $"Не распределено {distribution.RemainderPercent:0.0}%"
            : $"Остальное {distribution.RemainderPercent:0.0}%";
        if (distribution.EstimatesExceedBms)
        {
            _distributionNotice.Text = "⚠ Сумма оценок групп больше реального BMS. Сегменты обрезаны на 100%; проценты в легенде не изменены.";
            _distributionNotice.Foreground = Red;
        }
        else if (distribution.MissingCalibration)
        {
            _distributionNotice.Text = "Часть групп не откалибрована — серый сегмент означает нераспределённое потребление.";
            _distributionNotice.Foreground = Amber;
        }
        else
        {
            _distributionNotice.Text = "Колёса и ножи — расчётная нагрузка групп · серый — остаток BMS · оценки не применяются для защит.";
            _distributionNotice.Foreground = Dim;
        }
    }

    private void Temperature(string key, double? value)
    {
        var display = _temps[key];
        display.Label.Text = $"{Fmt(value, "0.0")} °C";
        display.Label.Foreground = Ramp(value, 0, 50);
        Animate(display.Bar, value, 0, 50);
    }
    public void SetCalibration(LubaLinkInspector.Services.BenchCurrentEstimator? model)
    {
        _calibration = model;
        // Distribution displays unknown groups explicitly until calibration completes.
    }

    public void Reset()
    {
        UpdateDistribution(null, null, null);
        _liftBar.Value = 0;
        foreach (var card in _wheels.Values.Concat(_cutters.Values))
        {
            var cutter = _cutters.Values.Contains(card);
            Motor(card, 0, null, null, cutter);
        }
        _liftValue.Text = "— мм";
        _calibration = null;
        foreach (var key in _temps.Keys) Temperature(key, null);
        _currentChart.Clear();
        _temperatureChart.Clear();
        _lastChartAt = DateTimeOffset.MinValue;
    }
    public void Refresh(Snapshot s)
    {
        var commandSpeed = Math.Abs(s.WheelCommandPercent) / 100d * 1.2;
        var wheelEstimate = _calibration?.WheelGroupAmps(commandSpeed);
        var knifeEstimate = _calibration is null ? null :
            s.CuttingCommandOn ? _calibration.CuttingGroupAmps : (double?)0;
        UpdateDistribution(s.BatteryCurrent, wheelEstimate, knifeEstimate);
        foreach (var (key, card) in _wheels)
        {
            var speed = Find(s.Wheels, key + "WMSpe");
            Motor(card, speed, Find(s.Wheels, key + "WMCur"),
                Find(s.Wheels, key + "WMTemp"), false);
        }
        var leftCurrent = s.LeftKnifeRpm > 100 && s.LeftKnifeCurrentRaw is 0 ? null : s.LeftKnifeCurrentRaw;
        var rightCurrent = s.RightKnifeRpm > 100 && s.RightKnifeCurrentRaw is 0 ? null : s.RightKnifeCurrentRaw;
        Motor(_cutters["l"], s.LeftKnifeRpm, leftCurrent, Find(s.Cutting, "lKMTemp"), true);
        Motor(_cutters["r"], s.RightKnifeRpm, rightCurrent, Find(s.Cutting, "rKMTemp"), true);
        _liftValue.Text = $"{Fmt(s.LiftHeightMm, "0.0")} мм";
        Animate(_liftBar, s.LiftHeightMm, 25, 70);
        Temperature("cpu", s.CpuTemp); Temperature("imu", s.ImuTemp);
        Temperature("battery", s.BatteryTemp); Temperature("bq", s.BqTemp);
        Temperature("mos", s.MosTemp); Temperature("cell1", s.CellT1); Temperature("cell2", s.CellT2);
        if (s.Timestamp - _lastChartAt < TimeSpan.FromMilliseconds(200)) return;
        _lastChartAt = s.Timestamp;
        var currents = new Dictionary<string, double>();
        if (s.BatteryCurrent is { } bms) currents["bms"] = bms;
        foreach (var key in _wheels.Keys)
            if (Find(s.Wheels, key + "WMCur") is { } n) currents[key] = n;
        if (leftCurrent is { } left) currents["knife_l"] = left;
        if (rightCurrent is { } right) currents["knife_r"] = right;
        if (currents.Count > 0) _currentChart.AddSample(s.Timestamp, currents);
        var temps = new Dictionary<string, double>();
        foreach (var (key, value) in new[] { ("cpu", s.CpuTemp), ("imu", s.ImuTemp),
            ("battery", s.BatteryTemp), ("bq", s.BqTemp), ("mos", s.MosTemp),
            ("cell1", s.CellT1), ("cell2", s.CellT2) })
            if (value is { } n) temps[key] = n;
        if (temps.Count > 0) _temperatureChart.AddSample(s.Timestamp, temps);
    }
}
