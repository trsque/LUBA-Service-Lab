#!/usr/bin/env python3
"""Static guardrails for UI/protocol wiring when the Windows SDK is unavailable."""

from pathlib import Path
import re
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
SRC = ROOT / "src" / "LubaLinkInspector"


def require(text: str, pattern: str, message: str) -> None:
    if not re.search(pattern, text, re.MULTILINE):
        raise SystemExit(f"FAIL: {message}")


for name in ("App.xaml", "MainWindow.xaml", "RobotWorkspaceControl.xaml", "NodesWindow.xaml", "ErrorsWindow.xaml",
             "ComplexTestWindow.xaml", "TestConfirmationDialog.xaml"):
    ET.parse(SRC / name)

xaml_sources = [path.read_text(encoding="utf-8") for path in SRC.glob("*.xaml")]
declared_resources = {
    key for source in xaml_sources for key in re.findall(r'x:Key="([^"]+)"', source)
}
referenced_resources = {
    key for source in xaml_sources for key in re.findall(r'\{StaticResource\s+([A-Za-z_][A-Za-z0-9_]*)', source)
}
missing_resources = sorted(referenced_resources - declared_resources)
if missing_resources:
    raise SystemExit(f"FAIL: missing StaticResource keys: {', '.join(missing_resources)}")

chart = (SRC / "Controls" / "RealtimeChart.cs").read_text(encoding="utf-8")
shell_xaml = (SRC / "MainWindow.xaml").read_text(encoding="utf-8")
shell_cs = (SRC / "MainWindow.xaml.cs").read_text(encoding="utf-8")
main_xaml = (SRC / "RobotWorkspaceControl.xaml").read_text(encoding="utf-8")
main_cs = (SRC / "RobotWorkspaceControl.xaml.cs").read_text(encoding="utf-8")
nodes_xaml = (SRC / "NodesWindow.xaml").read_text(encoding="utf-8")
nodes_cs = (SRC / "NodesWindow.xaml.cs").read_text(encoding="utf-8")
if 'x:Name="NavBatteryButton"' in main_xaml or 'x:Name="BatteryDiagnosticsTab"' in nodes_xaml:
    raise SystemExit("FAIL: obsolete standalone battery navigation/tab remains")
require(nodes_xaml, r'x:Name="ElectronicsBatteryCard"', "BMS cards missing from Electronics")
require(nodes_xaml, r'x:Name="BatterySohText"', "BMS SOH readout missing")
require(nodes_cs, r'SetBatteryWearReadout\(BatterySohText',
        "Electronics SOH must use the charge/discharge health calculation")
require(nodes_cs, r'"battery" or "bms" => SystemMonitorTab',
        "legacy battery navigation must open Electronics")
require(nodes_xaml, r'x:Name="DischargePowerChart"',
        "discharge power/SOC chart missing")
require(nodes_xaml, r'Tag="discharge-power:soc,reference_soc"',
        "actual and reference SOC must share the existing chart")
require(nodes_cs, r'BatteryReferenceCurveCatalog\.Curves',
        "discharge reference curve must come from the extracted catalog")
require(nodes_cs, r'DischargePowerChart\.ReplaceSeriesSamples\("reference_soc", projected\)',
        "discharge reference curve must feed the existing SOC chart")
charging_model = (SRC / "Models" / "ChargingSession.cs").read_text(encoding="utf-8")
decoder = (SRC / "Protocol" / "ProtocolDecoder.cs").read_text(encoding="utf-8")
ble = (SRC / "Services" / "BleRobotClient.cs").read_text(encoding="utf-8")
protocol = (SRC / "Protocol" / "LubaProtocol.cs").read_text(encoding="utf-8")
complex_window = (SRC / "ComplexTestWindow.xaml.cs").read_text(encoding="utf-8")
complex_window_xaml = (SRC / "ComplexTestWindow.xaml").read_text(encoding="utf-8")
app_xaml = (SRC / "App.xaml").read_text(encoding="utf-8")
confirmation_dialog = (SRC / "TestConfirmationDialog.xaml").read_text(encoding="utf-8")
gauge = (SRC / "Controls" / "TelemetryGauge.cs").read_text(encoding="utf-8")
open_api = (SRC / "Services" / "MammotionOpenApiClient.cs").read_text(encoding="utf-8")
credential_store = (SRC / "Services" / "OpenApiCredentialStore.cs").read_text(encoding="utf-8")
remote_xaml = (SRC / "RemoteRobotWindow.xaml").read_text(encoding="utf-8")
remote_cs = (SRC / "RemoteRobotWindow.xaml.cs").read_text(encoding="utf-8")
pdt_registry = (SRC / "Models" / "PdtFirmwareRegistry.cs").read_text(encoding="utf-8")

# Regression for v0.61.13: the 124 px BMS card made the old chart's
# 98 px left margin exceed its available time-label maximum (66.076 px).
require(chart, r"public bool CompactMode", "dashboard compact chart mode missing")
require(chart, r"DrawCompactSparkline\(dc, width, height\)", "mini chart still uses full-size axes")
require(chart, r"Math\.Max\(area\.Left, area\.Right - 36\)", "narrow time-axis clamp can throw")
require(chart, r"Math\.Max\(area\.Left, area\.Right - formatted\.Width - 7\)",
        "narrow point-label clamp can throw")
require(nodes_cs, r"DashboardPowerChart\.CompactMode = true",
        "BMS mini chart does not enable crash-safe compact rendering")
require(chart, r"public bool MultiTrackMode", "multi-track chart mode missing")
require(chart, r"SharedViewChanged", "synchronized chart zoom missing")
require(chart, r"BreakLineAfterSeconds", "telemetry gap handling missing")
require(chart, r"DrawPeriodicValueLabels", "point value labels missing")
require(chart, r"ShowLatestValueLabels", "live latest-value setting missing")
require(chart, r"DrawLatestValueLabels", "live latest-value labels missing")
require(chart, r"DrawPeakValueLabels", "peak labels missing")
require(chart, r"BuildPeakMask", "obvious peak detection missing")
require(chart, r"HighlightUnexpectedZero", "process interruption highlighting missing")
require(chart, r"RealtimeChartOperation", "test-stage overlays missing")
require(chart, r"TimeTickSeconds", "second-resolution complex-test scale missing")
require(chart, r"rawMaximum \+ headroom", "adaptive upper chart scale missing")
require(chart, r"PreferredTrackHeight\s*\{[^}]*\}\s*=\s*165", "readable multi-track height missing")
require(chart, r"CriticalSource", "confirmed-threshold source guard missing")
require(chart, r"TrackLabel", "compact multi-track axis titles missing")
require(chart, r"(?s)>= 50.*?>= 40.*?>= 30", "universal temperature colour bands missing")
require(chart, r'value\.ToString\("0\.0"', "numeric values are not rounded to tenths")
require(chart, r'IsSignedSeries.*SignedGradientColor', "signed current/power/speed gradient is missing")
require(chart, r'(?s)IsSatelliteSeries.*value < 10.*value <= 20',
        "satellite red/orange/green bands are missing")
require(shell_xaml, r'WindowState="Maximized"', "main window is not maximized by default")
require(shell_xaml, r'x:Name="RobotTabStrip"', "browser-style multi-robot tab host missing")
require(shell_xaml, r'x:Name="AddRobotButton"', "new robot tab action missing")
require(shell_cs, r'Dictionary<RobotWorkspaceControl, RobotTabState>', "independent robot workspace registry missing")
require(shell_cs, r'AddWorkspace\(bool select\)', "robot workspace creation missing")
require(shell_cs, r'RemoveWorkspaceAsync', "per-robot tab shutdown missing")
require(shell_cs, r'workspace\.ShutdownAsync\(\)', "closing a robot tab does not dispose that workspace")
require(main_cs, r'private readonly BleRobotClient _robot = new\(\);', "BLE client is not per robot workspace")
require(main_cs, r'DeviceList\.Visibility = workspaceHasAssignedRobot \? Visibility\.Collapsed',
        "connected workspace still exposes a second robot selector")
