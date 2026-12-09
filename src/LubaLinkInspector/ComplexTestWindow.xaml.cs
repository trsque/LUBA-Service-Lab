using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using LubaLinkInspector.Controls;
using LubaLinkInspector.Models;
using MediaBrush = System.Windows.Media.Brush;
using MediaColor = System.Windows.Media.Color;
using MediaColorConverter = System.Windows.Media.ColorConverter;
using WpfBinding = System.Windows.Data.Binding;

namespace LubaLinkInspector;

public partial class ComplexTestWindow : Window
{
    private readonly ComplexScenarioRequest _request;
    private IReadOnlyList<ComplexScenarioStepRecord> _steps = [];
    private int _activeStep = -1;

    public event Func<Task>? StopRequested;

    public Exception? InitializationException { get; private set; }

    public bool IsReady => InitializationException is null;

    public ComplexTestWindow(ComplexScenarioRequest request)
    {
        _request = request;
        InitializeComponent();
        TitleText.Text = request.DisplayName;
        if (request.Kind == ComplexScenarioKind.ParkingCharge)
        {
            ParkingConfigBorder.Visibility = Visibility.Visible;
            ParkingMetricsGrid.Visibility = Visibility.Visible;
            ParkingCyclesText.Text = request.ParkingCycles.ToString();
            ParkingStabilityText.Text = $"{request.ParkingChargeStabilitySeconds}s";
            ParkingExitText.Text = $"{request.ParkingExitDistanceMeters:0.0}m";
            ParkingSpeedText.Text = $"{request.ParkingExitSpeed:0.0}m/s";
        }
        try
        {
            ConfigureTable();
            ConfigureCharts();
        }
        catch (Exception error)
        {
            // The shell must remain visible even if a chart or a dynamic table column
            // cannot be initialized on a particular Windows installation.  The caller
            // displays the full error and does not start the actuator scenario.
            InitializationException = error;
            StatusText.Text = $"Окно открыто, но интерфейс теста не инициализирован: {error.Message}";
            StatusText.Foreground = (MediaBrush)FindResource("ErrorBrush");
            ConclusionText.Text = "Автоматический сценарий не запущен. Подробности сохранены в диагностическом журнале.";
            StopButton.IsEnabled = false;
        }
    }

    public void Begin(IReadOnlyList<ComplexScenarioStepRecord> steps)
    {
        _steps = steps;
        StepsGrid.ItemsSource = steps;
        StatusText.Text = "Автоматический алгоритм запущен; графики и таблица обновляются по фактической телеметрии.";
    }

    public void UpdateStep(int index, string status, string details, double progress)
    {
        _activeStep = index;
        Progress.Value = Math.Clamp(progress, 0, 100);
        StatusText.Text = $"Этап {index + 1}/{Math.Max(1, _steps.Count)} · {details}";
        if (index >= 0 && index < _steps.Count)
        {
            var step = _steps[index];
            step.ResultText = status;
            if (_request.Kind == ComplexScenarioKind.LiftCycle)
            {
                var marker = "команда ";
                var start = details.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                if (start >= 0)
                {
                    var raw = new string(details[(start + marker.Length)..].TakeWhile(char.IsDigit).ToArray());
                    if (!string.IsNullOrWhiteSpace(raw)) step.TargetText = raw + " мм";
                }
            }
            var color = status switch
            {
                "PASS" => MediaColor.FromRgb(69, 212, 157),
                "FAIL" => MediaColor.FromRgb(255, 107, 119),
                "ОТМЕНЁН" => MediaColor.FromRgb(130, 148, 170),
                _ => MediaColor.FromRgb(92, 169, 255)
            };
            var operation = new RealtimeChartOperation($"step-{index}", step.Name,
                step.StartedAt ?? DateTimeOffset.Now, step.EndedAt, color, status);
            PrimaryChart.UpsertOperation(operation);
            SecondaryChart.UpsertOperation(operation);
            StepsGrid.Items.Refresh();
            StepsGrid.ScrollIntoView(step);
        }
    }

    public void AddPowerSample(DateTimeOffset time, IReadOnlyDictionary<string, double> values)
    {
        if (_request.Kind is ComplexScenarioKind.PowerStability or ComplexScenarioKind.ParkingCharge or
            ComplexScenarioKind.ControllerStability) PrimaryChart.AddSample(time, values);
        else SecondaryChart.AddSample(time, values);
        UpdateMetrics(values);
    }

    public void AddMotorSample(DateTimeOffset time, IReadOnlyDictionary<string, double> values)
    {
        if (_request.Kind is ComplexScenarioKind.PowerStability or ComplexScenarioKind.ParkingCharge or
            ComplexScenarioKind.ControllerStability) SecondaryChart.AddSample(time, values);
        else PrimaryChart.AddSample(time, values);
        UpdateMetrics(values);
    }

