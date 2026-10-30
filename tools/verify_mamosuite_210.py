"""Static guardrails for MamoSuite 2.10.1.0 service integration."""
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
SRC = ROOT / "src" / "LubaLinkInspector"

catalog = (SRC / "Models" / "MamoSuite210Catalog.cs").read_text(encoding="utf-8")
protocol = (SRC / "Protocol" / "LubaProtocol.cs").read_text(encoding="utf-8")
ble = (SRC / "Services" / "BleRobotClient.cs").read_text(encoding="utf-8")
api = (SRC / "Services" / "MammotionOpenApiClient.cs").read_text(encoding="utf-8")
nodes_xaml = (SRC / "NodesWindow.xaml").read_text(encoding="utf-8")
nodes_cs = (SRC / "NodesWindow.xaml.cs").read_text(encoding="utf-8")
workspace_xaml = (SRC / "RobotWorkspaceControl.xaml").read_text(encoding="utf-8")
workspace_cs = (SRC / "RobotWorkspaceControl.xaml.cs").read_text(encoding="utf-8")
profile = (SRC / "Models" / "RobotProfile.cs").read_text(encoding="utf-8")

def require(content: str, token: str, message: str) -> None:
    if token not in content:
        raise SystemExit(f"FAIL: {message}: missing {token}")

# Mammotion Kit 4.12.6.0 from the user-supplied Inno Setup installer:
# verify that newly recovered OEM checks are read-only and visible from the
# Electronics tab, while state-changing LiDAR tests are excluded from batches.
for key, cmd in (
    ("kit4126_imu_status", "new(128, 4, 13, null, 4)"),
    ("kit4126_432_wheel_motor_temp", "new(130, 114, 1, null, 5)"),
    ("kit4126_432_wheel_mos_temp", "new(130, 93, 1, null, 5)"),
    ("kit4126_432_cutter_motor_temp", "new(130, 115, 1, null, 5)"),
    ("kit4126_432_cutter_mos_temp", "new(130, 112, 1, null, 5)"),
    ("kit4126_432_subcutter_motor_temp", "new(130, 116, 1, null, 5)"),
    ("kit4126_432_subcutter_mos_temp", "new(130, 95, 1, null, 5)"),
    ("kit4126_432_charge_station_temp", 'new(130, 69, 1, "getChargeStationTempture ", 5)'),
):
    start = catalog.find('new("' + key + '"')
    assert start >= 0, f"FAIL: Kit 4.12 test missing: {key}"
    end = catalog.find('new("', start + 5)
    case = catalog[start:end if end > start else None]
    assert "MamoSuiteTestRisk.ReadOnly" in case, f"FAIL: {key} is not read-only"
    assert cmd in case, f"FAIL: {key} command or receiver drifted"
    assert "Set:" not in case and "Done:" not in case, f"FAIL: {key} contains mutation command"
for key in ("lidar431_sleep", "lidar442_sleep", "lidar232_pps"):
    start = catalog.find('new("' + key + '"')
    assert start >= 0
    end = catalog.find('new("', start + 5)
    case = catalog[start:end if end > start else None]
    assert "MamoSuiteTestRisk.ManualInteraction" in case, (
        f"FAIL: state-changing LiDAR/PPS {key} was included in READ-ONLY batch"
    )
require(nodes_xaml, 'x:Name="Kit4126ReadOnlyButton"', "Kit 4.12 manual OEM diagnostic UI missing")
require(nodes_cs, 'Kit4126ReadOnlyButton_Click', "Kit 4.12 manual OEM diagnostics handler missing")
require(nodes_cs, 'test.Set is null && test.Done is null', "OEM manual read must exclude mutating stages")
require(nodes_cs, 'test.Risk == MamoSuiteTestRisk.ReadOnly', "OEM manual read risk gate missing")
require(nodes_cs, '"lidar442_gap" or "lidar442_pps"', "confirmed read-only LiDAR checks not accessible")
# The Electronics fallback may reference the symbolic catalog key but must never
# duplicate the protocol packet bytes or invent receiver/subcommand parameters.
require(nodes_cs, 'MamoSuiteTestRequested.Invoke(test.Key', "OEM UI must use catalog-executor routing")