require(main_cs, r'private readonly NodesWindow _nodesWindow;', "UI state is not per robot workspace")
require(main_xaml, r'x:Name="NavigationColumn"', "left navigation is not inside each robot workspace")
require(main_xaml, r'x:Name="CurrentStateHeaderText"', "current robot state missing in header")
require(main_xaml, r'x:Name="ActiveErrorsPopup"', "active error popup missing")
require(shell_cs, r'Title = \$"LUBA Service Lab v', "application name/version is not moved to the native window title")
require(main_xaml, r'x:Name="ServerAccountPopup"', "official server-login panel missing")
require(main_xaml, r'x:Name="ServerStatusGlyph"', "compact cloud server status is missing")
require(main_xaml, r'x:Name="ActiveIssuesBadge"[^>]*Width="32"[^>]*Height="32"[^>]*CornerRadius="16"',
        "round unread notification badge is missing")
if "UnreadRobotNotificationDot" in main_xaml:
    raise SystemExit("FAIL: obsolete unread notification dot remains")
require(main_cs, r'WorkspaceUnreadErrors => _unreadRobotNotifications',
        "workspace unread counter still tracks active problems instead of unread notifications")
require(main_cs, r'_unreadRobotNotifications = 0;[\s\S]{0,260}UpdateActiveErrorsHeader\(\);[\s\S]{0,160}ActiveErrorsPopup\.IsOpen = true',
        "opening notifications does not mark current notifications as read")
require(main_xaml, r'x:Name="NavigationScrollViewer"[^>]*VerticalScrollBarVisibility="Auto"',
        "left workspace navigation is not vertically scrollable")
require(main_xaml, r'<RowDefinition Height="82"\s*/>', "expanded fixed-height robot status row missing")
require(main_xaml, r'Height="74"', "expanded robot status panel height missing")
require(main_xaml, r'<Grid Height="60" VerticalAlignment="Center">',
        "robot status content is not tall enough for enlarged signal indicators")
require(app_xaml, r'<Style TargetType="ScrollBar">', "dark compact scrollbar styling missing")
require(main_xaml, r'x:Name="WifiHeaderIcon"', "live Wi-Fi header indication missing")
require(main_xaml, r'x:Name="CellularHeaderIcon"', "live 4G header indication missing")
require(main_xaml, r'x:Name="MainRobotStateText"', "decoded robot state is not in the main panel")
require(main_xaml, r'x:Name="HeaderSignalPanel"', "large active-robot signal panel missing")
require(main_xaml, r'x:Name="ActiveIssuesBadge"', "active notification badge missing")
require(shell_cs, r'DetailRow\.Visibility = selected \? Visibility\.Collapsed', "active robot tab does not collapse mini-status row")
require(shell_cs, r'CreateWorkspaceServiceTooltipContent', "robot-tab service/warranty hover popup missing")
if "HeaderLora" in main_xaml or "LoRaStatus" in main_xaml:
    raise SystemExit("FAIL: obsolete LoRa header indication remains")

require(nodes_xaml, r'Header="GNSS AGC"', "compact live AGCL card missing")
require(nodes_xaml, r'x:Name="ExportRobotArchiveButton"', "full robot-archive export button missing")
require(nodes_xaml, r'x:Name="AiProgressPanel"', "archive packaging progress panel missing")
require(nodes_xaml, r'x:Name="AiStageText"', "archive packaging stage label missing")
require(nodes_xaml, r'x:Name="AiProgressPercentText"', "archive packaging percent label missing")
require(nodes_xaml, r'x:Name="AiProgressDetailText"', "archive packaging progress detail missing")
require(nodes_xaml, r'ПОДГОТОВИТЬ ZIP &lt;512 MB', "one-click compact upload button missing")
if "AnalyzeArchiveWithAiButton" in nodes_xaml or "ОТКРЫТЬ НОВЫЙ CHATGPT" in nodes_xaml:
    raise SystemExit("FAIL: obsolete existing-file chooser / external launcher is still visible")
require(nodes_cs, r'ChatGptMainLogsPackagingService', "upload archive packager missing")
require(nodes_cs, r'PrepareUploadArchiveAsync', "compact upload workflow missing")
if "OpenChatGpt" in nodes_cs or "Clipboard.SetText" in nodes_cs or "RevealFileInExplorer" in nodes_cs:
    raise SystemExit("FAIL: archive workflow still launches external UI or writes to clipboard")
require(main_cs, r'DownloadRobotArchiveForAiAsync', "no-dialog robot archive staging path missing")
require(main_cs, r'Upload Archive", "incoming"', "robot archive is not staged in app-local storage")
require(main_cs, r'ExportRobotArchiveWithFolderChoiceAsync', "separate full-archive folder picker missing")
require(main_cs, r'_activeAiArchiveProgress', "archive download progress bridge missing")

require(nodes_xaml, r'controls:TelemetryProgressBar x:Name="AgcL1Bar"', "reliable AGCL progress bar missing")
require(nodes_xaml, r'controls:TelemetryProgressBar x:Name="MonitorSchemeAgcL1Bar"', "Field Monitor reliable AGCL bar missing")
require(nodes_xaml, r'Content="↻"', "round manual AGCL refresh button missing")
require(main_cs, r'nextAgc = now\.AddSeconds\(20\)', "responsive AGCL burst interval missing")
require(ble, r'const int attempts = 32[\s\S]*?Task\.Delay\(120, cancellationToken\)',
        "high-frequency AGCL burst is missing")
if not (re.search(r'(?s)CreateAgcRequest.*?agc_req_.*?MessageTypePdtInfoRequest', protocol) and
        (re.search(r'\.Varint\(2, 60\)', protocol) or "PdtFirmwareRegistry.RoverAgc.TypeCommand" in protocol)):
    raise SystemExit("FAIL: exact asynchronous PDT_INFO_REQ / RTK_AGC request missing")
require(decoder, r'(?s)ProtoReader\.Find\(response, 3\).*?field\.Number == 1.*?dataMessages',
        "exact PdtInfoRsp/PdtItem.dataMsg AGCL parsing missing")

require(nodes_xaml, r'ElementName=RobotGnssSignalText', "Field Monitor does not reuse RTK Test robot GNSS readout")
require(nodes_xaml, r'ElementName=BaseGnssSignalText', "Field Monitor does not reuse RTK Test base GNSS readout")
require(nodes_xaml, r'ElementName=RtkLinkSignalText', "Field Monitor does not reuse RTK Test link readout")
require(nodes_cs, r'public void MarkPositioningTelemetryStale\(\)', "stale RTK/GNSS clearing hook missing")
require(main_cs, r'_nodesWindow\.MarkPositioningTelemetryStale\(\)', "connection watchdog does not clear stale RTK/GNSS readouts")

require(nodes_xaml, r'x:Name="ErrorNodeBarsItems"', "dynamic error-node graph missing")
require(nodes_xaml, r'x:Name="ErrorTopItems"', "dynamic error top missing")
require(nodes_xaml, r'x:Name="RobotErrorTimeline"', "lightweight error timeline missing")
require(nodes_cs, r'ErrorTimelinePoint', "error timeline snapshot preparation missing")
require(nodes_xaml, r'x:Name="RobotErrorHistoryGrid"', "full error list missing")
require(nodes_cs, r'ErrorNodeBarsItems_SelectionChanged', "error-node selection does not filter details")
require(nodes_cs, r'PrepareErrorHistory\(history, token\)', "error summaries are not prepared in background")
require(nodes_cs, r'ErrorPageSize\s*=\s*500', "error table pagination missing")
require(nodes_cs, r'Task\.Delay\(140, token\)', "incoming error-history updates are not coalesced")
require(main_cs, r'(?s)MergeErrorHistoryAsync.*?Task\.Run\(\(\) => _errorHistoryStore\.Merge',
        "error-history file merge is still performed on the UI thread")
