using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using UserControl = System.Windows.Controls.UserControl;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;

namespace LubaLinkInspector.Controls;

/// <summary>
/// Compact read-only overview for an ACTIVE bench stress session.
/// Never drives an actuator. All values come from existing verified telemetry.
/// A displayed RAW current is deliberately NOT converted to amperes.
/// </summary>
public sealed class BenchStressOverview : UserControl
{
    public sealed record Snapshot(
        DateTimeOffset Timestamp,
        string Stage, double ProgressPercent, TimeSpan Elapsed, TimeSpan Total,
        double LoadIndex, int AnomalyCount,
        IReadOnlyDictionary<string, double> Wheels,
        IReadOnlyDictionary<string, double> Cutting,
        double? LeftKnifeRpm, double? RightKnifeRpm,
        double? LeftKnifeCurrentRaw, double? RightKnifeCurrentRaw,
        double? LiftHeightMm,
        double? CpuTemp, double? ImuTemp, double? EmmcTemp,
        double? BatteryTemp, double? LidarTemp,
        double? BatteryVoltage, double? BatteryCurrent, double? Soc,
        double MotorTemperatureLimit,
        string? GroupStatus);

    private static readonly SolidColorBrush Green = Brush("#40E6A4");
    private static readonly SolidColorBrush Yellow = Brush("#F9BE4B");
    private static readonly SolidColorBrush Orange = Brush("#FF805E");
    private static readonly SolidColorBrush Muted = Brush("#96B2CA");
    private static readonly SolidColorBrush Pale = Brush("#E8F5FF");
    private readonly Dictionary<string, MotorDisplay> _wheels = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, MotorDisplay> _cutters = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, TextBlock> _temperatures = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, TelemetryProgressBar> _temperatureBars = new(StringComparer.OrdinalIgnoreCase);
    private readonly TextBlock _stageText = Text("ПОДГОТОВКА", 22, Pale, FontWeights.Bold);
    private readonly TextBlock _progressText = Text("0%", 24, Green, FontWeights.Bold);
    private readonly TextBlock _elapsedText = Text("00:00 / 05:00", 14, Pale);
    private readonly TextBlock _anomaliesText = Text("Замечаний: 0", 14, Pale);
    private readonly TextBlock _loadText = Text("Индекс команд: —", 13, Muted);
    private readonly TextBlock _groupText = Text("Группы доступны", 13, Green);
    private readonly TextBlock _liftText = Text("Положение деки: —", 14, Pale);
    private readonly TextBlock _powerText = Text("Батарея: —", 14, Pale);
    private readonly TelemetryProgressBar _progressBar = Bar(Green);
    private readonly RealtimeChart _currentChart = new();
    private readonly RealtimeChart _temperatureChart = new();
    private DateTimeOffset _lastChartAt = DateTimeOffset.MinValue;

    private sealed class MotorDisplay
    {
        public required TextBlock Speed;
        public required TextBlock Current;
        public required TextBlock Temperature;
        public required TelemetryProgressBar SpeedBar;
        public required TelemetryProgressBar TemperatureBar;
    }

