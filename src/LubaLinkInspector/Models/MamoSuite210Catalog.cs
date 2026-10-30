using System.Globalization;

namespace LubaLinkInspector.Models;

public enum MamoSuiteTestRisk
{
    ReadOnly,
    ManualInteraction,
    MotionHazard
}

public enum MamoSuiteRuleKind
{
    Contains,
    Exact,
    FieldEquals,
    Range,
    GreaterOrEqual,
    Greater,
    NotEqual
}

public sealed record MamoSuiteRule(
    MamoSuiteRuleKind Kind,
    string? Field = null,
    double? A = null,
    double? B = null,
    string? Text = null)
{
    public string DisplayText => Kind switch
    {
        MamoSuiteRuleKind.Contains => Text ?? "text",
        MamoSuiteRuleKind.Exact => $"== {Text}",
        MamoSuiteRuleKind.FieldEquals => $"{Field}: == {Text}",
        MamoSuiteRuleKind.Range => $"{Field}: {A:0.###}…{B:0.###}",
        MamoSuiteRuleKind.GreaterOrEqual => $"{Field}: >= {A:0.###}",
        MamoSuiteRuleKind.Greater => $"{Field}: > {A:0.###}",
        MamoSuiteRuleKind.NotEqual => $"{Field}: != {A:0.###}",
        _ => "—"
    };
}

public sealed record MamoSuiteCommandStep(
    int Command,
    byte SubCommand,
    int Receiver,
    string? Data,
    double TimeoutSeconds = 4)
{
    public string DisplayText =>
        $"{Command}/{SubCommand} → {Receiver}" +
        (string.IsNullOrWhiteSpace(Data) ? string.Empty : $" · {Data}");
}

public sealed record MamoSuiteServiceTestDescriptor(
    string Key,
    string Group,
    string Label,
    string Description,
    string Scope,
    MamoSuiteTestRisk Risk,
    MamoSuiteCommandStep Get,
    IReadOnlyList<MamoSuiteRule> Rules,
    MamoSuiteCommandStep? Set = null,
    MamoSuiteCommandStep? Done = null,
    bool RepeatUntilSatisfied = false,
    string? UserInstruction = null)
{
    public string RiskText => Risk switch
    {
        MamoSuiteTestRisk.ReadOnly => "READ-ONLY",
        MamoSuiteTestRisk.ManualInteraction => "MANUAL",
        MamoSuiteTestRisk.MotionHazard => "MOTION",
        _ => Risk.ToString().ToUpperInvariant()
    };

    public string CommandText => Get.DisplayText;
    public string ExpectedText => Rules.Count == 0 ? "RAW / discovery" :
        string.Join(" · ", Rules.Select(rule => rule.DisplayText));

    public bool AppliesTo(RobotProfile profile)
    {
        if (Scope.Equals("ALL", StringComparison.OrdinalIgnoreCase)) return true;
        var text = $"{profile.HardwareCode} {profile.ProductName}";
        return Scope.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(token => text.Contains(token, StringComparison.OrdinalIgnoreCase));
    }
}

public sealed record MamoSuiteServiceTestResult(
    string Key,
    string Label,
    bool? Passed,
    DateTimeOffset Time,
    string Summary,
    string Raw,
    IReadOnlyDictionary<string, string> Values)
{
    public string StatusText => Passed switch
    {
        true => "PASS",
        false => "FAIL",
        null => "RX"
    };
}

public sealed record MamoSuiteReferenceItem(string Category, string Name, string Status, string Notes);

public sealed record MamoSuiteModelProfile(
    string InternalModel,
    string Product,
    int LiftMinMm,
    int LiftMaxMm,
    double WorkSpeedMax,
    double CuttingSpeedMax,
    int PathSpaceMin,
    int PathSpaceMax);

public sealed record MamoSuiteBatteryCurveInfo(
    string Name,
    int PointCount,
    double RawXMin,
    double RawXMax,
    double RawYMin,
    double RawYMax);

/// <summary>
/// Directly transcribed from MamoSuite 2.10.1.0 embedded service configuration.
/// The target/receiver is part of the command identity: the same 130/x sub-command
/// can mean different things on another model or target (for example 130/110).
/// Never collapse this catalog into a global sub-command -> meaning map.
/// </summary>
public static class MamoSuite210Catalog
{
    private static MamoSuiteRule Contains(string text) =>
        new(MamoSuiteRuleKind.Contains, Text: text);
    private static MamoSuiteRule Exact(string text) =>
        new(MamoSuiteRuleKind.Exact, Text: text);
    private static MamoSuiteRule FieldEquals(string field, string text) =>
        new(MamoSuiteRuleKind.FieldEquals, Field: field, Text: text);
    private static MamoSuiteRule Range(string field, double min, double max) =>
        new(MamoSuiteRuleKind.Range, field, min, max);
    private static MamoSuiteRule Ge(string field, double min) =>
        new(MamoSuiteRuleKind.GreaterOrEqual, field, min);
    private static MamoSuiteRule Gt(string field, double min) =>
        new(MamoSuiteRuleKind.Greater, field, min);
    private static MamoSuiteRule Ne(string field, double value) =>
        new(MamoSuiteRuleKind.NotEqual, field, value);