if "UpdateLayout(" in nodes_cs or "Диагностические цепочки" in nodes_xaml:
    raise SystemExit("FAIL: blocking error layout or diagnostic chains remain")

for field in ("Device Name", "Device SN", "Product Model Name", "Device Version", "Region Spec",
              "Гарантия · Start Date", "Гарантия · End Date",
              "Гарантия · Количество дней осталось до конца", "Гарантия · Статус"):
    if field not in open_api:
        raise SystemExit(f"FAIL: remote profile field missing: {field}")
require(open_api, r'ToString\("dd\.MM\.yyyy"\)', "remote warranty dates still include time")
require(main_cs, r'(?s)if \(_mammotionService\.IsAuthenticated\).*?OpenRemoteRobotWindow\(\)',
        "authenticated server button does not open remote Device Name lookup")
require(remote_xaml, r'Content="Скопировать"', "remote robot copy buttons missing")
require(remote_cs, r'BuildRows', "remote robot warranty/copy row mapping missing")
require(remote_cs, r'Brushes\.LightGreen', "active remote warranty colour missing")
require(remote_cs, r'Brushes\.IndianRed', "expired remote warranty colour missing")
require(pdt_registry, r'"wheels", 24', "firmware PDT wheel ID missing")
require(pdt_registry, r'"cutting", 25', "firmware PDT cutting ID missing")
require(pdt_registry, r'"station_temperature", 68', "firmware PDT station temperature ID missing")
require(pdt_registry, r'"chassis_angle", 92', "firmware PDT chassis angle ID missing")
require(pdt_registry, r'ManualReadOnlyProbes', "manual firmware read-only probe registry missing")
require(protocol, r'CreateFirmwarePdtProbeRequest', "firmware PDT probe request factory missing")
require(ble, r'RequestFirmwarePdtProbeAsync', "BLE firmware PDT probe entry point missing")
for name in ("FirmwareWheelDetailsText", "FirmwareCuttingDetailsText", "FirmwareLiftDetailsText",
             "FirmwareBmsDetailsText", "FirmwareRtkProbeText", "FirmwareRainText", "FirmwareTiltText",
             "FirmwareStationIrText", "FirmwareChargerCircuitText", "FirmwareChassisAngleText",
             "FirmwareChargingDetailsText", "StressFirmwareProbeText"):
    require(nodes_xaml, fr'x:Name="{name}"', f"firmware diagnostics UI missing: {name}")
require(nodes_cs, r'lfWMPhaseCur', "wheel phase-current diagnostics missing")
require(nodes_cs, r'lKMPhaseCur', "cutting phase-current diagnostics missing")
require(nodes_cs, r'lKMCur', "firmware-confirmed cutter MotorPhaseCurrent missing")
require(decoder, r'Alias\("lKMPhaseCur", "lKMCur"', "left cutter phase-current alias missing")
require(decoder, r'Alias\("rKMPhaseCur", "rKMCur"', "right cutter phase-current alias missing")
require(nodes_cs, r'RecordStressTelemetryFrame\(time, "charger_circuit"', "firmware charger probe is not recorded by Stress Test")
require(nodes_cs, r'StressFirmwareProbeText', "Stress Test firmware probe live card is not wired")
require(decoder, r'Alias\("chem_id"', "BMS ChemID alias missing")
require(decoder, r'Alias\("afe_voltage"', "BMS AFE voltage alias missing")
require(decoder, r'Alias\("cfet"', "BMS CFET alias missing")

direct_address = ble.find("FromBluetoothAddressAsync")
full_scan = ble.find("DeviceInformation.FindAllAsync")
if direct_address < 0 or full_scan < 0 or direct_address > full_scan:
    raise SystemExit("FAIL: first BLE connection does not try cached Bluetooth address first")
require(main_xaml, r'(?s)<Grid Visibility="Collapsed">.*?x:Name="ProfileHeaderText"',
        "internal profile must remain hidden")
require(main_cs, r"BlePollingProfile", "adaptive BLE polling profiles are not wired")
require(main_cs, r"_bleWorkload\.CurrentMode", "LIVE/SERVICE/ARCHIVE mode selection is missing")
require(main_cs, r"UpdateCurrentStateHeader", "evidence-based current state missing")
require(nodes_xaml, r'x:Name="ComplexTestsTab"', "complex diagnostics section missing")
require(nodes_xaml, r'StartComplexScenarioButton_Click', "complex tests are not executable scenarios")
require(nodes_xaml, r'x:Name="ComplexScenarioStepsGrid"', "complex test step protocol missing")
require(main_cs, r"RunCuttingComplexScenarioAsync", "automatic cutting scenario missing")
require(main_cs, r"RunWheelComplexScenarioAsync", "automatic wheel scenario missing")
require(main_cs, r"RunLiftCycleComplexScenarioAsync", "cyclic lift complex scenario missing")
require(main_cs, r"WaitForLiftTargetAsync", "closed-loop lift target confirmation missing")
require(main_cs, r"SafeStopComplexActuatorsAsync", "complex scenario safe stop missing")
require(main_cs, r"_robot\.ReturnToDockAfterServiceUndockAsync",
        "parking must send one-shot OEM RETURN after its own undock, even when service READ ONLY is latched")
require(ble, r"_serviceUndockCommandAt", "parking return must be restricted to the same recent BLE undock")
require(main_cs, r"exitMotion\.EstimatedMeters < request\.ParkingExitDistanceMeters", "parking exit must reach its measured distance")
require(main_cs, r"_lastBmsSampleAt > undockRequestedAt", "first-cycle undock must be confirmed by fresh BMS RX")
require(main_cs, r"!HasDockEvidenceAfter\(undockRequestedAt\)", "parking return must reject fresh dock evidence after exit")
require(main_cs, r"ParkingDockEvidence\.ObservedReturningAfter", "PARK return must use verified fresh status 14")
require(main_cs, r"AttemptAutomaticReconnectAsync", "automatic BLE reconnect missing")
require(main_cs, r"Watchdog: active telemetry silent", "active BLE takeover watchdog missing")
require(main_cs, r"Watchdog: transport silent", "idle BLE recovery escalation missing")
require(main_cs, r"TelemetryStaleReconnectSeconds\s*=\s*8", "active-mode telemetry watchdog must retain 8 s limit")
require(main_cs, r"IdleTransportStaleReconnectSeconds\s*=\s*30", "idle transport silence limit missing")
require(main_cs, r"IdleBleLossGraceSeconds\s*=\s*3", "idle BLE disconnect grace missing")
require(main_cs, r"connected && critical && age is", "active watchdog must retain decoded RX evidence")
require(main_cs, r"TickIdleBleSupervisor\(now\)", "shared idle BLE supervisor missing")
require(main_cs, r"IdleHeartbeatSeconds\s*=\s*10", "idle heartbeat interval missing")
require(main_cs, r"_idleProbesWithoutRx >= 2", "FF02 re-arm requires two no-RX probes")
require(main_cs, r"IdleFf02VerifySeconds\s*=\s*8", "FF02 repair must be verified by actual RX")
require(main_cs, r"var rawAt = _robot.LastRawFrameAt", "idle recovery must use RAW arrival")
require(main_cs, r"!BleSafetyCritical && !_prioritySystemDiagnosticPending", "idle recovery must not interfere with active safety and priority diagnostics")
require(ble, r"TryIdleLinkMaintenanceAsync", "shared low-priority BLE maintenance missing")
require(ble, r"WriteClientCharacteristicConfigurationDescriptorAsync\(descriptor\)\s*\.AsTask\(limit.Token\)", "FF02 CCCD re-arm must be bounded")
require(ble, r"BLE KEEP-ALIVE · 130/46", "read-only battery heartbeat missing")
require(ble, r"Volatile.Write\(ref _discoveryRxWindowActive, 1\)", "Discovery must use shared supervisor")
require(main_cs, r"BeginAutomaticReconnect\(true,\s*\$\"Watchdog:", "watchdog must still force reset stale GATT")
require(ble, r"Interlocked\.Exchange\(ref _lastRawFrameUtcTicks, receivedAt\.UtcDateTime\.Ticks\)", "raw FF02 transport freshness missing")
require(main_cs, r"item\.Kind\.StartsWith\(\"RX\"", "connection freshness still counts outgoing packets")
require(main_cs, r"ForceReconnectAsync", "stale GATT transport is not force-reset")
if re.search(r'_errorsWindow\.ShowAndActivate', main_cs):
    raise SystemExit("FAIL: robot errors still open a separate window")
