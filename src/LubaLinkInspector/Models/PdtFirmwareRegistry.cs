namespace LubaLinkInspector.Models;

public sealed record PdtCommandDescriptor(
    string Key,
    byte? TypeCommand,
    string DisplayName,
    bool FirmwareConfirmed,
    bool TransportReady,
    bool ReadOnly,
    string? CommandText,
    string Source,
    string Notes);

/// <summary>
/// Firmware-derived service command map. IDs marked FirmwareConfirmed are derived from the
/// supplied Luba-VS 1.30.31.10 H723 chassis firmware unless explicitly noted.  TransportReady is intentionally separate:
/// discovering a firmware case ID does not prove that every product/generation accepts the
/// same BLE MessageBus envelope or payload.
/// </summary>
public static class PdtFirmwareRegistry
{
    public static readonly PdtCommandDescriptor RtkTest = new(
        "rtk_test", 10, "GNSS Satellite C/N0", true, true, true, null,
        "MamoSuite 2.10.1.0 + Luba-VS 1.30.31.10 / H723 + live VS8EKG4G capture",
        "MamoSuite names 130/10 'Signal-to-noise ratio of satellite search'. Factory rules: cno avg >= 43 and car satelites >= 90. Earlier live scalar ~43.7–44.1 is therefore C/N0 evidence, not an unknown RTK scalar.");

    public static readonly PdtCommandDescriptor Wheels = new(
        "wheels", 24, "Wheel PDT", true, true, true, "wheelShow",
        "Luba-VS 1.30.31.10 / H723 + Mammotion Kit", "wheelShow confirmed. WMCur fields are the firmware MotorPhaseCurrent values; WMTemp fields are live wheel-motor temperatures. wheelSet remains actuator-only.");

    public static readonly PdtCommandDescriptor Cutting = new(
        "cutting", 25, "Cutter / Knife PDT", true, true, true, "knifeShow",
        "Luba-VS 1.30.31.10 / H723 + Mammotion Kit", "knifeShow confirmed. lKMCur/rKMCur are the firmware left/right KnifeMotorPhaseCurrent values. knifeSet remains actuator-only.");

    // 43 is retained because it is already validated by live Service Lab/Mammotion service flows.
    // The newly analysed H723 image did NOT prove that 43 is the Lift switch case, so it must not
    // be presented as firmware-confirmed.
    public static readonly PdtCommandDescriptor LiftLegacy = new(
        "lift", 43, "Lift mechanism (legacy transport)", false, true, true, "liftMotorShowEnable",
        "Existing Service Lab/Mammotion service capture; VSANNCF3 2026-09-30", "130/43 returns lift height and a numeric current FIELD. On VSANNCF3 current stayed 0 while height moved: true lift-motor amperes remain UNVALIDATED.");

    public static readonly PdtCommandDescriptor BatteryTelemetry = new(
        "battery_telemetry", 46, "Battery / BMS telemetry", true, true, true, null,
        "Luba-VS 1.30.31.10 / H723 + Mammotion Kit", "Lightweight chassis battery report exposes bat_level, bat_voltage, bat_current, bat_charge_state and bat_fw_identfy. Detailed PDT BMS remains a separate module request.");

    public static readonly PdtCommandDescriptor ChargingInfo = new(
        "charging_info", 9, "Charging Information", true, false, true, null,
        "MamoSuite 2.10.1.0 factory config + Mammotion Kit + Luba-VS 1.30.31.10 / H723",
        "Official service limits: charger2ic_V 24–28 V, charger2ic_A >=1.3 A, ic2battery_V 21–26 V, ic2battery_A >=1.3 A. VSANNCF3 2026-09-30 returned ACK only, so this remains manual/read-only and unavailable fields must never be shown as measurements.");

    public static readonly PdtCommandDescriptor ChargingCurrentCheck = new(
        "charge_current_check", 40, "Charging Current Check", true, true, true, null,
        "MamoSuite 2.10.1.0 · funtion_test_config.json",
        "Read-only service check 130/40. MamoSuite expects success=1; this is a service result flag, not a measured current.");

