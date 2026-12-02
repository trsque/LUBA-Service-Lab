using System.Text.Json.Serialization;

namespace LubaLinkInspector.Models;

public sealed record DiagnosticPowerSample(
    DateTimeOffset Time,
    double Voltage,
    double Current,
    double StateOfCharge,
    double? BatteryTemperature,
    double? StationTemperature,
    Dictionary<string, double>? MotorCurrents = null,
    Dictionary<string, double>? MotorTemperatures = null,
    Dictionary<string, double>? MotorSpeeds = null,
    double? BqTemperature = null,
    double? MosTemperature = null,
    double? StateOfHealth = null,
    int? CycleCount = null,
    double? DesignCapacityMah = null,
    double? MeasuredRemainingCapacityMah = null);

public enum ParkingStartPosition
{
    Docked,
    OutsideStation
}

public enum ComplexScenarioKind
{
    CuttingStartStop,
    WheelDynamics,
    ParkingCharge,
    PowerStability,
    PositionRecovery,
    ControllerStability,
    LiftCycle
}

public sealed record ComplexScenarioRequest(
    ComplexScenarioKind Kind,
    string DisplayName,
    int LiftMinimum = 25,
    int LiftMaximum = 70,
    int LiftStep = 5,
    int LiftCycles = 5,
    int LiftPauseSeconds = 2,
    string? ClientLoraNumber = null,
    string? TestLoraNumber = null,
    bool TemporarilySwitchLora = false,
    int ParkingCycles = 3,
    int ParkingChargeStabilitySeconds = 20,
    double ParkingExitDistanceMeters = 1.0,
    double ParkingExitSpeed = 0.3,
    ParkingStartPosition ParkingStartPosition = ParkingStartPosition.Docked);

public enum AutoMapRunVariant
{
    OutdoorRtk = 2,
    Indoor = 3,
    DropMow = 4,
    VisionNoStar = 16
}

public sealed record AutoMapRunRequest(
    TimeSpan Duration,
    AutoMapRunVariant Variant,
    string? ClientLoraNumber,
    string? TestLoraNumber,
    bool TemporarilySwitchLora);

public sealed record StressTestRequest(
    TimeSpan Duration,
    bool Wheels,
    bool CuttingMotors,
    bool Lift,
    double MaximumWheelPercent = 90,
    bool PeakLoadEnabled = true,
    int PeakDurationSeconds = 3,
    int PeakIntervalMinSeconds = 15,
    int PeakIntervalMaxSeconds = 40,
    int SustainedLoadSeconds = 30,
    bool MonitorBms = true,
    bool MonitorElectronics = true,
    bool MonitorPositioning = true,
    bool MonitorLidar = true,
    bool MonitorNetworks = true,
    bool MonitorCamera = true,
    bool MonitorSensors = true,
    double CriticalBatteryTemperature = 55,
    double CriticalMotorTemperature = 80,
    double CriticalElectronicsTemperature = 85,
    double MaximumBatteryCurrent = 0,
    bool AbortOnMotorStall = true);

public sealed record StressCommandRecord(
    DateTimeOffset Time,
    string Name,
    string Details,
    double LoadPercent,
    double? WheelCommandPercent = null,
    double? CutterCommandPercent = null,
    double? LiftTarget = null);

public sealed record StressAnomalyRecord(
    DateTimeOffset Time,
    string Subsystem,
    string Description,
    string Severity,
    string Key)
{
    [JsonIgnore] public string DisplayText => $"{Time:HH:mm:ss.fff} · {Severity} · {Subsystem} · {Description}";
}

public sealed record StressTelemetryFrame(
    DateTimeOffset Time,
    string Subsystem,
    Dictionary<string, double> Values);