require(main_cs, r'AddRobotNotification', "robot-origin notification history missing")
require(main_xaml, r'x:Name="RobotNotificationToastPopup"', "robot notification toast missing")
require(main_cs, r'QueueRobotNotificationToast', "robot notification toast queue missing")
require(main_cs, r'Assembly\.GetName\(\)\.Version', "header version is hardcoded")
if re.search(r'new\s+ToolTip\s*\{', main_cs):
    raise SystemExit("FAIL: ToolTip is ambiguous while WinForms compatibility is enabled")
require(open_api, r'https://api-ex-user\.cloud-cn\.mammotion\.com', "service login endpoint missing")
require(open_api, r'/aftersale/repair-tools/device/warranty', "service warranty endpoint missing")
require(open_api, r'grant_type.*password', "service password grant missing")
require(nodes_xaml, r'x:Name="CompleteChargingSessionButton"', "manual charging-session finish missing")
require(nodes_xaml, r'x:Name="CompleteChargingSessionButton"[^>]+IsEnabled="False"',
        "charging session finish is active before current confirmation")
require(decoder, r"ActiveErrors", "live active error channel missing")
require(decoder, r"codeIndex < 2", "unknown error records without timestamps are discarded")
require(decoder, r"lidar_health_reply", "LUBA 3 short LiDAR acknowledgement is discarded")
require(decoder, r"celltemperature_0", "LUBA 3 detailed battery temperature aliases missing")
require(ble, r"Полевое чтение подробного BMS без включения PDT",
        "read-only detailed BMS request for an active robot missing")
require(ble, r"(?s)targetedModes.*?BluetoothCacheMode\.Cached.*?BluetoothCacheMode\.Uncached",
        "fast cached-first GATT discovery missing")
require(ble, r"outerAttempt <= 2", "fast two-pass reconnect budget missing")
require(nodes_xaml, r'x:Name="DischargeCuttingChart"',
        "dedicated discharge cutting track missing")
require(nodes_xaml, r'<UniformGrid Grid.Row="3" Columns="6"',
        "discharge metrics are not arranged as six matching cards")
require(nodes_xaml, r'<UniformGrid Columns="6"',
        "charging metrics are not arranged as six matching cards")
require(nodes_xaml, r'x:Name="ChargingDurationText"', "charging time card missing")
require(nodes_xaml, r'x:Name="DischargeTimeDetailText"', "discharge time details missing")
require(nodes_xaml, r'x:Name="DischargePowerDetailText"', "separate discharge power card missing")
require(nodes_cs, r'ChargingEnergyCardText\.Text = .*record\.EstimatedFullCapacityText',
        "charging battery-capacity estimate missing")
require(nodes_cs, r'AddChargingCapacityPoint', "charging Ah/Wh capacity chart missing")
require(charging_model, r'TimeWeightedAverage', "time-weighted battery averages missing")
require(nodes_xaml, r'x:Name="ChargingCapacityAhHistoryChart"', "charging Ah capacity history chart missing")
require(nodes_xaml, r'x:Name="ChargingEnergyWhHistoryChart"', "charging Wh energy history chart missing")
require(nodes_xaml, r'x:Name="ChargingEstimatedAhBar"', "live Ah estimate bar missing")
require(nodes_xaml, r'x:Name="ChargingEstimatedWhBar"', "live Wh estimate bar missing")
require(nodes_xaml, r'Расчётный факт', "calculated live battery value is not labelled")
require(nodes_xaml, r'x:Name="MonitorSchemeWheelLfText"', "field-monitor robot scheme missing")
require(nodes_xaml, r'x:Name="MonitorSchemeWheelLfGauge"', "discharge-style field robot scheme missing")
require(nodes_xaml, r'Visibility="Collapsed" Height="0"', "duplicate field-monitor cards remain visible")
for schematic_field in ("MonitorSchemeBatteryTemperatureText", "MonitorSchemeBqTemperatureText",
                        "MonitorSchemeMosTemperatureText", "MonitorSchemeStationTemperatureText",
                        "MonitorSchemeLiftText", "MonitorSchemeSatellitesText", "MonitorSchemeAgcText",
                        "MonitorSchemeNetworkText"):
    require(nodes_xaml, fr'x:Name="{schematic_field}"', f"expanded schematic field missing: {schematic_field}")
require(nodes_cs, r'SetMonitorSchemeNetworkReadout', "Wi-Fi/4G values are not wired to the schematic")
require(nodes_cs, r'SetMonitorSchemePositionReadout', "independently coloured positioning is not wired")
require(nodes_xaml, r'x:Name="MonitorWheelRfSpeedText"', "RF/LF/RR/LR monitor table missing")
require(nodes_xaml, r'x:Name="MonitorCutterLeftTemperatureText"', "cutter monitor table temperature missing")
require(nodes_xaml, r'x:Name="MonitorWheelDetailChart"', "per-wheel field chart missing")
require(nodes_xaml, r'x:Name="MonitorCuttingDetailChart"', "per-cutter field chart missing")
require(nodes_xaml, r'x:Name="PositioningStateChart"', "RTK/VIO/INS graph missing")
require(nodes_xaml, r'x:Name="PositioningSatelliteChart"', "satellite graph missing")
require(nodes_xaml, r'x:Name="PositioningLidarChart"', "conditional LiDAR graph missing")
require(nodes_xaml, r'x:Name="GnssAgcDiagnosticText"', "GNSS AGC guided diagnostic card missing")
require(nodes_xaml, r'x:Name="ImuDiagnosticText"', "IMU guided diagnostic card missing")
require(ble, r"RunGuidedDiagnosticAsync", "guided diagnostic execution missing")
require(protocol, r'CreateAgcRequest', "asynchronous PDT RTK AGC request missing")
require(nodes_cs, r'value / 5d', "LUBA 3 electrical RPM normalization missing")
require(nodes_cs, r'"rfWMSpe", "rbWMSpe"', "LUBA 3 mirrored right-wheel normalization missing")
require(nodes_cs, r'raw_current"\] = rawCurrent', "signed raw BMS current missing")
require(nodes_cs, r'RobotStateCharts', "synchronized robot-state bands missing")
if re.search(r'257\s*=>\s*"OK"', nodes_cs):
    raise SystemExit("FAIL: composite VIO value 257 must not be presented as confirmed OK")
require(nodes_cs, r'(?s)0 => "НЕТ СИГНАЛА".*?1 => "ИНИЦИАЛИЗАЦИЯ".*?2 => "НОРМА".*?3 => "ПЛОХОЙ СИГНАЛ"',
        "confirmed VIO quality names missing")
require(main_cs, r'while \(!cancellationToken\.IsCancellationRequested && _connectedDevice is not null\)',
        "automatic BLE reconnect still has a fixed retry limit")
require(main_cs, r'RefreshMatchingServerRobotAsync',
        "server robot data is not refreshed on BLE connection")
require(open_api, r'DeviceNamesMatch\(returnedName, deviceName\)',
        "service response is not guarded by exact BLE robot name")
require(open_api, r'FindFirstText\(roots, "productModelName"',
        "human-readable productModelName is not preferred")
require(decoder, r'TotalMileageMeters = Int\(maintain, 1\)',
        "maintenance mileage is not decoded")
require(nodes_cs, r'goodSatellites = satelliteValues\.Length > 0.*?All\(value => value >= 20\)',
        "20-satellite colour threshold missing")
require(nodes_cs, r'(?s)"R", "gnss_r".*?"BL1", "gnss_bl1".*?"BL2", "gnss_bl2".*?"CL1", "gnss_cl1".*?"CL2", "gnss_cl2"',
        "GNSS Antenna R/BL1/BL2/CL1/CL2 mapping missing")