    public BenchStressOverview()
    {
        var root = new StackPanel { Margin = new Thickness(0, 0, 0, 5) };
        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.08, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.8, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.18, GridUnitType.Star) });

        var summary = new StackPanel();
        summary.Children.Add(Text("СЕССИЯ / ТЕПЛОВОЙ КОНТРОЛЬ", 13, Muted, FontWeights.SemiBold));
        summary.Children.Add(Spacer(5));
        summary.Children.Add(_stageText);
        summary.Children.Add(Spacer(4));
        summary.Children.Add(_progressText);
        _progressBar.Height = 12;
        _progressBar.Margin = new Thickness(0, 7, 0, 12);
        summary.Children.Add(_progressBar);
        summary.Children.Add(_elapsedText);
        summary.Children.Add(Spacer(5));
        summary.Children.Add(_anomaliesText);
        summary.Children.Add(Spacer(3));
        summary.Children.Add(_loadText);
        summary.Children.Add(Spacer(3));
        summary.Children.Add(_groupText);
        var temperatureStrip = new Grid { Margin = new Thickness(0, 5, 0, 0) };
        foreach (var _ in Enumerable.Range(0, 5))
            temperatureStrip.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var temperatureColumn = 0;
        foreach (var (key, title) in new[]
        {
            ("cpu", "CPU / SoC"), ("imu", "IMU"), ("emmc", "eMMC"),
            ("battery", "Батарея"), ("lidar", "LiDAR")
        })
        {
            var cell = new StackPanel();
            var row = new Grid { Margin = new Thickness(0, 1, 0, 1) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(65) });
            row.Children.Add(Text(title, 11, Muted, FontWeights.SemiBold));
            var value = Text("—", 12, Pale, FontWeights.SemiBold);
            value.HorizontalAlignment = System.Windows.HorizontalAlignment.Right;
            Grid.SetColumn(value, 1);
            row.Children.Add(value);
            cell.Children.Add(row);
            var bar = Bar(Green);
            bar.Height = 4;
            cell.Children.Add(bar);
            var tile = Panel(cell);
            tile.Padding = new Thickness(8, 5, 8, 5);
            Grid.SetColumn(tile, temperatureColumn++);
            temperatureStrip.Children.Add(tile);
            _temperatures[key] = value;
            _temperatureBars[key] = bar;
        }
        Put(top, Panel(summary), 0);

        var drive = new StackPanel();
        drive.Children.Add(Text("ПРИВОД · 4 КОЛЕСА", 15, Pale, FontWeights.SemiBold));
        drive.Children.Add(Spacer(5));
        var motorsGrid = new Grid();
        motorsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        motorsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.42, GridUnitType.Star) });
        motorsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        motorsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        motorsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var body = new Border
        {
            CornerRadius = new CornerRadius(18),
            Background = new LinearGradientBrush(Clr("#213B50"), Clr("#A4BED1"), 110),
            BorderBrush = Green, BorderThickness = new Thickness(2),
            Margin = new Thickness(3, 22, 3, 22), MinHeight = 100
        };
        var robotLabel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        robotLabel.Children.Add(new TextBlock
        {
            Text = "LUBA", FontSize = 15, FontWeight = FontWeights.Bold,
            Foreground = Brush("#0A2033"), HorizontalAlignment = System.Windows.HorizontalAlignment.Center
        });
        robotLabel.Children.Add(new TextBlock
        {
            Text = "AWD", FontSize = 10, FontWeight = FontWeights.SemiBold,
            Foreground = Brush("#193E54"), HorizontalAlignment = System.Windows.HorizontalAlignment.Center
        });
        body.Child = robotLabel;
        Grid.SetColumn(body, 1); Grid.SetRowSpan(body, 2); motorsGrid.Children.Add(body);
        AddMotor(motorsGrid, "lf", "ЛЕВОЕ ПЕРЕДНЕЕ", 0, 0, false);
        AddMotor(motorsGrid, "rf", "ПРАВОЕ ПЕРЕДНЕЕ", 2, 0, false);
        AddMotor(motorsGrid, "lb", "ЛЕВОЕ ЗАДНЕЕ", 0, 1, false);
        AddMotor(motorsGrid, "rb", "ПРАВОЕ ЗАДНЕЕ", 2, 1, false);
        drive.Children.Add(motorsGrid);
        Put(top, Panel(drive), 1);

        var right = new StackPanel();
        right.Children.Add(Text("НОЖЕВЫЕ МОТОРЫ · 2", 15, Pale, FontWeights.SemiBold));
        var cuts = new Grid { Margin = new Thickness(0, 3, 0, 3) };
        cuts.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        cuts.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        cuts.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        AddMotor(cuts, "l", "ЛЕВЫЙ НОЖ", 0, 0, true);
        AddMotor(cuts, "r", "ПРАВЫЙ НОЖ", 1, 0, true);
        right.Children.Add(cuts);
        right.Children.Add(Spacer(4));
        right.Children.Add(Text("ПОДЪЁМ ДЕКИ", 14, Pale, FontWeights.SemiBold));
        right.Children.Add(_liftText);
        right.Children.Add(Spacer(3));
        right.Children.Add(Text("ЭЛЕКТРОПИТАНИЕ", 14, Pale, FontWeights.SemiBold));
        right.Children.Add(_powerText);
        Put(top, Panel(right), 2);
        root.Children.Add(top);
        root.Children.Add(temperatureStrip);

        var charts = new Grid { Margin = new Thickness(0, 6, 0, 0) };
        charts.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        charts.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        SetupChart(_currentChart, "RAW", new[]
        {
            new RealtimeSeriesDefinition("lf", "Колесо LF", Clr("#39C8FE")),
            new RealtimeSeriesDefinition("rf", "Колесо RF", Clr("#40E6A4")),
            new RealtimeSeriesDefinition("lb", "Колесо LR", Clr("#F9BE4B")),
            new RealtimeSeriesDefinition("rb", "Колесо RR", Clr("#FA8756")),
            new RealtimeSeriesDefinition("knife_l", "Нож L", Clr("#B18DF9")),
            new RealtimeSeriesDefinition("knife_r", "Нож R", Clr("#F376B4"))
        });
        SetupChart(_temperatureChart, "°C", new[]
        {
            new RealtimeSeriesDefinition("motor_max", "Моторы (max)", Clr("#40E6A4")),
            new RealtimeSeriesDefinition("cpu", "CPU", Clr("#39C8FE")),
            new RealtimeSeriesDefinition("imu", "IMU", Clr("#B18DF9")),
            new RealtimeSeriesDefinition("emmc", "eMMC", Clr("#F376B4")),
            new RealtimeSeriesDefinition("battery", "Батарея", Clr("#F9BE4B"))
        });
        Put(charts, ChartPanel("ФАЗНЫЕ ТОКИ МОТОРОВ · RAW (НЕ АМПЕРЫ)", _currentChart), 0);
        Put(charts, ChartPanel("ТЕМПЕРАТУРЫ УЗЛОВ · °C", _temperatureChart), 1);
        root.Children.Add(charts);
        Content = root;
    }

    private void AddMotor(Grid grid, string key, string title, int col, int row, bool cutter)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 1, 0, 1) };
        panel.Children.Add(Text(title, 12, Pale, FontWeights.SemiBold));
        var speed = Text(cutter ? "RPM —" : "Скорость —", 14, Pale);
        var speedBar = Bar(Green); speedBar.Height = 8;
        panel.Children.Add(speed); panel.Children.Add(speedBar);
        var current = Text("Фаза — RAW", 12, Muted);
        panel.Children.Add(current);
        var temp = Text("Температура —", 12, Pale);
        var tempBar = Bar(Yellow); tempBar.Height = 7;
        panel.Children.Add(temp); panel.Children.Add(tempBar);
        var card = Panel(panel);
        card.Padding = new Thickness(8, 6, 8, 6);
        card.Margin = new Thickness(2, 2, 2, 2);
        Grid.SetColumn(card, col); Grid.SetRow(card, row); grid.Children.Add(card);
        (cutter ? _cutters : _wheels)[key] = new MotorDisplay
        { Speed = speed, Current = current, Temperature = temp,
          SpeedBar = speedBar, TemperatureBar = tempBar };
    }

    private static Border ChartPanel(string title, RealtimeChart chart)
    {
        var stack = new StackPanel();
        stack.Children.Add(Text(title, 14, Pale, FontWeights.SemiBold));
        stack.Children.Add(chart);
        return Panel(stack);
    }

    private static void SetupChart(RealtimeChart chart, string unit,
        RealtimeSeriesDefinition[] series)
    {
        chart.PreferredStandardHeight = 100;
        chart.Unit = unit;
        chart.CompactMode = true;
        chart.ShowStatistics = false;
        chart.ShowLatestValueLabels = false;
        chart.ShowHiddenSeriesInLegend = false;
        chart.Configure(series);
        chart.MinHeight = 100;
        chart.Height = 112;
        chart.Margin = new Thickness(0, 3, 0, 0);
    }

    private static Border Panel(UIElement child) => new()
    {
        Background = new LinearGradientBrush(Clr("#10253C"), Clr("#15223D"), 125),
        BorderBrush = Brush("#315D79"), BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(11), Padding = new Thickness(13),
        Margin = new Thickness(3, 0, 3, 0), Child = child
    };
    private static void Put(Grid target, UIElement child, int column)
    { Grid.SetColumn(child, column); target.Children.Add(child); }
    private static TextBlock Text(string value, double size, Brush color, FontWeight? weight = null)
        => new() { Text = value, FontSize = size, Foreground = color, FontWeight = weight ?? FontWeights.Normal,
                   TextWrapping = TextWrapping.Wrap };
    private static FrameworkElement Spacer(double height) => new Border { Height = height };
    private static TelemetryProgressBar Bar(Brush fill) => new()
    {
        Height = 7, Minimum = 0, Maximum = 100, Value = 0, Fill = fill,
        TrackBrush = Brush("#223B50")
    };
    private static Color Clr(string s) => (Color)System.Windows.Media.ColorConverter.ConvertFromString(s)!;
    private static SolidColorBrush Brush(string s) => new(Clr(s));
    private static string Fmt(double? n, string pattern, string unit) =>
        n is { } v && double.IsFinite(v) ? v.ToString(pattern, CultureInfo.InvariantCulture) + unit : "—";
    private static double? Lookup(IReadOnlyDictionary<string,double> data, string key) =>
        data.TryGetValue(key, out var v) && double.IsFinite(v) ? v : null;
    private static Brush TemperatureColor(double? temp, double limit) =>
        temp is null ? Muted : temp >= limit ? Orange : temp >= limit - 10 ? Yellow : Green;

    public void Refresh(Snapshot s)
    {
        _stageText.Text = s.Stage.Replace('-', ' ');
        _progressText.Text = $"{Math.Clamp(s.ProgressPercent, 0, 100):0}%";
        _progressBar.Value = Math.Clamp(s.ProgressPercent, 0, 100);
        _elapsedText.Text = $"{s.Elapsed:mm\\:ss} / {s.Total:mm\\:ss}";
        _anomaliesText.Text = $"Замечания: {s.AnomalyCount}";
        _anomaliesText.Foreground = s.AnomalyCount > 0 ? Yellow : Pale;
        _loadText.Text = $"Командный индекс нагрузки: {s.LoadIndex:0}% (не физическая мощность)";
        _groupText.Text = string.IsNullOrWhiteSpace(s.GroupStatus) ?
            "Группы доступны" : s.GroupStatus;
        _groupText.Foreground = string.IsNullOrWhiteSpace(s.GroupStatus) ? Green : Yellow;
        foreach (var (prefix, display) in _wheels)
        {
            var speed = Lookup(s.Wheels, prefix+"WMSpe");
            var phase = Lookup(s.Wheels, prefix+"WMCur");
            var temperature = Lookup(s.Wheels, prefix+"WMTemp");
            display.Speed.Text = "Скорость: " + Fmt(speed, "0.00", " м/с");
            display.Current.Text = "Фаза: " + Fmt(phase, "0.000", " RAW");
            display.Temperature.Text = "Температура: " + Fmt(temperature, "0.0", " °C");
            display.SpeedBar.Value = speed is null ? 0 : Math.Clamp(Math.Abs(speed.Value)/1.2*100, 0, 100);
            display.TemperatureBar.Value = temperature is null ? 0 : Math.Clamp(temperature.Value/s.MotorTemperatureLimit*100, 0, 100);
            display.Temperature.Foreground = TemperatureColor(temperature, s.MotorTemperatureLimit);
            display.TemperatureBar.Fill = TemperatureColor(temperature, s.MotorTemperatureLimit);
        }
        RefreshKnife(_cutters["l"], s.LeftKnifeRpm, s.LeftKnifeCurrentRaw,
            Lookup(s.Cutting, "lKMTemp"), s.MotorTemperatureLimit);
        RefreshKnife(_cutters["r"], s.RightKnifeRpm, s.RightKnifeCurrentRaw,
            Lookup(s.Cutting, "rKMTemp"), s.MotorTemperatureLimit);
        _liftText.Text = "Положение: " + Fmt(s.LiftHeightMm, "0.0", " мм");
        _powerText.Text = "АКБ: " + Fmt(s.Soc, "0", " %") + " · " +
            Fmt(s.BatteryVoltage, "0.0", " V") + " · " +
            Fmt(s.BatteryCurrent, "+0.0;-0.0;0.0", " A");
        UpdateTemp("cpu", s.CpuTemp, 85);
        UpdateTemp("imu", s.ImuTemp, 85);
        UpdateTemp("emmc", s.EmmcTemp, 85);
        UpdateTemp("battery", s.BatteryTemp, 55);
        UpdateTemp("lidar", s.LidarTemp, 85);

        // Compact plots are display-only. The existing full-resolution session logger
        // continues independently and does not discard samples.
        if (s.Timestamp - _lastChartAt >= TimeSpan.FromSeconds(1))
        {
            _lastChartAt = s.Timestamp;
            var currents = new Dictionary<string,double>();
            foreach (var key in _wheels.Keys)
                if (Lookup(s.Wheels, key+"WMCur") is { } value)
                    currents[key] = value;
            if (s.LeftKnifeCurrentRaw is { } l && double.IsFinite(l)) currents["knife_l"] = l;
            if (s.RightKnifeCurrentRaw is { } r && double.IsFinite(r)) currents["knife_r"] = r;
            if (currents.Count > 0) _currentChart.AddSample(s.Timestamp, currents);
            var temp = new Dictionary<string,double>();
            var motorTemps = _wheels.Keys.Select(key => Lookup(s.Wheels,key+"WMTemp"))
                .Concat(new[] { Lookup(s.Cutting, "lKMTemp"), Lookup(s.Cutting, "rKMTemp") })
                .Where(x => x is not null).Select(x => x!.Value).ToArray();
            if (motorTemps.Length > 0) temp["motor_max"] = motorTemps.Max();
            foreach (var (key, value) in new[] {
                ("cpu",s.CpuTemp), ("imu",s.ImuTemp),
                ("emmc",s.EmmcTemp), ("battery",s.BatteryTemp) })
                if (value is { } v && double.IsFinite(v)) temp[key] = v;
            if (temp.Count > 0) _temperatureChart.AddSample(s.Timestamp, temp);
        }
    }

    private static void RefreshKnife(MotorDisplay card, double? rpm, double? phase,
        double? temperature, double limit)
    {
        card.Speed.Text = "RPM: " + Fmt(rpm,"0"," об/мин");
        card.Current.Text = "Фаза: " + Fmt(phase,"0.000"," RAW");
        card.Temperature.Text = "Температура: " + Fmt(temperature,"0.0"," °C");
        // Relative scale for presentation only, never an RPM target or a control limit.
        card.SpeedBar.Value = rpm is null ? 0 : Math.Clamp(Math.Abs(rpm.Value)/4000*100,0,100);
        card.TemperatureBar.Value = temperature is null ? 0 : Math.Clamp(temperature.Value/limit*100,0,100);
        card.Temperature.Foreground = TemperatureColor(temperature, limit);
        card.TemperatureBar.Fill = TemperatureColor(temperature, limit);
    }

    private void UpdateTemp(string key, double? value, double displayLimit)
    {
        _temperatures[key].Text = Fmt(value, "0.0", " °C");
        _temperatures[key].Foreground = TemperatureColor(value, displayLimit);
        _temperatureBars[key].Value = value is null ? 0 :
            Math.Clamp(value.Value/displayLimit*100,0,100);
        _temperatureBars[key].Fill = TemperatureColor(value, displayLimit);
    }
}