# LUBA 3 2026-10-29: missing PDT_INFO54 must not block independent OEM
# MessageBus read-only GETs. Verify that the actual route and evidence rules
# cannot regress to a mandatory legacy PDT handshake or ACK-only false RX.
require(ble, 'var directReadOnly = _profile.IsLuba3 &&', "LUBA3 direct OEM read-only route missing")
require(ble, 'if (!directReadOnly)', "LUBA3 read-only must not require PDT 83 status/enable")
require(ble, 'test.Set is null && test.Done is null', "direct OEM route must exclude state changes")
require(ble, 'IsMamoSuiteBareAck', "OEM ACK-only responses can still report sensor data")
require(ble, 'test.Rules.Count > 0 &&', "empty-rule OEM checks still finish on initial ACK")
require(ble, 'OEM RX ROUTE MISMATCH', "target/receiver mismatch is silently discarded")
# Manual Connect Checking now owns the factory READ-ONLY fallback and excludes
# passive telemetry/transport RX, even when PDT54 does not answer.
require(workspace_cs, 'RunServiceRequestAsync(() => _robot.RequestConnectivityCheckAsync())',
        "Connect Checking must submit the real read-only PDT54 request")
assert 'ShowLuba3OemConnectivityFallback' not in workspace_cs, (
    "FAIL: old duplicated OEM/passive RX fallback still runs on PDT54 timeout"
)
require(nodes_cs, '"kit4126_imu_status" => ["PDT_IMU"]', "IMU Kit factory test not moved into the table")
require(nodes_cs, '"lidar442_gap" => ["PDT_LIDAR"]', "LiDAR Kit factory test not moved into the table")
require(nodes_cs, 'public void ShowLuba3OemConnectivityFallback(', "legacy OEM transport readout compatibility method missing")
require(catalog, 'HM442|LB2PL|LUBA 2|LUBA 3', "LUBA3 firmware/product profile cannot use OEM IMU test")
# The 2026-10-30 LUBA3 field capture confirmed a direct 128/4→13
# firmware status:OK reply with all six inertial axes. Only an explicit,
# in-flight OEM GET with these fields may upgrade IMU to a scoped PASS.
require(catalog, '[FieldEquals("status", "OK"),', "IMU direct self-report status criterion missing")
for axis in ("ax:", "ay:", "az:", "gx:", "gy:", "gz:"):
    require(catalog, f'Contains("{axis}")', f"IMU explicit OEM self-check must include {axis}")
require(nodes_cs, 'test.Rules.Count > 0 &&', "Connect Checking cannot accept a rule-free RX as PASS")
require(nodes_cs, 'result.Passed is not null', "Connect Checking OEM verdict must be explicit")

assert 'PDT_INFO 54 NO RESPONSE' in nodes_cs, "PDT54 absence must be reported by Connect Checking UI"

# Actual LUBA 3 v0.61.5-test screenshot (2026-10-29): IMU status:OK
# with ax/ay/az/gx/gy/gz/temp, while both HM442 LiDAR OEM GETs
# returned the unlabelled scalar "0".  This must not be treated as a
# failed factory field or as proof of a working LiDAR.
for key, named in (("lidar442_gap", '[FieldEquals("gap_angle", "225")]'),
                   ("lidar442_pps", '[FieldEquals("sync_status", "1")]'),
                   ("lidar432_gap", '[FieldEquals("gap_angle", "225")]'),
                   ("lidar432_pps", '[FieldEquals("sync_status", "1")]')):
    begin = catalog.find('new("' + key + '"')
    assert begin >= 0, f"missing LiDAR test {key}"
    end = catalog.find('new("', begin + 5)
    case = catalog[begin:end if end >= 0 else None]
    assert named in case, f"FAIL: unlabelled scalar can still falsely FAIL {key}"