    public static IReadOnlyList<MamoSuiteServiceTestDescriptor> Tests { get; } =
    [
        // Mammotion Kit 4.12.6.0 HM442 / VAMNCL6A (2026-10-30) passive link tests.
        // Never add motor SET, lift SET, lidar sleep/wake or a manual-action test here.
        new("kit4126_hm442_mcu_log", "Связь", "MCU Log · ping/pong",
            "130/5 → 13. Vendor reply: mcu-log:PING_PONG_TEST OK.",
            "HM442", MamoSuiteTestRisk.ReadOnly,
            new(130, 5, 13, null, 3),
            [Contains("mcu-log:PING_PONG_TEST OK")]),
        new("kit4126_hm442_mcu_data", "Связь", "MCU Data · ping/pong",
            "130/6 → 13; NOT the station IR 130/6 → 1.",
            "HM442", MamoSuiteTestRisk.ReadOnly,
            new(130, 6, 13, null, 3),
            [Contains("mcu-data:PING_PONG_TEST OK")]),
        new("kit4126_hm442_gnss_link", "GNSS / RTK", "GNSS read-only reply",
            "130/10 → 1: presence of a report is NOT an RTK accuracy check.",
            "HM442", MamoSuiteTestRisk.ReadOnly,
            new(130, 10, 1, null, 3), []),
        new("kit4126_hm442_bms_link", "Батарея", "BMS link telemetry",
            "130/46 → 1: module telemetry only, not battery SOH.",
            "HM442", MamoSuiteTestRisk.ReadOnly,
            new(130, 46, 1, null, 3), []),
        new("kit4126_hm442_wheel_link", "Приводы", "Wheel driver read-only telemetry",
            "130/24 wheelShow: driver reports fields even if a motor is disconnected.",
            "HM442", MamoSuiteTestRisk.ReadOnly,
            new(130, 24, 1, "wheelShow", 3), []),
        new("kit4126_hm442_cutter_link", "Приводы", "Cutter driver read-only telemetry",
            "130/25 knifeShow: no knives are started; not an actuator PASS.",
            "HM442", MamoSuiteTestRisk.ReadOnly,
            new(130, 25, 1, "knifeShow", 3), []),
        new("kit4126_hm442_charge_link", "Зарядка", "Charger/IC read-only telemetry",
            "130/9 → 1: report fields only; 0 A off-station must not be FAIL.",
            "HM442", MamoSuiteTestRisk.ReadOnly,
            new(130, 9, 1, null, 3), []),
        new("kit4126_hm442_station_ir_link", "Зарядка", "Station IR passive readout",
            "130/6 ir_test → 1; no positioning or operator action requested.",
            "HM442", MamoSuiteTestRisk.ReadOnly,
            new(130, 6, 1, "ir_test", 4), []),

        new("sat_cno", "GNSS / RTK", "Спутниковый C/N0 · заводской тест",
            "MamoSuite: Signal-to-noise ratio of satellite search.",
            "ALL", MamoSuiteTestRisk.ReadOnly,
            new(130, 10, 1, null, 13),
            [Ge("cno avg", 43), Ge("car satelites", 90)]),

        new("all_key", "Электроника", "Кнопки STOP / HOME / UNLOCK / START",
            "MamoSuite keySet/keyClr transition test.",
            "ALL", MamoSuiteTestRisk.ManualInteraction,
            new(130, 0, 1, null, 1.2),
            [Contains("stop:0"), Contains("home:0"), Contains("unlock:0"), Contains("start:0"),
             Contains("stop:1"), Contains("home:1"), Contains("unlock:1"), Contains("start:1")],
            Set: new(130, 80, 1, "keySet", 3),
            Done: new(130, 80, 1, "keyClr", 3),
            RepeatUntilSatisfied: true,
            UserInstruction: "После запуска нажмите и отпустите STOP, HOME, UNLOCK и START."),
        new("safe_key", "Электроника", "Safety key · remove / insert",
            "MamoSuite safety-key transition test.",
            "ALL", MamoSuiteTestRisk.ManualInteraction,
            new(130, 0, 1, null, 1.2),
            [Contains("safe:0"), Contains("safe:1")],
            Set: new(130, 80, 1, "keySet", 3),
            Done: new(130, 80, 1, "keyClr", 3),
            RepeatUntilSatisfied: true,
            UserInstruction: "Выньте и снова вставьте safety key."),
        new("lift_key", "Электроника", "Lift safety · 4 канала",
            "MamoSuite legacy lift-key transition test using L1/L2/R1/R2.",
            "ALL", MamoSuiteTestRisk.ManualInteraction,
            new(130, 0, 1, null, 1.2),
            [Contains("L1:1"), Contains("L2:1"), Contains("R1:1"), Contains("R2:1")],
            Set: new(130, 80, 1, "keySet", 3),
            Done: new(130, 80, 1, "keyClr", 3),
            RepeatUntilSatisfied: true,
            UserInstruction: "Поднимите переднюю часть робота, затем опустите её."),

        new("wheel_forward_factory", "Колёса", "Колёса · MamoSuite FORWARD",
            "Factory motion check: Line 0.8..1.2 and WAng -0.2..0.2.",
            "ALL", MamoSuiteTestRisk.MotionHazard,
            new(130, 24, 1, "wheelShow", 3),
            [Range("Line", 0.8, 1.2), Range("WAng", -0.2, 0.2)],
            Set: new(130, 24, 1, "wheelSet 1 0", 3),
            Done: new(130, 24, 1, "wheelSet 0 0", 3),
            RepeatUntilSatisfied: true,
            UserInstruction: "Колёса будут вращаться вперёд. Робот должен быть надёжно установлен на подставке."),
        new("wheel_back_factory", "Колёса", "Колёса · MamoSuite BACK",
            "Factory source preserves the MamoSuite Line interval exactly as -1.2..0.8; it is not silently tightened.",
            "ALL", MamoSuiteTestRisk.MotionHazard,
            new(130, 24, 1, "wheelShow", 3),
            [Range("Line", -1.2, 0.8), Range("WAng", -0.2, 0.2)],
            Set: new(130, 24, 1, "wheelSet -1 0", 3),
            Done: new(130, 24, 1, "wheelSet 0 0", 3),
            RepeatUntilSatisfied: true,
            UserInstruction: "Колёса будут вращаться назад. Робот должен быть надёжно установлен на подставке."),

        new("cutter_430_factory", "Ножи", "HM430 · MamoSuite cutter",
            "Factory cutter test: KMSpe 2800..3200.",
            "HM430", MamoSuiteTestRisk.MotionHazard,
            new(130, 25, 1, "knifeShow", 3),
            [Range("KMSpe", 2800, 3200)],
            Set: new(130, 25, 1, "knifeSet 1", 3),
            Done: new(130, 25, 1, "knifeSet 0", 3),
            RepeatUntilSatisfied: true,
            UserInstruction: "Ножи будут вращаться. Поднимите и закрепите робот."),
        new("cutter_441_factory", "Ножи", "HM441 · MamoSuite cutter",
            "Factory cutter test: left 2800..3200 RPM, right -3200..-2800 RPM.",
            "HM441", MamoSuiteTestRisk.MotionHazard,
            new(130, 25, 1, "knifeShow", 3),
            [Range("lKMSpe", 2800, 3200), Range("rKMSpe", -3200, -2800)],
            Set: new(130, 25, 1, "knifeSet 1", 3),
            Done: new(130, 25, 1, "knifeSet 0", 3),
            RepeatUntilSatisfied: true,
            UserInstruction: "Ножи будут вращаться. Поднимите и закрепите робот."),
        new("cutter_240_241_factory", "Ножи", "240/241 family · MamoSuite cutter",
            "Factory cutter test: left 3400..4000 RPM, right -4000..-3400 RPM.",
            "240|241", MamoSuiteTestRisk.MotionHazard,
            new(130, 25, 1, "knifeShow", 3),
            [Range("lKMSpe", 3400, 4000), Range("rKMSpe", -4000, -3400)],
            Set: new(130, 25, 1, "knifeSet 1", 3),
            Done: new(130, 25, 1, "knifeSet 0", 3),
            RepeatUntilSatisfied: true,
            UserInstruction: "Ножи будут вращаться. Поднимите и закрепите робот."),

        new("lift_down_25_factory", "Подъём ножей", "Lift motor · DOWN 25",
            "MamoSuite 130/43 factory lift test. Source range height 20..25.",
            "HM430|HM431|HM432|HM434|HM441|HM442|LUBA 2|LUBA 3",
            MamoSuiteTestRisk.MotionHazard,
            new(130, 43, 1, "liftMotorShowEnable", 3),
            [Range("height", 20, 25)],
            Set: new(130, 43, 1, "liftMotorSet 25", 3),
            Done: new(130, 43, 1, "liftMotorShowDisable", 3),
            RepeatUntilSatisfied: true,
            UserInstruction: "Механизм высоты будет перемещаться к 25 мм."),
        new("lift_up_70_factory", "Подъём ножей", "Lift motor · UP 70",
            "MamoSuite JSON spells the cleanup 'iftMotorShowDisable'; Service Lab deliberately uses the already live-validated 'liftMotorShowDisable' cleanup and documents this source discrepancy.",
            "HM430|HM431|HM432|HM434|HM441|HM442|LUBA 2|LUBA 3",
            MamoSuiteTestRisk.MotionHazard,
            new(130, 43, 1, "liftMotorShowEnable", 3),
            [Range("height", 65, 70)],
            Set: new(130, 43, 1, "liftMotorSet 70", 3),
            Done: new(130, 43, 1, "liftMotorShowDisable", 3),
            RepeatUntilSatisfied: true,
            UserInstruction: "Механизм высоты будет перемещаться к 70 мм."),
        new("lift_down_20_mini_factory", "Подъём ножей", "MINI · Lift DOWN 20",
            "MamoSuite MINI factory lift test.",
            "MINI", MamoSuiteTestRisk.MotionHazard,
            new(130, 43, 1, "liftMotorShowEnable", 3),
            [Range("height", 20, 25)],
            Set: new(130, 43, 1, "liftMotorSet 20", 3),
            Done: new(130, 43, 1, "liftMotorShowDisable", 3),
            RepeatUntilSatisfied: true,
            UserInstruction: "Механизм высоты будет перемещаться к 20 мм."),
        new("lift_up_65_mini_factory", "Подъём ножей", "MINI · Lift UP 65",
            "MamoSuite MINI factory lift test; source cleanup typo is replaced only by the already validated cleanup spelling.",
            "MINI", MamoSuiteTestRisk.MotionHazard,
            new(130, 43, 1, "liftMotorShowEnable", 3),
            [Range("height", 65, 70)],
            Set: new(130, 43, 1, "liftMotorSet 65", 3),
            Done: new(130, 43, 1, "liftMotorShowDisable", 3),
            RepeatUntilSatisfied: true,
            UserInstruction: "Механизм высоты будет перемещаться к 65 мм."),

        new("bumper_left", "Электроника", "Передний бампер · LEFT",
            "Официальный MamoSuite front bumper transition test.",
            "ALL", MamoSuiteTestRisk.ManualInteraction,
            new(130, 0, 1, null, 2),
            [Contains("bumper_FL:0"), Contains("bumper_FL:1")],
            RepeatUntilSatisfied: true,
            UserInstruction: "Нажимайте и отпускайте левую часть переднего бампера."),
        new("bumper_right", "Электроника", "Передний бампер · RIGHT",
            "Официальный MamoSuite front bumper transition test.",
            "ALL", MamoSuiteTestRisk.ManualInteraction,
            new(130, 0, 1, null, 2),
            [Contains("bumper_FR:0"), Contains("bumper_FR:1")],
            RepeatUntilSatisfied: true,
            UserInstruction: "Нажимайте и отпускайте правую часть переднего бампера."),
        new("bumper_center", "Электроника", "Передний бампер · CENTER",
            "Центральное нажатие должно дать переходы обоих фронтальных каналов.",
            "ALL", MamoSuiteTestRisk.ManualInteraction,
            new(130, 0, 1, null, 2),
            [Contains("bumper_FL:0"), Contains("bumper_FL:1"), Contains("bumper_FR:0"), Contains("bumper_FR:1")],
            RepeatUntilSatisfied: true,
            UserInstruction: "Нажимайте и отпускайте центральную часть переднего бампера."),

        new("ultra_left", "Электроника", "Ультразвук · LEFT · MamoSuite",
            "Official per-port service test; payload/range bytes preserved exactly from MamoSuite 2.10.1.0.",
            "ALL", MamoSuiteTestRisk.ManualInteraction,
            new(130, 41, 1, "0 100 10 80 63 77", 5),
            [Contains("ULTRA_RESULT:PASS")],
            UserInstruction: "Поставьте препятствие примерно в 60–70 см перед левым ультразвуковым датчиком."),
        new("ultra_mid", "Электроника", "Ультразвук · MID · MamoSuite",
            "Obstacle 60–70 cm; official per-port service test.",
            "ALL", MamoSuiteTestRisk.ManualInteraction,
            new(130, 41, 1, "1 100 10 80 117 143", 5),
            [Contains("ULTRA_RESULT:PASS")],
            UserInstruction: "Поставьте препятствие примерно в 60–70 см перед центральным ультразвуковым датчиком."),
        new("ultra_right", "Электроника", "Ультразвук · RIGHT · MamoSuite",
            "Obstacle 60–70 cm; official per-port service test.",
            "ALL", MamoSuiteTestRisk.ManualInteraction,
            new(130, 41, 1, "3 100 10 80 82 99", 5),
            [Contains("ULTRA_RESULT:PASS")],
            UserInstruction: "Поставьте препятствие примерно в 60–70 см перед правым ультразвуковым датчиком."),
        new("ultra_1000", "Электроника", "Ультразвук · 1000 циклов",
            "MamoSuite durability/obstruction test. В конфигурации прямо указано, что колёса двигаются.",
            "ALL", MamoSuiteTestRisk.MotionHazard,
            new(130, 42, 1, "1 0 1000 1 90 63 77 117 143 0 500 82 99", 25),
            [Contains("UltrasonicTest:PASS")],
            UserInstruction: "Робот ОБЯЗАТЕЛЬНО на подставке. Препятствие 60–70 см перед тремя ультразвуками."),

        // MamoSuite also ships a second function-test-group layer with generic 60–70 cm
        // payloads. Preserve both variants rather than silently choosing one.
        new("ultra_left_group", "Электроника", "Ультразвук LEFT · GROUP 60–70",
            "funtion_test_group.json variant; separate from the tuned funtion_test_config payload.",
            "ALL", MamoSuiteTestRisk.ManualInteraction,
            new(130, 41, 1, "0 100 10 80 60 70", 15),
            [Contains("ULTRA_RESULT:PASS")],
            UserInstruction: "Поставьте препятствие 60–70 см перед левым ультразвуковым датчиком."),
        new("ultra_mid_group", "Электроника", "Ультразвук MID · GROUP 60–70",
            "funtion_test_group.json variant; separate from the tuned funtion_test_config payload.",
            "ALL", MamoSuiteTestRisk.ManualInteraction,
            new(130, 41, 1, "1 100 10 80 60 70", 15),
            [Contains("ULTRA_RESULT:PASS")],
            UserInstruction: "Поставьте препятствие 60–70 см перед центральным ультразвуковым датчиком."),
        new("ultra_right_group", "Электроника", "Ультразвук RIGHT · GROUP 60–70",
            "funtion_test_group.json variant; separate from the tuned funtion_test_config payload.",
            "ALL", MamoSuiteTestRisk.ManualInteraction,
            new(130, 41, 1, "3 100 10 80 60 70", 15),
            [Contains("ULTRA_RESULT:PASS")],
            UserInstruction: "Поставьте препятствие 60–70 см перед правым ультразвуковым датчиком."),
        new("ultra_1000_group", "Электроника", "Ультразвук 1000 · GROUP 60–70",
            "funtion_test_group.json motion variant; wheels move.",
            "ALL", MamoSuiteTestRisk.MotionHazard,
            new(130, 42, 1, "1 0 1000 1 90 60 70 60 70 0 500 60 70", 25),
            [Contains("UltrasonicTest:PASS")],
            UserInstruction: "Робот ОБЯЗАТЕЛЬНО на подставке. Препятствие 60–70 см перед тремя ультразвуками."),

        new("rain", "Электроника", "Датчик дождя · MamoSuite",
            "Factory range from funtion_test_config.json; rainSet is enabled only for the test and disabled in cleanup.",
            "ALL", MamoSuiteTestRisk.ManualInteraction,
            new(130, 47, 1, "rainSet 1", 20),
            [Range("rain", 0, 0.8)],
            Done: new(130, 47, 1, "rainSet 0", 3),
            UserInstruction: "Капните воду на датчик дождя для проверки реакции."),

        new("chassis_roll", "Электроника", "Chassis angle · ROLL",
            "MamoSuite aging_check_roll.",
            "ALL", MamoSuiteTestRisk.ManualInteraction,
            new(130, 92, 1, "roll", 10),
            [Range("roll", 4, 15)],
            Done: new(130, 92, 1, "off_check", 3),
            UserInstruction: "Наклоните корпус по оси roll в соответствии с сервисной проверкой."),
        new("chassis_pitch", "Электроника", "Chassis angle · PITCH",
            "MamoSuite aging_check_pitch.",
            "ALL", MamoSuiteTestRisk.ManualInteraction,
            new(130, 92, 1, "pitch", 10),
            [Range("pitch", 4, 15)],
            Done: new(130, 92, 1, "off_check", 3),
            UserInstruction: "Наклоните корпус по оси pitch в соответствии с сервисной проверкой."),

        new("lift_trigger_230", "Электроника", "Lift safety trigger · 230 family",
            "MamoSuite lift_key_230: keySet -> 130/95 -> keyClr.",
            "230", MamoSuiteTestRisk.ManualInteraction,
            new(130, 95, 1, null, 10),
            [Contains("lift_trigger_num: 1")],
            Set: new(130, 80, 1, "keySet", 3),
            Done: new(130, 80, 1, "keyClr", 3),
            UserInstruction: "Поднимите робот целиком, чтобы сработала защита подъёма."),

        new("charge_info", "Зарядка", "Charging information · MamoSuite",
            "Official MamoSuite charging thresholds.",
            "ALL", MamoSuiteTestRisk.ReadOnly,
            new(130, 9, 1, null, 10),
            [Range("charger2ic_V", 24, 28), Ge("charger2ic_A", 1.3), Range("ic2battery_V", 21, 26), Ge("ic2battery_A", 1.3)]),
        new("charge_info_group", "Зарядка", "Charging information · GROUP limits",
            "funtion_test_group.json carries wider limits than funtion_test_config.json; both are preserved for field comparison.",
            "ALL", MamoSuiteTestRisk.ReadOnly,
            new(130, 9, 1, null, 10),
            [Range("charger2ic_V", 19, 31), Ge("charger2ic_A", 0), Range("ic2battery_V", 21, 26), Ge("ic2battery_A", 0)]),
        new("charge_current", "Зарядка", "Charging status flag · MamoSuite",
            "130/40 is charging status only in this main-controller LUBA context; other targets/models reuse sub 40.",
            "LUBA|HM4", MamoSuiteTestRisk.ReadOnly,
            new(130, 40, 1, null, 10),
            [Contains("success:1")]),
        new("station_temp", "Зарядка", "Charging station temperature",
            "MamoSuite canonical station temperature test.",
            "ALL", MamoSuiteTestRisk.ReadOnly,
            new(130, 68, 1, "getChargeStationTempture", 10),
            [Range("pdt_charge_station_tempture", 20, 50)]),
        new("station_ir_left", "Зарядка", "Charging station IR · LEFT",
            "Official two-channel IR alignment response.",
            "ALL", MamoSuiteTestRisk.ReadOnly,
            new(130, 6, 1, "ir_test", 10),
            [FieldEquals("ir0_pass", "pass")]),
        new("station_ir_right", "Зарядка", "Charging station IR · RIGHT",
            "Official two-channel IR alignment response.",
            "ALL", MamoSuiteTestRisk.ReadOnly,
            new(130, 6, 1, "ir_test", 10),
            [FieldEquals("ir1_pass", "pass")]),

        new("lidar431_sleep", "LiDAR", "HM431 · LiDAR sleep/wake",
            "OEM command 130/37 changes LiDAR sleep/wake state; never include in a READ-ONLY batch.",
            "HM431", MamoSuiteTestRisk.ManualInteraction,
            new(130, 37, 1, "15", 3),
            [Exact("ok")],
            UserInstruction: "Этот сервисный тест может изменить режим LiDAR. Выполняйте отдельно на неподвижном роботе; не запускайте во время кошения."),

        new("lidar232_temp", "LiDAR", "232 · LiDAR temperature",
            "MamoSuite LiDAR Test(232), target 13.",
            "232", MamoSuiteTestRisk.ReadOnly,
            new(130, 110, 13, "temp: %f", 10),
            [Ge("temp", 0.001)]),
        new("lidar232_eeprom", "LiDAR", "232 · EEPROM data",
            "MamoSuite EEPROM service check, target 13.",
            "232", MamoSuiteTestRisk.ReadOnly,
            new(130, 51, 13, null, 10),
            [Exact("0")]),
        new("lidar232_pps", "LiDAR", "232 · PPS sync",
            "PPS readout has an OEM cleanup command ppsSet 0; do not classify as READ-ONLY.",
            "232", MamoSuiteTestRisk.ManualInteraction,
            new(130, 110, 13, "sync_status: %d", 10),
            [Exact("1")],
            Done: new(130, 12, 1, "ppsSet 0", 3),
            UserInstruction: "Тест включает завершающую команду PPS. Выполняйте отдельно на неподвижном роботе."),

        new("lidar442_sleep", "LiDAR", "HM442 · LiDAR sleep/wake",
            "OEM command 130/37 changes LiDAR sleep/wake state; never include in a READ-ONLY batch.",
            "HM442|LUBA 3", MamoSuiteTestRisk.ManualInteraction,
            new(130, 37, 13, "15", 25),
            [Exact("0")],
            UserInstruction: "Этот сервисный тест может изменить режим LiDAR. Выполняйте отдельно на неподвижном роботе; не запускайте во время кошения."),
        new("lidar442_gap", "LiDAR", "HM442 · LiDAR zero angle",
            "AK1 factory reference 225. Bare scalar 0/1 may be ACK/status; only the named gap_angle field can be judged.",
            "HM442|LUBA 3", MamoSuiteTestRisk.ReadOnly,
            new(130, 110, 13, "gap_angle: %d", 5),
            [FieldEquals("gap_angle", "225")]),
        new("lidar442_pps", "LiDAR", "HM442 · LiDAR PPS",
            "OEM reference sync_status=1; bare scalar 0/1 without field name is an unverified transport response.",
            "HM442|LUBA 3", MamoSuiteTestRisk.ReadOnly,
            new(130, 110, 13, "sync_status: %d", 20),
            [FieldEquals("sync_status", "1")]),

        new("lidar432_temp", "LiDAR", "HM432 · LiDAR temperature",
            "MamoSuite LiDAR Test(432), target 13.",
            "HM432", MamoSuiteTestRisk.ReadOnly,
            new(130, 110, 13, "temp: %f", 3),
            [Ne("temp", 0)]),
        new("lidar432_pps", "LiDAR", "HM432 · LiDAR PPS",
            "OEM reference sync_status=1; bare scalar 0/1 without field name is an unverified transport response.",
            "HM432", MamoSuiteTestRisk.ReadOnly,
            new(130, 110, 13, "sync_status: %d", 5),
            [FieldEquals("sync_status", "1")]),
        new("lidar432_gap", "LiDAR", "HM432 · LiDAR zero angle",
            "AK1 reference 225; only an explicitly named gap_angle value can be judged.",
            "HM432", MamoSuiteTestRisk.ReadOnly,
            new(130, 110, 13, "gap_angle: %d", 5),
            [FieldEquals("gap_angle", "225")]),
        new("lidar432_uart1", "LiDAR", "HM432 · UART1 ttyS1 RX",
            "MamoSuite UART service path, target 13.",
            "HM432", MamoSuiteTestRisk.ReadOnly,
            new(130, 109, 13, "ttyS1 rx", 3),
            [Exact("ok")]),
        new("lidar432_uart7", "LiDAR", "HM432 · UART7 ttyS7 RX",
            "MamoSuite UART service path, target 13.",
            "HM432", MamoSuiteTestRisk.ReadOnly,
            new(130, 109, 13, "ttyS7 rx", 3),
            [Exact("ok")]),
        new("lidar432_uart4", "LiDAR", "HM432 · UART4 ttyS4 TX",
            "MamoSuite UART service path, target 13.",
            "HM432", MamoSuiteTestRisk.ReadOnly,
            new(130, 109, 13, "ttyS4 tx", 3),
            [Exact("ok")]),

        // Mammotion Kit 4.12.6.0: read-only OEM GETs, scoped to model/receiver.
        // Real LUBA3 v0.61.10 capture on 2026-10-30 verified the 128/4→13 GET
        // delivers explicit "status:OK" and ax/ay/az/gx/gy/gz. A direct, matched
        // reply with ALL fields is enough for a scoped IMU firmware self-report
        // PASS, but not proof of IMU calibration or motion accuracy.
        // Unsolicited IMU telemetry is never a Connect Checking verdict.
        // LiDAR 130/110 scalar "0" and temperature-only probes remain UNVERIFIED.
        new("kit4126_imu_status", "IMU", "IMU · firmware self-check (Kit 4.12)",
            "READ-ONLY self-report: explicitly polled status:OK plus 3 accelerometer and 3 gyro axes. PASS means firmware reports IMU OK, not sensor calibration.",
            "HM432|HM441|HM442|LB2PL|LUBA 2|LUBA 3", MamoSuiteTestRisk.ReadOnly,
            new(128, 4, 13, null, 4),
            [FieldEquals("status", "OK"),
             Contains("ax:"), Contains("ay:"), Contains("az:"),
             Contains("gx:"), Contains("gy:"), Contains("gz:")]),
        new("kit4126_432_wheel_motor_temp", "Колёса", "HM432 · температуры колёсных моторов",
            "Kit 4.12 HM432 GET 130/114: LF/LB/RF/RB motor temperatures. OEM factory reference 20–44 °C; observational only in service.",
            "HM432", MamoSuiteTestRisk.ReadOnly,
            new(130, 114, 1, null, 5),
            []),
        new("kit4126_432_wheel_mos_temp", "Колёса", "HM432 · температуры MOS колёс",
            "Kit 4.12 HM432 GET 130/93: LF/LB/RF/RB MOS temperatures; not interchangeable with motor temperatures.",
            "HM432", MamoSuiteTestRisk.ReadOnly,
            new(130, 93, 1, null, 5),
            []),
        new("kit4126_432_cutter_motor_temp", "Ножи", "HM432 · температура основного мотора ножей",
            "Kit 4.12 HM432 GET 130/115: cutter_motor_temp; read-only raw observation.",
            "HM432", MamoSuiteTestRisk.ReadOnly,
            new(130, 115, 1, null, 5),
            []),
        new("kit4126_432_cutter_mos_temp", "Ножи", "HM432 · температура MOS основного ножа",
            "Kit 4.12 HM432 GET 130/112: cutter_motor_mos_temp; read-only raw observation.",
            "HM432", MamoSuiteTestRisk.ReadOnly,
            new(130, 112, 1, null, 5),
            []),
        new("kit4126_432_subcutter_motor_temp", "Ножи", "HM432 · температура дополнительного мотора ножей",
            "Kit 4.12 HM432 GET 130/116: sub_cutter_motor_temp; not a motor-start request.",
            "HM432", MamoSuiteTestRisk.ReadOnly,
            new(130, 116, 1, null, 5),
            []),
        new("kit4126_432_subcutter_mos_temp", "Ножи", "HM432 · температура MOS дополнительного ножа",
            "Kit 4.12 HM432 GET 130/95: sub_cutter_motor_mos_temp. Subcommand 95 is model/receiver-sensitive.",
            "HM432", MamoSuiteTestRisk.ReadOnly,
            new(130, 95, 1, null, 5),
            []),
        new("kit4126_432_charge_station_temp", "Зарядка", "HM432 · температура зарядной станции",
            "Kit 4.12 HM432 GET 130/69; other OEM families may use 130/68. Never conflate addresses.",
            "HM432", MamoSuiteTestRisk.ReadOnly,
            new(130, 69, 1, "getChargeStationTempture ", 5),
            []),

        new("subcutter432", "Ножи", "HM432 · Sub cutter",
            "MamoSuite Sub Cutter Test(432). Same 130/110 as LiDAR but receiver=1 instead of 13.",
            "HM432", MamoSuiteTestRisk.MotionHazard,
            new(130, 110, 1, "knifeShow", 3),
            [Range("lKMSpe", -3000, -2500), Range("lKMCur", 0.05, 1.7), Range("lKMTemp", 20, 44)],
            Set: new(130, 110, 1, "knifeSet 1", 3),
            Done: new(130, 110, 1, "knifeSet 0", 3),
            RepeatUntilSatisfied: true,
            UserInstruction: "Нож будет вращаться. Робот должен быть поднят и надёжно закреплён.")
    ];