    public void AddNavigationSample(DateTimeOffset time, IReadOnlyDictionary<string, double> values)
    {
        if (_request.Kind == ComplexScenarioKind.PositionRecovery) PrimaryChart.AddSample(time, values);
        UpdateMetrics(values);
    }

    public void Complete(string verdict, string conclusion)
    {
        Progress.Value = 100;
        StatusText.Text = verdict;
        StatusText.Foreground = (MediaBrush)FindResource(verdict == "PASS" ? "AccentBrush" :
            verdict == "ОТМЕНЁН" ? "WarnBrush" : "ErrorBrush");
        ConclusionText.Text = conclusion;
        StopButton.IsEnabled = false;
    }

    private void UpdateMetrics(IReadOnlyDictionary<string, double> values)
    {
        if (_activeStep < 0 || _activeStep >= _steps.Count) return;
        var step = _steps[_activeStep];
        double? Pick(params string[] keys)
        {
            foreach (var key in keys) if (values.TryGetValue(key, out var value)) return value;
            return null;
        }
        if (Pick("lift_height") is { } height) step.ActualText = $"{height:0.0} мм";
        if (Pick("lift_speed") is { } liftSpeed) step.SpeedText = $"{liftSpeed:0.0} мм/с";
        if (Pick("voltage") is { } voltage) step.VoltageText = $"{voltage:0.0} V";
        if (Pick("soc") is { } soc) step.SocText = $"{soc:0.0}%";
        if (Pick("current") is { } bmsCurrent) step.CurrentText = $"{bmsCurrent:0.0} A";
        if (_request.Kind == ComplexScenarioKind.ParkingCharge)
        {
            if (Pick("system_status") is { } dockValue) ParkingDockMetricText.Text = dockValue.ToString("0");
            if (Pick("bat_charge_state") is { } chargeValue) ParkingChargeMetricText.Text = chargeValue.ToString("0");
            if (Pick("current") is { } currentValue) ParkingCurrentMetricText.Text = $"{currentValue:0.0} A";
            if (Pick("voltage") is { } voltageValue) ParkingVoltageMetricText.Text = $"{voltageValue:0.0} V";
            if (Pick("soc") is { } socValue) ParkingSocMetricText.Text = $"{socValue:0.0}%";
        }
        var temperatures = new[] { Pick("battery_temperature"), Pick("station_temperature") }
            .Where(value => value is not null).Select(value => value!.Value).ToArray();
        if (temperatures.Length > 0)
            step.TemperatureText = $"{temperatures.Min():0.0}…{temperatures.Max():0.0} °C";
        var rtk = Pick("rtk_status");
        var vio = Pick("vio_status");
        var gps = Pick("gps_stars");
        var lidar = Pick("lidar_state");
        var system = Pick("system_status");
        var charge = Pick("bat_charge_state");
        if (_request.Kind == ComplexScenarioKind.ParkingCharge && (system is not null || charge is not null))
            step.PositionText = $"Система {(system is null ? "—" : system.Value.ToString("0"))} · " +
                                $"заряд {(charge is null ? "—" : charge.Value.ToString("0"))}";
        else if (rtk is not null || vio is not null || gps is not null || lidar is not null)
            step.PositionText = $"RTK {(rtk is null ? "—" : rtk.Value.ToString("0"))} · " +
                                $"VIO {(vio is null ? "—" : vio.Value.ToString("0"))} · " +
                                $"GPS {(gps is null ? "—" : gps.Value.ToString("0"))} · " +
                                $"LiDAR {(lidar is null ? "—" : lidar.Value > 0 ? "OK" : lidar.Value < 0 ? "N/A" : "FAIL")}";
        if (Pick("cutter_left_rpm", "cutter_right_rpm") is { } rpm)
            step.PeakText = MaxText(step.PeakText, Math.Abs(rpm), "rpm");
        if (Pick("wheel_lf_speed", "wheel_rf_speed", "wheel_lb_speed", "wheel_rb_speed") is { } speed)
            step.SpeedText = MaxText(step.SpeedText, Math.Abs(speed), "speed");
        if (Pick("cutter_left", "wheel_lf", "lift") is { } current)
            step.CurrentText = MaxText(step.CurrentText, Math.Abs(current), "A");
        StepsGrid.Items.Refresh();
    }

    private static string MaxText(string previous, double value, string unit)
    {
        var old = 0d;
        if (!string.IsNullOrWhiteSpace(previous))
            double.TryParse(previous.Split(' ')[0], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out old);
        return $"{Math.Max(old, value):0.0} {unit}";
    }