require(ble, "missingNamedLidarField", "unverified LiDAR scalar must be explicit")
require(ble, "RX · OEM телеметрия получена", "IMU status:OK still displayed as inconclusive")
require(ble, "UNVERIFIED RX · ответ получен", "LiDAR unlabelled zero must be unverified")
require(nodes_cs, "ApplyOemReadOnlyEvidence", "OEM results not reflected in Electronics")
require(nodes_cs, 'ConnectCheckingFactoryRowKey', "OEM tests not mapped to the Connect Checking table")
require(nodes_cs, 'test.Rules.Count > 0 &&', "PASS/FAIL without factory test criteria")
require(nodes_cs, 'result.Passed is not null', "PASS/FAIL without explicit OEM verdict")
require(nodes_cs, 'var verdict = noData ? "NO DATA" :', "raw OEM transport RX must not become PASS")
require(nodes_cs, '"UNVERIFIED"', "unverified OEM data not distinguished from PASS")
require(nodes_cs, 'await RunConnectCheckingFactoryChecksAsync();', "OEM check batch missing from manual button")
# Model-aware LINK OK/RX ONLY never promotes actuator telemetry to hardware PASS.
for key, route in (
    ("kit4126_hm442_mcu_log", "new(130, 5, 13, null, 3)"),
    ("kit4126_hm442_mcu_data", "new(130, 6, 13, null, 3)"),
    ("kit4126_hm442_gnss_link", "new(130, 10, 1, null, 3)"),
    ("kit4126_hm442_bms_link", "new(130, 46, 1, null, 3)"),
    ("kit4126_hm442_wheel_link", 'new(130, 24, 1, "wheelShow", 3)'),
    ("kit4126_hm442_cutter_link", 'new(130, 25, 1, "knifeShow", 3)'),
    ("kit4126_hm442_charge_link", "new(130, 9, 1, null, 3)"),
    ("kit4126_hm442_station_ir_link", 'new(130, 6, 1, "ir_test", 4)'),
):
    begin = catalog.find('new("' + key + '"')
    assert begin >= 0, f"FAIL: HM442 safe probe missing: {key}"
    end = catalog.find('new("', begin + 5)
    entry = catalog[begin:end if end >= 0 else None]
    assert route in entry, f"FAIL: HM442 probe route changed: {key}"
    assert "MamoSuiteTestRisk.ReadOnly" in entry and '"HM442"' in entry
    assert "Set:" not in entry and "Done:" not in entry
require(nodes_cs, 'var hasModuleFields = test.Key switch', "scalar ACK can still masquerade as a connected module")
require(nodes_cs, 'mcuResults.Count == 2', "MCU could PASS with only one ping/pong result")
require(nodes_cs, '"RX ONLY"', "passive motor telemetry can still become a motor PASS")
require(nodes_xaml, 'x:Name="ChargerToIcVoltageText"', "charger voltage card missing")
require(nodes_xaml, 'x:Name="IcToBatteryCurrentText"', "IC-to-battery current card missing")
for token in ('"charger_source_voltage"', '"charger_source_current"',
              '"charger_battery_voltage"', '"charger_battery_current"'):
    require(nodes_cs, token, "charger U/I chart series missing")
require(workspace_cs, 'await _robot.RequestChargingInfoAsync(cancellationToken);',
        "non-mutating 130/9 charger polling missing")

# HM442 factory-profile route must skip the unrelated and repeatedly timed-out
# PDT_INFO54 request and execute only individually scoped, read-only OEM GETs.
require(nodes_cs, 'var directHm442Factory = _robotProfile.HardwareCode.Equals(', "HM442 factory route selection missing")
require(nodes_cs, 'if (!directHm442Factory)', "HM442 still blocked behind PDT_INFO54")
require(nodes_cs, '"HM442 · прямые безопасные OEM GET · без PDT54"', "HM442 status does not expose actual route")
require(nodes_cs, 'test.Risk == MamoSuiteTestRisk.ReadOnly &&', "HM442 OEM factory batch may run mutating tests")
require(nodes_cs, 'test.Set is null && test.Done is null', "HM442 OEM factory batch may run SET/DONE")