    public static readonly PdtCommandDescriptor StationIrAlignment = new(
        "station_ir_alignment", 6, "Charging Station IR Alignment", true, true, true, "ir_test",
        "MamoSuite 2.10.1.0 · funtion_test_config.json",
        "Read-only 130/6 alignment test. MamoSuite accepts ir0_pass=pass and ir1_pass=pass for the two station IR channels.");

    public static readonly PdtCommandDescriptor Rain = new(
        "rain", 47, "Rain sensor PDT", true, false, true, null,
        "MamoSuite 2.10.1.0 + Luba-VS 1.30.31.10 / H723",
        "MamoSuite test is stateful: 130/47 rainSet 1, evaluate rain in 0..0.8, then rainSet 0. It is implemented only through the cleanup-aware MamoSuite runner, not as a generic one-shot probe.");

    public static readonly PdtCommandDescriptor Tilt = new(
        "tilt", 48, "Tilt PDT", true, false, true, null,
        "Luba-VS 1.30.31.10 / H723", "Context-sensitive ID: existing service generations also use sub 48 with getLidarModel text.");

    public static readonly PdtCommandDescriptor RoverAgc = new(
        "rover_agc", 60, "Rover AGC PDT", true, true, true, "agc 1 5",
        "Luba-VS 1.30.31.10 / H723 + existing service transport", "L1/L2/L5 AGC flow is already implemented.");

    public static readonly PdtCommandDescriptor StationIr = new(
        "station_ir", 62, "Charging Station IR PDT", true, false, true, null,
        "Luba-VS 1.30.31.10 / H723", "Firmware confirms station IR checks; exact request text/payload is not yet transport-validated.");

    public static readonly PdtCommandDescriptor ChargerCircuit = new(
        "charger_circuit", 67, "Charger / Other Circuit PDT", true, false, true, null,
        "Luba-VS 1.30.31.10 / H723", "Readout path confirmed in firmware; writes remain disabled.");

    public static readonly PdtCommandDescriptor StationTemperature = new(
        "station_temperature", 68, "Charging Station Temperature", true, true, true, "getChargeStationTempture",
        "MamoSuite 2.10.1.0 + Luba-VS 1.30.31.10 / H723",
        "68 is the canonical service ID; MamoSuite factory range is 20–50 °C. 69 is kept only as a legacy fallback.");

    public static readonly PdtCommandDescriptor ChassisAngle = new(
        "chassis_angle", 92, "Chassis Angle PDT", true, false, true, null,
        "MamoSuite 2.10.1.0 + Luba-VS 1.30.31.10 / H723",
        "MamoSuite confirms 130/92 roll and pitch tests with factory range 4..15 and off_check cleanup. Implemented through the model-aware MamoSuite runner.");

    public static readonly PdtCommandDescriptor Imu = new(
        "imu", 4, "IMU telemetry (type 128)", true, true, true, null,
        "Luba-VS 1.30.31.10 / H723 + live capture",
        "Live 128/4 responses expose status, id, stamp, temp, ax/ay/az and gx/gy/gz. Read-only telemetry; no actuator path.");

    public static IReadOnlyList<PdtCommandDescriptor> All { get; } =
    [
        RtkTest, Wheels, Cutting, LiftLegacy, BatteryTelemetry, StationIrAlignment, ChargingInfo,
        ChargingCurrentCheck, Rain, Tilt, RoverAgc, StationIr, ChargerCircuit, StationTemperature,
        ChassisAngle, Imu
    ];

    public static string FirmwareSummary => string.Join(" · ", All
        .Where(item => item.FirmwareConfirmed && item.TypeCommand is not null)
        .Select(item => $"{item.TypeCommand}:{item.DisplayName}"));

    public static PdtCommandDescriptor? Find(string key) =>
        All.FirstOrDefault(item => item.Key.Equals(key, StringComparison.OrdinalIgnoreCase));

    public static IReadOnlyList<PdtCommandDescriptor> ManualReadOnlyProbes { get; } =
        All.Where(item => item.FirmwareConfirmed && item.ReadOnly && item.TypeCommand is not null).ToArray();
}

public sealed record PdtInfoProbeDescriptor(
    string Key,
    int PdtType,
    string DisplayName,
    bool LiveConfirmed,
    string Source,
    string Notes);

