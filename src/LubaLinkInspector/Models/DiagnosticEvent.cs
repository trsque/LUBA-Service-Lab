namespace LubaLinkInspector.Models;

public sealed record DiagnosticEvent(
    DateTimeOffset Time,
    string Kind,
    string Summary,
    string Hex,
    string? PayloadText = null)
{
    public string TimeText => Time.ToLocalTime().ToString("HH:mm:ss.fff");
}

public sealed record RobotSnapshot(
    int? SystemStatus = null,
    int? ChargeState = null,
    int? BatteryPercent = null,
    int? SensorStatus = null,
    int? SelfCheckStatus = null,
    int? VslamStatus = null,
    int? VioStatus = null,
    int? InsStatus = null,
    int? RtkStatus = null,
    int? PositionLevel = null,
    int? GpsStars = null,
    int? L2Stars = null,
    int? GnssR = null,
    int? GnssBl1 = null,
    int? GnssBl2 = null,
    int? GnssCl1 = null,
    int? GnssCl2 = null,
    int? RtkRobotSignal = null,
    int? RtkBaseSignal = null,
    int? RtkConnectionStatus = null,
    int? RtkMode = null,
    int? RtkAge = null,
    int? RtkLatitudeStdRaw = null,
    int? RtkLongitudeStdRaw = null,
    long? RtkDistributionStatus = null,
    int? RtkTop4TotalMean = null,
    int? RtkCoViewStars = null,
    int? RtkReset = null,
    int? RtkRtcmReady = null,
    string? RtkLoraInfo = null,
    string? RtkMqttInfo = null,
    string? RtkScoreInfo = null,
    double? VioX = null,
    double? VioY = null,
    double? VioHeading = null,
    int? VioBrightness = null,
    int? VioDetectedFeatures = null,
    int? VioTrackedFeatures = null,
    double? VioSurvivalDistance = null,
    bool? WifiConnected = null,
    int? WifiRssi = null,
    string? WifiSsid = null,
    bool? CellularConnected = null,
    int? CellularRssi = null,
    string? CellularOperator = null,
    int? TotalMileageMeters = null,
    int? TotalWorkSeconds = null,
    int? BatteryCycles = null,
    int? WorkProgress = null,
    int? KnifeHeight = null,
    int? CutterMode = null,
    int? CutterRpm = null,
    int? BladeUsedSeconds = null,
    int? BladeWarnSeconds = null,
    string? Firmware = null,
    string? HardwareProfile = null,
    string? LidarFirmware = null,
    string? LoraNumber = null,
    string? LoraSource = null,
    IReadOnlyList<RobotFirmwareComponent>? FirmwareModules = null)
{
    // Mammotion DeviceWorkState values from rpt_dev_status.sysStatus.
    // Use these same IDs for the report and main workspace header.
    public string SystemText => SystemStatus switch
    {
        0 => "НЕ АКТИВИРОВАН",
        1 => "В СЕТИ",
        2 => "НЕ В СЕТИ",
        3 => "ВЫКЛЮЧЕН",
        8 => "ОТКЛЮЧЁН",
        10 => "ИНИЦИАЛИЗАЦИЯ",
        11 => "ГОТОВ",
        12 => "НЕТ ПОДКЛЮЧЕНИЯ",
        13 => "РАБОТАЕТ",
        14 => "ВОЗВРАЩАЕТСЯ",
        15 => "ЗАРЯЖАЕТСЯ",
        16 => "ОБНОВЛЕНИЕ",
        17 => "ЗАБЛОКИРОВАН",
        18 => "СИСТЕМНАЯ ОШИБКА",
        19 => "ПАУЗА",
        20 => "РУЧНОЕ КОШЕНИЕ",
        22 => "ОБНОВЛЕНИЕ ЗАВЕРШЕНО",
        23 => "ОШИБКА ОБНОВЛЕНИЯ",
        31 or 32 or 34 or 35 or 36 or 38 or 43 or 44 => "РЕДАКТИРОВАНИЕ КАРТЫ",
        37 => "ОШИБКА ПОЗИЦИОНИРОВАНИЯ",
        39 => "ПАУЗА ВОЗВРАТА",
        45 => "АВТОКАРТИРОВАНИЕ",
        46 => "ПАУЗА КАРТИРОВАНИЯ",
        47 => "ВОЗВРАТ С КАРТИРОВАНИЯ",
        48 => "СОН",
        50 => "СБРОС ЗАРЯДКИ",
        51 => "ДВИЖЕНИЕ НАЗАД",
        52 => "ВОССТАНОВЛЕНИЕ",
        null => "НЕТ ДАННЫХ",
        _ => $"НЕИЗВЕСТНЫЙ РЕЖИМ {SystemStatus}"
    };

    public string RtkText => RtkStatus switch
    {
        null when PositionLevel is not null || RtkDistributionStatus is not null || GpsStars is not null => "STATUS —",
        null => "НЕТ ДАННЫХ",
        0 => "НЕТ РЕШЕНИЯ",
        1 or 2 => "SINGLE",
        4 => "FIX",
        5 => "FLOAT",
        _ => "НЕИЗВЕСТНО"
    };

    // rpt_dev_status.vslam_status is a legacy/composite firmware value on a number
    // of robots (for example 257 == 0x0101).  Only direct 0..3 values are the
    // confirmed VioSignalType state from the Mammotion application.  Never label a
    // composite value as OK merely because it is non-zero.
    public int? VioQualityStatus => VioStatus is >= 0 and <= 3 ? VioStatus :
        VslamStatus is >= 0 and <= 3 ? VslamStatus : null;

    public string VioText => VioQualityStatus switch
    {
        null => "Нет данных",
        0 => "НЕТ СИГНАЛА",
        1 => "ИНИЦИАЛИЗАЦИЯ",
        2 => "НОРМА",
        3 => "ПЛОХОЙ СИГНАЛ",
        _ => "НЕИЗВЕСТНО"
    };
}