require(nodes_cs, "var lidarOperationalEvidence = pps is > 0", "ACK-only LiDAR falsely marked operational")
require(nodes_cs, 'Pick("pps", "sync_status")', "OEM named LiDAR PPS not parsed")
require(nodes_cs, 'Pick("blind", "zone", "gap_angle")', "OEM LiDAR zero angle not parsed")
require(nodes_cs, 'lidarActive = !lidarFault && lidarOperationalEvidence', "LiDAR health lights still pulse on ACK")
require(profile, "HM442", "LUBA3 profile missing")
decoder = (SRC / "Protocol" / "ProtocolDecoder.cs").read_text(encoding="utf-8")
require(decoder, '109 or 110 when sender == 13', "LiDAR routing not scoped to service target 13")
require(decoder, 'sender == 1 && decoded is not null', "legacy MCU LiDAR text route not guarded")
require(decoder, 'An unqualified "ok"/"0" is an ACK', "UART ok synthesized from bare ACK")
rows = (SRC / "Models" / "MamoSuiteConnectivityRow.cs").read_text(encoding="utf-8")
require(rows, 'public string DisplayCombinedStatus => DisplayHardwareStatus;', "table still displays transport RX statuses")
require(rows, 'public MediaBrush CombinedBrush => HardwareBrush;', "table still colors raw telemetry as PASS")

# LUBA3 v0.61.6 field screenshot: LiDAR gap and PPS were rendered
# identically from the last test, and 16:21:02 single-shot RX stayed live even
# when the other nodes were at 16:22:28. Keep OEM sensors independent and stale.
require(nodes_cs, 'var lidarFunction = lidar &&', "LiDAR functional/sensor evidence split missing")
require(nodes_cs, 'result.Key.Contains("pps", StringComparison.OrdinalIgnoreCase)', "PPS must map only to functional LiDAR")
require(nodes_cs, 'new[] { "PDT_LIDAR_FUNC" } : new[] { "PDT_LIDAR" }', "LiDAR and LiDAR Function overwrite each other")
# Connect Checking is a manual diagnostic snapshot now, not a live dashboard:
# frozen rows must NOT expire/refresh in the background while auto is unchecked.
require(nodes_cs, '_connectCheckingAutoTimer.Start();', "opt-in auto Connect Checking scheduler is missing")
require(nodes_cs, 'if (!_connectCheckingBusy && !force) return;', "Connect Checking summary must stay frozen outside an explicit check")
require(nodes_cs, 'if (!_connectCheckingBusy) return;', "live updates must not rewrite the frozen Connect Checking snapshot")
require(nodes_cs, 'if (info.PdtType != 54 || !_connectCheckingBusy ||', "unsolicited PDT54 can still update the frozen table")
assert '_oemFreshnessTimer.Start();' not in nodes_cs, "5-second OEM timer still rewrites manual snapshot"
require(nodes_cs, 'ConnectCheckingAutoPollCheckBox_Changed', "Connect Checking auto checkbox event missing")
require(nodes_cs, 'Interval = TimeSpan.FromSeconds(60)', "Connect Checking automatic cadence must be conservative")
require(nodes_xaml, 'x:Name="ConnectCheckingAutoPollCheckBox"', "manual Connect Checking checkbox UI missing")
require(nodes_xaml, 'Content="Обновить Connect Checking"', "explicit manual Connect Checking button missing")
require(nodes_cs, 'await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Background);',
        "Connect Checking snapshot must process queued WPF RX before it freezes")