    public static MamoSuiteServiceTestDescriptor? Find(string key) =>
        Tests.FirstOrDefault(test => test.Key.Equals(key, StringComparison.OrdinalIgnoreCase));

    public static IReadOnlyList<MamoSuiteReferenceItem> FunctionConfigReferences { get; } =
        new (string Key, string Command, string Status)[]
        {
            ("sat_cno", "130/10 · target 1", "RUNNABLE"),
            ("rover_agc", "130/60 agc 1 5 · target 1", "EXISTING"),
            ("x3_speaker", "SET 130/8 · target 13", "CATALOG ONLY"),
            ("buzzer", "SET/DONE 130/3 buzzer 1/0 · target 1", "CATALOG ONLY"),
            ("all_key", "130/0 + 130/80 keySet/keyClr · target 1", "RUNNABLE"),
            ("safe_key", "130/0 + 130/80 keySet/keyClr · target 1", "RUNNABLE"),
            ("x3_fan", "130/41 data 1 · target 13", "CATALOG ONLY"),
            ("rain", "130/47 rainSet 1/0 · target 1", "RUNNABLE"),
            ("bumper_left", "130/0 · target 1", "RUNNABLE"),
            ("bumper_right", "130/0 · target 1", "RUNNABLE"),
            ("bumper_mid", "130/0 · target 1", "RUNNABLE"),
            ("cutter_240_241", "130/25 knifeSet/knifeShow · target 1", "SCOPED"),
            ("cutter_430", "130/25 knifeSet/knifeShow · target 1", "SCOPED"),
            ("cutter_441", "130/25 knifeSet/knifeShow · target 1", "SCOPED"),
            ("wheel_forward", "130/24 wheelSet 1 0 / wheelShow · target 1", "RUNNABLE"),
            ("wheel_back", "130/24 wheelSet -1 0 / wheelShow · target 1", "RUNNABLE"),
            ("lift_motor_down_25", "130/43 liftMotorSet 25 · target 1", "SCOPED"),
            ("lift_motor_down_20", "130/43 liftMotorSet 20 · target 1", "SCOPED"),
            ("lift_motor_up_70", "130/43 liftMotorSet 70 · target 1", "SCOPED"),
            ("lift_motor_up_65", "130/43 liftMotorSet 65 · target 1", "SCOPED"),
            ("ultrasonic_port_1", "130/41 · target 1", "RUNNABLE"),
            ("ultrasonic_port_2", "130/41 · target 1", "RUNNABLE"),
            ("ultrasonic_port_3", "130/41 · target 1", "RUNNABLE"),
            ("ultrasonic_thousand", "130/42 · target 1 · WHEELS MOVE", "MOTION"),
            ("open_4g", "131/4 data 1 · target 15", "CATALOG ONLY"),
            ("check_4g", "130/26 + 130/9 · target 13", "CATALOG ONLY"),
            ("close_4g", "131/5 data 1 · target 15", "CATALOG ONLY"),
            ("battery_led", "130/81 · target 1 · manual visual verdict", "CATALOG ONLY"),
            ("red_led", "130/20 pwmLedSet 1 · target 1", "CATALOG ONLY"),
            ("red_led_230", "130/49 mainLedSet 1 0 / 0 0 · target 1", "CATALOG ONLY"),
            ("blue_led", "130/20 pwmLedSet 3 · target 1", "CATALOG ONLY"),
            ("blue_led_230", "130/49 mainLedSet 1 2 / 0 2 · target 1", "CATALOG ONLY"),
            ("green_led", "130/20 pwmLedSet 2 · target 1", "CATALOG ONLY"),
            ("green_led_230", "130/49 mainLedSet 1 1 / 0 1 · target 1", "CATALOG ONLY"),
            ("camera_led", "SET/DONE 130/40 · target 13", "CATALOG ONLY"),
            ("soc_led", "SET/DONE 130/50 socLedSet · target 1", "CATALOG ONLY"),
            ("check_led", "130/81 · target 1 · manual visual verdict", "CATALOG ONLY"),
            ("main_led", "SET 130/49 mainLedSet 1 0 · target 1", "CATALOG ONLY"),
            ("lift_key", "130/0 + 130/80 keySet/keyClr · target 1", "RUNNABLE"),
            ("lift_key_230", "130/95 + 130/80 keySet/keyClr · target 1", "SCOPED"),
            ("wiper_motor", "130/30 · target 13", "CATALOG ONLY"),
            ("collecter", "130/22 collectGrassSet/Show · target 1", "CATALOG ONLY"),
            ("drop_grass_rise", "130/21 dropGrassRise · target 1", "CATALOG ONLY"),
            ("drop_grass_down", "130/21 dropGrassDown · target 1", "CATALOG ONLY"),
            ("charge_info", "130/9 · target 1", "RUNNABLE"),
            ("charge_station_tempture", "130/68 getChargeStationTempture · target 1", "RUNNABLE"),
            ("charge_current", "130/40 · target 1", "SCOPED"),
            ("ir_left", "130/6 ir_test · target 1", "RUNNABLE"),
            ("ir_right", "130/6 ir_test · target 1", "RUNNABLE"),
            ("aging_check_roll", "130/92 roll/off_check · target 1", "RUNNABLE"),
            ("aging_check_pitch", "130/92 pitch/off_check · target 1", "RUNNABLE")
        }.Select(item => new MamoSuiteReferenceItem("FUNCTION CONFIG", item.Key, item.Status,
            item.Command + " · source: funtion_test_config.json")).ToArray();