public sealed class ComplexScenarioStepRecord
{
    public int Index { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Status { get; set; } = "ОЖИДАНИЕ";
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public string Details { get; set; } = string.Empty;
    public string TargetText { get; set; } = "—";
    public string ActualText { get; set; } = "—";
    public string PeakText { get; set; } = "—";
    public string CurrentText { get; set; } = "—";
    public string SpeedText { get; set; } = "—";
    public string VoltageText { get; set; } = "—";
    public string SocText { get; set; } = "—";
    public string TemperatureText { get; set; } = "—";
    public string PositionText { get; set; } = "—";
    public string TelemetryText { get; set; } = "—";
    public string ResultText { get; set; } = "—";

    [JsonIgnore] public string DurationText => StartedAt is null ? "—" :
        Clock((EndedAt ?? DateTimeOffset.Now) - StartedAt.Value);

    private static string Clock(TimeSpan span) => DurationTextFormatter.Format(span);
}

public sealed class DiagnosticRunRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string RobotName { get; set; } = "LUBA";
    public string RobotKey { get; set; } = string.Empty;
    public string ProductName { get; set; } = "Unknown product";
    public string HardwareProfile { get; set; } = "UNKNOWN";
    public string TestType { get; set; } = string.Empty;
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset EndedAt { get; set; }
    public string Verdict { get; set; } = string.Empty;
    public string Conclusion { get; set; } = string.Empty;
    public DischargeLoadOptions? LoadOptions { get; set; }
    public StressTestRequest? StressOptions { get; set; }
    public string? Firmware { get; set; }
    public string? RawCapturePath { get; set; }
    public List<string> Events { get; set; } = [];
    public List<StressCommandRecord> CommandTimeline { get; set; } = [];
    public List<StressAnomalyRecord> Anomalies { get; set; } = [];
    public List<DiagnosticEvent> RawEvents { get; set; } = [];
    public List<StressTelemetryFrame> Telemetry { get; set; } = [];
    public List<DiagnosticPowerSample> Samples { get; set; } = [];
    public List<ComplexScenarioStepRecord> Steps { get; set; } = [];
    public Dictionary<string, double> Metrics { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    [JsonIgnore] public string CreatedText => StartedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
    [JsonIgnore] public string EndedText => EndedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
    [JsonIgnore] public string DurationText
    {
        get
        {
            var span = EndedAt - StartedAt;
            return DurationTextFormatter.Format(span);
        }
    }

    [JsonIgnore] public string StartSocText => Samples.Count == 0 ? "—" : $"{Samples[0].StateOfCharge:0.0}%";
    [JsonIgnore] public string CurrentSocText => Samples.Count == 0 ? "—" : $"{Samples[^1].StateOfCharge:0.0}%";
    [JsonIgnore] public string FinalSocText => CurrentSocText;
    [JsonIgnore] public string SocDropText => Samples.Count == 0 ? "—" :
        $"{Math.Max(0, Samples[0].StateOfCharge - Samples[^1].StateOfCharge):0.0}%";
    [JsonIgnore] public string AverageCurrentText => Samples.Count == 0 ? "—" :
        $"{TimeWeightedAverage(sample => DischargeCurrent(sample.Current)):0.0} A";
    [JsonIgnore] public string MaximumCurrentText => Samples.Count == 0 ? "—" :
        $"{Samples.Max(sample => DischargeCurrent(sample.Current)):0.0} A";
    [JsonIgnore] public string AveragePowerText => Samples.Count == 0 ? "—" :
        $"{TimeWeightedAverage(sample => DischargeCurrent(sample.Current) * sample.Voltage):0.0} W";
    [JsonIgnore] public string MaximumPowerText => Samples.Count == 0 ? "—" :
        $"{Samples.Max(sample => DischargeCurrent(sample.Current) * sample.Voltage):0.0} W";
    [JsonIgnore] public string AverageVoltageText => Samples.Count == 0 ? "—" :
        $"{TimeWeightedAverage(sample => sample.Voltage):0.0} V";
    [JsonIgnore] public string MinimumVoltageText => Samples.Count == 0 ? "—" :
        $"{Samples.Min(sample => sample.Voltage):0.0} V";
    [JsonIgnore] public string StateOfHealthText => Samples.LastOrDefault(sample => sample.StateOfHealth is not null)?.StateOfHealth is { } soh
        ? $"{soh:0.0}%" : "—";
    [JsonIgnore] public string CycleCountText => Samples.LastOrDefault(sample => sample.CycleCount is not null)?.CycleCount is { } cycles
        ? cycles.ToString(System.Globalization.CultureInfo.InvariantCulture) : "—";
    [JsonIgnore] public string EnergyText => Samples.Count < 2 ? "—" : $"{IntegratePower():0.0} Wh";
    [JsonIgnore] public string CapacityText => Samples.Count < 2 ? "—" : $"{IntegrateCurrent():0.0} Ah";
    [JsonIgnore] public string EstimatedCapacityText
    {
        get
        {
            if (Samples.Count < 2) return "—";
            var drop = Math.Max(0, Samples[0].StateOfCharge - Samples[^1].StateOfCharge);
            return drop < 0.5 ? "—" : $"{IntegrateCurrent() * 100 / drop:0.0} Ah";
        }
    }
    [JsonIgnore] public string DischargeRateText => TryGetDischargeRate(out var rate)
        ? $"{rate:0.0} %/ч" : "—";
    [JsonIgnore] public string EstimatedEndTimeText
    {
        get
        {
            if (!TryGetDischargeRate(out var rate) || Samples.Count == 0) return "—";
            var remainingHours = Math.Max(0, Samples[^1].StateOfCharge) / rate;
            if (!double.IsFinite(remainingHours) || remainingHours > 168) return "—";
            return Samples[^1].Time.AddHours(remainingHours).ToLocalTime().ToString("HH:mm:ss");
        }
    }
    [JsonIgnore] public string TemperatureRangeText
    {
        get
        {
            var values = Samples.SelectMany(sample =>
                    new[] { sample.BatteryTemperature, sample.BqTemperature, sample.MosTemperature, sample.StationTemperature }
                        .Where(value => value is not null).Select(value => value!.Value)
                        .Concat(sample.MotorTemperatures is null
                            ? Enumerable.Empty<double>()
                            : sample.MotorTemperatures.Values))
                .ToArray();
            return values.Length == 0 ? "—" : $"{values.Min():0.0}…{values.Max():0.0} °C";
        }
    }
    [JsonIgnore] public string LoadsText => LoadOptions is null ? "не сохранено" : string.Join(", ", new[]
    {
        LoadOptions.Wheels ? $"колёса {LoadOptions.WheelSpeed:0.0}" : null,
        LoadOptions.CuttingMotors ? "ножи" : null,
        LoadOptions.LiftMechanism ? "подъём" : null
    }.Where(value => value is not null));
    [JsonIgnore] public string InterruptionsText
    {
        get
        {
            if (Samples.Count < 2) return "0";
            var count = 0;
            for (var index = 1; index < Samples.Count; index++)
            {
                var gap = Samples[index].Time - Samples[index - 1].Time;
                if (gap.TotalSeconds > 8 ||
                    (DischargeCurrent(Samples[index - 1].Current) > 0.15 &&
                     DischargeCurrent(Samples[index].Current) < 0.05)) count++;
            }
            return count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    private static double DischargeCurrent(double current) => Math.Max(0, -current);

    private double IntegrateCurrent() => Integrate(sample => DischargeCurrent(sample.Current));
    private double IntegratePower() => Integrate(sample => DischargeCurrent(sample.Current) * sample.Voltage);

    private bool TryGetDischargeRate(out double percentPerHour)
    {
        percentPerHour = 0;
        if (Samples.Count < 2) return false;
        var hours = (Samples[^1].Time - Samples[0].Time).TotalHours;
        var drop = Samples[0].StateOfCharge - Samples[^1].StateOfCharge;
        if (hours <= 0 || drop <= 0.2) return false;
        percentPerHour = drop / hours;
        return double.IsFinite(percentPerHour) && percentPerHour > 0;
    }

    private double Integrate(Func<DiagnosticPowerSample, double> selector)
    {
        double total = 0;
        for (var index = 1; index < Samples.Count; index++)
        {
            var hours = Math.Max(0, (Samples[index].Time - Samples[index - 1].Time).TotalHours);
            total += (selector(Samples[index - 1]) + selector(Samples[index])) / 2 * hours;
        }
        return total;
    }

    private double TimeWeightedAverage(Func<DiagnosticPowerSample, double> selector)
    {
        if (Samples.Count == 0) return 0;
        if (Samples.Count == 1) return selector(Samples[0]);
        var hours = Math.Max(0, (Samples[^1].Time - Samples[0].Time).TotalHours);
        return hours <= 0 ? selector(Samples[^1]) : Integrate(selector) / hours;
    }
}