startup = workspace_cs.split('private async Task InitializeServiceCapabilitiesAsync()', 1)[-1].split('private async Task ', 1)[0]
assert 'RequestConnectivityCheckAsync' not in startup, (
    "FAIL: startup still sends an implicit PDT_INFO54 query while manual mode is selected"
)
# Connect Checking has become a frozen factory-verdict-only table.
assert 'row.LiveStatus = "TELEMETRY RX"' not in nodes_cs, "passive packet still modifies Connect Checking status"
assert 'CaptureIndependentReadOnlyConnectivityEvidence' not in nodes_cs, "old RX-based table fallback returned"
require(nodes_cs, 'A verdict-only summary', "legacy RX counters remain in Connect Checking summary")
require(nodes_cs, '"PDT_WHEEL_MOTOR_TEMP"', "former Kit wheel motor temperature check missing")
require(nodes_cs, '"PDT_CUTTER_MOS_TEMP"', "former Kit cutter MOS check missing")
require(nodes_cs, '"PDT_CHARGE_STATION_TEMP"', "former Kit station temperature check missing")
assert 'Header="Значение / детали"' not in nodes_xaml, "redundant last table column still visible"
assert 'Header="Mammotion Kit 4.12' not in nodes_xaml, "separate Kit test panel still visible above table"
assert 'Header="MCU / SoC и IMU' not in nodes_xaml, "separate MCU/IMU panel still visible"
require(nodes_xaml, 'Header="СТАТУС"', "compact verdict column missing")
require(nodes_xaml, 'FontSize="17" FontWeight="Bold"', "high-visibility verdict font missing")
require(nodes_xaml, 'Value="PASS"', "PASS row styling missing")
require(nodes_xaml, 'Value="FAIL"', "FAIL row styling missing")

# Dedicated UI / navigation.
for token in (
    'x:Name="MamoSuiteLabTab"',
    'x:Name="MamoSuiteTestsGrid"',
    'x:Name="MamoSuiteFunctionConfigGrid"',
    'x:Name="MamoSuiteFactoryPoolGrid"',
    'x:Name="MamoSuiteModulesGrid"',
    'x:Name="MamoSuiteScpGrid"',
    'x:Name="MamoSuiteQcGrid"',
    'x:Name="MamoSuiteEndpointsGrid"',
    'x:Name="MamoSuiteRunSafeButton"',
):
    require(nodes_xaml, token, "MamoSuite Service Lab UI incomplete")
require(workspace_xaml, 'x:Name="NavMamoSuiteButton" Tag="mamosuite"', "MamoSuite navigation button missing")
# The separate MamoSuite page is intentionally hidden after its safe service tests
# were integrated into Electronics. Keep its controls and backend for bindings.
require(workspace_xaml, 'x:Name="NavMamoSuiteButton" Tag="mamosuite" Visibility="Collapsed"',
        "MamoSuite navigation must be hidden, service layer retained")
require(nodes_xaml, 'x:Name="MamoSuiteLabTab" Header="MamoSuite 2.10" Visibility="Collapsed"',
        "Legacy MamoSuite page must be hidden while tests are integrated")
if '(NavMamoSuiteButton, "⌬", "MamoSuite 2.10")' in workspace_cs:
    raise SystemExit("FAIL: Hidden MamoSuite page must not remain in visible navigation")
for token in ('Tag="all_key"', 'Tag="rain"', 'Tag="bumper_left"', 'Tag="ultra_left"'):
    require(nodes_xaml, token, "Integrated Electronics factory test missing")
require(nodes_cs, '"mamosuite" or "factory" => MamoSuiteLabTab', "MamoSuite route missing")
for token in (
    '"PDT_LIDAR"', '"PDT_LIDAR_FUNC"', '"PDT_CUTTER_MOTOR"', '"PDT_LIFT_MOTOR"',
    '"PDT_FRONT_BUMPER"', '"PDT_CHARGE_IC"', '"PDT_LEFT_PROTECT_KEY"', '"PDT_RIGHT_PROTECT_KEY"',
):
    require(nodes_cs, token, "VA32XZEJ extended PDT_INFO 54 row missing")