require(credential_store, r'(?s)CryptProtectData.*?CryptUnprotectData',
        "Windows-user encrypted service credential storage missing")
require(main_cs, r'(?s)RobotWorkspaceControl_Loaded.*?ConnectServerAsync', "automatic server login on workspace startup missing")
require(nodes_cs, r'(?s)_chargingSuppressedByDischarge.*?_dischargeRecording',
        "charging/discharging mutual exclusion missing")
require(main_cs, r'ClearDisconnectedTelemetryUi', "disconnect telemetry reset missing")
require(nodes_cs, r'NamedControls<RealtimeChart>', "hosted charts are not cleared independently of visual parent")
require(open_api, r'FindText\(root, "access_token", "accessToken", "token"\)',
        "nested service token response support missing")
require(open_api, r'mammotion-service-errors\.log', "safe service diagnostic log missing")
require(nodes_xaml, r'x:Name="SystemMonitorTab"', "real-time electronics section missing")
require(nodes_xaml, r'x:Name="ConnectionChecksSummaryText"', "13-item connection summary missing")
for connection_name in ("CheckLoraText", "CheckBmsText", "CheckRtkText",
                        "CheckLeftMotorText", "CheckRightMotorText", "CheckAs5600Text"):
    require(nodes_xaml, rf'x:Name="{connection_name}"', f"connection item {connection_name} missing")
if 'x:Name="SystemCpuText"' in nodes_xaml or 'x:Name="SystemMemoryText"' in nodes_xaml:
    raise SystemExit("FAIL: duplicate CPU / memory card is still present")
require(nodes_xaml, r'x:Name="ErrorSearchBox"', "embedded error filters missing")
require(main_cs, r'SystemMonitoringLoopAsync', "automatic MCU/IMU/GNSS monitoring missing")
require(nodes_cs, r'EvaluateUnexpectedStop', "abnormal work-stop detector missing")
require(nodes_xaml, r'x:Name="LidarTestTab"[^>]+Visibility="Collapsed"',
        "separate LiDAR section is still visible")
require(ble, r'l5 is >= 0 and <= 70', "MamoSuite rover_agc limit 0..70 is missing")
require(nodes_xaml, r'ToolTip="Обновить AGCL сейчас"', "manual circular AGCL refresh button missing")
require(ble, r'SendAgcBurstAndWaitAsync[\s\S]*?CreateGuidedDiagnosticRequest\(GuidedDiagnosticKind\.GnssAgc',
        "direct MamoSuite rover_agc burst is missing")
if not (re.search(r'GuidedDiagnosticKind\.GnssAgc[\s\S]*?CreateWrappedMessageBusRequest\(130, 60', protocol) or
        ("GuidedDiagnosticKind.GnssAgc" in protocol and "PdtFirmwareRegistry.RoverAgc.TypeCommand" in protocol)):
    raise SystemExit("FAIL: direct MamoSuite rover_agc command is missing")
require(protocol, r'CreatePdtMessageBusModeRequest', "legacy MamoSuite PDT message-bus fallback is missing")
require(main_cs, r'RequestFastTelemetryPollAsync\(cancellationToken, profile\.LightweightMotorCycle',
        "lightweight LUBA Mini telemetry rotation missing")
if 'RefreshErrorHistoryAsync(false)' in main_cs:
    raise SystemExit("FAIL: persistent error history still starts during first BLE connection")
require(decoder, r'type\.Value\.Varint == 252',
        "BMS PDT responses are not excluded before AGCL decoding")
require(decoder, r'sessionId\.StartsWith\("agc_req_"',
        "AGCL decoder does not verify its request session")
require(decoder, r'RtkDistributionStatus', "RTK distribution status / satellite fields missing")
require(main_cs, r'RobotNotificationReceived', "robot push notifications are not connected to the header")
require(nodes_xaml, r'ErrorNodeBarsItems_SelectionChanged', "interactive error-node chart missing")
if 'ErrorChainsItems' in nodes_xaml:
    raise SystemExit("FAIL: diagnostic chains must be removed")
require(nodes_cs, r'_lastAgcUpdatedAt', "last valid AGCL values are not retained")
require(decoder, r'ProtoReader\.Find\(report, 9\)', "VIO report category is still ignored")
require(decoder, r'InsStatus', "independent INS status decoding missing")
require(chart, r'IsTemperatureSeries\(definition\)\) return 5\.0',
        "minor temperature changes can still be marked as red peaks")
require(nodes_xaml, r'x:Name="TemporaryLoraSwitchCheckBox"', "temporary RTK LoRa workflow missing")
require(nodes_cs, r'(?s)MediaColor\.FromRgb\(69, 212, 157\).*?ChargingCurrentBolt\.Foreground.*?SetPulsing\(ChargingCurrentBolt',
        "charging-current bolt is not green and pulsing",)
require(nodes_xaml, r'(?s)<TabItem x:Name="DischargeTestTab".*?<ScrollViewer[^>]+VerticalScrollBarVisibility="Auto"',
        "complete discharge page is not scrollable")
require(nodes_xaml, r'(?s)<TabItem x:Name="WheelTestTab".*?x:Name="WheelForwardButton"',
        "wheel test start controls missing")
require(nodes_xaml, r'x:Name="RobotWheelLfGauge"[^>]+Kind="Wheel"',
        "discharge view does not reuse wheel animation")
require(nodes_xaml, r'x:Name="RobotLeftCutterGauge"[^>]+Kind="Cutter"',
        "discharge view does not reuse cutter animation")
require(nodes_cs, r'trackLabel: "Токи колёс"', "wheel chart track title missing")
require(nodes_cs, r'trackLabel: "Обороты ножей"', "cutter chart track title missing")
require(nodes_cs, r'_chargingCandidateSamples >= 3', "stable charging-current confirmation missing")
require(nodes_xaml, r'x:Name="LiftHeightSlider"[^>]+Minimum="25"[^>]+Maximum="70"[^>]+ValueChanged="LiftHeightSlider_ValueChanged"',
        "internal automatic 25–70 mm lift target missing")
if re.search(r'<Border\b[^>]*\bFontFamily=', nodes_xaml):
    raise SystemExit("FAIL: Border cannot declare FontFamily; use inherited TextElement styling")
require(nodes_xaml, r'x:Name="LiftUpArrow".*?Text="↑  ВВЕРХ"', "lift upward direction animation missing")
require(nodes_xaml, r'x:Name="LiftDownArrow".*?Text="↓  ВНИЗ"', "lift downward direction animation missing")
require(nodes_cs, r'QueueLiftHeightCommand', "debounced automatic lift command missing")
require(nodes_cs, r'new TestConfirmationDialog', "complex-test confirmation dialog is not used")
require(nodes_cs, r'TryOpenComplexTestWindow', "guarded complex-test window opening missing")
require(nodes_cs, r'RestoreComplexTestWindow', "existing complex-test window restore missing")
require(nodes_cs, r'SaveComplexTestError', "complex-test runtime error log missing")
require(nodes_cs, r'window\.Activate\(\)', "complex-test window is not brought to foreground")
require(complex_window_xaml, r'WindowState="Maximized"', "complex-test window is not maximized")
require(app_xaml, r'ShutdownMode="OnExplicitShutdown"', "explicit WPF shutdown mode missing")
require(main_cs, r'ShutdownResourcesAsync\(\)\.WaitAsync', "bounded shutdown cleanup missing")
require(confirmation_dialog, r'Content="НАЧАТЬ ТЕСТ"', "complex-test explicit start action missing")
require(confirmation_dialog, r'Content="ОТМЕНА"', "complex-test cancel action missing")
require(nodes_xaml, r'History зарядных сессий только этого робота|История зарядных сессий только этого робота',
        "per-robot charging history section missing")
require(nodes_xaml, r'Подъёмный механизм — единая временная шкала',
        "unified lift diagnostics chart missing")