    public static IReadOnlyList<MamoSuiteReferenceItem> FactoryPoolReferences { get; } =
        new[]
        {
            "1 · Buzzer Test",
            "2 · LED CHECK TEST",
            "3 · IMU Test",
            "4 · Wheel / Pump Motor",
            "5 · Sensors Test",
            "6 · Hall Test",
            "7 · Button Test",
            "8 · Communication / PPS",
            "9 · Trash Basket Hall Test",
            "10 · Charge Info"
        }.Select(name => new MamoSuiteReferenceItem("FUNCTION GROUP POOL", name, "UNMAPPED",
            "Подтверждено в function_test_group_pool.json. Не запускается, пока семейство/transport не сопоставлены с текущим роботом."))
        .ToArray();

    public static IReadOnlyList<MamoSuiteReferenceItem> ReferenceModules { get; } =
        new[]
        {
            "PDT_4G","PDT_4G_HUB","PDT_AS5600","PDT_BMS","PDT_BMS_BAK","PDT_BMS_MAIN",
            "PDT_CAMERA","PDT_CHARGE_IC","PDT_COLLECTOR_MOTOR","PDT_COLLECT_MOTOR","PDT_CUTTER2_MOTOR",
            "PDT_CUTTER_MOTOR","PDT_DEVICE_RTK","PDT_ENCODER","PDT_FRONT_BUMPER","PDT_IMU","PDT_INFO_REQ","PDT_IR",
            "PDT_KEYBD","PDT_LEFT_MOTOR","PDT_LEFT_PROTECT_KEY","PDT_LIDAR","PDT_LIDAR_FUNC",
            "PDT_LIFT_MOTOR","PDT_LORA","PDT_MCU","PDT_MOD_2WHEEL_MOTOR","PDT_MOD_4WHEEL_MOTOR",
            "PDT_MOD_BATTERY","PDT_MOD_CONNECTIVITY","PDT_MOD_DROPCOLLECT_MOTOR","PDT_MOD_RTK_AGC",
            "PDT_PMU","PDT_RIGHT_MOTOR","PDT_RIGHT_PROTECT_KEY","PDT_SC8815","PDT_WHEEL_MOTOR","PDT_WIFI"
        }.Select(name => new MamoSuiteReferenceItem("PDT MODULE", name,
            name is "PDT_MOD_BATTERY" or "PDT_MOD_CONNECTIVITY" or "PDT_MOD_RTK_AGC" ? "TRANSPORT KNOWN" : "CATALOG",
            "Имя подтверждено в MamoSuite 2.10.1.0; числовой transport ID не назначается без доказательства.")).ToArray();