if catalog.count('("') < 51:
    raise SystemExit("FAIL: MamoSuite function-test source catalog appears incomplete")
require(catalog, '"ultrasonic_thousand"', "51-entry function config source catalog missing")
require(catalog, '"10 · Charge Info"', "MamoSuite function group pool catalog missing")

# Context-aware command identity: target/receiver must be preserved.
require(protocol, "CreateMamoSuiteServiceRequest", "target-aware service request builder missing")
require(protocol, "step.Receiver", "MamoSuite receiver is not part of request identity")
require(catalog, 'new(130, 110, 13, "gap_angle: %d"', "LiDAR 130/110 target 13 mapping missing")
require(catalog, 'new(130, 110, 1, "knifeShow"', "sub-cutter 130/110 target 1 mapping missing")
if 'Dictionary<byte, string>' in catalog or 'SubCommandMeaning' in catalog:
    raise SystemExit("FAIL: MamoSuite commands must not collapse to a global sub-command meaning map")

# Official MamoSuite test evidence.
for token in (
    'new(130, 10, 1, null, 13)',
    'Ge("cno avg", 43)',
    'Ge("car satelites", 90)',
    'new(130, 0, 1, null, 2)',
    'Contains("bumper_FL:0")',
    'Contains("bumper_FR:1")',
    'new(130, 41, 1, "0 100 10 80 63 77", 5)',
    'new(130, 41, 1, "1 100 10 80 117 143", 5)',
    'new(130, 41, 1, "3 100 10 80 82 99", 5)',
    'new(130, 42, 1, "1 0 1000 1 90 63 77 117 143 0 500 82 99", 25)',
    'Contains("UltrasonicTest:PASS")',
    'new(130, 47, 1, "rainSet 1", 20)',
    'Range("rain", 0, 0.8)',
    'Done: new(130, 47, 1, "rainSet 0", 3)',
    'new(130, 92, 1, "roll", 10)',
    'new(130, 92, 1, "pitch", 10)',
    'Done: new(130, 92, 1, "off_check", 3)',
    'Range("charger2ic_V", 24, 28)',
    'Ge("charger2ic_A", 1.3)',
    'Range("ic2battery_V", 21, 26)',
    'Ge("ic2battery_A", 1.3)',
    'new(130, 95, 1, null, 10)',
    'Contains("lift_trigger_num: 1")',
    'Set: new(130, 80, 1, "keySet", 3)',
    'Done: new(130, 80, 1, "keyClr", 3)',
):
    require(catalog, token, "MamoSuite factory test mapping incomplete")

# Motion hazards must be explicit and not wired into fast polling.
require(catalog, 'MamoSuiteTestRisk.MotionHazard', "motion hazard classification missing")
require(catalog, 'RepeatUntilSatisfied: true', "active factory tests do not wait for physical evidence")
require(ble, 'await Task.Delay(350, cancellationToken)', "motion settle interval missing")
require(nodes_cs, 'new TestConfirmationDialog(test.Label', "motion test confirmation missing")
if '"ultra_1000"' in nodes_cs[nodes_cs.find("RunElectronicsFastProbeTickAsync"):
                                nodes_cs.find("RunElectronicsProbeAsync")]:
    raise SystemExit("FAIL: ultrasonic 1000-cycle motion test entered automatic electronics polling")
# Hazardous 1000-cycle wheel-driving test remains catalog-only after Electronics redesign.
if 'Tag="ultra_1000" Content="1000 циклов ⚠"' in nodes_xaml:
    raise SystemExit("FAIL: high-risk 1000-cycle motor movement must not be a sensor-card quick action")
require(catalog, '"ultra_1000"', "Original factory test must remain in catalog, not be deleted")