/// <summary>
/// Read-only MctlPdt PdtInfoReq modules transported as LubaMsg type 252 to service bridge 13.
/// Battery=53 is live-confirmed by Mammotion Kit. The remaining entries are deliberately
/// exposed as read-only probes: a successful RX promotes evidence, but no write/actuator
/// payload is ever generated by this catalog.
/// </summary>
public static class PdtInfoProbeCatalog
{
    public static IReadOnlyList<PdtInfoProbeDescriptor> All { get; } =
    [
        new("pdtinfo:0", 0, "Modules", false, "Mammotion protobuf PdtReqType", "Read-only discovery probe."),
        new("pdtinfo:1", 1, "Version", false, "Mammotion protobuf PdtReqType", "Read-only firmware/version probe."),
        new("pdtinfo:2", 2, "Battrey (legacy enum spelling)", false, "Mammotion protobuf PdtReqType", "Read-only legacy battery module probe."),
        new("pdtinfo:3", 3, "Keypad", false, "Mammotion protobuf PdtReqType", "Read-only keypad probe."),
        new("pdtinfo:4", 4, "DriverBoard", true, "Live VSANNCF3 2026-09-30", "Confirmed fl/fr/bl/br wheel states, cutter and lift group states. Numeric state meanings stay RAW."),
        new("pdtinfo:5", 5, "Bumper", false, "Mammotion protobuf PdtReqType", "Read-only bumper probe."),
        new("pdtinfo:6", 6, "UsageInfo", false, "Mammotion protobuf PdtReqType", "Read-only usage/maintenance probe."),
        new("pdtinfo:7", 7, "LoraRtk", true, "Live VSANNCF3 2026-09-30", "Confirmed LoRa/RTK connection and quality RAW codes; rover/base/co-view satellite fields. Code meanings not validated."),
        new("pdtinfo:8", 8, "Wifi_Ble", true, "Live VSANNCF3 2026-09-30", "Confirmed SSID, MAC, RSSI and hexadecimal IPv4 text. Preserve strings and source."),
        new("pdtinfo:9", 9, "G4", true, "Live VSANNCF3 2026-09-30", "Confirmed 4G modem model/revision and RAW SIM/connect fields; preserve identifiers as strings."),
        new("pdtinfo:10", 10, "Bus_Info", false, "Mammotion protobuf PdtReqType", "Read-only bus probe."),
        new("pdtinfo:11", 11, "IMU_Info", true, "Live VSANNCF3 2026-09-30", "Confirmed imu_state and human-readable imu_value; compound values remain RAW."),
        new("pdtinfo:12", 12, "Camera_Info", true, "Live VSANNCF3 2026-09-30", "Confirmed cam_state=normal; no proof of every camera's image-quality self-test."),
        new("pdtinfo:50", 50, "2-wheel motor", true, "Live VSANNCF3 2026-09-30", "Transport verified, but reported motor currents and temperatures were zero while live PDT 130/24 measured nonzero temperatures. Do not use as validated measurements."),
        new("pdtinfo:51", 51, "4-wheel motor", false, "Mammotion protobuf PdtReqType", "Read-only four-wheel motor probe."),
        new("pdtinfo:52", 52, "Drop/Collect motor", false, "Mammotion protobuf PdtReqType", "Read-only drop/collect motor probe."),
        new("pdtinfo:53", 53, "Battery", true, "Mammotion Kit + MctlPdt", "Live-confirmed detailed Battery/BMS module."),
        new("pdtinfo:54", 54, "Connectivity / Connect Checking", true,
            "Live VS57GPQ8 2026-10-07 + VA32XZEJ 2026-10-08 + MamoSuite 2.10.1.0",
            "LIVE CONFIRMED: PDT_MOD_CONNECTIVITY is PDT_INFO type 54. VS57GPQ8 returned the older 13-row set. " +
            "VA32XZEJ (capture 2026-10-08, FW reported 2.3.30.39) returned an extended 20-row set: " +
            "PDT_4G/PDT_4G_HUB/PDT_WIFI/PDT_IMU/PDT_CAMERA/PDT_LIDAR/PDT_LIDAR_FUNC/PDT_MCU/PDT_IR/PDT_BMS/" +
            "PDT_DEVICE_RTK/PDT_LEFT_MOTOR/PDT_RIGHT_MOTOR/PDT_CUTTER_MOTOR/PDT_LORA/PDT_FRONT_BUMPER/" +
            "PDT_CHARGE_IC/PDT_LEFT_PROTECT_KEY/PDT_RIGHT_PROTECT_KEY/PDT_LIFT_MOTOR. " +
            "The row set is generation-dependent; absence of a module name is not a FAIL."),
        new("pdtinfo:60", 60, "RTK AGC", true, "Live VSANNCF3 2026-09-30", "Confirmed MainL1/MainL2/MainL5 response 53/64/63. Show provenance independently of PDT 130/60.")
    ];