require(decoder, r'bq_temperature', "BQ temperature normalization missing")
require(decoder, r'mos_temperature', "MOS temperature normalization missing")
require(complex_window, r"TimeTickSeconds\s*=\s*10", "10-second complex-test scale missing")
require(complex_window, r"Заданная высота", "lift target/actual chart missing")
require(complex_window, r"using WpfBinding = System\.Windows\.Data\.Binding;",
        "ComplexTestWindow WPF Binding alias missing")
require(complex_window, r"new WpfBinding\(property\)",
        "dynamic complex-test columns use ambiguous Binding")
require(complex_window, r"InitializationException", "complex-test initialization failure guard missing")
require(gauge, r"TelemetryGaugeKind", "shared animated telemetry visual missing")
require(gauge, r"using MediaColor = System\.Windows\.Media\.Color;",
        "TelemetryGauge WPF Color alias missing")
require(gauge, r"using WpfPen = System\.Windows\.Media\.Pen;",
        "TelemetryGauge WPF Pen alias missing")
require(gauge, r"using WpfPoint = System\.Windows\.Point;",
        "TelemetryGauge WPF Point alias missing")
require(gauge, r'Geometry\.Parse\([^\n]+\)\.Clone\(\)',
        "voltage gauge still mutates a frozen parsed Geometry")
require(gauge, r'for \(var index = 0; index < 6; index\+\+\)',
        "rotating cutter-disc visual missing")
require(gauge, r'lucide\.dev/icons/thermometer', "licensed temperature icon attribution missing")

for forbidden, message in (
    ("Схема позиционирования", "positioning scheme was not removed"),
    ("НАВИГАЦИЯ / LiDAR", "separate navigation/LiDAR row was not removed"),
    ("Исполнительные системы — колёса, ножи и механизм подъёма", "actuator graph was not removed"),
    ("Оценка батареи по текущему сеансу · графики пересчитываются", "obsolete live-chart caption remains"),
):
    if forbidden in nodes_xaml:
        raise SystemExit(f"FAIL: {message}")


require(main_cs, r'(?s)IsAckOnlyTelemetry\(telemetry\).*?pending\.Snapshot',
        "telemetry coalescer does not preserve rich samples over trailing ACKs")
require(main_cs, r'TELEMETRY UI LIVE',
        "live telemetry decoder-to-UI evidence marker missing")
require(main_cs, r'TELEMETRY APPLY ERROR',
        "per-stream telemetry UI error isolation marker missing")
require(nodes_cs, r'snapshot\.Node is "wheel" or "cutting" or "lift"',
        "core motor/lift ACK-only defensive guard missing")
require(nodes_cs, r'key\.Equals\("reply_received"',
        "ACK-only reply_received filter missing")

# v0.44 passive Electronics self-check regression guardrails.
for name in ("CheckLeftCutterDot", "CheckLeftCutterText",
             "CheckRightCutterDot", "CheckRightCutterText", "MotorSelfCheckSummaryText"):
    require(nodes_xaml, fr'x:Name="{name}"', f"electronics self-check UI missing {name}")
require(nodes_cs, r"RefreshMotorSelfChecks\(DateTimeOffset now\)",
        "timestamped passive motor self-check evaluator missing")
require(nodes_cs, r"nativeSelfCheck == 26", "native wheel fault 26 not connected")
require(nodes_cs, r"nativeSelfCheck == 27", "native cutter fault 27 not connected")
require(nodes_cs, r"nativeSelfCheck == 10", "native self-check recovery reset missing")
require(nodes_cs, r'case "wheel_extended":[\s\S]*?_lastWheelExtendedTelemetryAt',
        "unvalidated extended wheel report is not timestamped on actual RX")
require(nodes_cs, r'case "cutting_extended":[\s\S]*?_lastCutterExtendedTelemetryAt',
        "unvalidated extended cutter report is not timestamped on actual RX")
require(nodes_cs, r'\bOFFLINE\b', "network disconnected state still confused with hardware FAIL")
require(nodes_cs, r"_lastWheelNodeSamples\[prefix\] = time",
        "individual wheel sample freshness tracking is missing")
require(nodes_cs, r"_lastCutterNodeSamples\[prefix\] = time",
        "individual cutter sample freshness tracking is missing")
require(nodes_cs, r"if \(actualIrValues\) _lastStationIrProbeAt = time",
        "station IR status can be promoted from ACK-only response")
# v0.44 four independent wheel channels and archive/BMS UI.
for name in ("Lf", "Lb", "Rf", "Rb"):
    require(nodes_xaml, fr'x:Name="Check{name}WheelDot"',
            f"independent {name} wheel node missing")
    require(nodes_xaml, fr'x:Name="Check{name}WheelText"',
            f"independent {name} wheel status missing")
    require(nodes_cs, fr"WheelNode\(Check{name}WheelDot, Check{name}WheelText",
            f"independent {name} wheel not wired")
for name in ("AglxArchiveTab", "LoadAglxButton", "AglxSegmentBox",
             "AglxChartsPanel", "FirmwareBmsGroupedGrid", "FirmwareBmsSourceText"):
    require(nodes_xaml, fr'x:Name="{name}"', f"v0.44 diagnostic UI missing {name}")
require(nodes_cs, r"RefreshGroupedFirmwareBmsFields",
        "BMS 53 grouped RAW field display missing")
require(nodes_cs, r"LoadAglxButton_Click",
        "AGLX archive chart loading missing")
require(nodes_cs, r"NO LIVE BLE getter",
        "ARCHIVE MOS label lacks live transport caveat")

if "snapshot.Values.Count == 0 ? null : hasRightMotor" in nodes_cs:
    raise SystemExit("FAIL: missing right-wheel telemetry is still a hardware FAIL")


# Approved Service Control Dashboard: visual structure and confirmed RX data wiring.
dashboard = nodes_xaml.split("<!-- Approved service dashboard concept.", 1)[-1].split(
    'Header="Подробная техническая схема', 1)[0]
assert re.search(r'<Viewbox[^>]*Stretch="Uniform"[^>]*StretchDirection="Both"',
                 dashboard, re.S), (
    "Dashboard must scale with the viewport instead of clipping horizontally")
assert 'x:Name="ServiceDashboardViewbox"' in dashboard, "Dashboard viewport missing"
assert 'MaxWidth="1510" MaxHeight="738"' in dashboard, (
    "Dashboard 1080p enlargement must stay bounded to preserve the approved proportions")
assert 'Width="1410" Height="687"' in dashboard, "Dashboard composition geometry was changed unexpectedly"
assert '<UniformGrid Grid.Row="1" Columns="3"' in dashboard, (
    "Approved dashboard has exactly 3 top cards: power, battery, diagnostics")
for name in (
    "DashboardMonitorVoltageValueText", "DashboardMonitorCurrentValueText",
    "DashboardMonitorPowerValueText", "DashboardMonitorSocValueText",
    "DashboardBatteryBar", "DashboardPowerChart",
    "DashboardMonitorPositionRtkText", "DashboardMonitorPositionVioText",
    "DashboardDriveSummaryText", "DashboardMonitorHealthText",
    "DashboardRecentEventsList", "DashboardMonitorSchemeLiftText",
    "DashboardTempBatteryBar", "DashboardTempBqBar",
    "DashboardTempMosBar", "DashboardTempStationBar",
    "DashboardWheel1Gauge", "DashboardWheel2Gauge",
    "DashboardWheel3Gauge", "DashboardWheel4Gauge",
    "DashboardCutter1Gauge", "DashboardCutter2Gauge",
    "DashboardMonitorSchemeLidarText",
):
    require(dashboard, fr'x:Name="{name}"', f"Dashboard live control {name} missing")
for name in ("Lf", "Rf", "Lr", "Rr"):
    require(dashboard, fr'x:Name="DashboardWheel{name}RxDot"',
            f"Wheel {name} RX freshness light missing")
