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
        double? BatteryCurrent, string? GroupStatus);

    private static readonly Brush TextBrush = Brush("#EAF5FF");
    private static readonly Brush Dim = Brush("#95B3CB");
    private static readonly Brush Green = Brush("#3EE0A3");
    private static readonly Brush Amber = Brush("#FFC35A");
    private static readonly Brush Red = Brush("#FF697B");
    private readonly Dictionary<string, MotorCard> _wheels = new();
    private readonly Dictionary<string, MotorCard> _cutters = new();
    private readonly Dictionary<string, (TextBlock Label, TelemetryProgressBar Bar)> _temps = new();
    private readonly TextBlock _mode = Label("ГОТОВ К ТЕСТУ", 16, TextBrush, true);
    private readonly TextBlock _progress = Label("0%  ·  00:00 / 05:00", 16, Green, true);
    private readonly TextBlock _health = Label("Замечаний 0", 12, Dim);
    private readonly TextBlock _liftValue = Label("— мм", 22, TextBrush, true);
    private readonly TelemetryProgressBar _overall = NewBar();
    private readonly Border _deck = new() { Height = 8, Background = Green, CornerRadius = new CornerRadius(4) };
    private readonly RealtimeChart _currentChart = new();
    private readonly RealtimeChart _temperatureChart = new();
    private DateTimeOffset _lastChartAt = DateTimeOffset.MinValue;

    private sealed record MotorCard(TextBlock Speed, TextBlock Current, TextBlock Temp,
        TelemetryProgressBar SpeedBar, TelemetryProgressBar CurrentBar, TelemetryProgressBar TempBar);

    public BenchStressOverview()
    {
        var root = new StackPanel();
        var header = new Grid { Margin = new Thickness(2, 0, 2, 7) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var title = new StackPanel();
        title.Children.Add(_mode);
        header.Children.Add(title);
        var progressStack = new StackPanel { Width = 260, Margin = new Thickness(12, 0, 0, 0) };
        progressStack.Children.Add(_progress);
        _overall.Height = 12;
        progressStack.Children.Add(_overall);
        progressStack.Children.Add(_health);
        Grid.SetColumn(progressStack, 1);
        header.Children.Add(progressStack);
        root.Children.Add(Tile(header));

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
        Put(columns, Tile(wheelColumn), 0);

        var cutters = new StackPanel();
        cutters.Children.Add(Label("✦  НОЖИ И ПОДЪЁМ", 15, Brush("#B9A1FF"), true));
        AddMotor(cutters, _cutters, "l", "ЛЕВЫЙ НОЖ", true);
        AddMotor(cutters, _cutters, "r", "ПРАВЫЙ НОЖ", true);
        var lift = new StackPanel();
        lift.Children.Add(Label("↕  ПОДЪЁМ · ФАКТ", 12, Brush("#FFC35A"), true));
        var liftRow = new Grid { Height = 78, Margin = new Thickness(5, 4, 0, 0) };
        liftRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
        liftRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var ruler = new Grid { Height = 70, Margin = new Thickness(5, 0, 5, 0) };
        ruler.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        foreach (var mm in new[] { 70, 60, 50, 40, 30, 25 })
        {
            var tick = Label($"{mm} ─", 11, Dim);
            tick.VerticalAlignment = VerticalAlignment.Top;
            tick.Margin = new Thickness(0, (70 - mm) / 45d * 62, 0, 0);
            ruler.Children.Add(tick);
        }
        _deck.VerticalAlignment = VerticalAlignment.Top;
        _deck.Margin = new Thickness(0, 0, 0, 0);
        ruler.Children.Add(_deck);
        liftRow.Children.Add(ruler);
        Grid.SetColumn(_liftValue, 1);
        _liftValue.VerticalAlignment = VerticalAlignment.Center;
        liftRow.Children.Add(_liftValue);
        lift.Children.Add(liftRow);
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
        card.Current.Text = $"Ток {Fmt(current, "0.000")} RAW";
        card.Temp.Text = $"Температура {Fmt(temp, "0.0")} °C";
        Animate(card.SpeedBar, speed is null ? null : Math.Abs(speed.Value), 0, cutter ? 4000 : 1.2);
        Animate(card.CurrentBar, current is null ? null : Math.Abs(current.Value), 0, cutter ? 8 : 5);
        Animate(card.TempBar, temp, 0, 50);
        card.Temp.Foreground = Ramp(temp, 0, 50);
    }
    private void Temperature(string key, double? value)
    {
        var display = _temps[key];
        display.Label.Text = $"{Fmt(value, "0.0")} °C";
        display.Label.Foreground = Ramp(value, 0, 50);
        Animate(display.Bar, value, 0, 50);
    }
    public void Reset()
    {
        _mode.Text = "ТЕСТ ОСТАНОВЛЕН";
        _progress.Text = "0%  ·  00:00 / 00:00";
        _overall.BeginAnimation(TelemetryProgressBar.ValueProperty, null);
        _overall.Value = 0;
        _health.Text = "Замечаний 0";
        foreach (var card in _wheels.Values.Concat(_cutters.Values))
        {
            var cutter = _cutters.Values.Contains(card);
            Motor(card, 0, null, null, cutter);
        }
        _liftValue.Text = "— мм";
        _deck.Margin = new Thickness(0, 62, 0, 0);
        foreach (var key in _temps.Keys) Temperature(key, null);
        _currentChart.Clear();
        _temperatureChart.Clear();
        _lastChartAt = DateTimeOffset.MinValue;
    }
    public void Refresh(Snapshot s)
    {
        _mode.Text = s.Stage switch
        {
            "WARMUP" => "РАЗГОН",
            "MAX LOAD" => "ОСНОВНАЯ НАГРУЗКА",
            "SPEED VARIATION" => "СМЕНА СКОРОСТИ",
            "CONTROLLED REVERSE" => "КОНТРОЛИРУЕМЫЙ РЕВЕРС",
            "FINISH" => "ЗАВЕРШЕНИЕ",
            "COMPLETE" => "ТЕСТ ЗАВЕРШЁН",
            _ => s.Stage.Replace('-', ' ')
        };
        _progress.Text = $"{Math.Clamp(s.ProgressPercent, 0, 100):0}%  ·  {s.Elapsed:mm\\:ss} / {s.Total:mm\\:ss}";
        Animate(_overall, s.ProgressPercent, 0, 100);
        _health.Text = s.AnomalyCount == 0 ? "Замечаний 0" : $"Замечаний {s.AnomalyCount}";
        _health.Foreground = s.AnomalyCount == 0 ? Green : Amber;
        foreach (var (key, card) in _wheels)
            Motor(card, Find(s.Wheels, key + "WMSpe"), Find(s.Wheels, key + "WMCur"),
                Find(s.Wheels, key + "WMTemp"), false);
        var leftCurrent = s.LeftKnifeRpm > 100 && s.LeftKnifeCurrentRaw is 0 ? null : s.LeftKnifeCurrentRaw;
        var rightCurrent = s.RightKnifeRpm > 100 && s.RightKnifeCurrentRaw is 0 ? null : s.RightKnifeCurrentRaw;
        Motor(_cutters["l"], s.LeftKnifeRpm, leftCurrent, Find(s.Cutting, "lKMTemp"), true);
        Motor(_cutters["r"], s.RightKnifeRpm, rightCurrent, Find(s.Cutting, "rKMTemp"), true);
        _liftValue.Text = $"{Fmt(s.LiftHeightMm, "0.0")} мм";
        _deck.Margin = new Thickness(0, s.LiftHeightMm is { } h ? Math.Clamp((70 - h) / 45 * 62, 0, 62) : 62, 0, 0);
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