    public static IReadOnlyList<MamoSuiteReferenceItem> ServiceCheckPoints { get; } =
        new[]
        {
            "SCP_4G","SCP_BAT_BMS_ADC_CONNECT","SCP_BAT_BMS_UART_CONNECT","SCP_BAT_BMS_VOL",
            "SCP_BAT_PMU2MCU_UART_CONNECT","SCP_BAT_PMU_UART_CONNECT","SCP_BAT_PMU_VOL","SCP_BUMPER_IN_PLACE",
            "SCP_CAMERA","SCP_CHARGE_CHIP_CONNECT","SCP_CHARGE_INPUT_VOL","SCP_GNSS","SCP_IMU",
            "SCP_IR_LEFT_CAPTURE_CONNECT","SCP_IR_RIGHT_CAPTURE_CONNECT","SCP_KEYBOARD_CONNECT","SCP_LED_CONNECT",
            "SCP_LED_GROUP_CONNECT","SCP_LEFT_BEHIND_SENSOR","SCP_LEFT_FRONT_SENSOR","SCP_LIDAR","SCP_LORA",
            "SCP_MCU_DATA","SCP_MCU_IMU_CONNECT","SCP_MCU_LOG","SCP_MOTOR_COLLECT_CONNECT",
            "SCP_MOTOR_CUTTER_CONNECT","SCP_MOTOR_LIFT_CONNECT","SCP_MOTOR_UNLOAD_CONNECT",
            "SCP_MOTOR_WHEEL_BEHIND_CONNECT","SCP_MOTOR_WHEEL_CONNECT","SCP_MOTOR_WHEEL_FRONT_CONNECT",
            "SCP_MOTOR_WHEEL_LEFT_CONNECT","SCP_MOTOR_WHEEL_RIGHT_CONNECT","SCP_RAIN_DETECT_CONNECT",
            "SCP_RIGHT_BEHIND_SENSOR","SCP_RIGHT_FRONT_SENSOR","SCP_ULTRASONIC_CONNECT","SCP_UNKOWN","SCP_WIFI"
        }.Select(name => new MamoSuiteReferenceItem("SERVICE CHECK", name, "DISCOVERY",
            "Service-check point name confirmed in MamoSuite 2.10.1.0; request schema remains unassigned until captured.")).ToArray();