    private void ConfigureTable()
    {
        void Column(string header, string property, DataGridLength width) =>
            StepsGrid.Columns.Add(new DataGridTextColumn
            {
                Header = header,
                Binding = new WpfBinding(property),
                Width = width
            });
        Column("#", nameof(ComplexScenarioStepRecord.Index), 45);
        Column("Операция", nameof(ComplexScenarioStepRecord.Name), new DataGridLength(2, DataGridLengthUnitType.Star));
        Column("Статус", nameof(ComplexScenarioStepRecord.Status), 100);
        Column("Время", nameof(ComplexScenarioStepRecord.DurationText), 80);
        if (_request.Kind == ComplexScenarioKind.LiftCycle)
        {
            Column("Задано", nameof(ComplexScenarioStepRecord.TargetText), 95);
            Column("Фактически", nameof(ComplexScenarioStepRecord.ActualText), 105);
            Column("Скорость", nameof(ComplexScenarioStepRecord.SpeedText), 105);
        }
        else if (_request.Kind == ComplexScenarioKind.CuttingStartStop)
        {
            Column("Пик оборотов", nameof(ComplexScenarioStepRecord.PeakText), 120);
            Column("Пик тока", nameof(ComplexScenarioStepRecord.CurrentText), 105);
        }
        else if (_request.Kind == ComplexScenarioKind.WheelDynamics)
        {
            Column("Скорость", nameof(ComplexScenarioStepRecord.SpeedText), 110);
            Column("Нагрузка/ток", nameof(ComplexScenarioStepRecord.CurrentText), 120);
        }
        else if (_request.Kind == ComplexScenarioKind.ParkingCharge)
        {
            Column("Наведение / положение", nameof(ComplexScenarioStepRecord.PositionText), 210);
            Column("Ток BMS", nameof(ComplexScenarioStepRecord.CurrentText), 100);
            Column("Напряжение", nameof(ComplexScenarioStepRecord.VoltageText), 100);
            Column("SOC", nameof(ComplexScenarioStepRecord.SocText), 80);
            Column("Температуры", nameof(ComplexScenarioStepRecord.TemperatureText), 125);
        }
        else if (_request.Kind == ComplexScenarioKind.PowerStability)
        {
            Column("Ток BMS", nameof(ComplexScenarioStepRecord.CurrentText), 100);
            Column("Напряжение", nameof(ComplexScenarioStepRecord.VoltageText), 100);
            Column("SOC", nameof(ComplexScenarioStepRecord.SocText), 80);
            Column("Температуры", nameof(ComplexScenarioStepRecord.TemperatureText), 125);
        }
        else if (_request.Kind == ComplexScenarioKind.PositionRecovery)
            Column("RTK / VIO / спутники / LiDAR", nameof(ComplexScenarioStepRecord.PositionText), 300);
        else if (_request.Kind == ComplexScenarioKind.ControllerStability)
        {
            Column("Ток BMS", nameof(ComplexScenarioStepRecord.CurrentText), 100);
            Column("Напряжение", nameof(ComplexScenarioStepRecord.VoltageText), 100);
            Column("Температуры", nameof(ComplexScenarioStepRecord.TemperatureText), 125);
        }
        Column("Результат / телеметрия", nameof(ComplexScenarioStepRecord.Details), new DataGridLength(3, DataGridLengthUnitType.Star));
    }

