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
    private readonly TextBlock _bmsValue = Label("Ток BMS — A", 13, TextBrush, true);
    private readonly TextBlock _calibrationStatus = Label("Калибровка BMS не выполнена", 10, Dim);
    private readonly TextBlock _wheelGroupShare = Label("Колёса · доля BMS — · нет калибровки", 11, Dim);
    private readonly TextBlock _cuttingGroupShare = Label("Ножи · доля BMS — · нет калибровки", 11, Dim);
    private readonly TelemetryProgressBar _wheelGroupBar = NewBar();
    private readonly TelemetryProgressBar _cuttingGroupBar = NewBar();
    private readonly TelemetryProgressBar _bmsBar = NewBar();
    private readonly TelemetryProgressBar _liftBar = NewBar();
    private LubaLinkInspector.Services.BenchCurrentEstimator? _calibration;
    private const double BmsDisplayScaleAmps = 6.0; // UI scale only; no change to protective limits.
    private readonly RealtimeChart _currentChart = new();
    private readonly RealtimeChart _temperatureChart = new();
    private DateTimeOffset _lastChartAt = DateTimeOffset.MinValue;

    private sealed record MotorCard(TextBlock Speed, TextBlock Current, TextBlock Temp,
        TelemetryProgressBar SpeedBar, TelemetryProgressBar CurrentBar, TelemetryProgressBar TempBar);

    public BenchStressOverview()
    {
        var root = new StackPanel();
        var columns = new Grid();
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.22, GridUnitType.Star) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.05, GridUnitType.Star) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(.94, GridUnitType.Star) });

        var wheelColumn = new StackPanel();
        wheelColumn.Children.Add(Label("◉  КОЛЁСНЫЕ МОТОРЫ", 15, Brush("#52CFFF"), true));
        var wheelGrid = new UniformGrid { Columns = 2 };
        AddMotor(wheelGrid, _wheels, "lf", "ПЕРЕДНЕЕ ЛЕВОЕ", false);
        AddMotor(wheelGrid, _wheels, "rf", "ПЕРЕДНЕЕ ПРАВОЕ", false);
        AddMotor(wheelGrid, _wheels, "lb", "ЗАДНЕЕ ЛЕВОЕ", false);
        AddMotor(wheelGrid, _wheels, "rb", "ЗАДНЕЕ ПРАВОЕ", false);
        wheelColumn.Children.Add(wheelGrid);
        var wheelSharePanel = new StackPanel { Margin = new Thickness(3, 7, 3, 0) };
        wheelSharePanel.Children.Add(_wheelGroupShare);
        _wheelGroupBar.Height = 10;
        wheelSharePanel.Children.Add(_wheelGroupBar);
        wheelColumn.Children.Add(Tile(wheelSharePanel));
        var bmsPanel = new StackPanel { Margin = new Thickness(3, 10, 3, 0) };
        bmsPanel.Children.Add(_bmsValue);
        _bmsBar.Height = 11;
        bmsPanel.Children.Add(_bmsBar);
        bmsPanel.Children.Add(Label("Общий ток BMS · шкала 0–6 А (только индикация)", 10, Dim));
        bmsPanel.Children.Add(_calibrationStatus);
        wheelColumn.Children.Add(Tile(bmsPanel));
        Put(columns, Tile(wheelColumn), 0);

        var cutters = new StackPanel();
        cutters.Children.Add(Label("✦  НОЖИ И ПОДЪЁМ", 15, Brush("#B9A1FF"), true));
        AddMotor(cutters, _cutters, "l", "ЛЕВЫЙ НОЖ", true);
        AddMotor(cutters, _cutters, "r", "ПРАВЫЙ НОЖ", true);
        var cuttingSharePanel = new StackPanel { Margin = new Thickness(3, 7, 3, 0) };
        cuttingSharePanel.Children.Add(_cuttingGroupShare);
        _cuttingGroupBar.Height = 10;
        cuttingSharePanel.Children.Add(_cuttingGroupBar);
        cutters.Children.Add(Tile(cuttingSharePanel));
        var lift = new StackPanel { Margin = new Thickness(3, 8, 3, 0) };
        var liftHeader = new Grid();
        liftHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        liftHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        liftHeader.Children.Add(Label("↕  ПОДЪЁМ · ФАКТИЧЕСКАЯ ВЫСОТА", 12, Amber, true));
        Grid.SetColumn(_liftValue, 1);
        liftHeader.Children.Add(_liftValue);
        lift.Children.Add(liftHeader);
        _liftBar.Height = 13;
        _liftBar.Margin = new Thickness(0, 7, 0, 4);
        lift.Children.Add(_liftBar);
        var liftLimits = new Grid();
        liftLimits.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        liftLimits.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        liftLimits.Children.Add(Label("25 мм", 10, Dim));
        var liftMax = Label("70 мм", 10, Dim);
        Grid.SetColumn(liftMax, 1);
        liftLimits.Children.Add(liftMax);
        lift.Children.Add(liftLimits);
        cutters.Children.Add(Tile(lift));
        Put(columns, Tile(cutters), 1);

        var temperatures = new StackPanel();
        temperatures.Children.Add(Label("♨  ТЕМПЕРАТУРЫ", 15, Brush("#FFB76A"), true));
        foreach (var (key, name) in new[] { ("cpu", "CPU"), ("imu", "IMU"),
                     ("battery", "БАТАРЕЯ"), ("bq", "BQ"), ("mos", "MOS"),
                     ("cell1", "CELL T1"), ("cell2", "CELL T2") })
        {
            var line = new Grid { Margin = new Thickness(2, 7, 2, 0) };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.Children.Add(Label(name, 12, Dim, true));
            var value = Label("— °C", 12, TextBrush, true);
            Grid.SetColumn(value, 1); line.Children.Add(value);
            temperatures.Children.Add(line);
            var bar = NewBar(); bar.Height = 11;
            temperatures.Children.Add(bar);
            _temps[key] = (value, bar);
        }
        Put(columns, Tile(temperatures), 2);
        root.Children.Add(columns);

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
        var stack = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
        stack.Children.Add(Label(name, 11, cutter ? Brush("#B9A1FF") : Brush("#52CFFF"), true));
        var speed = Label(cutter ? "RPM —" : "— м/с", 14, TextBrush, true);
        var speedBar = NewBar(); stack.Children.Add(speed); stack.Children.Add(speedBar);
        var current = Label("Ток — RAW", 11, Dim);
        var currentBar = NewBar(); currentBar.Height = 7; stack.Children.Add(current); stack.Children.Add(currentBar);
        var temp = Label("Температура — °C", 11, Dim);
        var tempBar = NewBar(); tempBar.Height = 7; stack.Children.Add(temp); stack.Children.Add(tempBar);
        var card = Tile(stack); card.Padding = new Thickness(8, 4, 8, 4);
        card.Margin = new Thickness(2, 4, 2, 0); parent.Children.Add(card);
        store[key] = new MotorCard(speed, current, temp, speedBar, currentBar, tempBar);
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
        card.Current.Text = $"Фаза {Fmt(current, "0.000")} RAW (не A)";
        card.Temp.Text = $"Температура {Fmt(temp, "0.0")} °C";
        Animate(card.SpeedBar, speed is null ? null : Math.Abs(speed.Value), 0, cutter ? 4000 : 1.2);
        Animate(card.CurrentBar, current is null ? null : Math.Abs(current.Value), 0, cutter ? 8 : 5);
        Animate(card.TempBar, temp, 0, 50);
        card.Temp.Foreground = Ramp(temp, 0, 50);
    }

    private static void ShowGroupShare(TextBlock label, TelemetryProgressBar bar,
        string name, double? estimatedGroupAmps, double? signedBmsCurrent)
    {
        var percent = LubaLinkInspector.Services.BenchCurrentEstimator.SharePercent(estimatedGroupAmps, signedBmsCurrent);
        label.Text = percent is { } share
            ? $"{name} · ≈{estimatedGroupAmps:0.00} А · {share:0.1}% BMS · ОЦЕНКА ГРУППЫ"
            : $"{name} · доля BMS — · нет калибровки/разряда";
        label.Foreground = percent is null ? Dim : Green;
        Animate(bar, percent, 0, 100);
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
        _calibrationStatus.Text = model?.Status ?? "Калибровка BMS не выполнена";
    }

    public void Reset()
    {
        _bmsValue.Text = "Ток BMS — A";
        _calibrationStatus.Text = "Калибровка BMS не выполнена";
        _bmsBar.Value = 0;
        _wheelGroupBar.Value = 0;
        _cuttingGroupBar.Value = 0;
        _wheelGroupShare.Text = "Колёса · доля BMS — · нет калибровки";
        _cuttingGroupShare.Text = "Ножи · доля BMS — · нет калибровки";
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
        _calibrationStatus.Text = _calibration?.Status ?? "Калибровка BMS не выполнена";
        var bmsDischarge = LubaLinkInspector.Services.BenchCurrentEstimator.DischargeAmps(s.BatteryCurrent);
        _bmsValue.Text = s.BatteryCurrent is { } signed
            ? $"BMS {signed:+0.00;-0.00;0.00} А · РАЗРЯД {bmsDischarge?.ToString("0.00") ?? "—"} А / 6 А шкала"
            : "Ток BMS — A · нет данных";
        Animate(_bmsBar, bmsDischarge, 0, BmsDisplayScaleAmps);
        foreach (var (key, card) in _wheels)
        {
            var speed = Find(s.Wheels, key + "WMSpe");
            Motor(card, speed, Find(s.Wheels, key + "WMCur"),
                Find(s.Wheels, key + "WMTemp"), false);
        }
        var commandSpeed = Math.Abs(s.WheelCommandPercent) / 100d * 1.2;
        ShowGroupShare(_wheelGroupShare, _wheelGroupBar, "ВСЕ КОЛЁСА",
            _calibration?.WheelGroupAmps(commandSpeed), s.BatteryCurrent);
        var leftCurrent = s.LeftKnifeRpm > 100 && s.LeftKnifeCurrentRaw is 0 ? null : s.LeftKnifeCurrentRaw;
        var rightCurrent = s.RightKnifeRpm > 100 && s.RightKnifeCurrentRaw is 0 ? null : s.RightKnifeCurrentRaw;
        Motor(_cutters["l"], s.LeftKnifeRpm, leftCurrent, Find(s.Cutting, "lKMTemp"), true);
        Motor(_cutters["r"], s.RightKnifeRpm, rightCurrent, Find(s.Cutting, "rKMTemp"), true);
        ShowGroupShare(_cuttingGroupShare, _cuttingGroupBar, "ОБА НОЖА",
            _calibration is null ? null : s.CuttingCommandOn ? _calibration.CuttingGroupAmps : 0, s.BatteryCurrent);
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