    public static IReadOnlyList<MamoSuiteReferenceItem> QcTests { get; } =
        new[]
        {
            "QC_APP_TEST_BLE_RSSI","QC_APP_TEST_BUMPER_FRONTLEFT","QC_APP_TEST_BUMPER_FRONTRIGHT","QC_APP_TEST_BUZZ",
            "QC_APP_TEST_CHARGESTATION_TEMP","QC_APP_TEST_CHARGE_STATUS","QC_APP_TEST_CNO_REF_STATION","QC_APP_TEST_CNO_ROVER",
            "QC_APP_TEST_COMPLETE_SIGNAL","QC_APP_TEST_HEADLAMP_TEST","QC_APP_TEST_LIFT","QC_APP_TEST_LOCATION_STATE",
            "QC_APP_TEST_LORA_RSSI","QC_APP_TEST_MAX","QC_APP_TEST_PPS_EXTI_COUNT","QC_APP_TEST_RAIN","QC_APP_TEST_REF_STATION_LINK_STATUS",
            "QC_APP_TEST_ROLL_LEFT","QC_APP_TEST_ROLL_RIGHT","QC_APP_TEST_SAFE_KEY","QC_APP_TEST_SATELLITES_COMMON_VIEW",
            "QC_APP_TEST_SATELLITES_REF_STATION_L1","QC_APP_TEST_SATELLITES_REF_STATION_L2","QC_APP_TEST_SATELLITES_ROVER",
            "QC_APP_TEST_STATIC_OBSTACLE_DETECTION","QC_APP_TEST_STOP","QC_APP_TEST_ULTRA0_COVER","QC_APP_TEST_ULTRA1_COVER",
            "QC_APP_TEST_ULTRA2_COVER","QC_APP_TEST_ULTRA_UNCOVER","QC_APP_TEST_UNLOCK","QC_APP_TEST_WIPER_TEST",
            "QC_APP_TEST_X3_SPEAKER"
        }.Select(name => new MamoSuiteReferenceItem("QC TEST", name, "CATALOG",
            "QC test identifier confirmed in MamoSuite 2.10.1.0.")).ToArray();