    private void ConfigureCharts()
    {
        static RealtimeSeriesDefinition S(string key, string label, string color, string unit,
            string group, double? min = null, double? max = null, bool absolute = false) =>
            new(key, label, (MediaColor)MediaColorConverter.ConvertFromString(color), unit, false,
                ChartSeriesRenderMode.Line, false, group, min, max, null, null, null, null,
                null, group is "rpm" or "speed" or "current" or "motor-current",
                group is "rpm" ? 100 : 0.10, group is "rpm" ? 20 : 0.05, absolute);
        foreach (var chart in new[] { PrimaryChart, SecondaryChart })
        {
            chart.MultiTrackMode = true;
            chart.ShowStatistics = false;
            chart.TimeTickSeconds = 10;
            chart.PreferredTimeLabelSeconds = 10;
            chart.AdaptiveTimeLabels = true;
            chart.ShowLatestValueLabels = true;
            chart.ShowPointValueLabels = true;
            chart.BreakLineAfterSeconds = 4;
        }

        var power = new[]
        {
            S("voltage", "Напряжение", "#45D49D", "V", "voltage", 18, 26),
            S("current", "Ток BMS", "#5CA9FF", "A", "current"),
            S("power", "Мощность со знаком", "#E879F9", "W", "power"),
            S("soc", "SOC", "#FFB648", "%", "soc", 0, 100),
            S("battery_temperature", "T батареи", "#B4F06A", "°C", "temperature", 0),
            S("station_temperature", "T станции", "#FF6B77", "°C", "temperature", 0)
        };
        var cutter = new[]
        {
            S("cutter_left_rpm", "Нож L", "#45D49D", "rpm", "rpm", 0, 3000, true),
            S("cutter_right_rpm", "Нож R", "#5CA9FF", "rpm", "rpm", 0, 3000, true),
            S("cutter_left", "Ток L", "#B4F06A", "A оценка", "current", 0),
            S("cutter_right", "Ток R", "#FF6B77", "A оценка", "current", 0)
        };
        var wheels = new[]
        {
            S("wheel_lf_speed", "LF скорость", "#45D49D", "speed", "speed"),
            S("wheel_rf_speed", "RF скорость", "#5CA9FF", "speed", "speed"),
            S("wheel_lb_speed", "LR скорость", "#FFB648", "speed", "speed"),
            S("wheel_rb_speed", "RR скорость", "#E879F9", "speed", "speed"),
            S("wheel_lf_load", "LF нагрузка", "#8BE0BB", "%", "load", 0, 100),
            S("wheel_rf_load", "RF нагрузка", "#8DC8FF", "%", "load", 0, 100),
            S("wheel_lb_load", "LR нагрузка", "#FFD486", "%", "load", 0, 100),
            S("wheel_rb_load", "RR нагрузка", "#F1B0FF", "%", "load", 0, 100)
        };
        var lift = new[]
        {
            S("lift_height", "Фактическая высота", "#45D49D", "мм", "height", _request.LiftMinimum, _request.LiftMaximum),
            S("lift_target", "Заданная высота", "#FFB648", "мм", "height", _request.LiftMinimum, _request.LiftMaximum),
            S("lift_speed", "Скорость хода", "#5CA9FF", "мм/с", "speed"),
            S("lift", "Ток", "#E879F9", "A оценка", "current", 0)
        };
        var position = new[]
        {
            S("rtk_status", "RTK", "#45D49D", "state", "state"),
            S("vio_status", "VIO", "#E879F9", "state", "state"),
            S("gps_stars", "GPS", "#5CA9FF", "sat", "sat", 0),
            S("l2_stars", "L2", "#FFB648", "sat", "sat", 0),
            S("lidar_state", "LiDAR", "#7DD3FC", "state", "state"),
            S("lidar_pps", "LiDAR PPS", "#B4F06A", "pps", "lidar-pps", 0),
            S("lidar_temperature", "T LiDAR", "#FF6B77", "°C", "lidar-temperature", 0)
        };

        switch (_request.Kind)
        {
            case ComplexScenarioKind.CuttingStartStop:
                PrimaryGroup.Header = "Пуск, обороты, нагрузка и остановка ножей";
                PrimaryChart.Configure(cutter);
                SecondaryGroup.Header = "Питание режущей системы";
                SecondaryChart.Configure(power);
                break;
            case ComplexScenarioKind.WheelDynamics:
                PrimaryGroup.Header = "Скорость и расчётная нагрузка каждого колеса";
                PrimaryChart.Configure(wheels);
                SecondaryGroup.Header = "Питание колёсной системы";
                SecondaryChart.Configure(power);
                break;
            case ComplexScenarioKind.LiftCycle:
                PrimaryGroup.Header = "Заданное и фактическое положение, скорость и нагрузка";
                PrimaryChart.Configure(lift);
                SecondaryGroup.Header = "Питание подъёмного механизма";
                SecondaryChart.Configure(power);
                break;
            case ComplexScenarioKind.PositionRecovery:
                PrimaryGroup.Header = "RTK / VIO / спутники / LiDAR";
                PrimaryChart.Configure(position);
                SecondaryGroup.Visibility = Visibility.Collapsed;
                break;
            case ComplexScenarioKind.ParkingCharge:
                PrimaryGroup.Header = "Контакт, ток зарядки, напряжение, SOC и температуры";
                PrimaryChart.Configure(power);
                SecondaryGroup.Header = "Движение и повторные попытки наведения на станцию";
                SecondaryChart.Configure(wheels);
                StatusText.Text = $"Плавный выезд колёсами до ≥{_request.ParkingExitDistanceMeters:0.0} м, затем PARK; " +
                                  $"заданная скорость {_request.ParkingExitSpeed:0.0} м/с (ограничена 0.2–0.5). " +
                                  "Путь оценивается по телеметрии колёс.";
                break;
            default:
                PrimaryChart.Configure(power);
                SecondaryChart.Configure(cutter.Concat(wheels).ToArray());
                break;
        }
    }

    private async void StopButton_Click(object sender, RoutedEventArgs e)
    {
        StopButton.IsEnabled = false;
        if (StopRequested is not null) await StopRequested();
    }
}