require(nodes_cs, r"RefreshServiceDashboard\(now\)", "dashboard telemetry refresh disconnected")
require(nodes_cs, r"DashboardPowerChart.IsVisible", "removed voltage mini-chart must not collect invisible samples")
require(nodes_cs, r"DashboardBatteryBar.Value = levelAvailable", "dashboard SOC bar is not BMS-driven")
require(nodes_cs, r"TemperatureMeter\(DashboardTempStationBar", "station thermometer is not live")
require(nodes_cs, r"rxDot.ToolTip = anyFresh", "wheel RX dot lacks per-metric fresh/stale labelling")
require(nodes_cs, r"CaptureDashboardWheelFields\(normalizedWheelValues, time\)",
        "per-field wheel RX timestamps not captured")
require(nodes_cs, r"DashboardWheelFieldAt\(speedKey\)", "wheel speed lacks independent freshness")
for position in ("Lf", "Rf", "Lr", "Rr"):
    require(dashboard, fr'x:Name="DashboardRobot{position}StatusDot"',
            f"robot body {position} RX node missing")
    require(nodes_cs, fr"DashboardRobot{position}StatusDot.Fill = DashboardWheel{position}RxDot.Fill",
            f"robot body {position} RX node not wired")
require(nodes_cs, r'GaugeValue\(gauge, speed, DashboardWheelFieldAt\(key\)',
        "dashboard wheel animation not based on fresh motor speed RX")
require(nodes_cs, r'GaugeValue\(gauge, rpm, rpmAt, 3000, 100\)',
        "dashboard cutter animation not based on confirmed motor RPM")
require(nodes_cs, r'DashboardBmsFieldAt\("level"\)', "SOC freshness must track the actual BMS field")
require(nodes_cs, r'DashboardBmsFieldAt\("voltage"\)', "voltage freshness must track the actual BMS field")

require(nodes_cs, r"_dashboardBmsFieldRx\[field\] = time",
        "BMS partial frames may promote older measurement to live")
require(nodes_cs, r"currentBmsFields.TryGetValue\(\"voltage\"",
        "Dashboard voltage chart is fed from cached rather than actual RX")
require(nodes_cs, r"CaptureDashboardCutterFields\(snapshot.Values, time\)",
        "Cutter packet field-level timestamps are not captured")
require(nodes_cs, r"DashboardCutterFieldAt\(prefix \+ \"KMSpe\"\)",
        "Cutter RPM lacks its own freshness check")
require(nodes_cs, r"DashboardCutterFieldAt\(prefix \+ \"KMCur\"\)",
        "Cutter direct current lacks its own freshness check")
require(nodes_cs, r"var noValue = value.Split\('\\n'\).All\(MissingLine\)",
        "Partial RTK/network messages must preserve valid fields")
require(main_cs, r"SetDashboardNotifications\(_robotNotifications\)",
        "Robot notification timeline is not connected to actual history")
require(nodes_cs, r"public void SetDashboardNotifications\(IEnumerable<RobotErrorOccurrence>",
        "Dashboard cannot accept robot-originated errors")

# Original WPF concept: motion halos reflect active, fresh speed/RPM only.
for halo in ("WheelLf", "WheelRf", "WheelLr", "WheelRr", "CutterLeft", "CutterRight"):
    require(dashboard, fr'x:Name="Dashboard{halo}MotionHalo"',
            f"native concept motion halo {halo} missing")
    require(nodes_cs, fr'MotionHalo\(Dashboard{halo}MotionHalo',
            f"native concept motion halo {halo} not wired to telemetry")
require(nodes_cs, r"halo\.Tag is bool wasRunning && wasRunning == running",
        "motion animation restarts on each polling tick")
require(nodes_cs, r"halo\.Opacity = 0", "motion halo persists after stopped/stale RX")

concept_motion = (SRC / "NodesWindow.ConceptMotion.cs").read_text(encoding="utf-8")
for position in ("Lf", "Rf", "Lr", "Rr"):
    require(dashboard, fr'x:Name="DashboardWheel{position}Tread"',
            f"Wheel {position} native WPF treadmill overlay missing")
    require(concept_motion, fr'Wheel\("[a-z]{{2}}", DashboardWheel{position}Tread\)',
            f"Wheel {position} motion not connected to the RX source")
require(dashboard, r'x:Name="DashboardLiftRxDot"', "deck RX dot missing")
require(nodes_cs, r"RefreshConceptMotion\(now\)", "schematic motion refresh not wired")
require(concept_motion, r"DashboardWheelFieldAt\(field\)",
        "tire animation does not require per-wheel field timestamp")
require(concept_motion, r"Math\.Abs\(measured\) >= 0\.01",
        "tire would animate when motor is stopped")
require(concept_motion, r"now - measuredAt <= TimeSpan.FromSeconds\(12\)",
        "stale wheel speed would animate")
require(concept_motion, r"translation.BeginAnimation\(TranslateTransform.YProperty, null\)",
        "tire animation does not halt when hidden or stale")
require(concept_motion, r"DashboardLiftRxDot.Fill", "deck status dot not driven by actual RX")


# Interactive read-only 2D schematic inspector (no 3D engine or service commands).
schematic_inspector = (SRC / "NodesWindow.SchematicInspector.cs").read_text(encoding="utf-8")
for hotspot in ("WheelLf", "WheelRf", "WheelLr", "WheelRr",
                "CutterLeft", "CutterRight", "Bms", "Lift"):
    require(dashboard, fr'x:Name="DashboardInspect{hotspot}"[^>]+Click="DashboardInspectNode_Click"',
            f"{hotspot} schematic inspection target missing")
require(dashboard, r'x:Name="DashboardNodeInspectorPopup"', "schematic inspector popup absent")
require(dashboard, r'x:Name="DashboardNodeInspectorDetails"', "schematic inspector data panel absent")
require(schematic_inspector, r"DashboardInspectNode_Click", "schematic inspector handler missing")
require(schematic_inspector, r"DashboardWheelFieldAt\(speedKey\)",
        "wheel inspector does not use direct speed-field RX time")
require(schematic_inspector, r"DashboardCutterFieldAt\(primaryKey\)",
        "cutter inspector lacks per-field timestamp")
require(schematic_inspector, r"DashboardBmsFieldAt\(\"voltage\"\)",
        "BMS inspector lacks per-field RX timestamp")
require(schematic_inspector, r"now - rx.Value <= TimeSpan.FromSeconds\(ttlSeconds\)",
        "schematic inspector must distinguish LIVE and STALE")
require(nodes_cs, r"RefreshDashboardNodeInspector\(now\)",
        "inspector not refreshed from existing dashboard RX")
assert "SendCommand" not in schematic_inspector and "StartMotor" not in schematic_inspector, (
    "schematic inspector must not issue physical robot commands")

# Active manufacturer faults must not be inferred from old journal entries or RX.
schematic_faults = (SRC / "NodesWindow.SchematicFaults.cs").read_text(encoding="utf-8")
fault_locator = (SRC / "Models" / "SchematicFaultLocator.cs").read_text(encoding="utf-8")
workspace_cs = (SRC / "RobotWorkspaceControl.xaml.cs").read_text(encoding="utf-8")
for name in ("WheelLf", "WheelRf", "WheelLr", "WheelRr",
             "CutterLeft", "CutterRight", "Bms", "Lift"):
    require(dashboard, fr'x:Name="DashboardFault{name}"',
            f"missing fault outline for {name}")
    require(schematic_faults, fr'Marker\(DashboardFault{name},',
            f"missing active-error evidence for {name}")
require(dashboard, r'x:Name="DashboardFaultSummaryBadge"', "active fault overview absent")
require(schematic_faults, r'SetSchematicActiveRobotAlerts\(IEnumerable<RobotErrorOccurrence>',
        "read-only current-error receiver missing")
require(workspace_cs, r'SetSchematicActiveRobotAlerts\(locatedErrorCandidates\)',
        "fault overlay not fed by isolated active manufacturer errors")
require(workspace_cs, r'locatedErrorCandidates = _activeErrors',
        "active-error feed not derived from active error snapshot")