# Full symbol/reference catalog.
for token in (
    '"PDT_BMS_BAK"', '"PDT_BMS_MAIN"', '"PDT_CHARGE_IC"', '"PDT_FRONT_BUMPER"',
    '"PDT_INFO_REQ"', '"PDT_LIDAR"', '"PDT_LIDAR_FUNC"', '"PDT_PMU"', '"PDT_SC8815"',
    '"SCP_BAT_BMS_ADC_CONNECT"', '"SCP_BAT_PMU2MCU_UART_CONNECT"',
    '"SCP_CHARGE_CHIP_CONNECT"', '"SCP_CHARGE_INPUT_VOL"',
    '"QC_APP_TEST_CNO_ROVER"', '"QC_APP_TEST_MAX"', '"QC_APP_TEST_STATIC_OBSTACLE_DETECTION"',
):
    require(catalog, token, "MamoSuite discovery catalog incomplete")

# Read-only server probing and mutation boundary.
require(api, "ProbeMamoSuiteReadEndpointAsync", "MamoSuite read endpoint probe missing")
require(api, 'Status.Equals("READ PROBE"', "server endpoint safety gate missing")
for token in ('path.Contains("unbind"', 'path.Contains("upgrade"', 'path.Contains("upload"'):
    require(catalog, token, "mutating endpoint is not catalog-only guarded")
require(nodes_xaml, "CATALOG ONLY", "server mutation boundary is not visible in UI")

# LUBA 4 / battery references.
for token in (
    'new("137", "LUBA 4 AWD 3000", 30, 100, 1.2, 1.2, 24, 39)',
    'new("138", "LUBA 4 AWD 5000", 30, 100, 1.2, 1.2, 24, 39)',
    'new("139", "LUBA 4 AWD 10000", 25, 80, 1.2, 1.2, 32, 48)',
    'new("143", "LUBA 4 Pro AWD 3000", 35, 95, 1.2, 1.2, 24, 39)',
    '"HM442-9.4AH"',
):
    require(catalog, token, "APK-derived product/battery reference missing")
require(profile, "bool IsLuba4", "LUBA 4 generation flag missing")
require(profile, "9.4", "HM442 9.4 Ah capacity knowledge missing")

# Execution/results.
require(ble, "RunMamoSuiteServiceTestAsync", "MamoSuite executor missing")
require(ble, "_mamoSuiteResponseCollectors", "multipart MamoSuite response collector missing")
require(ble, "(type, subCommand, sender)", "MamoSuite collector is not target/sender aware")
require(ble, "CollectMamoSuiteGetAsync", "multipart MamoSuite GET path missing")
require(ble, "MamoSuiteRulesVerdict", "tri-state MamoSuite verdict engine missing")
require(ble, "INCONCLUSIVE", "missing MamoSuite evidence is still collapsed into FAIL")
require(ble, "NO DATA", "no-response MamoSuite state missing")
require(ble, 'test.Key.StartsWith("lift_"', "lift tests do not have a travel-specific time budget")
require(ble, '? 25', "lift test travel window is too short for validated LUBA 3 motion")
require(ble, 'raw.Contains("rain test fail"', "explicit rain failure response is not classified")
require(ble, 'raw.Contains("ULTRA_RESULT:FAIL"', "explicit ultrasonic failure response is not classified")
require(ble, "finally", "cleanup guard missing from executor")
require(catalog, "MamoSuiteRuleKind.FieldEquals", "field-specific text verdict support missing")
require(catalog, 'FieldEquals("ir0_pass", "pass")', "left IR verdict is not channel-specific")
require(catalog, 'FieldEquals("ir1_pass", "pass")', "right IR verdict is not channel-specific")
if 'Contains(":pass")' in catalog:
    raise SystemExit("FAIL: IR tests can false-PASS by matching the other channel")
require(nodes_cs, "MamoSuiteTestRequested", "MamoSuite UI event missing")
require(workspace_cs, "RunMamoSuiteServiceTestAsync", "MamoSuite BLE executor not wired")

print("PASS: MamoSuite 2.10 model-aware service catalog, safety boundaries and UI wiring verified")