    public static IReadOnlyList<MamoSuiteReferenceItem> AfterSaleEndpoints { get; } =
        new[]
        {
            "/aftersale/repair-tools/device/detail",
            "/aftersale/repair-tools/device/identity",
            "/aftersale/repair-tools/device/warranty",
            "/aftersale/repair-tools/device/active-time",
            "/aftersale/repair-tools/device/bind-status",
            "/aftersale/repair-tools/sim-info/",
            "/aftersale/repair-tools/after-sale-tools/all-version",
            "/aftersale/repair-tools/after-sale-tools/devices/version/check",
            "/aftersale/repair-tools/after-sale-tools/issue-instruction",
            "/aftersale/repair-tools/product/version/history",
            "/aftersale/repair-tools/device-test-result",
            "/aftersale/repair-tools/maintenance",
            "/aftersale/repair-tools/list",
            "/aftersale/repair-tools/list/",
            "/aftersale/repair-tools/page",
            "/aftersale/repair-tools/report",
            "/aftersale/repair-tools/feedback",
            "/aftersale/repair-tools/upload-info",
            "/aftersale/repair-tools/multifile/upload",
            "/aftersale/repair-tools/stream/subscription",
            "/aftersale/repair-tools/device/unbind",
            "/aftersale/repair-tools/after-sale-tools/token",
            "/aftersale/repair-tools/after-sale-tools/upgrade"
        }.Select(path =>
        {
            var unsafeMutation = path.Contains("unbind", StringComparison.OrdinalIgnoreCase) ||
                                 path.Contains("upgrade", StringComparison.OrdinalIgnoreCase) ||
                                 path.Contains("upload", StringComparison.OrdinalIgnoreCase) ||
                                 path.Contains("feedback", StringComparison.OrdinalIgnoreCase) ||
                                 path.Contains("report", StringComparison.OrdinalIgnoreCase) ||
                                 path.Contains("stream/subscription", StringComparison.OrdinalIgnoreCase) ||
                                 path.Contains("/token", StringComparison.OrdinalIgnoreCase) ||
                                 path.Contains("maintenance", StringComparison.OrdinalIgnoreCase) ||
                                 path.Contains("device-test-result", StringComparison.OrdinalIgnoreCase);
            return new MamoSuiteReferenceItem("AFTERSALE API", path,
                unsafeMutation ? "CATALOG ONLY" : "READ PROBE",
                unsafeMutation
                    ? "Endpoint найден, но Service Lab не вызывает его автоматически из-за возможной мутации."
                    : "Read-oriented endpoint из MamoSuite; экспериментальный запрос допускается только с авторизацией.");
        }).ToArray();