require(workspace_cs, r'entry.Source == "SYS_TOAPP_ERR_CODE" && entry.Code != 0',
        "generic status notification state could be mistaken for manufacturer motor code")
require(schematic_faults, r'NodeForCode\(entry.Code\)', "active code not localised conservatively")
require(schematic_faults, r'active > 0 \? Visibility.Visible : Visibility.Collapsed',
        "stale fault badges are never cleared")
require(schematic_inspector, r'ActiveFaultsForNode\(node\)',
        "inspector does not show active error evidence")
for code, node in ((111, "wheel:lf"), (131, "wheel:lb"),
                   (313, "cutter:l"), (323, "cutter:r"),
                   (2705, "bms"), (2741, "lift")):
    require(fault_locator, fr'{code}[^=]*=> "{re.escape(node)}"',
            f"explicit vendor code {code} not mapped correctly")
for ambiguous in (1028, 1202, 1005):
    assert not re.search(fr'\b{ambiguous}\s*(?:or|=>)', 
                         fault_locator.split("switch", 1)[1].split("//", 1)[0]), (
        f"generic error {ambiguous} must not be mapped to a specific component")
assert "SendCommand" not in schematic_faults and "StartMotor" not in schematic_faults, (
    "fault display must never issue commands to the robot")

# v0.61.18: the four wide motor cards are replaced with one large
# WPF schematic, source-bound callouts and separate robot-history counters.
node_centric = (SRC / "NodesWindow.NodeCentric.cs").read_text(encoding="utf-8")
require(dashboard, r'x:Name="DashboardNodeCentricCanvas" Width="1100" Height="390"',
        "large WPF node-centric schematic missing")
require(dashboard, r'x:Name="DashboardSchematicCanvas" Canvas.Left="381"',
        "physical robot drawing is not placed on enlarged canvas")
for name in ("Lf", "Rf", "Lr", "Rr", "CutterLeft", "CutterRight", "Bms", "Lift"):
    require(dashboard, fr'x:Name="NodeError{name}"',
            f"{name} active/history counter missing")
require(dashboard, r'x:Name="NodeBmsLiveText"', "BMS data not embedded in robot body")
require(dashboard, r'x:Name="DashboardMonitorSchemeLiftText"',
        "deck measurement missing from new schematic")
require(node_centric, r"QueueNodeCentricHistory\(RobotErrorHistorySnapshot history\)",
        "robot-specific historic source not connected")
require(nodes_cs, r"QueueNodeCentricHistory\(history\)",
        "saved and current robot histories must update the counters")
require(node_centric, r"Interlocked.Increment\(ref _nodeHistoryGeneration\)",
        "historical count tasks could cross robot identities")
require(node_centric, r"RawTimestamp is", "history occurrence deduplication missing")
require(node_centric, r"GroupBy\(item => item.Identity",
        "duplicate history fragments must not inflate counts")
require(node_centric, r"NodeBmsLiveText.Text", "embedded BMS has no live data")
require(schematic_inspector, r"HistoryForNode\(node\)",
        "popup does not include per-node historical events")
require(schematic_inspector, r"entry.Occurrences",
        "popup does not include occurrences per error code")
assert 'Grid.Column="0" Grid.Row="0" Style="{StaticResource ServiceDashboardCard}"' not in dashboard, (
    "old large wheel cards still occupy schematic space")

# Approved focused screen and actual Electronics → Connect Checking provenance.
require(dashboard, r'<RowDefinition Height="523"/><RowDefinition Height="0"/>',
        "lower card row must not use dashboard height")
require(dashboard, r'Grid.Row="3"[^>]*Visibility="Collapsed"',
        "original status/events/actions controls must be hidden, not deleted")
for panel in ("ПОЗИЦИОНИРОВАНИЕ", "ПРИВОДЫ", "ТЕМПЕРАТУРЫ"):
    require(dashboard, fr'Text="{panel}"|Text="[^"]*{panel}"',
            f"Compatibility readout for {panel} must remain, but hidden")
require(dashboard, r'x:Name="DashboardConnectRows"',
        "sensor/system dashboard must show actual Connect Checking row models")
require(nodes_cs, r'DashboardConnectRows.ItemsSource',
        "Connect Checking rows must be re-used without a second service poll")
require(dashboard, r'Text="{Binding DisplayHardwareStatus}"',
        "sensor status must come from frozen hardware diagnostics, not inferred RX")
require(dashboard, r'Text="{Binding HardwareTimeText}"',
        "Connect Checking rows must disclose last OEM result time")
require(dashboard, r'Text="{Binding HardwareRaw}"',
        "actual Connect Checking raw field must be visible, never invented")
require(dashboard, r'Click="RunConnectCheckingButton_Click"',
        "Connect Checking must be explicit rather than new automatic BLE requests")
require(dashboard, r'x:Name="DashboardPowerVoltageIcon"', "RX-only WPF power icon missing")
require(node_centric, r'DashboardPowerVoltageIcon.Tag',
        "power glyph animation must not restart for each telemetry packet")
require(dashboard, r'IsHitTestVisible="False"', "read-only schematic labels must not block node targets")
for n in ("DashboardWheel1Gauge", "DashboardWheel2Gauge",
          "DashboardWheel3Gauge", "DashboardWheel4Gauge",
          "DashboardCutter1Gauge", "DashboardCutter2Gauge"):
    require(dashboard, fr'x:Name="{n}"[^>]*Canvas.Left',
            f"{n} must be embedded directly into physical LUBA component")
require(dashboard, r'<ScrollViewer MaxHeight="245" VerticalScrollBarVisibility="Auto"',
        "inspector must scroll for long robot history")
require(nodes_cs, r'"♨ NO RX"', "absent cutter temp may not be fabricated")
require(node_centric, r'pill.BorderBrush = text.Foreground',
        "active and historical error badges need separate severity")
# Regressions: prioritise fast motor requests and eliminate slow PDT probes from
# the live graph loop. Slow factory PDT calls remain available on demand.
polling = (SRC / "RobotWorkspaceControl.xaml.cs").read_text(encoding="utf-8")
profile = (SRC / "Services" / "AdaptiveBleWorkload.cs").read_text(encoding="utf-8")
loop = polling.split("private async Task AutomaticPollingLoopAsync", 1)[1].split(
    "private async Task StopAutomaticPollingAsync", 1)[0]
assert loop.index("await _robot.RequestFastTelemetryPollAsync") < loop.index(
    "await _robot.RequestAutomaticDetailedBmsPollAsync"), (
    "motor samples must precede slow BMS transactions")
assert 'RequestFirmwarePdtProbeAsync("pdtinfo:7"' not in loop
assert 'RequestFirmwarePdtProbeAsync("pdtinfo:60"' not in loop
assert 'RequestFirmwarePdtProbeAsync("pdtinfo:4"' not in loop
require(profile, r'TimeSpan.FromMilliseconds\(mini \? 250 : 150\)',
        "bounded faster Mini/non-Mini live cadence must be preserved")
require(polling, r'var activelyMoving =\s*\(_lastCutterRpm is > 100',
        "background GNSS/IMU must not starve graphs during genuine motor motion")
require(polling, r'_lastCutterSampleAt is \{ \} cutterAt',
        "stale cutter RPM must never suppress periodic system checks")
require(polling, r'_lastWheelSampleAt is \{ \} wheelAt',
        "stale wheel speed must never suppress periodic system checks")
require(polling, r'if \(_highSpeedTelemetry \|\| activelyMoving\)',
        "active motor telemetry takes priority over periodic supplementary diagnostics")

assert 'Content="4/4 OK"' not in dashboard and 'Content="2/2 OK"' not in dashboard, (
    "Dashboard must not invent motor self-test PASS states")
require(main_xaml, r'x:Name="HeaderVoltageText"', "robot status strip voltage missing")
require(main_cs, r'HeaderVoltageText.Text = voltage', "robot status strip voltage not BMS-backed")

print("PASS: UI XML, multi-level charts, live state/errors and complex-test guardrails verified")