public sealed record AgcSnapshot(
    string SessionId,
    int? L1,
    int? L2,
    int? L5,
    int? DataState,
    string RawText);

public sealed record PdtInfoItemSnapshot(
    string DataMessage,
    int? DataState);

public sealed record PdtInfoSnapshot(
    string SessionId,
    int? PdtType,
    IReadOnlyDictionary<string, string> Values,
    string RawText,
    IReadOnlyList<PdtInfoItemSnapshot>? Items = null);

public sealed record RobotNotification(
    DateTimeOffset Time,
    string Kind,
    string Title,
    string Message,
    int? Code = null,
    int? State = null);

public sealed record BmsRawFieldRow(string Category, string Name, string RawValue, string Source);

public sealed record BmsSnapshot(string SessionId, IReadOnlyDictionary<string, string> Values)
{
    public BmsCapabilityProfile FirmwareProfile => BmsFirmwareProfileCatalog.Resolve(Values);
    public bool HasNativeSoh => FirmwareProfile.NativeStateOfHealth && Values.ContainsKey("soh");
    public bool HasNativeCycleCount => FirmwareProfile.NativeCycleCount &&
        (Values.ContainsKey("cycle_times") || Values.ContainsKey("cycle_count"));

    public string Value(string key, string suffix = "") =>
        Values.TryGetValue(key, out var value) ? value + suffix : "—";

    public string CellsText => string.Join(" · ", Enumerable.Range(0, 6)
        .Select(index => Values.TryGetValue($"cellvoltage_{index}", out var raw) &&
                         double.TryParse(raw, System.Globalization.NumberStyles.Float,
                             System.Globalization.CultureInfo.InvariantCulture, out var value)
            ? $"{value:0.0} V"
            : "—"));

    public string TemperaturesText =>
        $"BMS {FormattedValue("temperature", "°C")} · BQ {FormattedValue("bq_temperature", "°C")} · MOS {FormattedValue("mos_temperature", "°C")}";

    private string FormattedValue(string key, string unit) => Values.TryGetValue(key, out var raw) &&
        double.TryParse(raw, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var value)
            ? $"{value:0.0} {unit}" : "—";

    public string ProtectionText
    {
        get
        {
            var keys = new[] { "protect_info", "self_check", "protectInfo_0", "protectInfo_1", "protectInfo_2" };
            var values = keys.Where(Values.ContainsKey).Select(key => $"{key}={Values[key]}").ToArray();
            return values.Length == 0 ? "—" : string.Join(" · ", values);
        }
    }
}

public sealed record StationTemperatureSnapshot(int? Result, string Details)
{
    public string DisplayText
    {
        get
        {
            var value = Details.Trim().TrimEnd('\0');
            if (double.TryParse(value, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var temperature))
                return $"{temperature:0.0} °C";
            return string.IsNullOrWhiteSpace(value) ? "Получен ответ без значения" : value;
        }
    }
}

public sealed record WheelMotorValidationSnapshot(
    DateTimeOffset Time,
    IReadOnlyDictionary<string, double> Speeds,
    IReadOnlyDictionary<string, double> PhaseCurrents,
    IReadOnlyDictionary<string, bool> Moving)
{
    public bool AllFourMoving => new[] { "lf", "rf", "lb", "rb" }
        .All(key => Moving.TryGetValue(key, out var value) && value);

    public string MissingText => string.Join(", ", new[] { "LF", "RF", "LB", "RB" }
        .Where(label => !Moving.TryGetValue(label.ToLowerInvariant(), out var moving) || !moving));
}

public sealed record NodeTelemetrySnapshot(string Node, IReadOnlyDictionary<string, double> Values)
{
    public double? Value(string key) => Values.TryGetValue(key, out var value) ? value : null;
}

public sealed record MessageBusSnapshot(int? Type, int? SubCommand, int? Sender, int? Receiver, string? Data);

public sealed record RobotErrorOccurrence(
    DateTimeOffset? Time,
    int Code,
    string Name,
    string Recommendation,
    string Node,
    string Source = "Robot memory",
    long? RawTimestamp = null)
{
    public string LocalTimeText => Time?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") ?? "Время не распознано";
    public string CodeText => Code.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

public sealed record RobotErrorHistorySnapshot(
    IReadOnlyList<RobotErrorOccurrence> Entries,
    int? DeclaredCount,
    int? FormatVersion,
    IReadOnlyList<long> RawValues,
    int? TotalEventCounter = null,
    int? BufferLength = null,
    string SourceLabel = "Robot memory");

public enum SafeDiagnosticCommand
{
    Battery,
    WheelMotors,
    CuttingMotors,
    LiftMechanism
}

public enum GuidedDiagnosticKind
{
    Communication,
    Imu,
    GnssAgc
}

public sealed record GuidedDiagnosticResult(
    GuidedDiagnosticKind Kind,
    bool Passed,
    string Title,
    string Summary,
    IReadOnlyDictionary<string, string> Values,
    string RawResponse);