    public static IReadOnlyList<PdtInfoProbeDescriptor> ConnectivityCandidates { get; } =
        All.Where(item => item.PdtType == 54).ToArray();

    public static PdtInfoProbeDescriptor? Find(string key) =>
        All.FirstOrDefault(item => item.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
}

public enum BmsFirmwareFamily
{
    Unknown,
    LegacyLubaBms128,
    Bw6S4PV221,
    Bw6S2PV320,
    Bw6S5PLuba3,
    ModernBwUnknown
}

public sealed record BmsCapabilityProfile(
    BmsFirmwareFamily Family,
    string DisplayName,
    bool NativeStateOfHealth,
    bool NativeCycleCount,
    bool NativeDesignCapacity,
    bool CellVoltages,
    bool Temperatures,
    string Evidence);

public static class BmsFirmwareProfileCatalog
{
    public static readonly BmsCapabilityProfile Unknown = new(
        BmsFirmwareFamily.Unknown, "BMS profile: unknown", false, false, false, false, false,
        "No unique firmware signature in the current response.");

    public static BmsCapabilityProfile Resolve(IReadOnlyDictionary<string, string> values)
    {
        var joined = string.Join(" ", values.Select(pair => $"{pair.Key}={pair.Value}"));
        bool Has(string text) => joined.Contains(text, StringComparison.OrdinalIgnoreCase);
        bool Key(params string[] names) => names.Any(name => values.ContainsKey(name));

        if (Has("6S2P") || Has("v3.20") || Has("3.20") || Key("SocBQ", "socbq"))
            return new(BmsFirmwareFamily.Bw6S2PV320, "BW 6S2P · v3.20", false, false, false, true, true,
                "Firmware strings: CellVol / PackVol / Temp / SOC / SocBQ.");

        if (Has("BmsBwCd6S5P") || Has("6S5P"))
            return new(BmsFirmwareFamily.Bw6S5PLuba3, "BW 6S5P · LUBA 3", false, false, false, false, false,
                "Live VA32XZEJ 2026-10-08: 130/46 reports bat_fw_identfy=BmsBwCd6S5P. " +
                "This identifies the pack/BMS family but does not itself expose cells, temperatures, SOH or cycles.");

        if (Has("6S4P") || Has("v2.21") || Has("2.21") ||
            (values.TryGetValue("softwareVer", out var bwSoftware) && bwSoftware.Trim() == "221"))
            return new(BmsFirmwareFamily.Bw6S4PV221, "BW 6S4P · v2.21", false, true, true, true, true,
                "Live VS 1.30.29.26 capture confirms softwareVer=221, cycle_times and design_cap. Native SOH was not observed.");

        if (Has("1.28") || Key("ChemID", "chemid") ||
            (Key("soh") && Key("cycle_times", "cycle_count") && Key("design_cap", "design_capacity")))
            return new(BmsFirmwareFamily.LegacyLubaBms128, "LubaBMS · v1.28", true, true, true, true, true,
                "Firmware strings include SOC / SOH / Cycle / DesignCap / ChemID.");

        if (Key("cellvoltage_0", "CellVol", "cellvol") || Key("pack_voltage", "PackVol"))
            return new(BmsFirmwareFamily.ModernBwUnknown, "BW BMS · variant unknown", false, false, false, true, true,
                "Modern BW-style cell/pack telemetry detected; exact 6S2P/6S4P version not identified.");

        return Unknown;
    }
}