    public static IReadOnlyList<MamoSuiteModelProfile> Luba4Profiles { get; } =
    [
        new("137", "LUBA 4 AWD 3000", 30, 100, 1.2, 1.2, 24, 39),
        new("138", "LUBA 4 AWD 5000", 30, 100, 1.2, 1.2, 24, 39),
        new("139", "LUBA 4 AWD 10000", 25, 80, 1.2, 1.2, 32, 48),
        new("143", "LUBA 4 Pro AWD 3000", 35, 95, 1.2, 1.2, 24, 39),
        new("144", "LUBA 4 Pro AWD 3000", 35, 95, 1.2, 1.2, 24, 39)
    ];

    public static IReadOnlyList<MamoSuiteBatteryCurveInfo> BatteryCurves { get; } =
    [
        new("HM02-4.5AH", 100, 0, 5540, 5, 97),
        new("HM02-9.6Ah", 100, 0, 12784, 6, 98),
        new("HM430-4.5Ah", 100, 0, 8996, 6, 100),
        new("HM430-6.1Ah", 100, 0, 12658, 2, 100),
        new("HM441-12Ah", 100, 0, 16236, 4, 99),
        new("HM441-15Ah", 100, 0, 18956, 7, 99),
        new("HM442-9.4AH", 100, 0, 7470, 9, 100),
        new("MN230-2.4Ah", 100, 0, 5138, 12, 100),
        new("MN230-4.5Ah", 100, 0, 10692, 2, 100),
        new("MN230-6.1Ah", 100, 0, 15282, 2, 100),
        new("MN241-4.5Ah", 100, 0, 7548, 2, 97),
        new("MN241-9Ah", 100, 0, 15122, 3, 97),
        new("MN241-k-9Ah", 100, 0, 12972, 3, 99)
    ];

    public static IReadOnlyList<string> BatteryCurveProfiles { get; } =
        BatteryCurves.Select(curve => curve.Name).ToArray();

    public static string BuildReferenceSummary() =>
        $"MamoSuite 2.10.1.0 · runnable tests {Tests.Count} · function config {FunctionConfigReferences.Count} · " +
        $"PDT modules {ReferenceModules.Count} · pool groups {FactoryPoolReferences.Count} · " +
        $"service checkpoints {ServiceCheckPoints.Count} · QC IDs {QcTests.Count} · " +
        $"after-sale endpoints {AfterSaleEndpoints.Count} · battery curves {BatteryCurveProfiles.Count}";
}
