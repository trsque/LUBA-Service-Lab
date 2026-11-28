using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using LubaLinkInspector.Models;
using LubaLinkInspector.Services;
using MessageBox = System.Windows.MessageBox;
using WpfButton = System.Windows.Controls.Button;

namespace LubaLinkInspector;

    // Ножи работают до ручной остановки; приоритетный StopCuttingMotorsImmediatelyAsync всегда доступен.
public partial class RobotWorkspaceControl : System.Windows.Controls.UserControl
{
    public event EventHandler? WorkspaceHeaderChanged;

    private Window OwnerWindow => Window.GetWindow(this) ?? System.Windows.Application.Current.MainWindow
        ?? throw new InvalidOperationException("Robot workspace is not attached to a window.");

    public string WorkspaceRobotName => _connectedDevice?.Name ?? "????? ?????";
    public string WorkspaceProductName => ProductNameHeaderText?.Text is { Length: > 0 } model && model != "-" ? model : string.Empty;
    public bool WorkspaceConnected => _robot.IsConnected;
    public ulong? WorkspaceDeviceAddress => _connectedDevice?.Address;
    public double? WorkspaceSoc => ResolveWorkspaceSoc();
    public string WorkspaceRtk => DescribeRtkStatus(_lastRtkStatus);
    public string WorkspaceRobotState => GetFriendlyRobotState().ToUpperInvariant();
    public bool? WorkspaceWifiConnected => _workspaceWifiConnected;
    public bool? WorkspaceCellularConnected => _workspaceCellularConnected;
    public bool? WorkspaceVioHealthy => _workspaceVioStatus is null ? null : _workspaceVioStatus == 2;
    public bool? WorkspaceLidarHealthy => _workspaceLidarHealthy;
    public bool? WorkspaceRtkHealthy => _lastRtkStatus is null ? null : _lastRtkStatus == 4;
    public int WorkspaceUnreadErrors => _unreadRobotNotifications;
    public bool WorkspaceBusy => _stressTestCancellation is not null || _complexScenarioCancellation is not null ||
                                 _cuttersStartedByApp || _wheelsStartedByApp || _liftCycleCancellation is not null ||
                                 _dischargeLiftTask is not null || _autoMapLoraChanged;

    public bool IsDemoMode { get; private set; }
    private readonly System.Windows.Threading.DispatcherTimer _demoTimer = new() { Interval = TimeSpan.FromMilliseconds(750) };
    private int _demoTick;
    private double _demoSoc = 72;

    public void ToggleDemoMode()
    {
        IsDemoMode = !IsDemoMode;
        if (!IsDemoMode) { _demoTimer.Stop(); return; }
        _demoTick = 0; _demoSoc = 72;
        _demoTimer.Tick -= DemoTimer_Tick;
        _demoTimer.Tick += DemoTimer_Tick;
        _demoTimer.Start();
        ApplyDemoFrame();
    }

    private void DemoTimer_Tick(object? sender, EventArgs e)
    {
        if (IsDemoMode) ApplyDemoFrame();
    }

    private void ApplyDemoFrame()
    {
        _demoTick++;
        var phase = _demoTick / 8.0;
        var moving = (_demoTick / 12) % 3 != 2;
        var charging = (_demoTick / 24) % 4 == 3;
        var voltage = charging ? 25.3 : 24.8 + Math.Sin(phase) * .25;
        var current = charging ? 5.8 + Math.Sin(phase * 1.7) * .4 : moving ? 1.8 + Math.Abs(Math.Sin(phase)) * 2.1 : .18;
        var power = voltage * current;
        var temp = 27 + Math.Abs(Math.Sin(phase)) * 5;
        if (charging) _demoSoc = Math.Min(100, _demoSoc + .08); else _demoSoc = Math.Max(8, _demoSoc - .025);
        var state = charging ? "??????????" : moving ? "????? / ????????" : "?????";

        ProductNameHeaderText.Text = "LUBA 2 AWD 5000";
        RobotNameHeaderText.Text = "DEMO ROBOT � SIMULATOR";
        FirmwareHeaderText.Text = "3.7.0-demo";
        MainRobotStateBorder.Visibility = Visibility.Visible;
        HeaderSignalPanel.Visibility = Visibility.Visible;
        MainRobotStateText.Text = "DEMO � " + state.ToUpperInvariant();
        SocHeaderText.Text = $"{_demoSoc:0.0} %";
        HeaderVoltageText.Text = $"{voltage:0.00} V";
        HeaderBatteryFill.Width = 106 * _demoSoc / 100.0;
        BleHeaderStatusText.Text = "OK"; WifiHeaderStatusText.Text = "OK"; CellularHeaderStatusText.Text = "OK";
        VioHeaderStatusText.Text = "OK"; LidarHeaderStatusText.Text = "OK"; RtkHeaderStatusText.Text = "FIX";
        DashboardLiveLinkText.Text = "DEMO � LIVE SIMULATION";
        DashboardMonitorVoltageValueText.Text = $"{voltage:0.00} V";
        DashboardMonitorCurrentValueText.Text = $"{current:0.00} A";
        DashboardMonitorPowerValueText.Text = $"{power:0.0} W";
        DashboardMonitorSocValueText.Text = $"{_demoSoc:0.0} %";
        DashboardMonitorHealthText.Text = "SIMULATED � LOCAL DATA";
        DashboardMonitorSchemeBatteryTemperatureText.Text = $"Battery {temp:0.0} �C";
        DashboardMonitorRobotStateText.Text = state;
        DashboardMonitorRecordingStatusText.Text = "DEMO STREAM � 750 ms";
        DashboardMonitorPositionRtkText.Text = "FIX � 21 satellites";
        DashboardMonitorPositionVioText.Text = "OK � 98 % confidence";
        DashboardMonitorSchemeLidarText.Text = "OK � 240 points";
        DashboardMonitorSchemeRtkQualityText2.Text = "GOOD";
        DashboardDriveSummaryText.Text = moving ? "4 WHEELS � SIMULATED MOTION" : "MOTORS STANDBY";
        NodeBmsLiveText.Text = $"{_demoSoc:0.0}% � {voltage:0.00} V � {current:0.00} A";
        NodeBmsCurrentText.Text = $"{current:0.00} A";
        SocNodeText.Text = $"{_demoSoc:0.0} %";
        RobotStateNodeText.Text = state;
        RtkNodeText.Text = "FIX � 21 SV";
        WorkspaceHeaderChanged?.Invoke(this, EventArgs.Empty);
    }

    private double? ResolveWorkspaceSoc()
    {
        if (_lastBmsLevel is >= 0 and <= 100) return _lastBmsLevel;
        if (_lastRobotReportedSoc is >= 0 and <= 100) return _lastRobotReportedSoc;
        return null;
    }

    private string GetFriendlyRobotState()
    {
        if (!_robot.IsConnected) return _reconnectInProgress ? "???????????" : "????????";
        if (IsChargingConfirmed()) return "??????????";
        var cutting = Math.Abs(_lastCutterRpm ?? 0) > 100 || _cuttersStartedByApp;
        var moving = Math.Abs(_lastWheelSpeedAbs ?? 0) > 0.01 || _wheelsStartedByApp;
        if (cutting && moving) return "???????? � ???????? ? ????";
        if (cutting) return "???????? ????";
        if (moving) return "????????";
        // Official Mammotion DeviceWorkState / rpt_dev_status.sysStatus.
        // READY is 11, WORKING is 13; the old 3/4/5/7/8 table was incorrect.
        return _lastRobotSystemStatus switch
        {
            0 => "?? ???????????",
            1 => "? ????",
            2 => "?? ? ????",
            3 => "????????",
            8 => "????????",
            10 => "?????????????",
            11 => "ГОТОВ",
            12 => "??? ???????????",
            13 => "РАБОТАЕТ",
            14 => "ВОЗВРАЩАЕТСЯ",
            15 => "??????????",
            16 => "??????????",
            17 => "????????????",
            18 => "????????? ??????",
            19 => "ПАУЗА",
            20 => "?????? ???????",
            22 => "?????????? ?????????",
            23 => "?????? ??????????",
            31 or 32 or 34 or 35 or 36 or 38 or 43 or 44 => "?????????????? ?????",
            37 => "?????? ????????????????",
            39 => "????? ????????",
            45 => "????????????????",
            46 => "????? ????????????",
            47 => "??????? ? ????????????",
            48 => "???",
            50 => "????? ???????",
            51 => "???????? ?????",
            52 => "??????????????",
            null => "?????????",
            _ => $"??????????? ????? � {_lastRobotSystemStatus}"
        };
    }

    private void UpdateMainRobotStateUi()
    {
        if (MainRobotStateText is null) return;
        var state = GetFriendlyRobotState();
        MainRobotStateText.Text = state;
        var brushKey = !_robot.IsConnected ? "MutedBrush" :
            state.Contains("????????", StringComparison.OrdinalIgnoreCase) || state.Contains("????", StringComparison.OrdinalIgnoreCase)
                ? "WarnBrush" :
            state.Contains("????", StringComparison.OrdinalIgnoreCase) || state.Contains("????", StringComparison.OrdinalIgnoreCase)
                ? "ErrorBrush" : "AccentBrush";
        var brush = (System.Windows.Media.Brush)FindResource(brushKey);
        MainRobotStateText.Foreground = brush;
        MainRobotStateDot.Fill = brush;
        MainRobotStateBorder.BorderBrush = brush;
        MainRobotStateBorder.ToolTip = _lastRobotSystemStatus is null
            ? "???????? ?????????? ??????? ??????"
            : $"Mammotion DeviceWorkState: {_lastRobotSystemStatus}. ??? ??????????? ?? ??????? ????????? ????????.";
    }

    private readonly BleRobotClient _robot = new();
    private readonly BleWorkloadController _bleWorkload = new();
    private int _parkingReturnPending;
    private readonly CaptureStore _capture = new();

    private void CaptureUiMarker(string summary, string? details = null) =>
        _ = _capture.AppendAsync(new DiagnosticEvent(DateTimeOffset.Now, "UI", summary, string.Empty, details));
    private readonly LocalLogReceiver _logReceiver = new();
    private readonly ChargingSessionStore _chargingSessions = new();
    private readonly WarrantyStore _warrantyStore = new();
    private readonly RobotErrorHistoryStore _errorHistoryStore = new();
    private readonly SemaphoreSlim _errorHistoryMergeGate = new(1, 1);
    private readonly MammotionServiceClient _mammotionService = new();
    private readonly ServiceAccountCredentialStore _serviceCredentials = new();
    private readonly RobotModelCacheStore _robotModelCache = new();
    private readonly RobotNotificationStore _robotNotificationStore = new();
    private readonly HashSet<string> _warrantyToastShown = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<ulong> _serverModelLookupRequested = [];
    private readonly object _pendingUiTelemetryGate = new();
    private DiagnosticEvent? _pendingUiPacket;
    private RobotSnapshot? _pendingUiSnapshot;
    private BmsSnapshot? _pendingUiBms;
    private StationTemperatureSnapshot? _pendingUiStationTemperature;
    private readonly Dictionary<string, (NodeTelemetrySnapshot Snapshot, DateTimeOffset Time)> _pendingUiTelemetry = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTimeOffset> _lastTelemetryUiErrorAt = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _telemetryUiConfirmedNodes = new(StringComparer.OrdinalIgnoreCase);
    private BlePerformanceSnapshot? _lastBlePerformance;
    private DateTimeOffset _lastUiPerformancePublishAt = DateTimeOffset.MinValue;
    private DateTimeOffset _lastUiLagWarningAt = DateTimeOffset.MinValue;
    private long _uiFlushCount;
    private DateTimeOffset _uiRateWindowStarted = DateTimeOffset.Now;
    private double _uiUpdatesPerSecond;
    private string _lastTelemetryFlushSlowSegments = "";
    private readonly System.Windows.Threading.DispatcherTimer _telemetryUiTimer = new()
    {
        Interval = TimeSpan.FromMilliseconds(200)
    };
    private readonly NodesWindow _nodesWindow;
    private readonly ObservableCollection<BleDeviceItem> _visibleDevices = [];
    private readonly ObservableCollection<DiagnosticEvent> _packets = [];
    private readonly ObservableCollection<RobotErrorOccurrence> _activeErrors = [];
    private readonly ObservableCollection<RobotErrorOccurrence> _robotNotifications = [];
    private readonly ObservableCollection<RobotErrorOccurrence> _currentRobotAlerts = [];
    private readonly Dictionary<string, RobotErrorOccurrence> _currentRobotNotificationAlerts = new(StringComparer.Ordinal);
    private readonly HashSet<string> _robotNotificationKeys = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _lastRobotNotificationFingerprintByKind = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTimeOffset> _lastRobotErrorFingerprintAt = new(StringComparer.Ordinal);
    private readonly HashSet<string> _activeErrorNotificationKeys = new(StringComparer.Ordinal);
    private readonly Queue<RobotErrorOccurrence> _robotNotificationToastQueue = new();
    private readonly HashSet<ulong> _visibleAddresses = [];
    private CancellationTokenSource? _automaticPollingCancellation;
    private Task? _automaticPollingTask;
    private CancellationTokenSource? _systemMonitoringCancellation;
    private Task? _systemMonitoringTask;
    private volatile bool _prioritySystemDiagnosticPending;
    private bool _cuttersStartedByApp;
    private bool _wheelsStartedByApp;
    private bool _highSpeedTelemetry;
    private double? _lastBmsCurrent;
    private double? _lastBmsChargeState;
    private double? _lastBmsLevel;
    private DateTimeOffset? _lastBmsSampleAt;
    private double? _lastRobotReportedSoc;
    private DateTimeOffset? _lastRobotReportedSocAt;
    private DateTimeOffset _lastPacketListUpdate = DateTimeOffset.MinValue;
    private double? _lastWheelSpeedAbs;
    private double? _lastCutterRpm;
    private DateTimeOffset? _lastWheelSampleAt;
    private DateTimeOffset? _lastCutterSampleAt;
    private int? _lastRobotSystemStatus;
    private bool? _workspaceWifiConnected;
    private string? _lastRobotWifiSsid;
    private DateTimeOffset? _lastRobotWifiReportedAt;
    private readonly ProtectedWifiCredentialStore _wifiPasswords = new();
    private CancellationTokenSource? _preferredWifiCheckCancellation;
    private string? _wifiCredentialStorageWarning;
    private bool? _workspaceCellularConnected;
    private int? _workspaceVioStatus;
    private bool? _workspaceLidarHealthy;
    private CancellationTokenSource? _logCancellation;
    private IProgress<AiWorkflowProgress>? _activeAiArchiveProgress;
    private CancellationTokenSource? _liftCycleCancellation;
    private Task? _dischargeLiftTask;
    private double? _lastStationTemperature;
    private bool _hasErrorHistory;
    private bool _navigationCollapsed;
    private int _liftMinimum = 25;
    private int _liftMaximum = 70;
    private BleDeviceItem? _connectedDevice;
    private RobotIdentity? _connectedIdentity;
    private MammotionMowerDetails? _serverSelectedDetails;
    private RemoteRobotWindow? _remoteRobotWindow;
    private MammotionServiceMetadata? _serviceMetadata;
    private double? _lastTotalMileageMeters;
    private int? _lastTotalWorkSeconds;
    private int? _lastBatteryCycles;
    private CancellationTokenSource? _complexScenarioCancellation;
    private CancellationTokenSource? _stressTestCancellation;
    private DateTimeOffset _lastPacketReceivedAt = DateTimeOffset.MinValue;
    private int? _lastRtkStatus;
    private int _unreadRobotNotifications;
    private CancellationTokenSource? _robotNotificationToastCancellation;
    private bool _robotNotificationToastShowing;
    private bool _robotNotificationToastClosing;
    private CancellationTokenSource? _reconnectCancellation;
    private bool _reconnectInProgress;
    private long _connectedRobotGeneration;
    private string? _loadedLocalErrorHistoryKey;
    private DateTimeOffset _lastWatchdogReconnectAt = DateTimeOffset.MinValue;
    private string? _autoMapOwnerLora;
    private bool _autoMapLoraChanged;
    private const int TelemetryStaleReconnectSeconds = 8;
    private bool _manualDisconnectInProgress;
    private bool _isShuttingDown;
    private double? _lastLiftHeightMm;
    private DateTimeOffset? _lastLiftHeightAt;
    private double _lastLiftSpeedMmPerSecond;
    private List<(DateTimeOffset Time, int? Rtk, int? Vio, int? Gps, int? L2)>? _positioningTestSamples;
    private readonly System.Windows.Threading.DispatcherTimer _connectionHealthTimer = new()
    {
        Interval = TimeSpan.FromSeconds(1)
    };

    public RobotWorkspaceControl()
    {
        InitializeComponent();
        AppVersionText.Text = $"v{typeof(RobotWorkspaceControl).Assembly.GetName().Version?.ToString(3) ?? "-"}";
        _nodesWindow = new NodesWindow();
        var workspace = _nodesWindow.Content;
        _nodesWindow.Content = null;
        WorkspaceHost.Content = workspace;
        // Provision the workshop SSID under the current Windows user's DPAPI key.
        // The bundled fallback is used only if Windows prevents saving the secret.
        try { _wifiPasswords.Save(WorkshopWifiSettings.Ssid, WorkshopWifiSettings.InitialPassword); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException
                                      or System.Security.Cryptography.CryptographicException)
        {
            _wifiCredentialStorageWarning = "Windows ?? ????????? ????????? Wi-Fi ??????: " +
                                            error.GetType().Name;
        }
        DeviceList.ItemsSource = _visibleDevices;
        PacketGrid.ItemsSource = _packets;
        Loaded += (_, _) => ApplyResponsiveLayout(ActualWidth);
        // The Notifications popup is a journal, like MamoSuite Error Code Prompt:
        // keep every robot event/occurrence, not only the currently-active set.
        ActiveErrorsList.ItemsSource = _robotNotifications;
        BindIpBox.Text = DetectLocalIpv4() ?? "192.168.1.10";
        LogFolderBox.Text = Path.Combine(AppPaths.Root, "Logs");
        _nodesWindow.ConfigureWorkspace(BindIpBox.Text, LogFolderBox.Text, _packets);
        _nodesWindow.SetChargingSessions([]);

        _robot.DeviceSeen += RobotOnDeviceSeen;
        _robot.StateChanged += RobotOnStateChanged;
        _robot.RawFrameReceived += RobotOnRawFrameReceived;
        _robot.PacketReceived += RobotOnPacketReceived;
        // PDT_INFO carries lossless strings (RTK link states, MCU statuses, firmware versions).
        // Keep it out of the numeric-only coalescing path and update only this robot's workspace.
        _robot.PdtInfoObserved += observation =>
        {
            var queuedAt = DateTimeOffset.UtcNow;
            _ = Dispatcher.BeginInvoke(new Action(() =>
            {
                var started = Stopwatch.GetTimestamp();
                _nodesWindow.ApplyPdtInfoObservation(observation, DateTimeOffset.Now);
                var applyMs = (Stopwatch.GetTimestamp() - started) * 1000d / Stopwatch.Frequency;
                CaptureUiMarker("PDT_INFO PROFILE � UI UPDATE",
                    $"type={observation.Snapshot.PdtType}; sessionId={observation.Snapshot.SessionId}; disposition={observation.Disposition}; " +
                    $"dispatcher_wait_ms={(DateTimeOffset.UtcNow - queuedAt).TotalMilliseconds:0.0}; apply_ms={applyMs:0.0}");
            }));
        };
        _robot.WheelMotorValidationReceived += validation => _ = Dispatcher.BeginInvoke(
            new Action(() => _nodesWindow.ApplyWheelMotorValidation(validation)));
        _robot.PerformanceStatsChanged += RobotOnPerformanceStatsChanged;
        _robot.ErrorHistoryReceived += RobotOnErrorHistoryReceived;
        _robot.FactoryKeysLiveReceived += raw =>
            _ = Dispatcher.BeginInvoke(new Action(() => _nodesWindow.ObserveFactoryKeyResponse(raw)));
        _robot.ActiveErrorsChanged += RobotOnActiveErrorsChanged;
        _robot.RobotNotificationReceived += RobotOnRobotNotificationReceived;
        // ACK for action=5 is supporting RX evidence only: the actual return
        // is confirmed by a fresh DeviceWorkState 14 or fresh dock state.
        _robot.NavigationReturnAckReceived += ack =>
        {
            if (Volatile.Read(ref _parkingReturnPending) != 1) return;
            _ = Dispatcher.BeginInvoke(new Action(() =>
            {
                if (Volatile.Read(ref _parkingReturnPending) != 1) return;
                var message = $"PARK ACK � type={ack.Type}, action={ack.Action}, result RAW={ack.ResultCode}, navState={ack.NavState}";
                CaptureUiMarker("PARK � NAV ACK CANDIDATE", message);
                _nodesWindow.AddComplexScenarioEvent(message);
            }));
        };
        _robot.ProfileChanged += RobotOnProfileChanged;
        _robot.ConnectionChanged += RobotOnConnectionChanged;
        _logReceiver.ProgressChanged += LogReceiverOnProgressChanged;
        _chargingSessions.SessionChanged += ChargingSessionOnChanged;
        _nodesWindow.SyncRequested += () => RunUiActionAsync(_robot.SendSyncAsync);
        _nodesWindow.SnapshotRequested += () => RunUiActionAsync(_robot.RequestSystemSnapshotAsync);
        _nodesWindow.BatteryRequested += () => RunUiActionAsync(
            () => _robot.RequestDiagnosticAsync(SafeDiagnosticCommand.Battery));
        _nodesWindow.WheelsRequested += () => RunUiActionAsync(
            () => _robot.RequestDiagnosticAsync(SafeDiagnosticCommand.WheelMotors));
        _nodesWindow.CuttersRequested += () => RunUiActionAsync(
            () => _robot.RequestDiagnosticAsync(SafeDiagnosticCommand.CuttingMotors));
        _nodesWindow.LiftRequested += () => RunUiActionAsync(
            () => _robot.RequestDiagnosticAsync(SafeDiagnosticCommand.LiftMechanism));
        _nodesWindow.LiftHeightRequested += SetLiftHeightFromNodesAsync;
        _nodesWindow.LiftCycleRequested += StartLiftCycleAsync;
        _nodesWindow.StopLiftCycleRequested += StopLiftCycleAsync;
        _nodesWindow.StartCuttersRequested += () => StartCuttingTestAsync(_nodesWindow.CutterSafetyConfirmed);
        _nodesWindow.StopCuttersRequested += StopCuttingTestAsync;
        _nodesWindow.WheelForwardRequested += speed => StartWheelTestAsync(speed);
        _nodesWindow.WheelBackwardRequested += speed => StartWheelTestAsync(-speed);
        _nodesWindow.StopWheelsRequested += StopWheelTestAsync;
        _nodesWindow.ErrorHistoryRequested += OpenErrorHistoryAsync;
        _nodesWindow.LidarModelRequested += () => RunUiActionAsync(_robot.RequestLidarModelAsync);
        _nodesWindow.LidarHealthRequested += () => RunUiActionAsync(_robot.RequestLidarHealthAsync);
        _nodesWindow.LidarUartRequested += () => RunUiActionAsync(_robot.RunLidarUartTestAsync);
        _nodesWindow.AutoPollingChanged += enabled => AutoPollCheckBox.IsChecked = enabled;
        _nodesWindow.ChooseLogFolderRequested += ChooseLogFolderFromNodes;
        _nodesWindow.DownloadLogsRequested += DownloadLogsFromNodesAsync;
        _nodesWindow.DownloadAndAnalyzeLogsRequested += DownloadAndAnalyzeConnectedRobotAsync;
        _nodesWindow.DownloadForensicArchiveRequested += DownloadFullArchiveForForensicAsync;
        _nodesWindow.CancelForensicDownloadRequested += () => _logCancellation?.Cancel();
        _nodesWindow.DownloadRobotArchiveForAiRequested += DownloadRobotArchiveForAiAsync;
        _nodesWindow.ExportRobotArchiveRequested += ExportRobotArchiveWithFolderChoiceAsync;
        _nodesWindow.StartDischargeLoadRequested += StartDischargeLoadAsync;
        _nodesWindow.DischargeWheelSpeedChanged += UpdateDischargeWheelSpeedAsync;
        _nodesWindow.StopDischargeLoadRequested += StopDischargeLoadAsync;
        _nodesWindow.CancelDownloadRequested += () => _logCancellation?.Cancel();
        _nodesWindow.OpenCaptureFolderRequested += OpenCaptureFolder;
        _nodesWindow.OpenChargingFolderRequested += OpenChargingFolder;
        _nodesWindow.DeleteChargingSessionRequested += DeleteChargingSessionAsync;
        _nodesWindow.CompleteChargingSessionRequested += CompleteChargingSessionAsync;
        _nodesWindow.StartComplexScenarioRequested += StartComplexScenarioAsync;
        _nodesWindow.StopComplexScenarioRequested += StopComplexScenarioAsync;
        _nodesWindow.GuidedDiagnosticRequested += RunGuidedDiagnosticAsync;
        // Manual/automatic electronics probes need the real task result so the UI can
        // distinguish RX, timeout and disconnect without reporting a false success.
        _nodesWindow.FirmwarePdtProbeRequested += key =>
            RunServiceRequestAsync(() => _robot.RequestFirmwarePdtProbeAsync(key));
        _nodesWindow.MamoSuiteTestRequested += (key, token) =>
            RunServiceRequestAsync(() => _robot.RunMamoSuiteServiceTestAsync(key, token));
        _nodesWindow.MamoSuiteEndpointProbeRequested += ProbeMamoSuiteEndpointAsync;
        // The VA32XZEJ / LUBA 3 firmware 2.3.31.69 did not reply to PDT_INFO
        // type 54 in two live captures even while 130/24,25,43,46 kept answering.
        // Never equate missing OEM connectivity report to dead motors.
        // The Connect Checking window owns the explicit read-only factory-test
        // batch, so a timeout here must not trigger passive wheel/cutter RX probes.
        _nodesWindow.ConnectCheckingRequested += () =>
            RunServiceRequestAsync(() => _robot.RequestConnectivityCheckAsync());
        _nodesWindow.QuickMotorLinksRequested += async () =>
        {
            using var serviceTraffic = _bleWorkload.Enter(BleWorkloadMode.Service);
            if (!_robot.IsConnected) throw new InvalidOperationException("????? ?? ????????? ?? BLE.");
            try { await _robot.RequestConnectivityCheckAsync(); }
            catch (TimeoutException)
            {
                // Missing PDT54 must not suppress the independent read-only
                // wheelShow/knifeShow checks on VA/LUBA3 firmware.
            }
            await _robot.RequestDiagnosticAsync(SafeDiagnosticCommand.WheelMotors);
            await _robot.RequestDiagnosticAsync(SafeDiagnosticCommand.CuttingMotors);
            // Short receive window, no motor movement command.
            await Task.Delay(350);
        };
        _nodesWindow.ElectronicsEndTaskRequested += EndCurrentTaskFromElectronicsAsync;
        _nodesWindow.StartAutoMapRunRequested += StartAutoMapRunAsync;
        _nodesWindow.StopAutoMapRunRequested += StopAutoMapRunAsync;
        _nodesWindow.ResetAutoMapRunRequested += variant => _robot.ResetAutoMapRunAsync(variant);
        _nodesWindow.StartStressTestRequested += StartStressTestAsync;
        _nodesWindow.StopStressTestRequested += StopStressTestAsync;
        _nodesWindow.NavigationChanged += HighlightNavigation;
        // Inferred Service Lab alerts remain inside Field Monitor. The header is reserved
        // for notifications that arrived directly from the robot.
        _connectionHealthTimer.Tick += (_, _) =>
        {
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            UpdateConnectionHealth();
            var elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(started);
            var now = DateTimeOffset.UtcNow;
            if (elapsed >= TimeSpan.FromMilliseconds(120) &&
                now - _lastUiLagWarningAt > TimeSpan.FromSeconds(15))
            {
                _lastUiLagWarningAt = now;
                CaptureUiMarker("UI PERFORMANCE � slow health timer",
                    $"WPF health/connection/header refresh {elapsed.TotalMilliseconds:0} ms");
            }
        };
        _connectionHealthTimer.Start();
        _telemetryUiTimer.Tick += (_, _) => FlushPendingTelemetryToUiSafely();
        _telemetryUiTimer.Start();
        UpdateConnectionHealth();
        HighlightNavigation("monitor");
        Loaded += RobotWorkspaceControl_Loaded;
    }

    private void RobotWorkspaceControl_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        ApplyResponsiveLayout(e.NewSize.Width);
    }

    private void ApplyResponsiveLayout(double width)
    {
        if (width <= 0 || NavigationColumn is null)
            return;

        // Keep the workspace usable on laptops and remote-desktop windows.
        // The user can still override this with the menu button afterwards.
        var compact = width < 1180;
        var ultraCompact = width < 930;

        if (!_navigationCollapsed && compact)
            MenuToggleButton_Click(this, new RoutedEventArgs());
        else if (_navigationCollapsed && !compact && width >= 1280)
            MenuToggleButton_Click(this, new RoutedEventArgs());

        HeaderIdentityBorder.Visibility = ultraCompact ? Visibility.Collapsed : Visibility.Visible;
        HeaderFirmwareBorder.Visibility = ultraCompact ? Visibility.Collapsed : Visibility.Visible;
        // At very narrow widths, keep the important controls (robot, connection,
        // battery and errors) visible and let the workspace take the remaining space.
        if (ultraCompact)
        {
            HeaderBatteryBorder.Width = 96;
            ActiveErrorsButton.MinWidth = 112;
        }
        else
        {
            HeaderBatteryBorder.Width = 116;
            ActiveErrorsButton.MinWidth = 154;
        }
    }

    private async Task<string> EndCurrentTaskFromElectronicsAsync(CancellationToken cancellationToken)
    {
        if (!_robot.IsConnected)
            return "BLE LOST � ?????????? ??????.";
        if (WorkspaceBusy)
            throw new InvalidOperationException("END TASK ?????????? ??? ???????? ????????? ??????????.");

        var identityGeneration = Interlocked.Read(ref _connectedRobotGeneration);
        bool SameRobot() => _robot.IsConnected &&
            identityGeneration == Interlocked.Read(ref _connectedRobotGeneration);

        // Never authorize cancellation on a cached pre-connection status or an
        // uncorrelated packet (e.g. Wi-Fi, LoRa, sensor or battery only).
        var prePollAt = DateTimeOffset.Now;
        CaptureUiMarker("END TASK � PRE POLL", $"robotGeneration={identityGeneration}");
        await _robot.RequestTaskStateOnlyAsync(cancellationToken);
        for (var i = 0; i < 16 && SameRobot() &&
             !(_lastSystemStatusAt is { } preRx && preRx > prePollAt); i++)
            await Task.Delay(250, cancellationToken);
        if (!SameRobot()) return "BLE LOST � ????????? ?? ??????? ?? ????????????.";
        if (_lastSystemStatusAt is not { } freshAt || freshAt <= prePollAt)
        {
            CaptureUiMarker("END TASK � BLOCKED", "NO DATA � no fresh DeviceWorkState response");
            return "NO DATA � ????? ?? ??????? ?????? ????????. ??????? ?? ??????????.";
        }

        var before = _lastRobotSystemStatus;
        if (!TaskEndStateVerifier.IsActiveJob(before))
        {
            CaptureUiMarker("END TASK � BLOCKED", $"NO ACTIVE TASK � status={before}");
            return $"NO ACTIVE TASK � ?????? {before?.ToString() ?? "?"}. " +
                   "?????????? ?? ??????????: ???????? ??????? ?? ????????????.";
        }

        // This maps only paused auto-mapping to the existing OEM MamoSuite
        // Auto Map Run Reset: PdtTestReq(action=0). For normal mowing/return/
        // manual control use verified NavTaskCtrl(type=1/action=4), NEVER a
        // guessed generic PDT Reset opcode. Active moving Auto Map continues
        // through ordinary END TASK, not a PDT mode switch during movement.
        var pausedAutoMap = TaskEndStateVerifier.UseAutoMapReset(before);
        var commandAt = DateTimeOffset.Now;
        var route = pausedAutoMap ? "MamoSuite Auto Map Run Reset � PDT action=0"
                                  : "MamoSuite NavTaskCtrl � type=1/action=4";
        CaptureUiMarker("END TASK � OPERATOR CONFIRMED", $"pre={before}; route={route}; readOnly={_robot.ReadOnlyFieldMode}");
        RobotTaskControlAck? ack = null;
        try
        {
            if (pausedAutoMap)
            {
                if (_lastWheelSpeedAbs is > 0.02 || _lastCutterRpm is > 100)
                    return "BLOCKED � ????? ??? ????????/??????? ????. " +
                           "????????? PDT Reset ?? ????? ???????? ????????.";
                var variant = _robot.Profile.Capabilities.Lidar
                    ? AutoMapRunVariant.VisionNoStar : AutoMapRunVariant.OutdoorRtk;
                CaptureUiMarker("END TASK � PDT RESET TX", $"variant={variant}; pre={before}");
                await _robot.ResetAutoMapRunAsync(variant, cancellationToken);
            }
            else
            {
                CaptureUiMarker("END TASK � NAV TX", $"type=1; action=4; pre={before}; firmware={_robot.Profile.HardwareCode}");
                ack = await _robot.EndCurrentTaskAsync(cancellationToken, allowReadOnlyForTaskEnd: true);
                CaptureUiMarker("END TASK � NAV ACK", ack is null
                    ? "NO ACK" : $"type={ack.Type}; action={ack.Action}; result RAW={ack.ResultCode}; nav={ack.NavState}");
            }
        }
        catch (InvalidOperationException) when (!SameRobot())
        {
            return "BLE LOST � ????????? ??????? ??????????.";
        }
        if (!SameRobot()) return "BLE LOST � ????????? ??????? ??????????.";

        // No NavTaskCtrl ACK is expected from the separate PDT Auto Map Reset
        // transport; for normal END TASK, a missing ACK stays explicitly visible.
        var evidence = new TaskEndStateEvidence(commandAt);
        for (var attempt = 0; attempt < 18; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!SameRobot())
                return "BLE LOST � ??????? ??????????, ?? ????????? ?? ???????????.";

            var requestTime = DateTimeOffset.Now;
            try { await _robot.RequestTaskStateOnlyAsync(cancellationToken); }
            catch (InvalidOperationException) when (!SameRobot())
            { return "BLE LOST � ??????? ??????????, ?? ????????? ?? ???????????."; }
            // Wait for a NEW status RX, not a stale field or unrelated frame.
            for (var j = 0; j < 4 && SameRobot() &&
                 !(_lastSystemStatusAt is { } responseAt && responseAt > requestTime); j++)
                await Task.Delay(200, cancellationToken);
            if (!SameRobot()) return "BLE LOST � ????????? ?? ???????????.";
            if (_lastSystemStatusAt is { } received && received > requestTime)
            {
                evidence.Observe(received, _lastRobotSystemStatus);
                CaptureUiMarker("END TASK � POST STATE",
                    $"attempt={attempt + 1}; status={_lastRobotSystemStatus}; rx={received:O}; readySamples={evidence.ConsecutiveReadyReports}");
                if (evidence.ConfirmedEnded)
                {
                    var ackInfo = pausedAutoMap ? "PDT Reset (????????? ACK ?? ???????????)" :
                                  ack is null ? "NO ACK" :
                                  $"ACK result RAW={ack.ResultCode}, nav={ack.NavState?.ToString() ?? "?"}";
                    // VA32XZEJ / LUBA 3: NavTaskCtrl sometimes sends no ACK even
                    // though two fresh post-command DeviceWorkState reports prove READY.
                    // Distinguish verified lifecycle state from an unobserved command ACK.
                    var outcome = TaskEndStateVerifier.VerifiedOutcome(
                        evidence.ConfirmedEnded, ack is not null, pausedAutoMap);
                    CaptureUiMarker("END TASK � TERMINAL STATE", $"pre={before}; post=11; {ackInfo}; result={outcome}");
                    // Physical STOP is a separate safety action. READY is lifecycle
                    // evidence only; do not silently disable global READ ONLY here.
                    return $"{outcome} � ?????? {before}  READY (11), 2 ?????? RX; {ackInfo}. " +
                           "????????? ??????? ???? ?????? ???????? ?? ??????????????.";
                }
            }
            await Task.Delay(350, cancellationToken);
        }
        var ackSummary = pausedAutoMap ? "PDT Reset TX" :
                          ack is null ? "NO ACK" :
                          $"ACK result RAW={ack.ResultCode}, nav={ack.NavState?.ToString() ?? "?"}";
        var final = ack is null && !pausedAutoMap ? "NO ACK / NO STATE CHANGE" : "NO STATE CHANGE";
        CaptureUiMarker("END TASK � INCONCLUSIVE",
            $"pre={before}; post={_lastRobotSystemStatus}; route={route}; {ackSummary}; result={final}");
        return $"{final} � {ackSummary}; ?????? {before}  " +
               $"{_lastRobotSystemStatus?.ToString() ?? "NO DATA"}. " +
               "??????? ?? ???????????? ???????????. ??????????? ???.";
    }

    private async Task<MamoSuiteEndpointProbeResult> ProbeMamoSuiteEndpointAsync(
        string path, CancellationToken cancellationToken)
    {
        var deviceName = _connectedDevice?.Name ?? _connectedIdentity?.RobotName;
        if (string.IsNullOrWhiteSpace(deviceName))
            throw new InvalidOperationException("??????? ?????????? ?????? ?? BLE.");
        return await _mammotionService.ProbeMamoSuiteReadEndpointAsync(
            deviceName, path, cancellationToken);
    }

    private async Task StartAutoMapRunAsync(AutoMapRunRequest request)
    {
        if (!_robot.IsConnected) throw new InvalidOperationException("??????? ?????????? ????? ?? BLE.");
        if (_lastRobotSystemStatus == 4)
            throw new InvalidOperationException(
                "????? ????????? ? ?????? �????? / ???????�. ??????? ????????? ??? ???????? ?????????? ??????? ?? ??????, ????? ????????? ?????? Auto Map Run.");
        if (!IsChargingConfirmed())
            throw new InvalidOperationException(
                "Auto Map Run ??????????? ?? ???????: ?????????? ????? ?? ???????? ???????? ? ????????? ????????????? ???????.");
        if (_lastRtkStatus != 4 && request.Variant == AutoMapRunVariant.OutdoorRtk)
            throw new InvalidOperationException(
                "RTK ?? ??????: ??? ????????? Auto Map Run ????????? ?????? FIX ? ????? ? ??????? ????????.");
        var ownerLora = request.ClientLoraNumber;
        if (request.TemporarilySwitchLora && string.IsNullOrWhiteSpace(ownerLora))
            ownerLora = await _robot.ReadLoraNumberAsync();
        _autoMapOwnerLora = ownerLora;
        _autoMapLoraChanged = false;
        try
        {
            if (request.TemporarilySwitchLora)
            {
                if (string.IsNullOrWhiteSpace(_autoMapOwnerLora) || string.IsNullOrWhiteSpace(request.TestLoraNumber))
                    throw new InvalidOperationException("?? ??????? ???????? LoRa ????????? ???? ?? ?????? ????? ????????? RTK.");
                await _robot.SetLoraNumberAsync(request.TestLoraNumber);
                _autoMapLoraChanged = true;
                await Task.Delay(500);
            }
            await _robot.StartAutoMapRunAsync(request.Variant);
        }
        catch
        {
            await RestoreAutoMapLoraAsync();
            throw;
        }
    }

    private async Task StopAutoMapRunAsync()
    {
        try { await _robot.StopAutoMapRunAsync(); }
        finally { await RestoreAutoMapLoraAsync(); }
    }

    private async Task RestoreAutoMapLoraAsync()
    {
        if (!_autoMapLoraChanged || string.IsNullOrWhiteSpace(_autoMapOwnerLora)) return;
        var owner = _autoMapOwnerLora;
        _autoMapLoraChanged = false;
        try { await _robot.SetLoraNumberAsync(owner); }
        finally { _autoMapOwnerLora = null; }
    }

    private async void RobotWorkspaceControl_Loaded(object sender, RoutedEventArgs e)
    {
        Loaded -= RobotWorkspaceControl_Loaded;
        var saved = _serviceCredentials.Load();
        if (saved is null) return;
        ServerClientIdBox.Text = saved.Username;
        ServerStatusText.Foreground = (System.Windows.Media.Brush)FindResource("WarnBrush");
        ServerStatusText.Text = "?????????????? ???? ? Mammotion Service.";
        await ConnectServerAsync(saved.Username, saved.Password, saveCredentials: false, automatic: true);
    }

    private (WpfButton Button, string Icon, string Label)[] NavigationItems =>
    [
        (NavMonitorButton, "", "??????? ?????"),
        (NavComplexButton, "?", "??????????? ?????"),
        (NavStressButton, "?", "??????-????"),
        (NavChargingButton, "?", "???? ???????"),
        (NavDischargeButton, "?", "???? ????????"),
        (NavWheelButton, "?", "???? ?????"),
        (NavCuttingButton, "?", "???? ?????"),
        (NavLiftButton, "", "???? ???????"),
        (NavPositioningButton, "?", "????????????????"),
        (NavSystemsButton, "?", "???????????"),
        // Dedicated MamoSuite catalog page is temporarily hidden; service tests are integrated into Electronics.
        (NavBatteryButton, "?", "???????????"),
        (NavErrorsButton, "?", "??????? ??????"),
        (NavForensicButton, "⌕", "Forensic Lab"),
        (NavLogsButton, "✦", "ChatGPT логи")
    ];

    private void MenuToggleButton_Click(object sender, RoutedEventArgs e)
    {
        _navigationCollapsed = !_navigationCollapsed;
        NavigationColumn.Width = new GridLength(_navigationCollapsed ? 66 : 220);
        MenuToggleButton.Content = _navigationCollapsed ? "?" : "?  ???????? ????";
        MenuToggleButton.HorizontalContentAlignment = _navigationCollapsed
            ? System.Windows.HorizontalAlignment.Center : System.Windows.HorizontalAlignment.Left;
        // Section headings have no meaning in the narrow icon-only navigation.
        var sectionVisibility = _navigationCollapsed ? Visibility.Collapsed : Visibility.Visible;
        NavMonitoringGroupLabel.Visibility = sectionVisibility;
        NavTestsGroupLabel.Visibility = sectionVisibility;
        NavAnalyticsGroupLabel.Visibility = sectionVisibility;
        foreach (var (button, icon, label) in NavigationItems)
        {
            button.Content = _navigationCollapsed ? icon : $"{icon}  {label}";
            button.ToolTip = label;
            button.HorizontalContentAlignment = _navigationCollapsed
                ? System.Windows.HorizontalAlignment.Center : System.Windows.HorizontalAlignment.Left;
        }
    }

    private async void WifiHeaderButton_Click(object sender, RoutedEventArgs e)
    {
        RobotWifiPopup.IsOpen = !RobotWifiPopup.IsOpen;
        if (!RobotWifiPopup.IsOpen) return;
        if (!_robot.IsConnected)
        {
            RobotWifiStatusText.Text = "??? BLE-??????????? ? ??????. ????????? ???? ?????????? ?? ????????????.";
            RobotWifiConnectButton.IsEnabled = false;
            return;
        }
        await RefreshRobotWifiNetworksAsync();
    }

    private async void RobotWifiScanButton_Click(object sender, RoutedEventArgs e) =>
        await RefreshRobotWifiNetworksAsync();

    private async Task RefreshRobotWifiNetworksAsync()
    {
        RobotWifiScanButton.IsEnabled = false;
        RobotWifiConnectButton.IsEnabled = false;
        RobotWifiNetworksList.ItemsSource = null;
        RobotWifiPasswordBox.Clear();
        RobotWifiStatusText.Text = "?????? ???????????? Wi-Fi ????????? ?????? ?? BLE.";
        try
        {
            var networks = await _robot.ScanRobotWifiAsync();
            RobotWifiNetworksList.ItemsSource = networks;
            RobotWifiStatusText.Text = networks.Count == 0
                ? "????? ???????, ?? ?? ????????? Wi-Fi ?????."
                : $"????? ????????? {networks.Count} ?????. ???????? ???? 2.4 GHz.";
        }
        catch (Exception error)
        {
            RobotWifiStatusText.Text = $"Wi-Fi scan: {error.Message}";
        }
        finally
        {
            RobotWifiScanButton.IsEnabled = _robot.IsConnected;
        }
    }

    private void RobotWifiNetworksList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var selected = RobotWifiNetworksList.SelectedItem as RobotWifiNetwork;
        RobotWifiPasswordBox.Clear();
        RobotWifiPasswordBox.IsEnabled = selected?.HasPassword == true;
        RobotWifiConnectButton.IsEnabled = selected is { IsSupportedBand: true } && _robot.IsConnected
            && !_robot.ReadOnlyFieldMode;
        RobotWifiForgetPasswordButton.IsEnabled = false;
        if (selected is null) return;
        var workshop = string.Equals(selected.Ssid, WorkshopWifiSettings.Ssid, StringComparison.Ordinal);
        var knownPassword = false;
        if (selected.HasPassword)
        {
            if (workshop)
            {
                RobotWifiPasswordBox.Password = WorkshopWifiSettings.InitialPassword;
                knownPassword = true;
            }
            else if (_wifiPasswords.TryGet(selected.Ssid, out var savedPassword))
            {
                RobotWifiPasswordBox.Password = savedPassword;
                knownPassword = true;
                RobotWifiForgetPasswordButton.IsEnabled = true;
            }
        }
        RobotWifiStatusText.Text = !selected.IsSupportedBand
            ? $"{selected.Ssid}: ???? 5 GHz ?????????? ??? ??????. ???????? 2.4 GHz."
            : $"??????? {selected.Ssid} � {selected.BandLabel}. " +
              (knownPassword ? "?????? ?????????? ?????????????."
               : selected.HasPassword ? "??????? ??????." : "???? ??? ??????.");
        if (workshop && _wifiCredentialStorageWarning is not null)
            RobotWifiStatusText.Text += " " + _wifiCredentialStorageWarning;
    }

    private void RobotWifiForgetPasswordButton_Click(object sender, RoutedEventArgs e)
    {
        if (RobotWifiNetworksList.SelectedItem is not RobotWifiNetwork selected) return;
        _wifiPasswords.Forget(selected.Ssid);
        RobotWifiPasswordBox.Clear();
        RobotWifiForgetPasswordButton.IsEnabled = false;
        RobotWifiStatusText.Text = $"?????? ???? �{selected.Ssid}� ?????? ?? ????????? ??????????.";
    }

    private async void RobotWifiConnectButton_Click(object sender, RoutedEventArgs e)
    {
        if (RobotWifiNetworksList.SelectedItem is not RobotWifiNetwork selected ||
            !selected.IsSupportedBand || !_robot.IsConnected) return;
        var password = RobotWifiPasswordBox.Password;
        if (selected.HasPassword && password.Length < 8)
        {
            RobotWifiStatusText.Text = "??????? ?????? Wi-Fi (?? ?????? 8 ????????).";
            return;
        }
        RobotWifiConnectButton.IsEnabled = false;
        RobotWifiScanButton.IsEnabled = false;
        RobotWifiStatusText.Text = $"????????? ????? ? �{selected.Ssid}�.";
        try
        {
            // Persist before network I/O, even if the mower's acknowledgement times out.
            if (selected.HasPassword && RobotWifiRememberPasswordCheck.IsChecked == true)
            {
                try { _wifiPasswords.Save(selected.Ssid, password); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException
                                              or System.Security.Cryptography.CryptographicException)
                {
                    _wifiCredentialStorageWarning = "Windows ?? ????????? ????????? Wi-Fi ??????: " +
                                                    error.GetType().Name;
                }
            }
            var result = await _robot.ConnectRobotWifiAsync(
                selected.Ssid, password, selected.HasPassword);
            if (!result.IsSuccess)
            {
                RobotWifiStatusText.Text = result.Description;
                return;
            }

            // The ESP connection response confirms the attempt, not independently
            // that the full current robot snapshot already reports the new SSID.
            RobotWifiStatusText.Text = "ESP ?????????? Wi-Fi. ???????? ????????? ??????.";
            await _robot.RequestSystemSnapshotAsync();
            await Task.Delay(900);
            if (_workspaceWifiConnected == true &&
                string.Equals(_lastRobotWifiSsid, selected.Ssid, StringComparison.Ordinal))
                RobotWifiStatusText.Text = $"?????????? � �{selected.Ssid}� � ???????????? ?????????? ??????.";
            else
                RobotWifiStatusText.Text = $"ESP ??????? CONNECT_SUCCESS ??? �{selected.Ssid}�. " +
                    "????? SSID ???? ?? ??????????? ????? ?????????? - ????????????? ????? Mammotion App.";
        }
        catch (Exception error)
        {
            RobotWifiStatusText.Text = $"???????????: {error.Message}";
        }
        finally
        {
            // Retain the entered password for retry, and re-populate it on next scan.
            password = string.Empty;
            RobotWifiScanButton.IsEnabled = _robot.IsConnected;
            RobotWifiConnectButton.IsEnabled = _robot.IsConnected && !_robot.ReadOnlyFieldMode
                && selected.IsSupportedBand;
        }
    }

    private void BeginPreferredRobotWifiCheck(long generation)
    {
        _preferredWifiCheckCancellation?.Cancel();
        var cancellation = new CancellationTokenSource();
        _preferredWifiCheckCancellation = cancellation;
        _ = CheckPreferredRobotWifiAsync(generation, cancellation);
    }

    /// <summary>
    /// Uses the mower's BLE network-info and scan, never the PC's Wi-Fi list.
    /// Reconfiguration requires a confirmed mismatch/disconnect and an idle mower.
    /// </summary>
    private async Task CheckPreferredRobotWifiAsync(long generation, CancellationTokenSource cancellation)
    {
        var token = cancellation.Token;
        bool IsCurrent() =>
            !token.IsCancellationRequested && !_isShuttingDown && !_manualDisconnectInProgress &&
            _robot.IsConnected && generation == Interlocked.Read(ref _connectedRobotGeneration);
        bool IsBusy() =>
            _robot.ReadOnlyFieldMode || WorkspaceBusy ||
            _lastRobotSystemStatus is 13 or 14 or 19 or 20 or 39 or 45 or 46 or 47 ||
            _lastWheelSpeedAbs is > 0.02 || _lastCutterRpm is > 100;
        void Report(string message)
        {
            if (!IsCurrent()) return;
            RobotWifiStatusText.Text = message;
            WifiHeaderButton.ToolTip = message;
        }

        try
        {
            if (!IsCurrent()) return;
            var current = await _robot.GetRobotNetworkInfoAsync(token);
            if (!IsCurrent()) return;
            if (current is { Ssid.Length: > 0 })
            {
                _lastRobotWifiSsid = current.Ssid;
                _lastRobotWifiReportedAt = DateTimeOffset.UtcNow;
                _workspaceWifiConnected = true;
            }

            var associated = current?.Ssid;
            if (string.IsNullOrWhiteSpace(associated) && _workspaceWifiConnected == true)
                associated = _lastRobotWifiSsid;
            if (string.Equals(associated, WorkshopWifiSettings.Ssid, StringComparison.Ordinal))
            {
                Report($"Wi-Fi ????????: ????? ??? ????????? ? �{WorkshopWifiSettings.Ssid}�.");
                return;
            }
            // Unknown network state must not overwrite a mower's existing configuration.
            if (string.IsNullOrWhiteSpace(associated) && _workspaceWifiConnected != false)
            {
                Report("???????????? Wi-Fi: ??????? SSID ??????????; ???? ?????? ?? ??????????.");
                return;
            }
            if (IsBusy())
            {
                Report($"Wi-Fi ?????????? ?? �{WorkshopWifiSettings.Ssid}�. " +
                       "????? ????? ??? ? READ ONLY; ???????????? ????????.");
                return;
            }

            Report($"Wi-Fi: ??? �{WorkshopWifiSettings.Ssid}� ????????????? ??????.");
            var networks = await _robot.ScanRobotWifiAsync(token);
            if (!IsCurrent()) return;
            var target = networks.FirstOrDefault(n =>
                string.Equals(n.Ssid, WorkshopWifiSettings.Ssid, StringComparison.Ordinal));
            if (target is null)
            {
                Report($"Wi-Fi: �{WorkshopWifiSettings.Ssid}� ?? ??????? ???????, ???? ?? ????????.");
                return;
            }
            if (!target.IsSupportedBand || !target.HasPassword)
            {
                Report($"Wi-Fi: �{WorkshopWifiSettings.Ssid}� ?????????? ??? ?????????? ???? 2.4 GHz.");
                return;
            }
            if (IsBusy()) return;

            Report($"Wi-Fi: ????????? ????? ? �{WorkshopWifiSettings.Ssid}�.");
            var result = await _robot.ConnectRobotWifiAsync(
                WorkshopWifiSettings.Ssid, WorkshopWifiSettings.InitialPassword, true, token);
            if (!IsCurrent()) return;
            if (!result.IsSuccess)
            {
                Report($"Wi-Fi: ???????????? ?? ???????. {result.Description}");
                return;
            }

            for (var attempt = 0; attempt < 3; attempt++)
            {
                await Task.Delay(TimeSpan.FromSeconds(attempt == 0 ? 1 : 2), token);
                var confirmed = await _robot.GetRobotNetworkInfoAsync(token);
                if (!IsCurrent()) return;
                if (!string.Equals(confirmed?.Ssid, WorkshopWifiSettings.Ssid, StringComparison.Ordinal))
                    continue;
                _workspaceWifiConnected = true;
                _lastRobotWifiSsid = confirmed.Ssid;
                _lastRobotWifiReportedAt = DateTimeOffset.UtcNow;
                Report($"Wi-Fi: ????? ????????? ? �{WorkshopWifiSettings.Ssid}�, SSID ???????????.");
                return;
            }
            Report("Wi-Fi: ??????? ???????, ?? ??????????? SSID ???? ?? ???????????.");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error)
        {
            // Do not record credentials, outgoing protobuf frames, or their contents.
            Report($"???????????? Wi-Fi ?? ????????? ({error.GetType().Name}).");
        }
        finally
        {
            if (ReferenceEquals(_preferredWifiCheckCancellation, cancellation))
                _preferredWifiCheckCancellation = null;
            cancellation.Dispose();
        }
    }

    private void WorkspaceNavigationButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not WpfButton button || button.Tag is not string mode) return;
        _nodesWindow.ShowAndActivate(OwnerWindow, mode);
        HighlightNavigation(mode);
    }

    private void HighlightNavigation(string mode)
    {
        if (mode is "systems" or "electronics")
            _ = RefreshElectronicsConnectivityAsync();

        foreach (var (button, _, _) in NavigationItems)
        {
            var selected = string.Equals(button.Tag?.ToString(), mode, StringComparison.OrdinalIgnoreCase) ||
                           mode == "tests" && string.Equals(button.Tag?.ToString(), "tests", StringComparison.OrdinalIgnoreCase);
            button.Background = selected
                ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(31, 106, 91))
                : System.Windows.Media.Brushes.Transparent;
            button.Foreground = System.Windows.Media.Brushes.White;
        }
    }

    private int _electronicsConnectivityRefreshInFlight;

    private async Task RefreshElectronicsConnectivityAsync()
    {
        if (!_robot.IsConnected || _nodesWindow is null ||
            Interlocked.Exchange(ref _electronicsConnectivityRefreshInFlight, 1) != 0)
            return;

        try
        {
            // PDT_INFO 54 is the MamoSuite Connect Checking endpoint.  It must
            // be requested when the Electronics page is opened; passive BLE/RSSI
            // telemetry does not populate the module rows.
            await RunServiceRequestAsync(() => _robot.RequestConnectivityCheckAsync());
        }
        catch (Exception error)
        {
            CaptureUiMarker("ELECTRONICS CONNECTIVITY AUTO-PROBE FAILED", error.Message);
        }
        finally
        {
            Volatile.Write(ref _electronicsConnectivityRefreshInFlight, 0);
        }
    }

    private void ScanButton_Click(object sender, RoutedEventArgs e)
    {
        _visibleDevices.Clear();
        _visibleAddresses.Clear();
        _serverModelLookupRequested.Clear();
        _robot.StartScan();
    }

    private async void ConnectButton_Click(object sender, RoutedEventArgs e)
    {
        if (_robot.IsConnected)
        {
            await DisconnectRobotAsync();
            return;
        }
        if (DeviceList.SelectedItem is not BleDeviceItem device)
        {
            MessageBox.Show(OwnerWindow, "???????? ?????? ? ??????.", "LUBA Service Lab");
            return;
        }

        await RunUiActionAsync(async () =>
        {
            await StopAutomaticPollingAsync();
            _nodesWindow.ResetLiveTelemetry();
            _hasErrorHistory = false;
            _activeErrors.Clear();
            _robotNotifications.Clear();
            _currentRobotAlerts.Clear();
            _currentRobotNotificationAlerts.Clear();
            _robotNotificationKeys.Clear();
            _lastRobotNotificationFingerprintByKind.Clear();
            _lastRobotErrorFingerprintAt.Clear();
            _activeErrorNotificationKeys.Clear();
            _unreadRobotNotifications = 0;
            ResetRobotNotificationToast();
            UpdateActiveErrorsHeader();
            _lastRobotReportedSoc = null;
            _lastRobotReportedSocAt = null;
            _lastBmsLevel = null;
            _nodesWindow.SetRobotName(device.Name);
            Interlocked.Increment(ref _connectedRobotGeneration);
            _connectedDevice = device;
            RobotNameHeaderText.Text = device.Name;
            RobotNameHeaderText.ToolTip = $"BLE-??? ????????????? ??????: {device.Name}";
            ApplyConnectedRobotMetadata(device.Name, null);
            ApplyRobotIdentity(device, _robot.Profile);
            LoadRobotNotificationHistory();
            _nodesWindow.ConfigureTelemetryPerformance(_robot.Profile.IsMini);
            await _robot.ConnectAsync(device);
            await _capture.StartAsync(device.Name);
            CapturePathText.Text = _capture.CurrentPath ?? string.Empty;
            _nodesWindow.SetCapturePath(_capture.CurrentPath);
            await _robot.SendSyncAsync();
            await Task.Delay(180);
            await _robot.RequestSystemSnapshotAsync();
            await Task.Delay(650);
            // v0.41.3: an UNKNOWN/not-yet-decoded system status is not proof of an active task.
            // Enter read-only only from positive evidence: a known work/return status or live motion.
            var working = _lastRobotSystemStatus is 13 or 14 or 19 or 20 or 39 or 45 or 46 or 47 ||
                          _lastWheelSpeedAbs is > 0.02 || _lastCutterRpm is > 100;
            _robot.SetReadOnlyFieldMode(working);
            StartAutomaticPolling();
            StartSystemMonitoring();
            var connectionGeneration = Interlocked.Read(ref _connectedRobotGeneration);
            BeginPreferredRobotWifiCheck(connectionGeneration);
            _ = RefreshErrorHistoryAfterConnectAsync(connectionGeneration);
            _ = RefreshConnectedRobotMetadataAsync(device, connectionGeneration);
            _ = RefreshMatchingServerRobotAsync();
            if (!working) _ = InitializeServiceCapabilitiesAsync();
            else ServiceModeHeaderText.Text = "READ ONLY � LIVE ON";
            _nodesWindow.SetErrorHistoryStatus(
                "????????? ??????? ?????????. ??????? ?? ?????? ?????? ????? ????????? ????????????? ? ????.");
            UpdateConnectionHealth();
        });
    }

    private void ApplyConnectedRobotMetadata(string robotName, MammotionServiceMetadata? serviceMetadata)
    {
        var normalizedModel = RobotProfileCatalog.NormalizeProductName(serviceMetadata?.ProductModelName)
            ?? RobotProfileCatalog.NormalizeProductName(_connectedDevice?.ProductModelName);
        if (serviceMetadata is not null) serviceMetadata = serviceMetadata with { ProductModelName = normalizedModel };
        if (!string.IsNullOrWhiteSpace(normalizedModel) && _connectedDevice is not null)
        {
            _connectedDevice.ProductModelName = normalizedModel;
            _robotModelCache.Save(_connectedDevice.Address, robotName, normalizedModel);
        }
        _serverSelectedDetails = null;
        ServerRobotDetailsText.Text = $"?????????? ????????? ???????? {robotName}.";
        _serviceMetadata = serviceMetadata;
        _lastTotalMileageMeters = null;
        _lastTotalWorkSeconds = null;
        _lastBatteryCycles = null;
        // Never let an absent/stale service lookup discard a family backed by
        // firmware RX (especially LB2PL / LUBA 3).
        var verifiedHardware = _robot.Profile.HardwareCode;
        _robot.ConfigureProductModel(normalizedModel ?? (_robot.Profile.Generation > 0 ? _robot.Profile.ProductName : null),
            verifiedHardware == "UNKNOWN" ? null : verifiedHardware);
        _liftMinimum = 25;
        _liftMaximum = 70;
        _nodesWindow.ConfigureProductModel(serviceMetadata?.ProductModelName, _liftMinimum, _liftMaximum);
        ProductNameHeaderText.Text = normalizedModel ?? (_robot.Profile.Generation > 0
            ? _robot.Profile.ProductName : "?????? ?? ???????");
        ProductNameHeaderText.ToolTip = serviceMetadata?.ProductModelName is null
            ? "Product Name ??????????? ? ????????? ?????? Mammotion Kit ??? ????? ??????."
            : $"Product Name ?? ?????????? ?????? Mammotion Kit\n{serviceMetadata.Source}";

        if (serviceMetadata?.WarrantyEnd is DateTime serviceEnd)
        {
            var start = serviceMetadata.WarrantyStart ?? serviceEnd.AddYears(-2);
            _warrantyStore.Save(new WarrantyRecord
            {
                RobotName = robotName,
                StartDate = start,
                EndDate = serviceEnd
            });
            _nodesWindow.SetRobotName(robotName);
        }

        ApplyLocalProductTooltip();

        // Warranty metadata is still stored for reports, but intentionally does not occupy
        // the live connection bar: that space belongs to state, active errors and freshness.
    }

    private async Task RefreshConnectedRobotMetadataAsync(BleDeviceItem device, long generation)
    {
        var metadata = await Task.Run(() => MammotionKitMetadataReader.TryRead(device.Name));
        if (generation != Interlocked.Read(ref _connectedRobotGeneration) ||
            _connectedDevice?.Address != device.Address) return;
        await Dispatcher.InvokeAsync(() =>
        {
            ApplyConnectedRobotMetadata(device.Name, metadata);
            ApplyRobotIdentity(device, _robot.Profile);
        });
    }

    private async void RefreshProductModelButton_Click(object sender, RoutedEventArgs e)
    {
        var robotName = _connectedDevice?.Name ?? (DeviceList.SelectedItem as BleDeviceItem)?.Name;
        if (string.IsNullOrWhiteSpace(robotName))
        {
            MessageBox.Show(OwnerWindow, "??????? ???????? ??? ?????????? ??????.", "????????? ??????",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var metadata = await Task.Run(() => MammotionKitMetadataReader.TryRead(robotName));
        ApplyConnectedRobotMetadata(robotName, metadata);
        if (_connectedDevice is not null) ApplyRobotIdentity(_connectedDevice, _robot.Profile);
        if (_connectedDevice is not null && _mammotionService.IsAuthenticated)
            await RefreshMatchingServerRobotAsync();
        if (ProductNameHeaderText.Text == "?????? ?? ???????")
            MessageBox.Show(OwnerWindow,
                "Product Model Name ?? ??????. ????????? ????????? ??????????? ? ?????? BLE-??? ????????????? ??????.",
                "?????? ?? ???????", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void ApplyRobotIdentity(BleDeviceItem device, RobotProfile profile)
    {
        _connectedIdentity = RobotIdentity.Create(device.Name, profile.ProductName,
            profile.HardwareCode, device.Address);
        _chargingSessions.SetRobot(_connectedIdentity);
        _nodesWindow.SetRobotIdentity(_connectedIdentity, profile);
        _errorHistoryStore.SetRobot(_connectedIdentity);
        if (!string.Equals(_loadedLocalErrorHistoryKey, _connectedIdentity.StableKey,
                StringComparison.OrdinalIgnoreCase))
        {
            _loadedLocalErrorHistoryKey = _connectedIdentity.StableKey;
            _ = LoadSavedErrorHistoryAsync(_connectedIdentity, Interlocked.Read(ref _connectedRobotGeneration));
        }
        _nodesWindow.SetChargingSessions(_chargingSessions.LoadSessions(
            _connectedIdentity.StableKey, _connectedIdentity.RobotName));
        if (_serverSelectedDetails is not null)
            ApplyServerRobotDetails(_serverSelectedDetails, configureProductProfile: false);
        else
        {
            var trustedName = RobotProfileCatalog.NormalizeProductName(_connectedDevice?.ProductModelName);
            // Cached product labels written by v0.56.3 may say LUBA 2 even
            // though current LB2PL firmware proves this is a LUBA 3 chassis.
            if (profile.HardwareCode == "LB2PL" &&
                trustedName?.StartsWith("LUBA 2", StringComparison.OrdinalIgnoreCase) == true)
            {
                trustedName = null;
                _connectedDevice!.ProductModelName = profile.ProductName;
                _robotModelCache.Save(_connectedDevice.Address, _connectedDevice.Name, profile.ProductName);
            }
            var displayProductName = trustedName ?? profile.ProductName;
            ProductNameHeaderText.Text =
                displayProductName.Equals("Unknown product", StringComparison.OrdinalIgnoreCase) ||
                displayProductName.Equals("Mammotion mower", StringComparison.OrdinalIgnoreCase)
                    ? (profile.Generation == 2 ? "LUBA 2" : "?????? ?? ????????????")
                    : displayProductName;
            ApplyLocalProductTooltip();
        }
        _liftMinimum = 25;
        _liftMaximum = 70;
        ProfileHeaderText.Text = profile.HardwareCode;
        ProfileHeaderText.ToolTip = $"?????????? ???????: {profile.HardwareCode}. ??? ?? ???????????? ???????? ??????.";
        ProfileHeaderText.Foreground = (System.Windows.Media.Brush)FindResource(
            profile.HardwareCode == "UNKNOWN" ? "WarnBrush" : "AccentBrush");
        NavSystemsButton.IsEnabled = true;
        NavSystemsButton.ToolTip = "????????? MCU, IMU, ??????, ????? ? ????? ? ???????? ???????";
        LidarHeaderIcon.Foreground = (System.Windows.Media.Brush)FindResource(
            profile.Capabilities.Lidar ? "AccentBrush" : "MutedBrush");
        LidarHeaderIcon.ToolTip = profile.Capabilities.Lidar
            ? "LiDAR ?????????????? ??????? ???????"
            : "LiDAR ?? ??????? ??? ??????? ??????";
    }

    private async Task LoadSavedErrorHistoryAsync(RobotIdentity identity, long generation)
    {
        var savedErrors = await Task.Run(() => _errorHistoryStore.LoadFor(identity));
        if (savedErrors.Entries.Count == 0 || generation != Interlocked.Read(ref _connectedRobotGeneration)) return;
        await Dispatcher.InvokeAsync(() => _nodesWindow.ApplyErrorHistory(savedErrors));
    }

    private void RobotOnProfileChanged(RobotProfile profile) => _ = Dispatcher.BeginInvoke(new Action(() =>
    {
        if (_connectedDevice is not null) ApplyRobotIdentity(_connectedDevice, profile);
        StatusText.Text = $"??????? ?????????: {profile.DisplayName} � " +
                          $"LiDAR: {(profile.Capabilities.Lidar ? "??" : "???")}";
    }));

    private async Task InitializeServiceCapabilitiesAsync()
    {
        Exception? lastError = null;
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            await Dispatcher.InvokeAsync(() =>
            {
                StatusText.Text = $"????????????? {_robot.Profile.HardwareCode}: PDT {attempt}/3.";
                ServiceModeHeaderText.Text = $"PDT {attempt}/3 � LIVE ON";
            });
            try
            {
                await _robot.EnterServiceModeAsync();
                await Dispatcher.InvokeAsync(() =>
                {
                    StatusText.Text = $"????????????? ????????? � {_robot.Profile.DisplayName}";
                    ServiceModeHeaderText.Text = "PDT ON � LIVE ON";
                });
                if (_robot.Profile.Capabilities.Lidar)
                    await _robot.RequestLidarHealthAsync();

                // PDT_INFO 54 is operator-initiated, not a startup background probe.
                // Auto mode is an explicit opt-in via the Electronics checkbox.
                return;
            }
            catch (Exception error)
            {
                lastError = error;
                if (attempt < 3) await Task.Delay(450 * attempt);
            }
        }
        await Dispatcher.InvokeAsync(() =>
        {
            StatusText.Text = $"BLE ? ??????? ????????; PDT ????? ???????? ??? ??????? ?????: {lastError?.Message}";
            ServiceModeHeaderText.Text = "PDT RETRY � LIVE ON";
        });
    }

    private async Task RunGuidedDiagnosticAsync(GuidedDiagnosticKind kind)
    {
        if (!_robot.IsConnected)
        {
            _nodesWindow.ApplyGuidedDiagnosticFailure(kind, "??????? ?????????? ?????? ?? BLE.");
            return;
        }
        using var serviceTraffic = _bleWorkload.Enter(BleWorkloadMode.Service);
        var isolateAgc = kind == GuidedDiagnosticKind.GnssAgc;
        var restartPolling = isolateAgc && _automaticPollingTask is not null;
        try
        {
            if (isolateAgc)
            {
                _prioritySystemDiagnosticPending = true;
                StatusText.Text = "AGCL: ??????????????? ?????????? ? ??????? PDT.";
                await StopAutomaticPollingAsync();
            }
            var result = await _robot.RunGuidedDiagnosticAsync(kind);
            _nodesWindow.ApplyGuidedDiagnosticResult(result);
            StatusText.Text = $"{result.Title}: {(result.Passed ? "PASS" : "FAIL")} � {result.Summary}";
        }
        catch (Exception error)
        {
            _nodesWindow.ApplyGuidedDiagnosticFailure(kind, error.Message);
            StatusText.Text = $"????????? ???? ?? ????????: {error.Message}";
        }
        finally
        {
            if (isolateAgc)
            {
                _prioritySystemDiagnosticPending = false;
                if (restartPolling && _robot.IsConnected) StartAutomaticPolling();
            }
        }
    }

    private async Task DisconnectRobotAsync()
    {
        _manualDisconnectInProgress = true;
        try
        {
        _reconnectCancellation?.Cancel();
        _preferredWifiCheckCancellation?.Cancel();
        _complexScenarioCancellation?.Cancel();
        await StopLiftCycleAsync();
        await StopWheelTestAsync();
        await StopCuttingTestAsync();
        await StopAutomaticPollingAsync();
        await StopSystemMonitoringAsync();
        await RestoreAutoMapLoraAsync();
        await _robot.DisconnectAsync();
        await _capture.StopAsync();
        _lastRobotReportedSoc = null;
        _lastRobotReportedSocAt = null;
        _lastBmsLevel = null;
        _lastBmsCurrent = null;
        _lastBmsChargeState = null;
        _lastBmsSampleAt = null;
        _lastStationTemperature = null;
        _lastRobotSystemStatus = null;
        _lastSystemStatusAt = null;
        _workspaceWifiConnected = null;
        _lastRobotWifiSsid = null;
        _lastRobotWifiReportedAt = null;
        _workspaceCellularConnected = null;
        _workspaceVioStatus = null;
        _workspaceLidarHealthy = null;
        _lastWheelSpeedAbs = null;
        _lastCutterRpm = null;
        _lastPacketReceivedAt = DateTimeOffset.MinValue;
        Interlocked.Increment(ref _connectedRobotGeneration);
        _connectedDevice = null;
        _connectedIdentity = null;
        _hasErrorHistory = false;
        _loadedLocalErrorHistoryKey = null;
        _activeErrors.Clear();
        _currentRobotAlerts.Clear();
        _currentRobotNotificationAlerts.Clear();
        _packets.Clear();
        _chargingSessions.ObservationEnabled = true;
        _nodesWindow.ResetLiveTelemetry();
        _nodesWindow.SetChargingSessions([]);
        RobotNameHeaderText.Text = "-";
        ProductNameHeaderText.Text = "-";
        FirmwareHeaderText.Text = "-";
        SocHeaderText.Text = "- %";
        HeaderVoltageText.Text = "- V";
        HeaderBatteryFill.BeginAnimation(FrameworkElement.WidthProperty, null);
        HeaderBatteryFill.BeginAnimation(UIElement.OpacityProperty, null);
        HeaderBatteryFill.Width = 0;
        HeaderBatteryFill.Opacity = 0.8;
        HeaderBatteryFill.Fill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(83, 100, 122));
        HeaderBatteryBorder.ToolTip = "?????????? - V\n??? - A";
        BleHeaderIcon.Foreground = WifiHeaderIcon.Foreground = CellularHeaderIcon.Foreground =
            VioHeaderIcon.Foreground = LidarHeaderIcon.Foreground =
            RtkHeaderIcon.Foreground = (System.Windows.Media.Brush)FindResource("MutedBrush");
        BleHeaderIcon.ToolTip = "Bluetooth: ?? ?????????";
        WifiHeaderIcon.ToolTip = "Wi-Fi: ??? ??????";
        CellularHeaderIcon.ToolTip = "4G: ??? ??????";
        VioHeaderIcon.ToolTip = "VIO: ??? ??????";
        LidarHeaderIcon.ToolTip = "LiDAR: ??? ??????";
        RtkHeaderIcon.ToolTip = "RTK: ??? ??????";
        ResetHeaderSignalIndicators();
        BleHeaderStatusText.Text = "OFF";
        CurrentStateHeaderText.Text = "??? ??????";
        UpdateMainRobotStateUi();
        UpdateActiveErrorsHeader();
        UpdateConnectionHealth();
        }
        finally
        {
            _manualDisconnectInProgress = false;
        }
    }

    private void ClearDisconnectedTelemetryUi()
    {
        _preferredWifiCheckCancellation?.Cancel();
        _lastRobotReportedSoc = null;
        _lastRobotReportedSocAt = null;
        _lastBmsLevel = null;
        _lastBmsCurrent = null;
        _lastBmsChargeState = null;
        _lastBmsSampleAt = null;
        _lastStationTemperature = null;
        _lastRobotSystemStatus = null;
        _lastSystemStatusAt = null;
        _workspaceWifiConnected = null;
        _workspaceCellularConnected = null;
        _workspaceVioStatus = null;
        _workspaceLidarHealthy = null;
        _lastWheelSpeedAbs = null;
        _lastCutterRpm = null;
        _lastRtkStatus = null;
        _lastPacketReceivedAt = DateTimeOffset.MinValue;
        _packets.Clear();
        _activeErrors.Clear();
        _currentRobotAlerts.Clear();
        _currentRobotNotificationAlerts.Clear();
        _hasErrorHistory = false;
        _loadedLocalErrorHistoryKey = null;
        _chargingSessions.ObservationEnabled = true;
        _nodesWindow.ResetLiveTelemetry();
        RobotNameHeaderText.Text = "-";
        ProductNameHeaderText.Text = "-";
        ProductNameHeaderText.ToolTip = "?????? ????? ????????? ????? ?????????????? ????? ? ???????.";
        FirmwareHeaderText.Text = "-";
        ProfileHeaderText.Text = "-";
        ServerRobotDetailsText.Text = "BLE-????? ????????; ???????? ?????? ??????? ?? ???????????????.";
        SocHeaderText.Text = "- %";
        HeaderVoltageText.Text = "- V";
        HeaderBatteryFill.BeginAnimation(FrameworkElement.WidthProperty, null);
        HeaderBatteryFill.BeginAnimation(UIElement.OpacityProperty, null);
        HeaderBatteryFill.Width = 0;
        HeaderBatteryFill.Opacity = 0.8;
        HeaderBatteryFill.Fill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(83, 100, 122));
        HeaderBatteryBorder.ToolTip = "?????????? - V\n??? - A";
        BleHeaderIcon.Foreground = WifiHeaderIcon.Foreground = CellularHeaderIcon.Foreground =
            VioHeaderIcon.Foreground = LidarHeaderIcon.Foreground =
            RtkHeaderIcon.Foreground = (System.Windows.Media.Brush)FindResource("MutedBrush");
        WifiHeaderIcon.ToolTip = "Wi-Fi: ??? ??????";
        CellularHeaderIcon.ToolTip = "4G: ??? ??????";
        VioHeaderIcon.ToolTip = "VIO: ??? ??????";
        LidarHeaderIcon.ToolTip = "LiDAR: ??? ??????";
        RtkHeaderIcon.ToolTip = "RTK: ??? ??????";
        ResetHeaderSignalIndicators();
        BleHeaderStatusText.Text = "OFF";
        CurrentStateHeaderText.Text = "??? ???????????";
        UpdateMainRobotStateUi();
        UpdateActiveErrorsHeader();
    }

    private async void SyncButton_Click(object sender, RoutedEventArgs e) =>
        await RunUiActionAsync(_robot.SendSyncAsync);

    private async void SnapshotButton_Click(object sender, RoutedEventArgs e) =>
        await RunUiActionAsync(_robot.RequestSystemSnapshotAsync);

    private async void BatteryButton_Click(object sender, RoutedEventArgs e)
    {
        BatteryButton.IsEnabled = false;
        try
        {
            await RunUiActionAsync(() => _robot.RequestDiagnosticAsync(SafeDiagnosticCommand.Battery));
        }
        finally
        {
            BatteryButton.IsEnabled = true;
        }
    }

    private async void WheelsButton_Click(object sender, RoutedEventArgs e) =>
        await RunUiActionAsync(() => _robot.RequestDiagnosticAsync(SafeDiagnosticCommand.WheelMotors));

    private async void CuttersButton_Click(object sender, RoutedEventArgs e) =>
        await RunUiActionAsync(() => _robot.RequestDiagnosticAsync(SafeDiagnosticCommand.CuttingMotors));

    private async void LiftButton_Click(object sender, RoutedEventArgs e) =>
        await RunUiActionAsync(() => _robot.RequestDiagnosticAsync(SafeDiagnosticCommand.LiftMechanism));

    private void OpenNodesWindowButton_Click(object sender, RoutedEventArgs e) =>
        _nodesWindow.ShowAndActivate(OwnerWindow);

    private void OpenNodeCard_Click(object sender, RoutedEventArgs e)
    {
        var node = (sender as WpfButton)?.Tag?.ToString();
        _nodesWindow.ShowAndActivate(OwnerWindow, node);
    }

    private async void OpenErrorsWindowButton_Click(object sender, RoutedEventArgs e)
        => await OpenErrorHistoryAsync();

    private async Task OpenErrorHistoryAsync()
    {
        _nodesWindow.ShowAndActivate(OwnerWindow, "history");
        // Opening the tab is intentionally UI-only. A BLE history read can take several
        // seconds and must never block navigation; the user can explicitly repeat it from
        // inside the section while automatic collection continues in the background.
        if (!_hasErrorHistory)
            _nodesWindow.SetErrorHistoryStatus(_robot.IsConnected
                ? "??????? ??? ?? ?????????. ??????? �????????? ??????� ???? ????????? ???????? ??????????."
                : "???????????? ? ??????. ??????????? ????????? ??????? ????????? ?????????.");
        await Task.CompletedTask;
    }

    private async Task RefreshErrorHistoryAsync(bool showFailure)
    {
        if (!_robot.IsConnected)
        {
            _nodesWindow.SetErrorHistoryStatus("??????? ???????????? ? ??????.", true);
            return;
        }

        _nodesWindow.SetErrorHistoryLoading("????? ??????? ?? ????????? ??????? ? ?????? ??????.");
        try
        {
            var history = await MergeErrorHistoryAsync(await _robot.RequestErrorHistoryAsync());
            _hasErrorHistory = true;
            _nodesWindow.ApplyErrorHistory(history);
        }
        catch (Exception error)
        {
            _nodesWindow.SetErrorHistoryStatus(error.Message, true);
            if (showFailure)
                MessageBox.Show(OwnerWindow, error.Message, "??????? ??????", MessageBoxButton.OK,
                    MessageBoxImage.Warning);
        }
    }

    private async Task RefreshErrorHistoryAfterConnectAsync(long generation)
    {
        try
        {
            // AGCL/PDT startup has transport priority. History is still automatic, but starts
            // only after the first service window so it cannot starve positioning telemetry.
            await Task.Delay(_robot.Profile.IsMini ? 6500 : 3500);
            for (var wait = 0; wait < 20 && _prioritySystemDiagnosticPending; wait++)
                await Task.Delay(250);
            if (generation != Interlocked.Read(ref _connectedRobotGeneration) || !_robot.IsConnected || _hasErrorHistory)
                return;
            if (_robot.IsErrorHistoryReadActive) return;
            await Dispatcher.InvokeAsync(() =>
                _nodesWindow.SetErrorHistoryLoading("????????????? ????? ??????? ?????? ?? ?????? ??????."));
            var history = await MergeErrorHistoryAsync(await _robot.RequestErrorHistoryAsync());
            if (generation != Interlocked.Read(ref _connectedRobotGeneration) || !_robot.IsConnected) return;
            await Dispatcher.InvokeAsync(() =>
            {
                _hasErrorHistory = true;
                _nodesWindow.ApplyErrorHistory(history);
            });
        }
        catch (InvalidOperationException error) when (error.Message.Contains("??? ???????????", StringComparison.OrdinalIgnoreCase))
        {
            // A manual read won the race; its normal completion path updates the same UI.
        }
        catch (Exception error)
        {
            if (generation != Interlocked.Read(ref _connectedRobotGeneration)) return;
            await Dispatcher.InvokeAsync(() => _nodesWindow.SetErrorHistoryStatus(
                $"?????????????? ?????? ??????? ?? ?????????: {error.Message}. ???????? ?????? �????????? ??????�.", true));
        }
    }

    private async void SetLiftHeightButton_Click(object sender, RoutedEventArgs e)
    {
        var height = (int)Math.Round(LiftHeightSlider.Value);
        SetLiftHeightButton.IsEnabled = false;
        try
        {
            await RunUiActionAsync(() => SetLiftHeightFromNodesAsync(height));
        }
        finally
        {
            SetLiftHeightButton.IsEnabled = true;
        }
    }

    private async Task SetLiftHeightFromNodesAsync(int height)
    {
        CaptureUiMarker("ACTUATOR REQUEST � LIFT", $"target={height} mm; connected={_robot.IsConnected}");
        if (!_robot.IsConnected)
        {
            CaptureUiMarker("ACTUATOR BLOCKED � LIFT", "BLE disconnected");
            throw new InvalidOperationException("??????? ???????????? ? ??????.");
        }
        if (IsChargingConfirmed())
        {
            CaptureUiMarker("ACTUATOR BLOCKED � LIFT", "charging confirmed");
            throw new InvalidOperationException("????? ?????? ??????????. ??????? ??? ?? ??????? ????? ?????? ???????.");
        }
        if (_lastRobotSystemStatus is 3 or 4 or 5 or 7 or 8 || _lastWheelSpeedAbs is > 0.05 || _lastCutterRpm is > 100)
        {
            CaptureUiMarker("ACTUATOR BLOCKED � LIFT",
                $"work/motion state � status={_lastRobotSystemStatus}; wheel={_lastWheelSpeedAbs:0.000}; cutter={_lastCutterRpm:0}");
            throw new InvalidOperationException("????? ???????? ??? ????????? ??????? ???????. ???? ??????? ????????????.");
        }
        if (_robot.ReadOnlyFieldMode)
        {
            CaptureUiMarker("ACTUATOR MODE RELEASE � LIFT",
                "read-only was inferred but live safety checks show stationary service conditions");
            _robot.SetReadOnlyFieldMode(false);
            ServiceModeHeaderText.Text = "SERVICE � ACTUATOR";
        }
        CaptureUiMarker("ACTUATOR DISPATCH � LIFT", $"calling SetLiftHeightAsync / liftMotorSet {height}");
        await _robot.SetLiftHeightAsync(height);
    }

    private async Task StartLiftCycleAsync(int cycles, int pauseSeconds, int stepMillimeters)
    {
        if (!_robot.IsConnected)
        {
            MessageBox.Show(OwnerWindow, "??????? ???????????? ? ??????.", "???? ???????");
            return;
        }
        if (_cuttersStartedByApp || _wheelsStartedByApp)
        {
            MessageBox.Show(OwnerWindow, "??????? ?????????? ??????? ? ???????? ??????.", "???? ???????",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (IsChargingConfirmed() || _lastRobotSystemStatus is 3 or 4 or 5 or 7 or 8 ||
            _lastWheelSpeedAbs is > 0.05 || _lastCutterRpm is > 100)
        {
            CaptureUiMarker("ACTUATOR BLOCKED � LIFT CYCLE",
                $"charging/work/motion � status={_lastRobotSystemStatus}; wheel={_lastWheelSpeedAbs:0.000}; cutter={_lastCutterRpm:0}");
            MessageBox.Show(OwnerWindow, "???? ??????? ???????? ?????? ?? ??????????? ?????? ??? ???????? ???????.",
                "???? ???????", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (_robot.ReadOnlyFieldMode)
        {
            CaptureUiMarker("ACTUATOR MODE RELEASE � LIFT CYCLE",
                "read-only was inferred but live safety checks show stationary service conditions");
            _robot.SetReadOnlyFieldMode(false);
            ServiceModeHeaderText.Text = "SERVICE � ACTUATOR";
        }

        await StopLiftCycleAsync();
        _liftCycleCancellation = new CancellationTokenSource();
        _highSpeedTelemetry = true;
        var cancellationToken = _liftCycleCancellation.Token;
        _nodesWindow.SetLiftCycleState(true,
            $"???? ??????? � ?????? {cycles} � ??? {stepMillimeters} ?? � ????? {pauseSeconds} ?");
        try
        {
            for (var cycle = 1; cycle <= cycles; cycle++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                foreach (var height in BuildLiftHeights(_liftMinimum, _liftMaximum, stepMillimeters)
                             .Concat(BuildLiftHeights(_liftMaximum, _liftMinimum, stepMillimeters).Skip(1)))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    _nodesWindow.SetLiftCycleState(true,
                        $"???? {cycle}/{cycles}: ????????? {height} ?? � ??? {stepMillimeters} ??.");
                    await _robot.SetLiftHeightAsync(height);
                    await Task.Delay(TimeSpan.FromSeconds(pauseSeconds), cancellationToken);
                }
            }
            _nodesWindow.SetLiftCycleState(false,
                $"PASS � ????????? {cycles} ??????. ????????? ??????? ??????? ???? ? ????????.");
        }
        catch (OperationCanceledException)
        {
            _nodesWindow.SetLiftCycleState(false, "???? ?????????? ??????????.");
        }
        catch (Exception error)
        {
            _nodesWindow.SetLiftCycleState(false, $"FAIL � ???? ???????: {error.Message}", true);
        }
        finally
        {
            _liftCycleCancellation?.Dispose();
            _liftCycleCancellation = null;
            UpdateHighSpeedTelemetryMode();
        }
    }

    private static IEnumerable<int> BuildLiftHeights(int from, int to, int step)
    {
        yield return from;
        var direction = Math.Sign(to - from);
        for (var value = from + direction * step;
             direction > 0 ? value < to : value > to;
             value += direction * step)
            yield return value;
        if (from != to) yield return to;
    }

    private Task StopLiftCycleAsync()
    {
        _liftCycleCancellation?.Cancel();
        return Task.CompletedTask;
    }

    private async void StartCuttersButton_Click(object sender, RoutedEventArgs e)
        => await StartCuttingTestAsync(CutterSafetyCheckBox.IsChecked == true);

    private async Task StartCuttingTestAsync(bool safetyConfirmed)
    {
        CaptureUiMarker("ACTUATOR REQUEST � CUTTING",
            $"connected={_robot.IsConnected}; status={_lastRobotSystemStatus?.ToString() ?? "null"}; " +
            $"soc={_lastBmsLevel?.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) ?? "null"}; " +
            $"bmsCurrent={_lastBmsCurrent?.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) ?? "null"}; " +
            $"chargeState={_lastBmsChargeState?.ToString("0", System.Globalization.CultureInfo.InvariantCulture) ?? "null"}; " +
            $"wheelSpeed={_lastWheelSpeedAbs?.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) ?? "null"}");
        if (!_robot.IsConnected)
        {
            CaptureUiMarker("ACTUATOR BLOCKED � CUTTING", "BLE disconnected");
            MessageBox.Show(OwnerWindow, "??????? ???????????? ? ??????.", "LUBA Service Lab");
            return;
        }
        if (_wheelsStartedByApp)
        {
            CaptureUiMarker("ACTUATOR BLOCKED � CUTTING", "wheel test already active");
            MessageBox.Show(OwnerWindow, "??????? ?????????? ???????? ??????.", "?????? ????????????",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        // v0.41.2: do not block actuator TX on UI snapshot age. Read-only polling can lag
        // behind the BLE stream even while the robot is answering wheelShow/knifeShow normally.
        // Physical confirmation happens AFTER the command from matching PDT telemetry.
        if (IsChargingConfirmed())
        {
            CaptureUiMarker("ACTUATOR BLOCKED � CUTTING", "charging confirmed");
            MessageBox.Show(OwnerWindow, "????? ?????? ??????????. ??????? ??? ?? ??????? ? ?????????? ?? ????????? ?????.",
                "?????? ????????????", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (_lastBmsLevel is < 20)
        {
            CaptureUiMarker("ACTUATOR BLOCKED � CUTTING", "SOC below 20%");
            MessageBox.Show(OwnerWindow, "????? ??????? ???? 20%. ???? ??????? ??????? ????????????.",
                "????????????? ?????", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (_lastWheelSpeedAbs is > 0.05 || _lastRobotSystemStatus is 3 or 4 or 5 or 7 or 8)
        {
            CaptureUiMarker("ACTUATOR BLOCKED � CUTTING",
                $"movement/work state � status={_lastRobotSystemStatus}; wheelSpeed={_lastWheelSpeedAbs:0.000}");
            MessageBox.Show(OwnerWindow, "?????????? ???????? ??? ???????/?????????? ????? ??????. ???? ????? ????????????.",
                "?????? ????????????", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (_robot.ReadOnlyFieldMode)
        {
            CaptureUiMarker("ACTUATOR MODE RELEASE � CUTTING",
                "read-only was inferred but live safety checks show stationary service conditions");
            _robot.SetReadOnlyFieldMode(false);
            ServiceModeHeaderText.Text = "SERVICE � ACTUATOR";
        }
        CutterTestStatusText.Text = "??????? ??????? ??????? UI � ????????? knifeSet.";
        _nodesWindow.SetCuttingRunState(false, "??????? ??????? ??????? UI � ????????? knifeSet.");
        try
        {
            CaptureUiMarker("ACTUATOR DISPATCH � CUTTING", "calling StartCuttingMotorTestAsync / knifeSet");
            await _robot.StartCuttingMotorTestAsync();
            _cuttersStartedByApp = true;
            _highSpeedTelemetry = true;
            StartCuttersButton.IsEnabled = false;
            StopCuttersButton.IsEnabled = true;
            CutterTestStatusText.Text = "???? ???????? � ???????? ?? ?????? ?????????";
            CutterTestStatusText.Foreground = (System.Windows.Media.Brush)FindResource("ErrorBrush");
            _nodesWindow.SetCuttingRunState(true, "???? ???????? � ???????? ?? ?????? ?????????");
        }
        catch (Exception error)
        {
            _cuttersStartedByApp = false;
            UpdateHighSpeedTelemetryMode();
            StartCuttersButton.IsEnabled = true;
            StopCuttersButton.IsEnabled = false;
            CutterTestStatusText.Text = "?????? ?? ??????????? - ???? ???????????";
            CutterTestStatusText.Foreground = (System.Windows.Media.Brush)FindResource("ErrorBrush");
            _nodesWindow.SetCuttingRunState(false, "?????? ?? ??????????? - ???? ???????????", true);
            MessageBox.Show(OwnerWindow, error.Message, "?? ??????? ????????? ????", MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private async void StopCuttersButton_Click(object sender, RoutedEventArgs e) =>
        await StopCuttingTestAsync();

    private async Task StopCuttingTestAsync()
    {
        if (_cuttersStartedByApp && _robot.IsConnected)
        {
            try
            {
                await _robot.StopCuttingMotorsImmediatelyAsync();
            }
            catch (Exception error)
            {
                CutterTestStatusText.Text = $"?? ??????? ??????????? ?????????: {error.Message}";
                CutterTestStatusText.Foreground = (System.Windows.Media.Brush)FindResource("ErrorBrush");
                _nodesWindow.SetCuttingRunState(true,
                    $"?? ??????? ??????????? ?????????: {error.Message}", true);
                return;
            }
        }
        _cuttersStartedByApp = false;
        UpdateHighSpeedTelemetryMode();
        StartCuttersButton.IsEnabled = true;
        StopCuttersButton.IsEnabled = false;
        CutterTestStatusText.Text = "??????? ?????? ???????????";
        CutterTestStatusText.Foreground = (System.Windows.Media.Brush)FindResource("AccentBrush");
        _nodesWindow.SetCuttingRunState(false, "??????? ?????? ???????????");
    }

    private async Task StartWheelTestAsync(double signedSpeed)
    {
        CaptureUiMarker("ACTUATOR REQUEST � WHEELS",
            $"speed={signedSpeed:0.0}; connected={_robot.IsConnected}; status={_lastRobotSystemStatus?.ToString() ?? "null"}; " +
            $"soc={_lastBmsLevel?.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) ?? "null"}; " +
            $"bmsCurrent={_lastBmsCurrent?.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) ?? "null"}; " +
            $"chargeState={_lastBmsChargeState?.ToString("0", System.Globalization.CultureInfo.InvariantCulture) ?? "null"}");
        if (!_robot.IsConnected)
        {
            CaptureUiMarker("ACTUATOR BLOCKED � WHEELS", "BLE disconnected");
            MessageBox.Show(OwnerWindow, "??????? ???????????? ? ??????.", "LUBA Service Lab");
            return;
        }
        if (_cuttersStartedByApp)
        {
            CaptureUiMarker("ACTUATOR BLOCKED � WHEELS", "cutting test already active");
            MessageBox.Show(OwnerWindow, "??????? ?????????? ??????? ??????.", "?????? ????????????",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        // v0.41.2: stale UI timestamps are not a safety interlock. The command is followed
        // by direct wheelShow confirmation, so a delayed dispatcher snapshot must not suppress TX.
        if (IsChargingConfirmed())
        {
            CaptureUiMarker("ACTUATOR BLOCKED � WHEELS", "charging confirmed");
            MessageBox.Show(OwnerWindow, "??????? ????? ? ???????? ??????? ? ?????????? ?? ????????? ?????.",
                "?????? ????????????", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (_lastBmsLevel is < 20)
        {
            CaptureUiMarker("ACTUATOR BLOCKED � WHEELS", "SOC below 20%");
            MessageBox.Show(OwnerWindow, "????? ??????? ???? 20%.", "????????????? ?????",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (_lastRobotSystemStatus is 3 or 4 or 5 or 7 or 8)
        {
            CaptureUiMarker("ACTUATOR BLOCKED � WHEELS",
                $"work/return state � status={_lastRobotSystemStatus}");
            MessageBox.Show(OwnerWindow, "????? ????????? ? ??????? ??? ?????????? ??????.",
                "?????? ????????????", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (_lastCutterRpm is > 100)
        {
            CaptureUiMarker("ACTUATOR BLOCKED � WHEELS", $"cutters already rotating � rpm={_lastCutterRpm:0}");
            MessageBox.Show(OwnerWindow, "??????? ?????? ??? ?????????. ??????? ?????????? ????.",
                "?????? ????????????", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (_robot.ReadOnlyFieldMode)
        {
            CaptureUiMarker("ACTUATOR MODE RELEASE � WHEELS",
                "read-only was inferred but live safety checks show stationary service conditions");
            _robot.SetReadOnlyFieldMode(false);
            ServiceModeHeaderText.Text = "SERVICE � ACTUATOR";
        }

        var direction = signedSpeed > 0 ? "??????" : "?????";
        // NodesWindow already showed the actuator safety confirmation. Do not ask twice.
        _nodesWindow.SetWheelRunState(false, "??????? ??????? ??????? UI � ????????? wheelSet.");
        try
        {
            CaptureUiMarker("ACTUATOR DISPATCH � WHEELS",
                $"calling StartWheelMotorTestAsync / wheelSet {signedSpeed:0.0} 0");
            await _robot.StartWheelMotorTestAsync(signedSpeed);
            _wheelsStartedByApp = true;
            _highSpeedTelemetry = true;
            _nodesWindow.SetWheelRunState(true,
                $"?????? ???????? {direction.ToUpperInvariant()} � ???????? {Math.Abs(signedSpeed):0.0}");
        }
        catch (Exception error)
        {
            _wheelsStartedByApp = false;
            UpdateHighSpeedTelemetryMode();
            _nodesWindow.SetWheelRunState(false, "?????? ?? ??????????? - ?????? ???????????", true);
            MessageBox.Show(OwnerWindow, error.Message, "?? ??????? ????????? ??????", MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private async Task StopWheelTestAsync()
    {
        if (_wheelsStartedByApp && _robot.IsConnected)
        {
            try
            {
                await _robot.StopWheelMotorsImmediatelyAsync();
            }
            catch (Exception error)
            {
                _nodesWindow.SetWheelRunState(true,
                    $"?? ??????? ??????????? ?????????: {error.Message}", true);
                return;
            }
        }
        _wheelsStartedByApp = false;
        UpdateHighSpeedTelemetryMode();
        _nodesWindow.SetWheelRunState(false, "???????? ?????? ???????????");
    }

    private async Task StartDischargeLoadAsync(DischargeLoadOptions options)
    {
        if (!_robot.IsConnected)
            throw new InvalidOperationException("??????? ???????????? ? ??????.");

        await StopDischargeLoadAsync();
        try
        {
            await _chargingSessions.CompleteActiveAsync("?????????: ??????? ???? ????????");
            _chargingSessions.ObservationEnabled = false;
            _nodesWindow.SetChargingSuppressed(true);
            await _robot.StartDischargeLoadAsync(options);
            _cuttersStartedByApp = options.CuttingMotors;
            _wheelsStartedByApp = options.Wheels;
            _highSpeedTelemetry = options.CuttingMotors || options.Wheels || options.LiftMechanism;
            if (options.CuttingMotors)
                _nodesWindow.SetCuttingRunState(true, "???? ???????? � ???? ????????");
            if (options.Wheels)
                _nodesWindow.SetWheelRunState(true,
                    $"?????? ???????? � ???? ???????? � ???????? {options.WheelSpeed:0.0}");

            if (options.LiftMechanism)
            {
                _liftCycleCancellation = new CancellationTokenSource();
                _dischargeLiftTask = RunDischargeLiftLoadAsync(_liftCycleCancellation.Token);
                _nodesWindow.SetLiftCycleState(true,
                    $"?????? ?????????? ??????? ???????? {_liftMinimum}  {_liftMaximum} ??");
            }
        }
        catch
        {
            await StopDischargeLoadAsync();
            throw;
        }
    }

    private async Task UpdateDischargeWheelSpeedAsync(double speed)
    {
        if (!_wheelsStartedByApp)
            throw new InvalidOperationException("???????? ?????? ?? ???????? ? ??????? ????.");
        await _robot.UpdateWheelMotorTestSpeedAsync(speed);
        _nodesWindow.SetWheelRunState(true,
            $"?????? ???????? � ???? ???????? � ???????? ???????? ?? {speed:0.0}");
    }

    private async Task RunDischargeLiftLoadAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await _robot.SetLiftHeightAsync(_liftMinimum);
                await Task.Delay(800, cancellationToken);
                await _robot.SetLiftHeightAsync(_liftMaximum);
                await Task.Delay(800, cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception error)
        {
            await Dispatcher.InvokeAsync(new Action(() =>
                _nodesWindow.SetLiftCycleState(false, $"?????? ???????? ?? ????????: {error.Message}", true)));
        }
    }

    private async Task StopDischargeLoadAsync()
    {
        _liftCycleCancellation?.Cancel();
        if (_dischargeLiftTask is not null)
        {
            try { await _dischargeLiftTask; } catch { }
            _dischargeLiftTask = null;
        }
        _liftCycleCancellation?.Dispose();
        _liftCycleCancellation = null;
        _nodesWindow.SetLiftCycleState(false, "??????????? ???????? ??????? ???????????");

        await StopWheelTestAsync();
        await StopCuttingTestAsync();
        _chargingSessions.ObservationEnabled = true;
        _nodesWindow.SetChargingSuppressed(false);
        UpdateHighSpeedTelemetryMode();
    }

    private async Task StartStressTestAsync(StressTestRequest request)
    {
        if (_stressTestCancellation is not null)
            throw new InvalidOperationException("Stress Test ??? ???????????.");
        if (!_robot.IsConnected)
            throw new InvalidOperationException("??????? ???????????? ? ??????.");
        if (_lastBmsSampleAt is null || DateTimeOffset.Now - _lastBmsSampleAt.Value > TimeSpan.FromSeconds(10))
            throw new InvalidOperationException("??? ?????? BMS-??????????. ????????? ?????????? ??????? ????? ????????.");
        if (_lastBmsLevel is < 20)
            throw new InvalidOperationException("SOC ???? 20%. Stress Test ???????????? ?? ??????? ???????.");
        if (IsChargingConfirmed())
            throw new InvalidOperationException("??????? ????? ? ???????? ??????? ????? Stress Test.");
        if (_lastRobotSystemStatus is 3 or 4 or 5 or 7 or 8)
            throw new InvalidOperationException("????? ????????? ? ???????/?????????? ??????. ??????? ?????????? ??????? ??????.");

        var selected = string.Join(", ", new[]
        {
            request.Wheels ? "??????" : null,
            request.CuttingMotors ? "????" : null,
            request.Lift ? "??????" : null
        }.Where(value => value is not null));
        var confirmation = MessageBox.Show(OwnerWindow,
            $"????? ??????? Full System Stress Test ?? {DurationTextFormatter.Format(request.Duration)}.\n" +
            $"???????? ????????: {selected}.\n\n" +
            "????? ?????? ???? ??????? ?????????? ?? ????????? ?????? ? ????????? ?????????? ???????? ? ??????. " +
            "?????? ?????????? ???? ?????????? ??????? ???????? ???????. ???????????",
            "????????? Stress Test?", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (confirmation != MessageBoxResult.Yes)
            throw new InvalidOperationException("?????? Stress Test ??????? ?????????????.");

        await StopDischargeLoadAsync();
        _stressTestCancellation = new CancellationTokenSource();
        var token = _stressTestCancellation.Token;
        var startedAt = DateTimeOffset.Now;
        var seed = unchecked((int)(startedAt.UtcTicks ^ _connectedRobotGeneration));
        var random = new Random(seed);
        _nodesWindow.BeginStressTest(request, _capture.CurrentPath);
        _nodesWindow.RecordStressCommand("SEED", seed.ToString(System.Globalization.CultureInfo.InvariantCulture), 0);
        if (request.Wheels)
            _nodesWindow.RecordStressCommand("PROFILE LIMITATION",
                "??????? ?????????????? PDT API ?????? ????? speed command ??? ?????; ??????????? Left/Right commands ?? ???????????.", 0);
        if (request.CuttingMotors)
            _nodesWindow.RecordStressCommand("PROFILE LIMITATION",
                "??? ????? ???????????? ?????? ON/OFF ???????; LOW/MID/HIGH ?? ??????????? ?????????? RPM target.", 0);
        _chargingSessions.ObservationEnabled = false;
        _nodesWindow.SetChargingSuppressed(true);
        _highSpeedTelemetry = true;

        var cuttersRunning = false;
        var wheelsRunning = false;
        var currentWheelPercent = 0d;
        var currentCutterPercent = 0d;
        var phaseIndex = 0;
        var liftTargets = new[] { _liftMinimum, Math.Clamp(_liftMinimum + 10, _liftMinimum, _liftMaximum), _liftMaximum,
            Math.Clamp(_liftMaximum - 15, _liftMinimum, _liftMaximum) };
        var nextPeakAt = startedAt.AddSeconds(request.PeakLoadEnabled
            ? random.Next(request.PeakIntervalMinSeconds, request.PeakIntervalMaxSeconds + 1)
            : int.MaxValue / 1000);
        // Workshop-only plan: no lawn navigation, independent side commands or unverified knife RPM writes.

        async Task SetWheelsAsync(double percent, bool peak = false)
        {
            if (!request.Wheels) return;
            var limited = Math.Clamp(Math.Abs(percent), 0, request.MaximumWheelPercent);
            if (limited > 0 && _nodesWindow.IsStressActuatorGroupSuppressed("WHEEL"))
                limited = 0;
            if (limited > 0)
            {
                var factor = _nodesWindow.GetStressThermalLoadFactor();
                limited = factor < 0.15 ? 0 : limited * factor;
            }
            if (limited < 1)
            {
                if (wheelsRunning)
                {
                    await _robot.StopWheelMotorsImmediatelyAsync();
                    wheelsRunning = false;
                    _wheelsStartedByApp = false;
                }
                currentWheelPercent = 0;
                _nodesWindow.RecordStressCommand("MOTOR STOP", "wheels=0%", CalculateLoad(), 0);
                return;
            }
            var signedSpeed = Math.Clamp(limited / 100.0 * 1.2, 0.2, 1.2) * Math.Sign(percent == 0 ? 1 : percent);
            if (!wheelsRunning)
            {
                await _robot.StartWheelMotorTestAsync(signedSpeed);
                wheelsRunning = true;
                _wheelsStartedByApp = true;
            }
            else await _robot.UpdateWheelMotorTestSpeedAsync(signedSpeed);
            currentWheelPercent = Math.CopySign(limited, percent);
            _nodesWindow.SetWheelRunState(true, $"STRESS � wheels {currentWheelPercent:+0;-0;0}%");
            _nodesWindow.RecordStressCommand(peak ? "MOTOR PEAK" : "MOTOR LOAD",
                $"wheel command {currentWheelPercent:+0;-0;0}% � speed command {signedSpeed:+0.00;-0.00;0.00}",
                CalculateLoad(), currentWheelPercent);
        }

        async Task SetCuttersAsync(bool enabled, bool peak = false)
        {
            if (!request.CuttingMotors) return;
            if (_nodesWindow.IsStressActuatorGroupSuppressed("CUTTING") ||
                _nodesWindow.GetStressThermalLoadFactor() < 0.4)
                enabled = false;
            if (enabled && !cuttersRunning)
            {
                await _robot.StartCuttingMotorTestAsync();
                cuttersRunning = true;
                _cuttersStartedByApp = true;
                currentCutterPercent = 100;
                _nodesWindow.SetCuttingRunState(true, "STRESS � cutters ON");
                _nodesWindow.RecordStressCommand(peak ? "CUTTING PEAK" : "CUTTING START",
                    "cutting command ON (protocol has no verified variable RPM command)", CalculateLoad(), cutterCommandPercent: 100);
            }
            else if (!enabled && cuttersRunning)
            {
                await _robot.StopCuttingMotorsImmediatelyAsync();
                cuttersRunning = false;
                _cuttersStartedByApp = false;
                currentCutterPercent = 0;
                _nodesWindow.SetCuttingRunState(false, "STRESS � cutters OFF");
                _nodesWindow.RecordStressCommand("CUTTING STOP", "cutting command OFF", CalculateLoad(), cutterCommandPercent: 0);
            }
        }

        // A failed actuator command isolates only that *verified control group*.
        // Hard sensor, power and communication interlocks still abort active load.
        async Task TrySetWheelsAsync(double percent, bool peak = false)
        {
            try { await SetWheelsAsync(percent, peak); }
            catch (OperationCanceledException) { throw; }
            catch (Exception error)
            {
                _nodesWindow.SuppressStressActuatorGroup("WHEEL", $"??????? ???????: {error.Message}");
                try { await _robot.StopWheelMotorsImmediatelyAsync(); }
                catch (Exception stopError)
                {
                    _nodesWindow.RecordStressAnomaly("wheel-stop-unconfirmed", "SAFETY",
                        $"?? ???????????? ????????? ?????: {stopError.Message}", "CRITICAL");
                    throw new InvalidOperationException("Wheel STOP cannot be confirmed", stopError);
                }
                wheelsRunning = false;
                _wheelsStartedByApp = false;
                currentWheelPercent = 0;
                _nodesWindow.SetWheelRunState(false, "STRESS � wheel group isolated");
            }
        }

        async Task TrySetCuttersAsync(bool enabled, bool peak = false)
        {
            try { await SetCuttersAsync(enabled, peak); }
            catch (OperationCanceledException) { throw; }
            catch (Exception error)
            {
                _nodesWindow.SuppressStressActuatorGroup("CUTTING", $"??????? ?????: {error.Message}");
                try { await _robot.StopCuttingMotorsImmediatelyAsync(); }
                catch (Exception stopError)
                {
                    _nodesWindow.RecordStressAnomaly("cutter-stop-unconfirmed", "SAFETY",
                        $"?? ???????????? ????????? ?????: {stopError.Message}", "CRITICAL");
                    throw new InvalidOperationException("Cutting STOP cannot be confirmed", stopError);
                }
                cuttersRunning = false;
                _cuttersStartedByApp = false;
                currentCutterPercent = 0;
                _nodesWindow.SetCuttingRunState(false, "STRESS � cutter group isolated");
            }
        }

        double CalculateLoad()
        {
            var wheel = request.Wheels ? Math.Min(100, Math.Abs(currentWheelPercent)) * 0.45 : 0;
            var cutter = request.CuttingMotors ? currentCutterPercent * 0.45 : 0;
            var lift = request.Lift ? 10 : 0;
            var divisor = (request.Wheels ? 45 : 0) + (request.CuttingMotors ? 45 : 0) + (request.Lift ? 10 : 0);
            return divisor <= 0 ? 0 : (wheel + cutter + lift) / divisor * 100;
        }

        (string Stage, int Index, string Next) ResolveStage(TimeSpan elapsed)
        {
            var plan = LubaLinkInspector.Services.BenchStressPlanner.At(elapsed, request.Duration, phaseIndex,
                request.MaximumWheelPercent, request.Wheels, request.CuttingMotors, request.Lift,
                request.PeakLoadEnabled);
            return (plan.Stage, plan.Index, plan.Next);
        }

        void UpdateStage(TimeSpan elapsed)
        {
            var stage = ResolveStage(elapsed);
            _nodesWindow.UpdateStressStageProgress(elapsed, request.Duration, stage.Stage, stage.Index, stage.Next);
        }

        void CheckSafety()
        {
            token.ThrowIfCancellationRequested();
            if (!_robot.IsConnected)
                throw new InvalidOperationException("COMM LOSS: BLE-?????????? ????????.");
            if (_lastBmsSampleAt is null || DateTimeOffset.Now - _lastBmsSampleAt.Value > TimeSpan.FromSeconds(10))
                throw new InvalidOperationException("BMS telemetry stale >10 s.");
            if (_lastBmsLevel is < 10)
                throw new InvalidOperationException($"Critical battery: SOC {_lastBmsLevel:0}%.");
            var diagnosticFault = _nodesWindow.GetStressSafetyFault();
            if (!string.IsNullOrWhiteSpace(diagnosticFault))
                throw new InvalidOperationException(diagnosticFault);
        }

        try
        {
            // PREPARE: capture a short baseline before sending any actuator command.
            var prepareDuration = TimeSpan.FromSeconds(Math.Min(3, Math.Max(1.5, request.Duration.TotalSeconds * 0.03)));
            var prepareEnd = startedAt + prepareDuration;
            while (DateTimeOffset.Now < prepareEnd)
            {
                CheckSafety();
                var elapsed = DateTimeOffset.Now - startedAt;
                UpdateStage(elapsed);
                _nodesWindow.UpdateStressProgress(elapsed, request.Duration, 0, 0, "PREPARE � baseline telemetry");
                await Task.Delay(500, token);
            }

            // No early shared "StartDischargeLoad": each group is commanded independently,
            // so a recoverable group fault cannot abort an otherwise healthy workshop session.
            var cooldownStopped = false;
            while (DateTimeOffset.Now - startedAt < request.Duration)
            {
                CheckSafety();
                // Once a group has been isolated by a verified fault, remove only its active
                // load. Never restart an isolated group during the same session.
                if (_nodesWindow.IsStressActuatorGroupSuppressed("WHEEL") && wheelsRunning)
                    await TrySetWheelsAsync(0);
                if (_nodesWindow.IsStressActuatorGroupSuppressed("CUTTING") && cuttersRunning)
                    await TrySetCuttersAsync(false);
                var now = DateTimeOffset.Now;
                var elapsed = now - startedAt;
                var stage = ResolveStage(elapsed);
                UpdateStage(elapsed);
                _nodesWindow.UpdateStressProgress(elapsed, request.Duration, CalculateLoad(), 0,
                    $"{stage.Stage} � phase {phaseIndex + 1}");

                if (stage.Stage == "COOLDOWN")
                {
                    if (!cooldownStopped)
                    {
                        await SafeStopStressActuatorsAsync();
                        wheelsRunning = false;
                        cuttersRunning = false;
                        currentWheelPercent = 0;
                        currentCutterPercent = 0;
                        cooldownStopped = true;
                        _nodesWindow.RecordStressCommand("COOLDOWN", "all active actuator commands stopped; passive telemetry continues", 0,
                            request.Wheels ? 0 : null, request.CuttingMotors ? 0 : null);
                    }
                    await Task.Delay(500, token);
                    continue;
                }

                var peakStage = stage.Stage is "COMBINED PEAKS" or "SUSTAINED LOAD";
                if (request.PeakLoadEnabled && peakStage && now >= nextPeakAt)
                {
                    var peakTarget = request.Wheels ? request.MaximumWheelPercent : 0;
                    if (request.Wheels) await TrySetWheelsAsync(peakTarget, peak: true);
                    if (request.CuttingMotors) await TrySetCuttersAsync(true, peak: true);
                    double? liftTarget = null;
                    if (request.Lift && !_nodesWindow.IsStressActuatorGroupSuppressed("LIFT"))
                    {
                        liftTarget = liftTargets[(phaseIndex + 2) % liftTargets.Length];
                        await _robot.SetLiftHeightAsync((int)liftTarget.Value);
                    }
                    var sustained = stage.Stage == "SUSTAINED LOAD";
                    var loadEvent = sustained ? "SUSTAINED LOAD" : "COMBINED PEAK";
                    var loadDuration = sustained ? request.SustainedLoadSeconds : request.PeakDurationSeconds;
                    _nodesWindow.RecordStressCommand(loadEvent,
                        $"wheel={peakTarget:0}% � cutters={(request.CuttingMotors ? "ON" : "OFF")} � lift={(liftTarget?.ToString("0") ?? "OFF")} � duration={loadDuration}s",
                        100, request.Wheels ? peakTarget : null, request.CuttingMotors ? 100 : null, liftTarget);
                    var peakEnd = DateTimeOffset.Now.AddSeconds(loadDuration);
                    while (DateTimeOffset.Now < peakEnd && DateTimeOffset.Now - startedAt < request.Duration)
                    {
                        CheckSafety();
                        var peakElapsed = DateTimeOffset.Now - startedAt;
                        UpdateStage(peakElapsed);
                        _nodesWindow.UpdateStressProgress(peakElapsed, request.Duration, 100, 0,
                            sustained ? "SUSTAINED HIGH LOAD" : "COMBINED LOAD PEAK");
                        await Task.Delay(500, token);
                    }
                    nextPeakAt = DateTimeOffset.Now.AddSeconds(random.Next(request.PeakIntervalMinSeconds,
                        request.PeakIntervalMaxSeconds + 1));
                    phaseIndex++;
                    continue;
                }

                if (elapsed.TotalSeconds >= phaseIndex * 7 || phaseIndex == 0)
                {
                    var plan = LubaLinkInspector.Services.BenchStressPlanner.At(elapsed, request.Duration, phaseIndex,
                        request.MaximumWheelPercent, request.Wheels, request.CuttingMotors, request.Lift,
                        request.PeakLoadEnabled);
                    if (request.Wheels)
                    {
                        if (phaseIndex > 0 && phaseIndex % 6 == 0)
                        {
                            await TrySetWheelsAsync(0);
                            await Task.Delay(900, token);
                            CheckSafety();
                        }
                        await TrySetWheelsAsync(plan.WheelPercent);
                    }
                    if (request.CuttingMotors)
                        await TrySetCuttersAsync(plan.CuttingEnabled);
                    if (request.Lift && plan.LiftCycle &&
                        !_nodesWindow.IsStressActuatorGroupSuppressed("LIFT"))
                    {
                        var target = Math.Clamp(_liftMinimum + (int)Math.Round(
                            (_liftMaximum - _liftMinimum) * plan.LiftFraction), _liftMinimum, _liftMaximum);
                        await _robot.SetLiftHeightAsync(target);
                        _nodesWindow.RecordStressCommand("LIFT MOVE",
                            $"target {target} mm � workshop {plan.Stage}", CalculateLoad(), liftTarget: target);
                    }
                    phaseIndex++;
                }
                await Task.Delay(500, token);
            }
            await SafeStopStressActuatorsAsync();
            _nodesWindow.UpdateStressStageProgress(request.Duration, request.Duration, "COMPLETE", 8, "-");
            await _nodesWindow.CompleteStressTestAsync(false, "???????? ???????????? ?????????.");
        }
        catch (OperationCanceledException)
        {
            var safetyFault = _nodesWindow.GetStressSafetyFault();
            await SafeStopStressActuatorsAsync();
            await _nodesWindow.CompleteStressTestAsync(true, safetyFault is null
                ? "???? ?????????? ???????."
                : $"Safety fail-stop: {safetyFault}");
        }
        catch (Exception error)
        {
            _nodesWindow.RecordStressAnomaly("stress-abort", "SAFETY", error.Message, "CRITICAL");
            await SafeStopStressActuatorsAsync();
            await _nodesWindow.CompleteStressTestAsync(true, $"Safety fail-stop: {error.Message}");
        }
        finally
        {
            _stressTestCancellation?.Dispose();
            _stressTestCancellation = null;
            _chargingSessions.ObservationEnabled = true;
            _nodesWindow.SetChargingSuppressed(false);
            UpdateHighSpeedTelemetryMode();
        }
    }

    private async Task StopStressTestAsync()
    {
        _stressTestCancellation?.Cancel();
        await SafeStopStressActuatorsAsync();
    }

    private async Task SafeStopStressActuatorsAsync()
    {
        // Fail-stop is deliberately best-effort: one failed stop packet must not prevent the
        // second actuator group from receiving its stop command.
        if (_robot.IsConnected)
        {
            try { await _robot.StopWheelMotorsImmediatelyAsync(); } catch { }
            try { await _robot.StopCuttingMotorsImmediatelyAsync(); } catch { }
            // The verified protocol has no separate lift STOP opcode. Re-commanding the
            // latest confirmed actual height is the safest available hold command and avoids
            // inventing an unsupported packet.
            if (_lastLiftHeightMm is { } holdHeight)
                try { await _robot.SetLiftHeightAsync((int)Math.Round(holdHeight, MidpointRounding.AwayFromZero)); } catch { }
        }
        _wheelsStartedByApp = false;
        _cuttersStartedByApp = false;
        _nodesWindow.SetWheelRunState(false, "STRESS � wheels stopped");
        _nodesWindow.SetCuttingRunState(false, "STRESS � cutters stopped");
        UpdateHighSpeedTelemetryMode();
    }

    private async Task StartComplexScenarioAsync(ComplexScenarioRequest request)
    {
        if (_complexScenarioCancellation is not null)
            throw new InvalidOperationException("?????? ??????????? ???????? ??? ???????????.");
        if (!_robot.IsConnected)
            throw new InvalidOperationException("??????? ???????????? ? ??????.");
        var motorScenario = request.Kind is ComplexScenarioKind.CuttingStartStop or
            ComplexScenarioKind.WheelDynamics or ComplexScenarioKind.PowerStability or ComplexScenarioKind.LiftCycle;
        if (motorScenario)
        {
            if (_cuttersStartedByApp || _wheelsStartedByApp)
                throw new InvalidOperationException("??????? ?????????? ????? ?????????? ??????.");
            // Do not reject every complex test merely because the background BMS poll was
            // delayed. Wake PDT and explicitly obtain a fresh safety sample first.
            try
            {
                _highSpeedTelemetry = true;
                await _robot.EnterServiceModeAsync();
                await _robot.RequestDiagnosticAsync(SafeDiagnosticCommand.Battery);
                await Task.Delay(650);
                if (_lastBmsLevel is < 20)
                    throw new InvalidOperationException("????? ??????? ???? 20%; ???????? ??????????? ???? ????????????.");
                if (IsChargingConfirmed())
                    throw new InvalidOperationException("????? ??????????. ??? ????????? ????? ??????? ??? ?? ???????.");
            }
            catch
            {
                _highSpeedTelemetry = false;
                UpdateHighSpeedTelemetryMode();
                throw;
            }
        }

        var steps = ComplexScenarioSteps(request);
        _nodesWindow.BeginComplexScenario(request, steps);
        _complexScenarioCancellation = new CancellationTokenSource();
        var token = _complexScenarioCancellation.Token;
        _highSpeedTelemetry = true;
        UpdateHighSpeedTelemetryMode();
        var verdict = "PASS";
        var conclusion = "?????????????? ???????? ???????? ?????????; ????????????? ?????? ???.";
        try
        {
            switch (request.Kind)
            {
                case ComplexScenarioKind.CuttingStartStop:
                    await RunCuttingComplexScenarioAsync(steps.Count, token);
                    break;
                case ComplexScenarioKind.WheelDynamics:
                    await RunWheelComplexScenarioAsync(steps.Count, token);
                    break;
                case ComplexScenarioKind.ParkingCharge:
                    await RunParkingComplexScenarioAsync(request, steps.Count, token);
                    conclusion = "??? ?????: ???????? ???????  ????????? ?????  ?????????????? PARK  ?????????????? ??? ? ?????????? ???????? ?????????.";
                    break;
                case ComplexScenarioKind.PowerStability:
                    await RunPowerComplexScenarioAsync(steps.Count, token);
                    break;
                case ComplexScenarioKind.PositionRecovery:
                    conclusion = await RunPositionComplexScenarioAsync(request, steps.Count, token);
                    break;
                case ComplexScenarioKind.ControllerStability:
                    await RunControllerComplexScenarioAsync(steps.Count, token);
                    conclusion = "???????? ??????????? ??????????????? ????? ????????????. ???????? ?????????? ? ?????? ??????? ????????? ? ?????????.";
                    break;
                case ComplexScenarioKind.LiftCycle:
                    await RunLiftCycleComplexScenarioAsync(request, steps.Count, token);
                    conclusion = $"???????? ??????????? ?????? ??????? {request.LiftMinimum}-{request.LiftMaximum} ??: " +
                                 $"{request.LiftCycles} ??????, ??? {request.LiftStep} ??. ?????????, ????? ????????, ??????? ? ????????? ???????? ????????? ?? ????? ?????.";
                    break;
            }
        }
        catch (OperationCanceledException)
        {
            verdict = "???????";
            conclusion = "???????? ?????????? ??????????. ??? ?????????? ?????????????? ????????? ???????? ??????? ?????????? ?????????.";
        }
        catch (ParkingPreflightException error)
        {
            verdict = "INCONCLUSIVE";
            conclusion = $"???????? ?? ????????: {error.Message}";
            _nodesWindow.AddComplexScenarioEvent(conclusion);
            CaptureUiMarker("PARK � INCONCLUSIVE PRECHECK", error.Message);
        }
        catch (Exception error)
        {
            verdict = "FAIL";
            conclusion = $"???????? ??????? ?? ???????? ?????: {error.Message}";
            _nodesWindow.AddComplexScenarioEvent(conclusion);
            CaptureUiMarker("PARK / COMPLEX � FAILURE", error.Message);
        }
        finally
        {
            // Parking uses OEM autonomous navigation, not direct wheelSet/knifeSet.
            // Sending motor STOP to a docking robot at the end of each attempt can
            // itself interrupt the first docking cycle. Leave OEM navigation intact.
            if (request.Kind != ComplexScenarioKind.ParkingCharge ||
                _wheelsStartedByApp || _cuttersStartedByApp)
                await SafeStopComplexActuatorsAsync();
            if (request.Kind == ComplexScenarioKind.PositionRecovery) _positioningTestSamples = null;
            _complexScenarioCancellation.Dispose();
            _complexScenarioCancellation = null;
            UpdateHighSpeedTelemetryMode();
            await _nodesWindow.CompleteComplexScenarioAsync(verdict, conclusion);
        }
    }

    private static IReadOnlyList<string> ComplexScenarioSteps(ComplexScenarioRequest request)
    {
        if (request.Kind == ComplexScenarioKind.LiftCycle)
        {
            var liftSteps = new List<string> { "??????? ?????????? ?????????? ?????????" };
            for (var cycle = 1; cycle <= request.LiftCycles; cycle++)
            {
                liftSteps.Add($"???? {cycle}: ?????? {request.LiftMinimum}  {request.LiftMaximum} ??");
                liftSteps.Add($"???? {cycle}: ????????? {request.LiftMaximum}  {request.LiftMinimum} ??");
            }
            liftSteps.Add("????????? ???????????? ? ???????? ?????????");
            return liftSteps;
        }
        return request.Kind switch
        {
        ComplexScenarioKind.CuttingStartStop =>
        ["??????? ??????????", "?????? ???? ? ??????", "?????????????? ???????", "????????? ? ?????", "????????? ????", "????????? ??????????????"],
        ComplexScenarioKind.WheelDynamics =>
        ["??????? ??????????", "????? ???????? ??????", "??????? ???????? ??????", "???????????? ???????? ????????", "?????????", "??????", "????????? ??????????????"],
        ComplexScenarioKind.ParkingCharge => BuildParkingSteps(request),
        ComplexScenarioKind.PowerStability =>
        ["??????? ??????????", "???????? ?????", "??????????????", "???????? ?????", "??????????????", "?????????? ????????", "????????? ??????????????"],
        ComplexScenarioKind.PositionRecovery =>
        ["???????? ????????? RTK / VIO / LiDAR", "?????????? ???????? ???????? RTK", "????????? RTK FIX", "???????????? FIX ? VIO", "???????? LiDAR", "??????? LoRa ???????"],
        _ => ["??????? ????????", "??????????????? ?????", "???????? ?????????", "????????? ?????", "???????? ????????????"]
        };
    }

    private static IReadOnlyList<string> BuildParkingSteps(ComplexScenarioRequest request)
    {
        // Each cycle starts and ends docked. First cycle follows the same route as all later cycles.
        var steps = new List<string>(request.ParkingCycles * 7);
        for (var cycle = 1; cycle <= request.ParkingCycles; cycle++)
        {
            steps.Add($"???? {cycle}: ???????? ?????????????? ??? / ???????");
            steps.Add($"???? {cycle}: ????????? ??????? ?????? ?? ???????");
            steps.Add($"???? {cycle}: ????????????? ?????? ? ?????? charging state");
            steps.Add($"???? {cycle}: ?????????????? ??????? ???????? ?? ???????");
            steps.Add($"???? {cycle}: ????????????? ??????????? ????????");
            steps.Add($"???? {cycle}: ??????? ?? ????????");
            steps.Add($"???? {cycle}: ?????????? ??????? {request.ParkingChargeStabilitySeconds} ?");
        }
        return steps;
    }

    private async Task RunLiftCycleComplexScenarioAsync(ComplexScenarioRequest request, int count,
        CancellationToken token)
    {
        await RunComplexStageAsync(0, count, "?????? ???????? ?????????, ??? BMS ? ???????????", 3, token);
        var index = 1;
        for (var cycle = 1; cycle <= request.LiftCycles; cycle++)
        {
            await RunLiftSweepStageAsync(index++, count, cycle, request.LiftMinimum, request.LiftMaximum,
                request.LiftStep, request.LiftPauseSeconds, token);
            await RunLiftSweepStageAsync(index++, count, cycle, request.LiftMaximum, request.LiftMinimum,
                request.LiftStep, request.LiftPauseSeconds, token);
        }
        _nodesWindow.UpdateComplexScenarioStep(index, "???????????",
            $"????????? ??????? {request.LiftMinimum} ?? � ?????? ??????????? ????????????", index * 100d / count);
        try
        {
            await _robot.SetLiftHeightAsync(request.LiftMinimum);
            await WaitForLiftTargetAsync(index, count, request.LiftCycles, "????????? ????????????",
                request.LiftMinimum, 0, 1, token);
            _nodesWindow.UpdateComplexScenarioStep(index, "PASS",
                $"????????? ????????? {request.LiftMinimum} ?? ???????????? ??????????? ???????????", 100);
        }
        catch
        {
            _nodesWindow.UpdateComplexScenarioStep(index, token.IsCancellationRequested ? "???????" : "FAIL",
                $"????????? ????????? {request.LiftMinimum} ?? ?? ????????????", index * 100d / count);
            throw;
        }
    }

    private async Task RunLiftSweepStageAsync(int index, int count, int cycle, int from, int to, int step,
        int pauseSeconds, CancellationToken token)
    {
        var direction = to > from ? "??????" : "?????????";
        var heights = BuildLiftHeights(from, to, step).ToArray();
        _nodesWindow.UpdateComplexScenarioStep(index, "???????????",
            $"???? {cycle}: {direction} {from}  {to} ??", index * 100d / count);
        try
        {
            for (var point = 0; point < heights.Length; point++)
            {
                token.ThrowIfCancellationRequested();
                var height = heights[point];
                await _robot.SetLiftHeightAsync(height);
                _nodesWindow.UpdateComplexScenarioStep(index, "???????????",
                    $"???? {cycle}: {direction} � ??????? {height} ?? � ?????? ??????????? ????????? � ????? {point + 1}/{heights.Length}",
                    (index + (point + 1d) / heights.Length) * 100d / count);
                await WaitForLiftTargetAsync(index, count, cycle, direction, height, point, heights.Length, token);
                if (pauseSeconds > 0) await Task.Delay(TimeSpan.FromSeconds(pauseSeconds), token);
            }
            _nodesWindow.UpdateComplexScenarioStep(index, "PASS",
                $"???? {cycle}: {direction} ????????? � ?????????? ??????? {to} ??", (index + 1d) * 100d / count);
        }
        catch
        {
            _nodesWindow.UpdateComplexScenarioStep(index, token.IsCancellationRequested ? "???????" : "FAIL",
                $"???? {cycle}: {direction} ????????", index * 100d / count);
            throw;
        }
    }

    private async Task WaitForLiftTargetAsync(int index, int count, int cycle, string direction,
        int target, int point, int pointCount, CancellationToken token)
    {
        var started = DateTimeOffset.Now;
        var stableSamples = 0;
        while (DateTimeOffset.Now - started < TimeSpan.FromSeconds(60))
        {
            token.ThrowIfCancellationRequested();
            await _robot.RequestDiagnosticAsync(SafeDiagnosticCommand.LiftMechanism);
            await Task.Delay(250, token);
            var actual = _lastLiftHeightMm;
            var age = _lastLiftHeightAt is null ? TimeSpan.MaxValue : DateTimeOffset.Now - _lastLiftHeightAt.Value;
            var delta = actual is null ? double.NaN : Math.Abs(actual.Value - target);
            if (actual is not null && age <= TimeSpan.FromSeconds(3) && delta <= 1.5 &&
                Math.Abs(_lastLiftSpeedMmPerSecond) <= 0.8)
                stableSamples++;
            else
                stableSamples = 0;

            _nodesWindow.AddComplexLiftControlPoint(DateTimeOffset.Now, target, actual,
                _lastLiftSpeedMmPerSecond);
            _nodesWindow.UpdateComplexScenarioStep(index, "???????????",
                $"???? {cycle}: {direction} � ?????? {target} ?? � ?????????? " +
                $"{(actual is null ? "??? ??????" : actual.Value.ToString("0.0") + " ??")} � " +
                $"???????? {_lastLiftSpeedMmPerSecond:0.0} ??/? � ????????????? {stableSamples}/3",
                (index + (point + Math.Min(1d, (DateTimeOffset.Now - started).TotalSeconds / 60d)) /
                    Math.Max(1, pointCount)) * 100d / count);
            if (stableSamples >= 3) return;
            await Task.Delay(250, token);
        }
        throw new TimeoutException($"????????? ???????? ?? ?????????? {target} ??: ?????????? " +
                                   $"{(_lastLiftHeightMm is null ? "??? ??????" : _lastLiftHeightMm.Value.ToString("0.0") + " ??")}.");
    }

    private async Task RunCuttingComplexScenarioAsync(int count, CancellationToken token)
    {
        await RunComplexStageAsync(0, count, "?????? ??????? ???????? BMS ? ???????", 4, token);
        await RunComplexStageAsync(1, count, "??????? ??????? ????? ? ????????? ????????? ????????", 7, token,
            async () =>
            {
                await _robot.StartCuttingMotorTestAsync();
                _cuttersStartedByApp = true;
                _nodesWindow.SetCuttingRunState(true, "??????????? ???? � ?????? ????");
            });
        await RunComplexStageAsync(2, count, "??????? ???????????? ???????? ? ????????", 8, token);
        await RunComplexStageAsync(3, count, "??????? ????????? ? ????????? ??????", 6, token,
            async () =>
            {
                await _robot.StopCuttingMotorsImmediatelyAsync();
                _cuttersStartedByApp = false;
            });
        await RunComplexStageAsync(4, count, "????????? ???? ??? ?????????", 8, token,
            async () =>
            {
                await _robot.StartCuttingMotorTestAsync();
                _cuttersStartedByApp = true;
            });
        await RunComplexStageAsync(5, count, "???????????? ???? ? ???????? ?????????????? ???????", 7, token,
            async () =>
            {
                await _robot.StopCuttingMotorsImmediatelyAsync();
                _cuttersStartedByApp = false;
            });
    }

    private async Task RunWheelComplexScenarioAsync(int count, CancellationToken token)
    {
        await RunComplexStageAsync(0, count, "?????? ??????? ???????? BMS ? ??????? ????????", 4, token);
        await RunComplexStageAsync(1, count, "???? ?????? � ???????? 0.3", 6, token,
            async () => { await _robot.StartWheelMotorTestAsync(0.3); _wheelsStartedByApp = true; });
        await RunComplexStageAsync(2, count, "??????? ???????? 0.6", 6, token,
            () => _robot.UpdateWheelMotorTestSpeedAsync(0.6));
        await RunComplexStageAsync(3, count, "??????? ???????? 1.0", 6, token,
            () => _robot.UpdateWheelMotorTestSpeedAsync(1.0));
        await RunComplexStageAsync(4, count, "????????? ? ?????? ???????", 5, token,
            async () => { await _robot.StopWheelMotorsImmediatelyAsync(); _wheelsStartedByApp = false; });
        await RunComplexStageAsync(5, count, "?????? � ???????? 0.5", 7, token,
            async () => { await _robot.StartWheelMotorTestAsync(-0.5); _wheelsStartedByApp = true; });
        await RunComplexStageAsync(6, count, "????????? ????????? ? ??????????????", 6, token,
            async () => { await _robot.StopWheelMotorsImmediatelyAsync(); _wheelsStartedByApp = false; });
    }

    private async Task RunPowerComplexScenarioAsync(int count, CancellationToken token)
    {
        await RunComplexStageAsync(0, count, "??????? ?????????? ? ???????????", 5, token);
        await RunComplexStageAsync(1, count, "???????? ???????? 0.6", 9, token,
            async () => { await _robot.StartWheelMotorTestAsync(0.6); _wheelsStartedByApp = true; });
        await RunComplexStageAsync(2, count, "????????? ????? ? ?????????????? ??????????", 5, token,
            async () => { await _robot.StopWheelMotorsImmediatelyAsync(); _wheelsStartedByApp = false; });
        await RunComplexStageAsync(3, count, "???????? ??????? ???????", 9, token,
            async () => { await _robot.StartCuttingMotorTestAsync(); _cuttersStartedByApp = true; });
        await RunComplexStageAsync(4, count, "????????? ????? ? ??????????????", 5, token,
            async () => { await _robot.StopCuttingMotorsImmediatelyAsync(); _cuttersStartedByApp = false; });
        await RunComplexStageAsync(5, count, "?????????? ???????? ????? ? ?????", 12, token,
            async () =>
            {
                await _robot.StartDischargeLoadAsync(new DischargeLoadOptions(true, true, false, 0.6));
                _wheelsStartedByApp = true;
                _cuttersStartedByApp = true;
            });
        await RunComplexStageAsync(6, count, "????????? ???? ???????? ? ????????? ??????????????", 8, token,
            SafeStopComplexActuatorsAsync);
    }

    private async Task ConfirmInitialParkingDockAsync(int index, int count, int cycle,
        CancellationToken token)
    {
        var started = DateTimeOffset.Now;
        var deadline = started.AddSeconds(35);
        var nextProbe = started;
        var details = $"???? {cycle}: ???????? ????????? ????/??????? (DeviceWorkState 15 / BMS)";
        _nodesWindow.UpdateComplexScenarioStep(index, "???????????", details, index * 100d / count);
        CaptureUiMarker("PARK � DOCK PRECHECK", $"cycle={cycle}; status={_lastRobotSystemStatus}; " +
            $"stateRx={_lastSystemStatusAt:O}; bmsRx={_lastBmsSampleAt:O}");
        while (DateTimeOffset.Now < deadline)
        {
            token.ThrowIfCancellationRequested();
            if (!_robot.IsConnected)
                throw new ParkingPreflightException("BLE ???????? ????? ??????? ???????????? ?????.");
            var source = FreshDockEvidenceSource();
            if (source is not null)
            {
                var message = $"???? {cycle}: ??? ??????????? ?? {source}";
                _nodesWindow.UpdateComplexScenarioStep(index, "PASS", message, (index + 1d) * 100d / count);
                CaptureUiMarker("PARK � DOCK CONFIRMED", message);
                _nodesWindow.AddComplexScenarioEvent(message);
                return;
            }
            if (DateTimeOffset.Now >= nextProbe)
            {
                nextProbe = DateTimeOffset.Now.AddSeconds(10);
                try
                {
                    await _robot.RequestSystemSnapshotAsync();
                    CaptureUiMarker("PARK � STATE POLL TX", $"cycle={cycle}");
                }
                catch (Exception error) when (error is not OperationCanceledException)
                {
                    CaptureUiMarker("PARK � STATE POLL ERROR", error.Message);
                }
            }
            await Task.Delay(350, token);
        }
        var evidence = $"status={_lastRobotSystemStatus?.ToString() ?? "NO DATA"};" +
            $" statusRx={_lastSystemStatusAt:O}; chargeState={_lastBmsChargeState};" +
            $" BMS_current={_lastBmsCurrent}; bmsRx={_lastBmsSampleAt:O}";
        _nodesWindow.UpdateComplexScenarioStep(index, "INCONCLUSIVE",
            $"?? ??????? ????????????? ????; {evidence}", index * 100d / count);
        throw new ParkingPreflightException(
            $"??? ??????? ???????? ???? ??? ??????? ?? 35 ? ({evidence}). " +
            "??????? ??? ??? ?????? ?????? ?? ????????? ??????????? ????. " +
            "????????? ?????????? ????????, ????? SystemStatus/BMS ? ?????? RX.");
    }

    // Parking complex evidence uses the OEM one-touch undock and fresh wheel/PDT samples before PARK.
    // DriveParkingExitWheelsAsync / ParkingExitMotionTracker / ExitPdtAfterParkingExitAsync are the verified evidence stages.
    private async Task RunParkingComplexScenarioAsync(ComplexScenarioRequest request, int count, CancellationToken token)
    {
        var index = 0;
        for (var cycle = 1; cycle <= request.ParkingCycles; cycle++)
        {
            token.ThrowIfCancellationRequested();
            await ConfirmInitialParkingDockAsync(index++, count, cycle, token);
            if (!_robot.IsConnected)
                throw new InvalidOperationException("??? BLE-????? ????? ??????? ?? ???????.");

            // ONE-TOUCH LEAVE DOCK is OEM autonomous navigation, not wheelSet.
            var undockRequestedAt = DateTimeOffset.MinValue;
            await RunComplexStageAsync(index++, count,
                $"???? {cycle}: OEM ONE-TOUCH LEAVE DOCK � ??????????? ?????", 1, token,
                async () =>
                {
                    undockRequestedAt = DateTimeOffset.Now;
                    CaptureUiMarker("PARK � UNDOCK TX REQUEST", $"cycle={cycle}; state={_lastRobotSystemStatus}; readOnly={_robot.ReadOnlyFieldMode}");
                    await _robot.LeaveDockAsync();
                    _nodesWindow.AddComplexScenarioEvent(
                        $"{undockRequestedAt:HH:mm:ss.fff} � ???? {cycle} � OEM ????? TX; ?????? ????? ????????? ??????");
                });

            _nodesWindow.UpdateComplexScenarioStep(index, "???????????",
                $"???? {cycle}: ???????? ?????????????? ?????, ????? SystemStatus/BMS/Wheel RX",
                index * 100d / count);
            var sawWheelMotion = false;
            var sawOffDock = false;
            try
            {
                var deadline = DateTimeOffset.Now.AddSeconds(35);
                while (DateTimeOffset.Now < deadline)
                {
                    token.ThrowIfCancellationRequested();
                    if (!_robot.IsConnected)
                        throw new InvalidOperationException("BLE LOST ??? ????????? ??????.");
                    var now = DateTimeOffset.Now;
                    sawWheelMotion |= _lastWheelSampleAt > undockRequestedAt &&
                                      _lastWheelSpeedAbs is > 0.02;
                    sawOffDock = ParkingDockEvidence.ObservedOffDockAfter(
                        undockRequestedAt, now,
                        _lastRobotSystemStatus, _lastSystemStatusAt,
                        _lastBmsChargeState, _lastBmsCurrent, _lastBmsSampleAt,
                        _lastWheelSpeedAbs, _lastWheelSampleAt);
                    if (sawOffDock) break;
                    await Task.Delay(250, token);
                }
                if (!sawOffDock)
                    throw new InvalidOperationException(
                        $"OEM ????? ?? ??????????? ?????? ??????? ?? 35 ?: state={_lastRobotSystemStatus}; " +
                        $"statusRx={_lastSystemStatusAt:O}; BMS RX={_lastBmsSampleAt:O}; " +
                        $"wheelRX={_lastWheelSampleAt:O}. PARK ?? ???????????.");
                CaptureUiMarker("PARK � UNDOCK OBSERVED",
                    $"cycle={cycle}; state={_lastRobotSystemStatus}; motion={sawWheelMotion}; " +
                    $"stateRX={_lastSystemStatusAt:O}; bmsRX={_lastBmsSampleAt:O}");
                _nodesWindow.UpdateComplexScenarioStep(index, "PASS",
                    $"???? {cycle}: ????? ??????????? ?????? RX" +
                    (sawWheelMotion ? " ? ?????????" : " (??? ?????????????? ???????? ?????)"),
                    (index + 1d) * 100d / count);
            }
            catch
            {
                // Do not send wheelSet STOP to an OEM autonomous undock request:
                // it can itself derail docking. An inconclusive physical state
                // requires technician observation / the hardware emergency stop.
                _nodesWindow.UpdateComplexScenarioStep(index,
                    token.IsCancellationRequested ? "???????" : "INCONCLUSIVE",
                    $"???? {cycle}: ????? ?? ???????????; PARK ?? ???????????. ????????? ?????.",
                    index * 100d / count);
                CaptureUiMarker("PARK � UNDOCK INCONCLUSIVE", $"cycle={cycle}; status={_lastRobotSystemStatus}");
                throw;
            }
            index++;

            // One-shot action=5 is allowed after this BLE client sent OEM undock,
            // even if the robot's autonomous movement temporarily set READ ONLY.
            // Never disable the READ ONLY mode for motor test operations.
            var parkRequestedAt = DateTimeOffset.MinValue;
            Volatile.Write(ref _parkingReturnPending, 1);
            try
            {
                await RunComplexStageAsync(index++, count,
                    $"???? {cycle}: ????????? OEM PARK NavTaskCtrl action=5", 1, token,
                    async () =>
                    {
                        token.ThrowIfCancellationRequested();
                        if (!_robot.IsConnected || HasFreshDockEvidence())
                            throw new InvalidOperationException(
                                "PARK ?? ?????????: BLE ??????????? ??? ??? ??? ??? ???????????.");
                        parkRequestedAt = DateTimeOffset.Now;
                        CaptureUiMarker("PARK � TX REQUEST",
                            $"cycle={cycle}; readOnly={_robot.ReadOnlyFieldMode}; " +
                            $"status={_lastRobotSystemStatus}; receiver={(_robot.Profile.IsLuba3 ? "NAV" : "MAIN")}; action=5");
                        await _robot.ReturnToDockAfterServiceUndockAsync();
                        _nodesWindow.AddComplexScenarioEvent(
                            $"{parkRequestedAt:HH:mm:ss.fff} � ???? {cycle} � PARK TX ??????????? BLE; " +
                            "ACK ? ???????? ??????? ??????????? ????????");
                    });

                await WaitForComplexConditionAsync(index++, count,
                    $"???? {cycle}: ?????? ????? RETURNING (14) ??? ?????????????? ???",
                    () =>
                    {
                        if (!_robot.IsConnected) return false;
                        var now = DateTimeOffset.Now;
                        var returning = ParkingDockEvidence.ObservedReturningAfter(
                            parkRequestedAt, now, _lastRobotSystemStatus, _lastSystemStatusAt);
                        var dockAfter = HasFreshDockEvidence() &&
                            (_lastSystemStatusAt > parkRequestedAt &&
                             _lastRobotSystemStatus == 15 ||
                             _lastBmsSampleAt > parkRequestedAt &&
                             (_lastBmsChargeState is > 0 || _lastBmsCurrent is > 0.10));
                        if (returning || dockAfter)
                            CaptureUiMarker("PARK � RETURN OBSERVED",
                                $"cycle={cycle}; status={_lastRobotSystemStatus}; mode14={returning}; dock={dockAfter}");
                        return returning || dockAfter;
                    }, TimeSpan.FromMinutes(2), token);

                await WaitForComplexConditionAsync(index++, count,
                    $"???? {cycle}: ?????? ?????? ??? / ???????? ???????",
                    HasFreshDockEvidence, TimeSpan.FromMinutes(3), token);

                var stableSince = DateTimeOffset.MinValue;
                await WaitForComplexConditionAsync(index++, count,
                    $"???? {cycle}: ????????? ?????????????? ??? {request.ParkingChargeStabilitySeconds} ?",
                    () =>
                    {
                        if (HasFreshDockEvidence())
                        {
                            if (stableSince == DateTimeOffset.MinValue) stableSince = DateTimeOffset.Now;
                            return DateTimeOffset.Now - stableSince >=
                                   TimeSpan.FromSeconds(request.ParkingChargeStabilitySeconds);
                        }
                        stableSince = DateTimeOffset.MinValue;
                        return false;
                    }, TimeSpan.FromSeconds(request.ParkingChargeStabilitySeconds + 120), token);
                CaptureUiMarker("PARK � DOCK VERIFIED",
                    $"cycle={cycle}; source={FreshDockEvidenceSource()}; chargeCurrent={_lastBmsCurrent}");
                _nodesWindow.AddComplexScenarioEvent(
                    $"{DateTimeOffset.Now:HH:mm:ss.fff} � ???? {cycle} � ??? ???????? � " +
                    $"???????? {FreshDockEvidenceSource()}");
            }
            finally
            {
                Volatile.Write(ref _parkingReturnPending, 0);
            }
        }
    }

    private DateTimeOffset? _lastSystemStatusAt;

    private string? FreshDockEvidenceSource() =>
        !_robot.IsConnected ? null : ParkingDockEvidence.ConfirmedSource(
            DateTimeOffset.Now, _lastRobotSystemStatus, _lastSystemStatusAt,
            _lastBmsChargeState, _lastBmsCurrent, _lastBmsSampleAt);

    private bool HasFreshDockEvidence() => FreshDockEvidenceSource() is not null;

    private bool IsChargingConfirmed() => _lastRobotSystemStatus == 15 ||
                                           _lastBmsChargeState is > 0 ||
                                           _lastBmsCurrent is > 0.10;

    private async Task<string> RunPositionComplexScenarioAsync(ComplexScenarioRequest request, int count,
        CancellationToken token)
    {
        _positioningTestSamples = [];
        var started = DateTimeOffset.Now;
        await RunComplexStageAsync(0, count,
            $"RTK {DescribeRtkStatus(_lastRtkStatus)}; ??????? ????????, VIO/INS ? ????????? LiDAR", 10, token,
            async () =>
            {
                await _robot.RequestSystemSnapshotAsync();
                if (_robot.Profile.Capabilities.Lidar) await _robot.RequestLidarHealthAsync();
            });

        if (request.TemporarilySwitchLora)
        {
            // The screenshots and Mammotion Kit binary confirm the workflow, but not a safe,
            // model-independent BLE write command. Never guess a persistent radio binding.
            _nodesWindow.UpdateComplexScenarioStep(1, "??????????????",
                $"LoRa ??????? {request.ClientLoraNumber} ???????? ? ?????????. ?????????????? ?????? {request.TestLoraNumber} ?????????: ???????? ?? ??????????? ?????????? ??????? ??????.",
                2 * 100d / count);
        }
        else
        {
            _nodesWindow.UpdateComplexScenarioStep(1, "PASS", "???????? LoRa ?? ??????????", 2 * 100d / count);
        }

        await WaitForComplexConditionAsync(2, count, "?????? RTK FIX ? ????????? ????? ??????? ???????",
            () => _lastRtkStatus == 4, TimeSpan.FromMinutes(3), token);
        await RunComplexStageAsync(3, count, "??????????? ???????????? FIX, VIO ? ?????????", 45, token);
        await RunComplexStageAsync(4, count,
            _robot.Profile.Capabilities.Lidar
                ? "?????????? ????? ? ????????? LiDAR; ??????????? ? RTK/VIO"
                : "LiDAR ?? ?????????????? ??????? ??????? - ??? ?? ???????? ???????", 8, token,
            _robot.Profile.Capabilities.Lidar ? _robot.RequestLidarHealthAsync : null);
        _nodesWindow.UpdateComplexScenarioStep(5, "PASS",
            request.TemporarilySwitchLora
                ? "LoRa ?????? ?? ?????????, ??????? ?? ?????????; ???????? ???????? ?????????"
                : "LoRa ?? ?????????", 100);

        var samples = _positioningTestSamples.ToArray();
        _positioningTestSamples = null;
        var firstFix = samples.FirstOrDefault(sample => sample.Rtk == 4);
        var firstFixText = firstFix == default ? "?? ???????" : FormatClock(firstFix.Time - started);
        var fixPercent = TimeWeightedStatePercent(samples, status => status.Rtk == 4);
        var disconnects = samples.Zip(samples.Skip(1), (left, right) =>
            left.Rtk == 4 && right.Rtk != 4).Count(value => value);
        return $"RTK/VIO/LiDAR: ?????? FIX {firstFixText}; ????? FIX {fixPercent:0.0}%; " +
               $"?????? FIX {disconnects}; LiDAR {(_robot.Profile.Capabilities.Lidar ? "??????????????" : "?? ??????????????")}. " +
               (request.TemporarilySwitchLora
                   ? "?????? LoRa ?? ??????????? ??? ?????????????? ??????? ????????; ?????????? ???????? ?? ????????."
                   : "???????? LoRa ?? ??????????.");
    }

    private static string DescribeRtkStatus(int? status) => status switch
    {
        null => "??? ??????",
        0 => "NONE",
        1 or 2 => "SINGLE",
        4 => "FIX",
        5 => "FLOAT",
        _ => "??????????"
    };

    private static double TimeWeightedStatePercent(
        IReadOnlyList<(DateTimeOffset Time, int? Rtk, int? Vio, int? Gps, int? L2)> samples,
        Func<(DateTimeOffset Time, int? Rtk, int? Vio, int? Gps, int? L2), bool> predicate)
    {
        if (samples.Count < 2) return samples.Count == 1 && predicate(samples[0]) ? 100 : 0;
        double total = 0;
        double matched = 0;
        for (var index = 1; index < samples.Count; index++)
        {
            var seconds = Math.Max(0, (samples[index].Time - samples[index - 1].Time).TotalSeconds);
            total += seconds;
            if (predicate(samples[index - 1])) matched += seconds;
        }
        return total <= 0 ? 0 : matched / total * 100;
    }

    private async Task RunControllerComplexScenarioAsync(int count, CancellationToken token)
    {
        await RunComplexStageAsync(0, count, "??????? ???????? ?????", 5, token);
        await RunComplexStageAsync(1, count, "??????????? ????? BMS, ???????? ? ?????????", 20, token);
        var beforeGapCheck = _lastPacketReceivedAt;
        await RunComplexStageAsync(2, count, "???????? ???????? ? ????????? ??????????", 15, token);
        if (_lastPacketReceivedAt <= beforeGapCheck)
            throw new InvalidOperationException("?? ??????????? ???????? ?? ???????? ????? ???????.");
        await RunComplexStageAsync(3, count, "????????? ??????????????? ?????", 20, token);
        await RunComplexStageAsync(4, count, "????????? ????????????", 8, token);
    }

    private async Task RunComplexStageAsync(int index, int count, string details, int seconds,
        CancellationToken token, Func<Task>? action = null)
    {
        var startProgress = index * 100d / count;
        _nodesWindow.UpdateComplexScenarioStep(index, "???????????", details, startProgress);
        try
        {
            if (action is not null) await action();
            var started = DateTimeOffset.Now;
            while (DateTimeOffset.Now - started < TimeSpan.FromSeconds(seconds))
            {
                token.ThrowIfCancellationRequested();
                var ratio = Math.Clamp((DateTimeOffset.Now - started).TotalSeconds / Math.Max(seconds, 1), 0, 1);
                var remaining = TimeSpan.FromSeconds(Math.Max(0,
                    seconds - (DateTimeOffset.Now - started).TotalSeconds));
                _nodesWindow.UpdateComplexScenarioStep(index, "???????????",
                    $"{details} � ???????? {FormatClock(remaining)}",
                    (index + ratio) * 100d / count);
                await Task.Delay(500, token);
            }
            _nodesWindow.UpdateComplexScenarioStep(index, "PASS", details, (index + 1) * 100d / count);
        }
        catch
        {
            _nodesWindow.UpdateComplexScenarioStep(index, token.IsCancellationRequested ? "???????" : "FAIL",
                details, startProgress);
            throw;
        }
    }

    private async Task WaitForComplexConditionAsync(int index, int count, string details, Func<bool> condition,
        TimeSpan timeout, CancellationToken token)
    {
        var started = DateTimeOffset.Now;
        _nodesWindow.UpdateComplexScenarioStep(index, "???????????", details, index * 100d / count);
        while (!condition())
        {
            token.ThrowIfCancellationRequested();
            var elapsed = DateTimeOffset.Now - started;
            if (elapsed >= timeout)
            {
                _nodesWindow.UpdateComplexScenarioStep(index, "FAIL", $"????-??? {FormatClock(timeout)}: {details}",
                    index * 100d / count);
                throw new TimeoutException($"{details}: ??????? ?? ???????????? ?? {FormatClock(timeout)}.");
            }
            _nodesWindow.UpdateComplexScenarioStep(index, "???????????",
                $"{details} � ?????? {FormatClock(elapsed)}",
                (index + elapsed.TotalSeconds / timeout.TotalSeconds) * 100d / count);
            await Task.Delay(500, token);
        }
        _nodesWindow.UpdateComplexScenarioStep(index, "PASS", details, (index + 1) * 100d / count);
    }

    private Task StopComplexScenarioAsync()
    {
        _complexScenarioCancellation?.Cancel();
        return Task.CompletedTask;
    }

    private static string FormatClock(TimeSpan span) => DurationTextFormatter.Format(span);

    private async Task SafeStopComplexActuatorsAsync()
    {
        if (_robot.IsConnected)
        {
            try { await _robot.StopWheelMotorsImmediatelyAsync(); } catch { }
            try { await _robot.StopCuttingMotorsImmediatelyAsync(); } catch { }
            // The verified protocol has no separate lift STOP opcode. Re-commanding the
            // latest confirmed actual height is the safest available hold command and avoids
            // inventing an unsupported packet.
            if (_lastLiftHeightMm is { } holdHeight)
                try { await _robot.SetLiftHeightAsync((int)Math.Round(holdHeight, MidpointRounding.AwayFromZero)); } catch { }
        }
        _wheelsStartedByApp = false;
        _cuttersStartedByApp = false;
        _nodesWindow.SetWheelRunState(false, "???????? ?????? ??????????? ????? ???????????? ????????");
        _nodesWindow.SetCuttingRunState(false, "??????? ?????? ??????????? ????? ???????????? ????????");
    }

    private void UpdateHighSpeedTelemetryMode() =>
        _highSpeedTelemetry = _cuttersStartedByApp || _wheelsStartedByApp ||
                              _liftCycleCancellation is not null || _complexScenarioCancellation is not null;

    private void ChooseLogFolderButton_Click(object sender, RoutedEventArgs e)
        => ChooseLogFolder(LogFolderBox.Text);

    private void ChooseLogFolderFromNodes() => ChooseLogFolder(_nodesWindow.LogFolder);

    private void ChooseLogFolder(string selectedPath)
    {
        using var dialog = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = "???? ????????? ????? LUBA",
            SelectedPath = selectedPath,
            UseDescriptionForTitle = true
        };
        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            LogFolderBox.Text = dialog.SelectedPath;
            _nodesWindow.SetLogFolder(dialog.SelectedPath);
        }
    }

    private async void DownloadLogsButton_Click(object sender, RoutedEventArgs e)
    {
        var folder = PickArchiveDestination();
        if (folder is not null)
            await DownloadLogsAsync(BindIpBox.Text.Trim(), folder);
    }

    private string? PickArchiveDestination(string? title = null)
    {
        using var dialog = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = title ?? "???????? ????? ??? ???????? ?????",
            SelectedPath = Directory.Exists(_nodesWindow.LogFolder)
                ? _nodesWindow.LogFolder
                : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            UseDescriptionForTitle = true
        };
        if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return null;
        LogFolderBox.Text = dialog.SelectedPath;
        _nodesWindow.SetLogFolder(dialog.SelectedPath);
        return dialog.SelectedPath;
    }

    private async Task DownloadLogsFromNodesAsync()
    {
        var folder = PickArchiveDestination();
        if (folder is not null)
            _ = await DownloadLogsAsync(_nodesWindow.BindIp, folder, true);
    }

    private async Task DownloadAndAnalyzeConnectedRobotAsync()
    {
        var folder = PickArchiveDestination();
        if (folder is null) return;
        var path = await DownloadLogsAsync(_nodesWindow.BindIp, folder, false);
        if (path is null) return;
        await _nodesWindow.AnalyzeSourceAsync(path);
    }

    private async Task<string?> DownloadFullArchiveForForensicAsync(IProgress<AiWorkflowProgress> progress)
    {
        // Forensic analysis requires the complete original archive, including
        // MINI BlackBox and sensorpub RAW; it must not use the lossy GPT ZIP flow.
        var folder = PickArchiveDestination("???????? ????? ??? ??????? ????????? ?????? ??????");
        if (folder is null) return null;
        progress.Report(new AiWorkflowProgress(1, "?????? ????",
            "???????? ???????? ????? ??? ???????? MINI ??? sensorpub RAW"));
        return await DownloadLogsAsync(_nodesWindow.BindIp, folder, showCompletion: false, progress);
    }

    private Task<string?> DownloadRobotArchiveForAiAsync(IProgress<AiWorkflowProgress> progress)
    {
        // The destination is the final ZIP location; the original is downloaded to staging.
        var folder = PickArchiveDestination("???? ????????? ?????????????? ZIP-??????");
        if (folder is null) return Task.FromResult<string?>(null);
        // Download the large source archive into app-local staging; only the verified
        // <512 MB repacked result is written to the user's configured Logs folder.
        var incoming = Path.Combine(
            AppPaths.Root, "Upload Archive", "incoming");
        // The receiver creates staging only after Wi-Fi preflight was approved.
        return DownloadLogsAsync(_nodesWindow.BindIp, incoming, false, progress);
    }

    private async Task<string?> ExportRobotArchiveWithFolderChoiceAsync(IProgress<AiWorkflowProgress> progress)
    {
        using var dialog = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = "???? ????????? ?????? ????????? ????? LUBA",
            SelectedPath = Directory.Exists(_nodesWindow.LogFolder)
                ? _nodesWindow.LogFolder
                : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            UseDescriptionForTitle = true
        };
        if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK)
            return null;

        LogFolderBox.Text = dialog.SelectedPath;
        _nodesWindow.SetLogFolder(dialog.SelectedPath);
        progress.Report(new AiWorkflowProgress(3, "???????? ??????",
            $"????? ??????????: {dialog.SelectedPath}"));
        return await DownloadLogsAsync(_nodesWindow.BindIp, dialog.SelectedPath, false, progress);
    }

    private async Task<string?> DownloadLogsAsync(string bindIp, string logFolder, bool showCompletion = true,
        IProgress<AiWorkflowProgress>? aiProgress = null)
    {
        if (!_robot.IsConnected)
        {
            MessageBox.Show(OwnerWindow, "??????? ???????????? ? ??????.", "LUBA Service Lab");
            return null;
        }

        // Common preflight before allocating any listener, staging or robot upload request.
        // A matching SSID is useful evidence, but never proof HTTP transport is reachable.
        if (_lastRobotWifiReportedAt is null ||
            DateTimeOffset.UtcNow - _lastRobotWifiReportedAt > TimeSpan.FromSeconds(25))
        {
            try
            {
                await _robot.RequestSystemSnapshotAsync();
                await Task.Delay(650);
            }
            catch { /* A stale state is explicitly surfaced as unknown in the preflight. */ }
        }
        // OEM DevNet field 18 reports the *associated* SSID. A nearby scan is not evidence.
        try
        {
            var associated = await _robot.GetRobotNetworkInfoAsync();
            if (associated is { Ssid.Length: > 0 })
            {
                _lastRobotWifiSsid = associated.Ssid;
                _lastRobotWifiReportedAt = DateTimeOffset.UtcNow;
            }
        }
        catch (Exception) { /* Preflight visibly reports UNKNOWN rather than guessing. */ }
        var network = await LogDownloadNetworkPreflightService.CheckAsync(bindIp,
            _workspaceWifiConnected, _lastRobotWifiSsid, _lastRobotWifiReportedAt);
        if (network.NeedsConfirmation && MessageBox.Show(OwnerWindow,
                network.Warning, "???? ????? ????????? ?????",
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No)
            != MessageBoxResult.Yes)
            return null;

        using var archiveTraffic = _bleWorkload.Enter(BleWorkloadMode.Archive);
        CaptureUiMarker("BLE MODE � ARCHIVE",
            "??????? ?????? ?????????; ??????????? ?????????? ? ?????????????? ????????????");
        _logCancellation?.Cancel();
        _logCancellation?.Dispose();
        _logCancellation = new CancellationTokenSource(TimeSpan.FromMinutes(30));
        DownloadLogsButton.IsEnabled = false;
        CancelDownloadButton.IsEnabled = true;
        LogProgress.IsIndeterminate = true;
        LogProgressText.Text = "???????? ????????? ????????.";
        _nodesWindow.SetLogDownloadState(true, "???????? ????????? ????????.");
        _activeAiArchiveProgress = aiProgress;
        aiProgress?.Report(new AiWorkflowProgress(4, "???????? ??????",
            "???????? ????????? ???????? ? ????????????? URL ??? ??????", true));

        string? receivedArchivePath = null;
        try
        {
            var ticket = _logReceiver.Start(bindIp, logFolder, _logCancellation.Token);
            LogProgressText.Text = $"?????? ????? ?? ??????: {ticket.Url}";
            _nodesWindow.SetLogDownloadState(true, $"?????? ????? ?? ??????: {ticket.Url}");
            aiProgress?.Report(new AiWorkflowProgress(6, "???????? ??????",
                "????? ????????? ? ?????????? ????????? ?????.", true));
            await _robot.RequestLogDownloadAsync(ticket.Url);
            receivedArchivePath = await ticket.Completion;
            if (!File.Exists(receivedArchivePath) || new FileInfo(receivedArchivePath).Length == 0)
                throw new InvalidDataException("HTTP ???????? ???????????, ?? ???????? ???? ???? ??? ???????????.");
            // A successful HTTP reception is independent of optional renaming and UI steps.
            // Never claim the robot failed to upload because a subsequent local step threw.
            var savedPath = receivedArchivePath;
            string? postProcessWarning = null;
            try
            {
                savedPath = RenameLogArchive(receivedArchivePath);
                receivedArchivePath = savedPath;
            }
            catch (Exception renameError) when (renameError is IOException or UnauthorizedAccessException)
            {
                postProcessWarning = "???? ????????, ?? ?? ??????? ?????????????: " + renameError.Message;
            }
            LogProgress.IsIndeterminate = false;
            LogProgress.Value = 100;
            LogProgressText.Text = $"????? ???????: {Path.GetFileName(savedPath)}";
            try
            {
                _nodesWindow.SetAnalysisSource(savedPath);
                _nodesWindow.SetLogDownloadState(false,
                    postProcessWarning ?? $"????? ???????: {Path.GetFileName(savedPath)}", 100);
                aiProgress?.Report(new AiWorkflowProgress(22, "????? ???????",
                    $"{Path.GetFileName(savedPath)} � {FormatBytes(new FileInfo(savedPath).Length)}"));
            }
            catch (Exception localError)
            {
                postProcessWarning = "???? ??????? ? ????????, ?? ????????? ?? ?????????: " + localError.Message;
                LogProgressText.Text = postProcessWarning;
            }
            if (postProcessWarning is not null)
                LogProgressText.Text = postProcessWarning;
            if (showCompletion)
                MessageBox.Show(OwnerWindow, $"???? ?????????:\n{savedPath}", "??????", MessageBoxButton.OK,
                    MessageBoxImage.Information);
            return savedPath;
        }
        catch (OperationCanceledException)
        {
            LogProgressText.Text = "????????? ?????? ????????.";
            _nodesWindow.SetLogDownloadState(false, "????????? ?????? ????????.", 0);
            return null;
        }
        catch (Exception exception)
        {
            if (receivedArchivePath is { } path && File.Exists(path) &&
                new FileInfo(path).Length > 0)
            {
                var status = $"???? ????????: {path}. ?????? ??????????? ?????????: {exception.Message}";
                LogProgressText.Text = status;
                _nodesWindow.SetLogDownloadState(false, status, 100);
                MessageBox.Show(OwnerWindow, status, "????? ???????? � ?????? ?????????",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return path;
            }
            LogProgressText.Text = "?????? ????????? ??????.";
            _nodesWindow.SetLogDownloadState(false, $"??????: {exception.Message}", 0);
            MessageBox.Show(OwnerWindow, exception.Message, "?? ??????? ???????? ????", MessageBoxButton.OK,
                MessageBoxImage.Error);
            return null;
        }
        finally
        {
            DownloadLogsButton.IsEnabled = true;
            CancelDownloadButton.IsEnabled = false;
            LogProgress.IsIndeterminate = false;
            if (_logCancellation?.IsCancellationRequested != true)
                _nodesWindow.SetLogDownloadState(false, LogProgressText.Text, LogProgress.Value);
            _activeAiArchiveProgress = null;
            CaptureUiMarker("BLE MODE � ARCHIVE END",
                "?????????? ????? ???????? ? ??????????? ?????? ????? ?????? ?? ????????");
        }
    }

    private void CancelDownloadButton_Click(object sender, RoutedEventArgs e) => _logCancellation?.Cancel();

    private string RenameLogArchive(string sourcePath)
    {
        var robotName = _connectedIdentity?.RobotName ?? _connectedDevice?.Name ?? "LUBA";
        var safeName = string.Concat(robotName.Select(character =>
            Path.GetInvalidFileNameChars().Contains(character) ? '_' : character)).Trim();
        if (string.IsNullOrWhiteSpace(safeName)) safeName = "LUBA";
        var fileName = Path.GetFileName(sourcePath);
        var extension = fileName.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase) ? ".tar.gz" :
            fileName.EndsWith(".tar.zst", StringComparison.OrdinalIgnoreCase) ? ".tar.zst" :
            Path.GetExtension(fileName);
        if (string.IsNullOrWhiteSpace(extension)) extension = ".zip";
        var directory = Path.GetDirectoryName(sourcePath) ?? LogFolderBox.Text.Trim();
        var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", System.Globalization.CultureInfo.InvariantCulture);
        var target = Path.Combine(directory, $"{safeName}_{stamp}{extension}");
        for (var suffix = 2; File.Exists(target); suffix++)
            target = Path.Combine(directory, $"{safeName}_{stamp}_{suffix}{extension}");
        File.Move(sourcePath, target);
        return target;
    }

    private void PacketGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (PacketGrid.SelectedItem is not DiagnosticEvent item) return;
        PacketDetailsBox.Text = $"{item.Time:O}\r\n{item.Summary}\r\n{item.PayloadText}\r\n\r\nHEX:\r\n{item.Hex}";
    }

    private void OpenCaptureFolderButton_Click(object sender, RoutedEventArgs e)
        => OpenCaptureFolder();

    private void OpenCaptureFolder()
    {
        var directory = Path.GetDirectoryName(_capture.CurrentPath) ?? Path.Combine(
            AppPaths.Root, "Captures");
        Directory.CreateDirectory(directory);
        Process.Start(new ProcessStartInfo("explorer.exe", directory) { UseShellExecute = true });
    }

    private void OpenChargingFolder()
    {
        Directory.CreateDirectory(_chargingSessions.DirectoryPath);
        Process.Start(new ProcessStartInfo("explorer.exe", _chargingSessions.DirectoryPath)
            { UseShellExecute = true });
    }

    private async Task DeleteChargingSessionAsync(string sessionId)
    {
        if (!await _chargingSessions.DeleteAsync(sessionId))
            throw new InvalidOperationException("???? ?????????? ?????? ?? ??????.");
        if (_connectedIdentity is not null)
            _nodesWindow.SetChargingSessions(_chargingSessions.LoadSessions(
                _connectedIdentity.StableKey, _connectedIdentity.RobotName));
    }

    private async Task CompleteChargingSessionAsync()
    {
        await _chargingSessions.CompleteActiveAsync("??????????????? ????? ???????? ??????????");
        if (_connectedIdentity is not null)
            _nodesWindow.SetChargingSessions(_chargingSessions.LoadSessions(
                _connectedIdentity.StableKey, _connectedIdentity.RobotName));
    }

    private void RobotOnDeviceSeen(BleDeviceItem device) => _ = Dispatcher.BeginInvoke(new Action(() =>
    {
        device.ProductModelName ??= _robotModelCache.TryGet(device.Address, device.Name);
        var existing = _visibleDevices.FirstOrDefault(item => item.Address == device.Address);
        if (existing is not null)
        {
            existing.Name = device.Name;
            existing.Rssi = device.Rssi;
            existing.LastSeen = device.LastSeen;
            if (!string.IsNullOrWhiteSpace(device.ProductModelName)) existing.ProductModelName = device.ProductModelName;
            if (_connectedDevice?.Address == device.Address)
                _nodesWindow.ApplyConnectivitySignals(device.Rssi);
            TryQueueScannedModelLookup(existing);
            return;
        }
        if (!ShowAllDevicesCheckBox.IsChecked.GetValueOrDefault() && !device.IsLikelyLuba) return;
        if (_visibleAddresses.Add(device.Address))
        {
            _visibleDevices.Add(device);
            TryQueueScannedModelLookup(device);
        }
    }));

    private void TryQueueScannedModelLookup(BleDeviceItem device)
    {
        if (!_mammotionService.IsAuthenticated || !_serverModelLookupRequested.Add(device.Address)) return;
        _ = RefreshScannedDeviceModelAsync(device.Name, device.Address);
    }

    private async Task RefreshScannedDeviceModelAsync(string deviceName, ulong address)
    {
        try
        {
            var details = await _mammotionService.GetMowerAsync(deviceName);
            var model = RobotProfileCatalog.NormalizeProductName(details.Model);
            if (string.IsNullOrWhiteSpace(model)) return;
            _robotModelCache.Save(address, deviceName, model);
            await Dispatcher.InvokeAsync(() =>
            {
                var item = _visibleDevices.FirstOrDefault(candidate => candidate.Address == address);
                if (item is not null) item.ProductModelName = model;
            });
        }
        catch
        {
            // Discovery must remain fast/offline-capable; an unavailable server is not a scan failure.
        }
    }

    private void RobotOnStateChanged(string state) => _ = Dispatcher.BeginInvoke(new Action(() =>
    {
        StatusText.Text = state;
        if (state == "?????????? ????????" && _cuttersStartedByApp)
        {
            CutterTestStatusText.Text = "????? ???????? - ????????? ????? ?? ????????????";
            CutterTestStatusText.Foreground = (System.Windows.Media.Brush)FindResource("ErrorBrush");
            _nodesWindow.SetCuttingRunState(true,
                "????? ???????? - ????????? ????? ?? ????????????", true);
        }
        if (state == "?????????? ????????" && _wheelsStartedByApp)
        {
            _nodesWindow.SetWheelRunState(true,
                "????? ???????? - ????????? ????? ?? ????????????", true);
        }
    }));

    private void RobotOnConnectionChanged(bool connected, string message)
    {
        _ = Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!connected)
            {
                if (_stressTestCancellation is not null)
                {
                    _nodesWindow.RecordStressCommunicationLoss(
                        "BLE connection lost during Stress Test; active commands are being aborted.");
                    _stressTestCancellation.Cancel();
                }
                ClearDisconnectedTelemetryUi();
            }
            UpdateConnectionHealth();
            if (!connected)
                BeginAutomaticReconnect(false, "Windows ??????? ?? ?????? BLE");
        }));
    }

    private void BeginAutomaticReconnect(bool forceTransportReset, string reason)
    {
        if (_connectedDevice is null || _reconnectInProgress || _manualDisconnectInProgress || _isShuttingDown)
            return;
        _reconnectInProgress = true;
        _reconnectCancellation?.Cancel();
        _reconnectCancellation?.Dispose();
        _reconnectCancellation = new CancellationTokenSource();
        _ = AttemptAutomaticReconnectAsync(_reconnectCancellation.Token, forceTransportReset, reason);
    }

    private async Task AttemptAutomaticReconnectAsync(CancellationToken cancellationToken,
        bool forceTransportReset, string reason)
    {
        await StopAutomaticPollingAsync();
        await StopSystemMonitoringAsync();
        try
        {
            var attempt = 0;
            while (!cancellationToken.IsCancellationRequested && _connectedDevice is not null)
            {
                attempt++;
                cancellationToken.ThrowIfCancellationRequested();
                await Dispatcher.InvokeAsync(() =>
                {
                    StatusText.Text = $"{reason} � ???????? ???????????? BLE, ??????? {attempt}.";
                    ServiceModeHeaderText.Text = "BLE ????? � RECONNECT";
                });
                try
                {
                    var packetBeforeReconnect = _lastPacketReceivedAt;
                    if (forceTransportReset || attempt > 1)
                        await _robot.ForceReconnectAsync(cancellationToken);
                    else
                        await _robot.ReconnectAsync();
                    await _robot.SendSyncAsync();
                    await Task.Delay(180, cancellationToken);
                    await _robot.RequestSystemSnapshotAsync();
                    await Task.Delay(1200, cancellationToken);
                    if (_lastPacketReceivedAt <= packetBeforeReconnect)
                        throw new InvalidOperationException(
                            "Windows ?????? GATT, ?? ????? ?? ?????? ?? ?????? ?????? ??????????");
                    StartAutomaticPolling();
                    StartSystemMonitoring();
                    BeginPreferredRobotWifiCheck(Interlocked.Read(ref _connectedRobotGeneration));
                    _ = RefreshErrorHistoryAfterConnectAsync(Interlocked.Read(ref _connectedRobotGeneration));
                    if (_connectedDevice is not null)
                    {
                        _ = RefreshConnectedRobotMetadataAsync(_connectedDevice,
                            Interlocked.Read(ref _connectedRobotGeneration));
                    }
                    _ = RefreshMatchingServerRobotAsync();
                    await Dispatcher.InvokeAsync(() =>
                    {
                        StatusText.Text = "BLE ???????????? � ?????? ?????????? ?? ??????? ????????? ?????";
                        ServiceModeHeaderText.Text = _robot.ReadOnlyFieldMode ? "READ ONLY � LIVE ON" : "LIVE ON";
                    });
                    return;
                }
                catch (Exception error)
                {
                    await Dispatcher.InvokeAsync(() => StatusText.Text =
                        $"??????????????? {attempt} ?? ?????????: {error.Message}. " +
                        "?????? ?????????? ?????????????.");
                    await Task.Delay(TimeSpan.FromSeconds(Math.Min(15, 2 + attempt * 2)), cancellationToken);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Manual disconnect or a new explicit connection superseded the retry loop.
        }
        finally
        {
            _reconnectInProgress = false;
        }
    }

    private void RobotOnPacketReceived(DiagnosticEvent item, RobotSnapshot? snapshot, BmsSnapshot? bms,
        StationTemperatureSnapshot? stationTemperature, NodeTelemetrySnapshot? telemetry)
    {
        // Persist every raw diagnostic event, but coalesce visual state to 5 Hz.  The BLE/protobuf
        // processor must never wait for WPF layout or chart rendering (especially on LUBA Mini).
        _ = _capture.AppendAsync(item);
        if (item.Kind.StartsWith("RX", StringComparison.OrdinalIgnoreCase))
            _lastPacketReceivedAt = item.Time;
        lock (_pendingUiTelemetryGate)
        {
            _pendingUiPacket = item;
            if (snapshot is not null) _pendingUiSnapshot = snapshot;
            if (bms is not null) _pendingUiBms = bms;
            if (stationTemperature is not null) _pendingUiStationTemperature = stationTemperature;
            if (telemetry is not null)
            {
                // LUBA frequently emits a useful numeric response followed immediately by an
                // ACK-only "ok" response carrying the same node/sub-command.  Never let the
                // trailing ACK replace richer data while packets are being coalesced for the UI.
                if (_pendingUiTelemetry.TryGetValue(telemetry.Node, out var pending) &&
                    IsAckOnlyTelemetry(telemetry) && !IsAckOnlyTelemetry(pending.Snapshot))
                {
                    // Keep the richer pending sample.
                }
                else
                {
                    _pendingUiTelemetry[telemetry.Node] = (telemetry, item.Time);
                }
            }
        }
    }

    private static bool IsAckOnlyTelemetry(NodeTelemetrySnapshot snapshot)
    {
        if (snapshot.Values.Count == 0) return true;
        foreach (var key in snapshot.Values.Keys)
        {
            if (key.Equals("reply_received", StringComparison.OrdinalIgnoreCase)) continue;
            if (key.EndsWith("_reply", StringComparison.OrdinalIgnoreCase)) continue;
            return false;
        }
        return true;
    }

    private void RobotOnPerformanceStatsChanged(BlePerformanceSnapshot snapshot) => _lastBlePerformance = snapshot;

    private void FlushPendingTelemetryToUi()
    {
        DiagnosticEvent? item;
        RobotSnapshot? snapshot;
        BmsSnapshot? bms;
        StationTemperatureSnapshot? stationTemperature;
        (NodeTelemetrySnapshot Snapshot, DateTimeOffset Time)[] telemetry;
        lock (_pendingUiTelemetryGate)
        {
            item = _pendingUiPacket; _pendingUiPacket = null;
            snapshot = _pendingUiSnapshot; _pendingUiSnapshot = null;
            bms = _pendingUiBms; _pendingUiBms = null;
            stationTemperature = _pendingUiStationTemperature; _pendingUiStationTemperature = null;
            telemetry = _pendingUiTelemetry.Values.ToArray();
            _pendingUiTelemetry.Clear();
        }
        if (item is null && snapshot is null && bms is null && stationTemperature is null && telemetry.Length == 0)
        {
            PublishUiPerformanceStatsIfDue();
            return;
        }

        // Connection freshness and parent tab headers are already refreshed at 1Hz.
        // A second full health refresh every 200ms caused redundant WPF layout.
        if (item is not null && item.Time - _lastPacketListUpdate >= TimeSpan.FromMilliseconds(250))
        {
            _packets.Insert(0, item);
            while (_packets.Count > 300) _packets.RemoveAt(_packets.Count - 1);
            _lastPacketListUpdate = item.Time;
            ApplyLiftResponse(item.PayloadText);
        }
        // Keep the fast dispatcher work measurable by STREAM. Aggregated flush time by
        // itself was insufficient to identify which UI renderer caused scrolling freezes.
        var slowSegments = new List<string>(3);
        void MeasureUi(string key, Action apply)
        {
            var begin = System.Diagnostics.Stopwatch.GetTimestamp();
            try { apply(); }
            catch (Exception error) { ReportTelemetryUiError(key, error); }
            var duration = System.Diagnostics.Stopwatch.GetElapsedTime(begin);
            if (duration >= TimeSpan.FromMilliseconds(50))
                slowSegments.Add($"{key}={duration.TotalMilliseconds:0}ms");
        }

        // Apply each independent stream, preserving the previous isolation behavior.
        if (snapshot is not null)
            MeasureUi("robot_state", () => ApplySnapshot(snapshot));
        if (bms is not null)
            MeasureUi("bms", () => ApplyBmsSnapshot(bms, item?.Time ?? DateTimeOffset.Now));
        if (stationTemperature is not null)
            MeasureUi("station_temperature", () => ApplyStationTemperature(stationTemperature));
        foreach (var entry in telemetry)
            MeasureUi(entry.Snapshot.Node, () => ApplyTelemetry(entry.Snapshot, entry.Time));

        _lastTelemetryFlushSlowSegments = string.Join(", ", slowSegments.OrderByDescending(x =>
            double.TryParse(x.Split('=')[1].TrimEnd('m', 's'), out var milliseconds)
                ? milliseconds : 0).Take(8));
        _uiFlushCount++;
        var elapsed = DateTimeOffset.Now - _uiRateWindowStarted;
        if (elapsed.TotalSeconds >= 1)
        {
            _uiUpdatesPerSecond = _uiFlushCount / Math.Max(.001, elapsed.TotalSeconds);
            _uiFlushCount = 0;
            _uiRateWindowStarted = DateTimeOffset.Now;
        }
        PublishUiPerformanceStatsIfDue();
    }

    private void PublishUiPerformanceStatsIfDue()
    {
        var now = DateTimeOffset.UtcNow;
        if (now - _lastUiPerformancePublishAt < TimeSpan.FromSeconds(1)) return;
        _lastUiPerformancePublishAt = now;
        if (_lastBlePerformance is not null)
            _nodesWindow.ApplyPerformanceStats(_lastBlePerformance, _uiUpdatesPerSecond);
    }

    private void ReportTelemetryUiError(string stream, Exception error)
    {
        var now = DateTimeOffset.Now;
        if (!_lastTelemetryUiErrorAt.TryGetValue(stream, out var last) || now - last >= TimeSpan.FromSeconds(5))
        {
            _lastTelemetryUiErrorAt[stream] = now;
            CaptureUiMarker($"TELEMETRY APPLY ERROR � {stream}", error.ToString());
        }
        StatusText.Text = $"?????? UI ?????????? {stream}: {error.Message}";
        _nodesWindow.SetAutoPollStatus($"?????????? {stream}: ?????? UI � ????????? ?????? ?????????? ???????????");
    }

    private void FlushPendingTelemetryToUiSafely()
    {
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            FlushPendingTelemetryToUi();
            var elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(started);
            var now = DateTimeOffset.UtcNow;
            if (elapsed >= TimeSpan.FromMilliseconds(120) &&
                now - _lastUiLagWarningAt > TimeSpan.FromSeconds(15))
            {
                _lastUiLagWarningAt = now;
                CaptureUiMarker("UI PERFORMANCE � slow telemetry flush",
                    $"WPF telemetry flush {elapsed.TotalMilliseconds:0} ms; " +
                    $"node count {_telemetryUiConfirmedNodes.Count}; " +
                    $"slow segments: {_lastTelemetryFlushSlowSegments}");
            }
        }
        catch (Exception error)
        {
            // Live packets may introduce fields that this build does not understand yet.
            // Never let one malformed telemetry/UI update terminate the WPF dispatcher.
            StatusText.Text = $"????? ?????????? ????????: {error.Message}";
            _nodesWindow.SetAutoPollStatus(
                $"?????? ??????????: ????????? ???????????? ?????????? � {error.Message}");
        }
    }

    private void UpdateConnectionHealth()
    {
        if (!Dispatcher.CheckAccess())
        {
            _ = Dispatcher.BeginInvoke(new Action(UpdateConnectionHealth));
            return;
        }

        var connected = _robot.IsConnected;
        // A connected workspace is already identified by its upper robot tab. Keep the
        // device chooser only for creating/reconnecting that workspace, never as a second
        // robot selector while live.
        var workspaceHasAssignedRobot = connected || _reconnectInProgress || _connectedDevice is not null;
        DeviceList.Visibility = workspaceHasAssignedRobot ? Visibility.Collapsed : Visibility.Visible;
        ScanButton.Visibility = workspaceHasAssignedRobot ? Visibility.Collapsed : Visibility.Visible;
        MainRobotStateBorder.Visibility = workspaceHasAssignedRobot ? Visibility.Visible : Visibility.Collapsed;
        HeaderSignalPanel.Visibility = workspaceHasAssignedRobot ? Visibility.Visible : Visibility.Collapsed;
        var age = _lastPacketReceivedAt == DateTimeOffset.MinValue
            ? (TimeSpan?)null
            : DateTimeOffset.Now - _lastPacketReceivedAt;
        if (connected && age is { TotalSeconds: > TelemetryStaleReconnectSeconds } &&
            !_reconnectInProgress && !_manualDisconnectInProgress && !_isShuttingDown &&
            DateTimeOffset.Now - _lastWatchdogReconnectAt > TimeSpan.FromSeconds(10))
        {
            _lastWatchdogReconnectAt = DateTimeOffset.Now;
            BeginAutomaticReconnect(true,
                $"??? ???????? ??????? {Math.Max(1, (int)age.Value.TotalSeconds)} ?");
        }
        var fresh = connected && age is { TotalSeconds: <= 3 };
        var delayed = connected && age is { TotalSeconds: > 3 and <= 10 };
        if (!fresh)
            _nodesWindow.MarkPositioningTelemetryStale();
        _nodesWindow.RefreshLiveTelemetryFreshness(DateTimeOffset.Now);
        var color = fresh ? System.Windows.Media.Color.FromRgb(69, 212, 157) :
            delayed ? System.Windows.Media.Color.FromRgb(255, 182, 72) :
            connected ? System.Windows.Media.Color.FromRgb(255, 107, 119) :
            System.Windows.Media.Color.FromRgb(130, 148, 170);
        var brush = new SolidColorBrush(color);
        var bleRssi = _connectedDevice?.Rssi;
        BleHeaderIcon.Foreground = !connected
            ? (System.Windows.Media.Brush)FindResource("MutedBrush")
            : bleRssi is >= -75 ? (System.Windows.Media.Brush)FindResource("AccentBrush")
            : bleRssi is >= -90 ? (System.Windows.Media.Brush)FindResource("WarnBrush")
            : (System.Windows.Media.Brush)FindResource("ErrorBrush");
        BleHeaderIcon.ToolTip = !connected ? "Bluetooth: ?? ?????????" :
            $"Bluetooth: ?????????{(bleRssi is null ? string.Empty : $"\nRSSI {bleRssi} dBm")}";
        SetHeaderSignalDots(bleRssi, connected, BleHeaderIcon.Foreground,
            BleSignalDot1, BleSignalDot2, BleSignalDot3);
        BleHeaderStatusText.Text = connected ? "ON" : "OFF";
        BleHeaderStatusText.Foreground = BleHeaderIcon.Foreground;
        ConnectionHealthDot.Fill = brush;
        ConnectionHealthBorder.BorderBrush = brush;
        ConnectionHealthText.Text = !connected
            ? (_reconnectInProgress ? "???????????" : "????????")
            : fresh || delayed ? "?????????" : "??????";
        LastPacketHeaderText.Text = age is null ? "??????????: -" :
            age.Value.TotalSeconds < 1 ? "??????????: ??????" :
            $"????????? ?????: {Math.Max(1, (int)age.Value.TotalSeconds)} ? ?????";
        ConnectButton.Content = connected ? "?????????" : "??????????";
        ConnectButton.Background = connected
            ? (System.Windows.Media.Brush)FindResource("ErrorBrush")
            : (System.Windows.Media.Brush)FindResource("AccentBrush");
        ConnectButton.ToolTip = connected
            ? "????????? ???????? ??????"
            : "?????????? ?????????? ??????";
        UpdateMainRobotStateUi();
        // One tab update per health tick, not two per packet flush.
        WorkspaceHeaderChanged?.Invoke(this, EventArgs.Empty);
    }

    private void SetHeaderSignalDots(int? rssi, bool connected, System.Windows.Media.Brush activeBrush,
        params System.Windows.Shapes.Ellipse[] dots)
    {
        var level = !connected || rssi is null ? 0 : rssi >= -70 ? 3 : rssi >= -85 ? 2 : 1;
        var muted = (System.Windows.Media.Brush)FindResource("MutedBrush");
        for (var index = 0; index < dots.Length; index++)
            dots[index].Fill = index < level ? activeBrush : muted;
    }

    private void ResetHeaderSignalIndicators()
    {
        var muted = (System.Windows.Media.Brush)FindResource("MutedBrush");
        foreach (var dot in new[]
                 {
                     BleSignalDot1, BleSignalDot2, BleSignalDot3,
                     WifiSignalDot1, WifiSignalDot2, WifiSignalDot3,
                     CellularSignalDot1, CellularSignalDot2, CellularSignalDot3
                 }) dot.Fill = muted;
        foreach (var status in new[]
                 {
                     WifiHeaderStatusText, CellularHeaderStatusText, VioHeaderStatusText,
                     LidarHeaderStatusText, RtkHeaderStatusText
                 })
        {
            status.Text = "-";
            status.Foreground = muted;
        }
    }

    private void RobotOnRawFrameReceived(DiagnosticEvent item)
    {
        _ = _capture.AppendAsync(item);
        _nodesWindow.RecordStressRawEvent(item);
    }

    private async Task<RobotErrorHistorySnapshot> MergeErrorHistoryAsync(RobotErrorHistorySnapshot history)
    {
        await _errorHistoryMergeGate.WaitAsync();
        try
        {
            // Merge performs JSON loading/saving and sorting. Keep this work away from
            // the WPF dispatcher so a large accumulated history cannot freeze navigation.
            return await Task.Run(() => _errorHistoryStore.Merge(history));
        }
        finally
        {
            _errorHistoryMergeGate.Release();
        }
    }

    private async void RobotOnErrorHistoryReceived(RobotErrorHistorySnapshot history)
    {
        try
        {
            var merged = await MergeErrorHistoryAsync(history);
            await Dispatcher.InvokeAsync(() =>
            {
                // Persistent history can arrive in multiple pages. Mirror every exact
                // code+timestamp occurrence into Notifications.  Do not toast old events;
                // live SYS_TOAPP_ERR_CODE packets still produce immediate popups.
                foreach (var entry in history.Entries
                             .Where(item => item.Code != 0)
                             .OrderBy(item => item.Time ?? DateTimeOffset.MinValue))
                    AddRobotNotification(entry with { Source = "ROBOT_ERROR_HISTORY" },
                        showToast: false, markUnread: false);

                _nodesWindow.ApplyErrorHistory(merged);
                var counterText = history.TotalEventCounter is null
                    ? string.Empty
                    : $" � ??????? ?????? {history.TotalEventCounter}";
                _nodesWindow.SetErrorHistoryStatus(
                    $"???????? ????? ??????? � {merged.Entries.Count} ???????{counterText}.");
            }, System.Windows.Threading.DispatcherPriority.Background);
        }
        catch (Exception error)
        {
            await Dispatcher.InvokeAsync(() =>
                _nodesWindow.SetErrorHistoryStatus($"?? ??????? ???????? ???????: {error.Message}", true));
        }
    }

    private void RobotOnActiveErrorsChanged(RobotErrorHistorySnapshot snapshot) => _ = Dispatcher.BeginInvoke(new Action(() =>
    {
        var currentKeys = new HashSet<string>(StringComparer.Ordinal);
        _activeErrors.Clear();
        foreach (var entry in snapshot.Entries.OrderByDescending(item => item.Time))
        {
            _activeErrors.Add(entry);
            var key = $"{Math.Abs(entry.Code)}:{entry.Node}";
            currentKeys.Add(key);
            if (!_activeErrorNotificationKeys.Contains(key))
                AddRobotNotification(entry with
                {
                    Time = DateTimeOffset.Now,
                    Source = "SYS_REPORT_ACTIVE_ERROR",
                    RawTimestamp = DateTimeOffset.Now.ToUnixTimeMilliseconds()
                });
        }
        _activeErrorNotificationKeys.Clear();
        foreach (var key in currentKeys) _activeErrorNotificationKeys.Add(key);
        RefreshCurrentRobotAlerts();
    }));

    private static bool IsResolvedNotification(RobotNotification notification)
    {
        if (notification.Kind == "SYS_REPORT_SELF_CHECK_STATUS" && notification.State == 10) return true;
        if (notification.Kind == "SYS_TOAPP_ERR_CODE" && notification.Code == 0) return true;
        var text = $"{notification.Title} {notification.Message}".ToLowerInvariant();
        return text.Contains("?????????? ?????") || text.Contains("?????? ?????????") ||
               text.Contains("????????? ????????") || text.Contains("?????????????") ||
               text.Contains("resolved") || text.Contains("cleared") ||
               text.Contains("back to normal") || text.Contains("normal restored");
    }

    private void RobotOnRobotNotificationReceived(RobotNotification notification) => _ = Dispatcher.BeginInvoke(new Action(() =>
    {
        var fingerprint = $"{notification.Code}:{notification.State}:{notification.Title}:{notification.Message}";
        if (notification.Kind == "SYS_TOAPP_ERR_CODE" && notification.Code is not null and not 0)
        {
            // MamoSuite records repeated occurrences of the same error code.  Debounce only
            // transport duplicates arriving almost simultaneously; never collapse later events.
            var errorFingerprint = $"{notification.Kind}:{fingerprint}";
            if (_lastRobotErrorFingerprintAt.TryGetValue(errorFingerprint, out var previousAt) &&
                notification.Time - previousAt < TimeSpan.FromMilliseconds(900))
                return;
            _lastRobotErrorFingerprintAt[errorFingerprint] = notification.Time;
        }
        else
        {
            var hadPrevious = _lastRobotNotificationFingerprintByKind.TryGetValue(notification.Kind, out var previous);
            if (hadPrevious && string.Equals(previous, fingerprint, StringComparison.Ordinal)) return;
            _lastRobotNotificationFingerprintByKind[notification.Kind] = fingerprint;
        }

        // Clear/recovery packets only close the active problem. They are intentionally not shown
        // in the user notification list and do not create "?????????? ?????" toast messages.
        if (IsResolvedNotification(notification))
        {
            _currentRobotNotificationAlerts.Remove(notification.Kind);
            RefreshCurrentRobotAlerts();
            return;
        }

        var code = notification.Code ?? notification.State ?? 0;
        var node = notification.Kind == "SYS_TOAPP_ERR_CODE" && code != 0
            ? ErrorCatalog.Lookup(Math.Abs(code)).Node
            : "?????";
        var entry = new RobotErrorOccurrence(notification.Time, code, notification.Title,
            notification.Message, node, notification.Kind);
        _currentRobotNotificationAlerts[notification.Kind] = entry;
        AddRobotNotification(entry);
        RefreshCurrentRobotAlerts();
    }));

    private void RefreshCurrentRobotAlerts()
    {
        var merged = _activeErrors
            .Concat(_currentRobotNotificationAlerts.Values)
            .GroupBy(item => $"{Math.Abs(item.Code)}:{item.Node}:{item.Name}", StringComparer.OrdinalIgnoreCase)
            .Select(group => group.OrderByDescending(item => item.Time).First())
            .OrderByDescending(item => item.Time ?? DateTimeOffset.MinValue)
            .ToArray();
        _currentRobotAlerts.Clear();
        foreach (var entry in merged) _currentRobotAlerts.Add(entry);
        UpdateActiveErrorsHeader();
        WorkspaceHeaderChanged?.Invoke(this, EventArgs.Empty);
    }

    private static string RobotNotificationKey(RobotErrorOccurrence entry) =>
        $"{entry.Code}:{entry.RawTimestamp?.ToString() ?? entry.Time?.ToUnixTimeMilliseconds().ToString() ?? entry.Name}";

    private void AddRobotNotification(RobotErrorOccurrence entry, bool showToast = true, bool markUnread = true)
    {
        var key = RobotNotificationKey(entry);
        if (_robotNotificationKeys.Contains(key)) return;

        // A live event arrives with PC receive time; the same event can be returned moments
        // later from the robot ring with an authoritative Unix timestamp. Reconcile those two
        // representations without ever merging two robot-memory events that have distinct times.
        if (entry.Time is { } incomingTime)
        {
            for (var index = 0; index < _robotNotifications.Count; index++)
            {
                var existing = _robotNotifications[index];
                if (Math.Abs(existing.Code) != Math.Abs(entry.Code) || existing.Time is not { } existingTime) continue;
                if (Math.Abs((existingTime - incomingTime).TotalSeconds) > 2.0) continue;
                if (existing.RawTimestamp is not null && entry.RawTimestamp is not null) continue;

                if (entry.RawTimestamp is not null && existing.RawTimestamp is null)
                {
                    _robotNotificationKeys.Remove(RobotNotificationKey(existing));
                    _robotNotifications[index] = entry;
                    _robotNotificationKeys.Add(key);
                    if (_connectedIdentity is not null)
                        _robotNotificationStore.Save(_connectedIdentity.StableKey, _robotNotifications);
                    UpdateActiveErrorsHeader();
                }
                return;
            }
        }

        if (!_robotNotificationKeys.Add(key)) return;
        _robotNotifications.Insert(0, entry);
        while (_robotNotifications.Count > 200)
        {
            var removed = _robotNotifications[_robotNotifications.Count - 1];
            _robotNotifications.RemoveAt(_robotNotifications.Count - 1);
            _robotNotificationKeys.Remove(RobotNotificationKey(removed));
        }
        if (_connectedIdentity is not null)
            _robotNotificationStore.Save(_connectedIdentity.StableKey, _robotNotifications);
        if (markUnread) _unreadRobotNotifications++;
        _nodesWindow.RecordStressRobotError(entry);
        UpdateActiveErrorsHeader();
        if (showToast) QueueRobotNotificationToast(entry);
    }

    private void LoadRobotNotificationHistory()
    {
        if (_connectedIdentity is null) return;
        _robotNotifications.Clear();
        _robotNotificationKeys.Clear();
        foreach (var entry in _robotNotificationStore.Load(_connectedIdentity.StableKey)
                     .OrderByDescending(item => item.Time).Take(200))
        {
            _robotNotifications.Add(entry);
            _robotNotificationKeys.Add(RobotNotificationKey(entry));
        }
        _unreadRobotNotifications = 0;
        UpdateActiveErrorsHeader();
    }

    private void QueueRobotNotificationToast(RobotErrorOccurrence entry)
    {
        _robotNotificationToastQueue.Enqueue(entry);
        ShowNextRobotNotificationToast();
    }

    private bool IsRobotNotificationStillActive(RobotErrorOccurrence entry)
    {
        if (string.Equals(entry.Source, "SYS_REPORT_ACTIVE_ERROR", StringComparison.OrdinalIgnoreCase))
            return _activeErrors.Any(item => Math.Abs(item.Code) == Math.Abs(entry.Code) &&
                                             string.Equals(item.Node, entry.Node, StringComparison.OrdinalIgnoreCase));

        if (_currentRobotNotificationAlerts.TryGetValue(entry.Source, out var current))
            return Math.Abs(current.Code) == Math.Abs(entry.Code) &&
                   string.Equals(current.Name, entry.Name, StringComparison.OrdinalIgnoreCase);

        // Non-state informational notifications are allowed only while they are represented
        // in the merged current alert collection.
        return _currentRobotAlerts.Any(item => Math.Abs(item.Code) == Math.Abs(entry.Code) &&
                                               string.Equals(item.Name, entry.Name, StringComparison.OrdinalIgnoreCase));
    }

    private void ShowNextRobotNotificationToast()
    {
        if (_robotNotificationToastShowing || _robotNotificationToastClosing) return;

        // A warning can be cleared while it is still waiting in the toast queue.
        // Never show a stale "problem" after the robot has already reported recovery.
        RobotErrorOccurrence? entry = null;
        while (_robotNotificationToastQueue.Count > 0)
        {
            var candidate = _robotNotificationToastQueue.Dequeue();
            if (IsRobotNotificationStillActive(candidate))
            {
                entry = candidate;
                break;
            }
        }
        if (entry is null) return;

        _robotNotificationToastShowing = true;
        var activeEntry = entry;
        var combined = $"{activeEntry.Name} {activeEntry.Recommendation}";
        var critical = combined.Contains("STOP", StringComparison.OrdinalIgnoreCase) ||
                       combined.Contains("????", StringComparison.OrdinalIgnoreCase) ||
                       combined.Contains("????", StringComparison.OrdinalIgnoreCase) ||
                       combined.Contains("motor", StringComparison.OrdinalIgnoreCase) ||
                       combined.Contains("?????", StringComparison.OrdinalIgnoreCase) ||
                       activeEntry.Source.Contains("ERR", StringComparison.OrdinalIgnoreCase);
        var warning = !critical && (combined.Contains("????", StringComparison.OrdinalIgnoreCase) ||
                                    combined.Contains("??????", StringComparison.OrdinalIgnoreCase) ||
                                    combined.Contains("????????", StringComparison.OrdinalIgnoreCase) ||
                                    combined.Contains("?????", StringComparison.OrdinalIgnoreCase));
        var brush = (System.Windows.Media.Brush)FindResource(critical ? "ErrorBrush" : warning ? "WarnBrush" : "AccentBrush");
        RobotNotificationToastBorder.BorderBrush = brush;
        RobotNotificationToastAccent.Background = brush;
        RobotNotificationToastIcon.Foreground = brush;
        RobotNotificationToastIcon.Text = critical ? "!" : warning ? "" : "i";
        RobotNotificationToastTitle.Text = activeEntry.Name;
        RobotNotificationToastMessage.Text = string.IsNullOrWhiteSpace(activeEntry.Recommendation)
            ? "????? ??????? ????? ?????????."
            : activeEntry.Recommendation;
        RobotNotificationToastTime.Text = (activeEntry.Time ?? DateTimeOffset.Now).ToLocalTime().ToString("HH:mm:ss");
        RobotNotificationToastBorder.Opacity = 0;
        var translate = new TranslateTransform(0, -9);
        RobotNotificationToastBorder.RenderTransform = translate;
        RobotNotificationToastPopup.IsOpen = true;
        RobotNotificationToastBorder.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(190)));
        translate.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(-9, 0, TimeSpan.FromMilliseconds(220))
            { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
        StartRobotNotificationToastTimer();
    }

    private void StartRobotNotificationToastTimer()
    {
        _robotNotificationToastCancellation?.Cancel();
        _robotNotificationToastCancellation?.Dispose();
        _robotNotificationToastCancellation = new CancellationTokenSource();
        _ = AutoCloseRobotNotificationToastAsync(_robotNotificationToastCancellation.Token);
    }

    private async Task AutoCloseRobotNotificationToastAsync(CancellationToken token)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(5), token);
            await CloseRobotNotificationToastAsync();
        }
        catch (OperationCanceledException)
        {
            // Hovering or opening the notification history pauses/cancels the timer.
        }
    }

    private async Task CloseRobotNotificationToastAsync()
    {
        if (!_robotNotificationToastShowing || _robotNotificationToastClosing) return;
        _robotNotificationToastClosing = true;
        _robotNotificationToastCancellation?.Cancel();
        RobotNotificationToastBorder.BeginAnimation(OpacityProperty,
            new DoubleAnimation(RobotNotificationToastBorder.Opacity, 0, TimeSpan.FromMilliseconds(150)));
        await Task.Delay(165);
        RobotNotificationToastPopup.IsOpen = false;
        RobotNotificationToastBorder.BeginAnimation(OpacityProperty, null);
        RobotNotificationToastBorder.Opacity = 1;
        _robotNotificationToastShowing = false;
        _robotNotificationToastClosing = false;
        ShowNextRobotNotificationToast();
    }

    private void ResetRobotNotificationToast()
    {
        _robotNotificationToastCancellation?.Cancel();
        _robotNotificationToastQueue.Clear();
        RobotNotificationToastPopup.IsOpen = false;
        _robotNotificationToastShowing = false;
        _robotNotificationToastClosing = false;
    }

    private void RobotNotificationToast_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e) =>
        _robotNotificationToastCancellation?.Cancel();

    private void RobotNotificationToast_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_robotNotificationToastShowing) StartRobotNotificationToastTimer();
    }

    private async void RobotNotificationToast_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        e.Handled = true;
        _robotNotificationToastQueue.Clear();
        await CloseRobotNotificationToastAsync();
        _unreadRobotNotifications = 0;
        UpdateActiveErrorsHeader();
        ActiveErrorsPopup.IsOpen = true;
    }

    private void UpdateActiveErrorsHeader()
    {
        var activeCount = _currentRobotAlerts.Count;
        var journalCount = _robotNotifications.Count;
        var hasUnread = _unreadRobotNotifications > 0;
        ActiveIssuesBadge.Visibility = hasUnread ? Visibility.Visible : Visibility.Collapsed;
        ActiveIssuesBadgeText.Text = _unreadRobotNotifications > 99
            ? "99+"
            : _unreadRobotNotifications.ToString(System.Globalization.CultureInfo.InvariantCulture);
        ActiveErrorsButtonText.Text = "???????????";
        ActiveErrorsButton.ToolTip = BuildRobotNotificationToolTip(hasUnread);
        ActiveErrorsStatusText.Text = journalCount == 0
            ? "??????????? ?? ?????? ???? ???"
            : $"??????? ? ???????: {journalCount} � ???????? ??????: {activeCount}. ????? ??????? ??????.";
        ActiveErrorsButton.BorderBrush = (System.Windows.Media.Brush)FindResource(activeCount > 0 ? "ErrorBrush" : "AccentBrush");
        ActiveErrorsButton.BeginAnimation(OpacityProperty, hasUnread
            ? new DoubleAnimation(1, 0.72, TimeSpan.FromMilliseconds(650))
              { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever }
            : null);
        if (!hasUnread) ActiveErrorsButton.Opacity = 1;
        _nodesWindow.SetActiveErrorCount(activeCount);
        // Only current unresolved error evidence may receive component localisation:
        // active-error reports and explicit nonzero SYS_TOAPP_ERR_CODE events.
        // Generic status notifications can reuse numeric State IDs and must never
        // accidentally light up a motor with a matching manufacturer error number.
        var locatedErrorCandidates = _activeErrors
            .Concat(_currentRobotNotificationAlerts.Values.Where(entry =>
                entry.Source == "SYS_TOAPP_ERR_CODE" && entry.Code != 0))
            .GroupBy(entry => $"{Math.Abs((long)entry.Code)}:{entry.Node}",
                StringComparer.OrdinalIgnoreCase)
            .Select(group => group.OrderByDescending(entry =>
                entry.Time ?? DateTimeOffset.MinValue).First())
            .ToArray();
        _nodesWindow.SetSchematicActiveRobotAlerts(locatedErrorCandidates);
        _nodesWindow.SetDashboardNotifications(_robotNotifications);
        WorkspaceHeaderChanged?.Invoke(this, EventArgs.Empty);
    }

    private object BuildRobotNotificationToolTip(bool hasUnread)
    {
        if (_robotNotifications.Count == 0 && _currentRobotAlerts.Count == 0)
            return "??????????? ? ?????? ?? ?????? ???? ???";
        var entry = _currentRobotAlerts.FirstOrDefault() ?? _robotNotifications.First();
        var panel = new StackPanel { MaxWidth = 440 };
        var unreadText = hasUnread ? $" � ?????: {_unreadRobotNotifications}" : string.Empty;
        panel.Children.Add(new TextBlock
        {
            Text = $"???????: {_robotNotifications.Count} � ???????? ???????: {_currentRobotAlerts.Count}{unreadText}",
            FontWeight = FontWeights.Bold, FontSize = 14
        });
        panel.Children.Add(new TextBlock
        {
            Text = entry.Name,
            Margin = new Thickness(0, 5, 0, 0), FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap,
            Foreground = (System.Windows.Media.Brush)FindResource("ErrorBrush")
        });
        panel.Children.Add(new TextBlock
        {
            Text = entry.Time?.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss") ?? "????? ?? ???????",
            Margin = new Thickness(0, 3, 0, 0), Foreground = (System.Windows.Media.Brush)FindResource("MutedBrush")
        });
        if (!string.IsNullOrWhiteSpace(entry.Recommendation))
            panel.Children.Add(new TextBlock { Text = entry.Recommendation, Margin = new Thickness(0,4,0,0), TextWrapping = TextWrapping.Wrap });
        return panel;
    }

    private void ActiveErrorsButton_Click(object sender, RoutedEventArgs e)
    {
        ActiveErrorsPopup.IsOpen = !ActiveErrorsPopup.IsOpen;
        if (!ActiveErrorsPopup.IsOpen) return;
        _robotNotificationToastQueue.Clear();
        _ = CloseRobotNotificationToastAsync();
        _unreadRobotNotifications = 0;
        UpdateActiveErrorsHeader();
    }

    private void ServerAccountButton_Click(object sender, RoutedEventArgs e)
    {
        if (_mammotionService.IsAuthenticated)
        {
            ServerAccountPopup.IsOpen = false;
            OpenRemoteRobotWindow();
            return;
        }
        ServerAccountPopup.IsOpen = !ServerAccountPopup.IsOpen;
    }

    private void OpenRemoteRobotWindow()
    {
        if (_remoteRobotWindow is { IsVisible: true })
        {
            _remoteRobotWindow.Activate();
            return;
        }
        _remoteRobotWindow = new RemoteRobotWindow(_mammotionService, _connectedDevice?.Name)
        {
            Owner = OwnerWindow
        };
        _remoteRobotWindow.Closed += (_, _) => _remoteRobotWindow = null;
        _remoteRobotWindow.Show();
    }

    private async void ServerLoginButton_Click(object sender, RoutedEventArgs e)
    {
        var username = ServerClientIdBox.Text.Trim();
        var password = ServerClientSecretBox.Password;
        if (string.IsNullOrWhiteSpace(password))
        {
            var saved = _serviceCredentials.Load();
            if (saved is not null && string.Equals(saved.Username, username, StringComparison.OrdinalIgnoreCase))
                password = saved.Password;
        }
        await ConnectServerAsync(username, password, saveCredentials: true, automatic: false);
    }

    private async Task ConnectServerAsync(string username, string password, bool saveCredentials, bool automatic)
    {
        ServerLoginButton.IsEnabled = false;
        SetServerButtonState(".", "WarnBrush", "Mammotion Service: ???????????.");
        ServerStatusText.Foreground = (System.Windows.Media.Brush)FindResource("WarnBrush");
        ServerStatusText.Text = automatic
            ? "?????????????? ???? ? Mammotion Service."
            : "???? ????? ????????? ??????? ?????? Mammotion.";
        try
        {
            await _mammotionService.AuthenticateAsync(username, password);
            if (saveCredentials) _serviceCredentials.Save(username, password);
            ServerClientIdBox.Text = username.Trim();
            ServerStatusText.Foreground = (System.Windows.Media.Brush)FindResource("AccentBrush");
            ServerStatusText.Text = "?????? Mammotion ?????????. ?????? ????? ???????? ??????? ??????? Windows.";
            SetServerButtonState("V", "AccentBrush", $"Mammotion Service ????????? � {DateTime.Now:HH:mm:ss}");
            _serverModelLookupRequested.Clear();
            foreach (var found in _visibleDevices.ToArray()) TryQueueScannedModelLookup(found);
            if (_connectedDevice is not null) await RefreshMatchingServerRobotAsync();
            else ServerRobotDetailsText.Text = "?????????? ?????? ?? BLE - ???????? ????? ????????? ?? ??? ??????? ?????.";
            if (!automatic)
            {
                ServerAccountPopup.IsOpen = false;
                OpenRemoteRobotWindow();
            }
        }
        catch (Exception error)
        {
            ServerStatusText.Foreground = (System.Windows.Media.Brush)FindResource("ErrorBrush");
            ServerStatusText.Text = $"?????? ?? ?????????: {error.Message}";
            SetServerButtonState("?", "ErrorBrush", $"Mammotion Service ?? ????????? � {error.Message}");
        }
        finally
        {
            ServerClientSecretBox.Clear();
            ServerLoginButton.IsEnabled = true;
        }
    }

    private static string NormalizeRobotName(string? value) => string.IsNullOrWhiteSpace(value)
        ? string.Empty
        : new string(value.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    private bool ServerRobotMatchesConnected(string serverName) =>
        _connectedDevice is not null &&
        NormalizeRobotName(serverName).Equals(NormalizeRobotName(_connectedDevice.Name),
            StringComparison.Ordinal);

    private void DeleteServerCredentialsButton_Click(object sender, RoutedEventArgs e)
    {
        _serviceCredentials.Delete();
        _mammotionService.ForgetAuthentication();
        _serverSelectedDetails = null;
        ServerClientIdBox.Clear();
        ServerClientSecretBox.Clear();
        ServerStatusText.Foreground = (System.Windows.Media.Brush)FindResource("MutedBrush");
        ServerStatusText.Text = "??????????? ?????? ???????. ?????????????? ??????????? ?????????.";
        SetServerButtonState("?", "ErrorBrush", "Mammotion Service: ??????????? ?????? ???????");
    }

    private void SetServerButtonState(string glyph, string brushKey, string tooltip)
    {
        var brush = (System.Windows.Media.Brush)FindResource(brushKey);
        ServerStatusGlyph.Text = glyph;
        ServerStatusGlyph.Foreground = brush;
        ServerAccountButton.BorderBrush = brush;
        ServerAccountButton.ToolTip = tooltip;
    }

    private async Task RefreshMatchingServerRobotAsync()
    {
        var generation = Interlocked.Read(ref _connectedRobotGeneration);
        var expectedBleName = _connectedDevice?.Name;
        if (string.IsNullOrWhiteSpace(expectedBleName)) return;
        try
        {
            if (!_mammotionService.IsAuthenticated)
            {
                var saved = _serviceCredentials.Load();
                if (saved is not null)
                    await _mammotionService.AuthenticateAsync(saved.Username, saved.Password);
                // If no credentials are stored locally, continue: GetMowerAsync can still
                // adopt the shared in-process Mammotion session established by another tab.
            }
            var details = await _mammotionService.GetMowerAsync(expectedBleName);
            if (generation != Interlocked.Read(ref _connectedRobotGeneration) ||
                !ServerRobotMatchesConnected(details.Name)) return;
            await Dispatcher.InvokeAsync(() =>
            {
                _serverSelectedDetails = details;
                ServerRobotDetailsText.Text = details.DisplayText;
                ApplyServerRobotDetails(details);
                ServerStatusText.Foreground = (System.Windows.Media.Brush)FindResource("AccentBrush");
                ServerStatusText.Text = $"?????? ????????? � ???????? {expectedBleName} ????????? {DateTime.Now:HH:mm:ss}.";
            });
        }
        catch (Exception error)
        {
            await Dispatcher.InvokeAsync(() =>
            {
                if (error.Message.Contains(MammotionServiceClient.AuthenticationRequiredMessage, StringComparison.OrdinalIgnoreCase))
                {
                    ServerStatusText.Foreground = (System.Windows.Media.Brush)FindResource("WarnBrush");
                    ServerStatusText.Text = MammotionServiceClient.AuthenticationRequiredMessage +
                        (_serverSelectedDetails is null
                            ? string.Empty
                            : " ????????? ????? ?????????? ???????? ?????????; ?????? ????? ???? ???????????.");
                }
                else
                {
                    ServerStatusText.Foreground = (System.Windows.Media.Brush)FindResource("WarnBrush");
                    ServerStatusText.Text = $"???????? ?????? ?? ?????????: {error.Message}";
                }
            });
        }
    }

    private void ApplyServerRobotDetails(MammotionMowerDetails details, bool configureProductProfile = true)
    {
        var normalizedModel = RobotProfileCatalog.NormalizeProductName(details.Model);
        if (_robot.Profile.HardwareCode == "LB2PL" &&
            normalizedModel?.StartsWith("LUBA 2", StringComparison.OrdinalIgnoreCase) == true)
        {
            // Old service caches can disagree with the live LUBA 3 X5/MCU
            // firmware signature. Keep the verified generation visible.
            normalizedModel = _robot.Profile.ProductName;
        }
        if (!string.IsNullOrWhiteSpace(normalizedModel))
        {
            ProductNameHeaderText.Text = normalizedModel;
            if (_connectedDevice is not null)
            {
                _connectedDevice.ProductModelName = normalizedModel;
                _robotModelCache.Save(_connectedDevice.Address, _connectedDevice.Name, normalizedModel);
            }
            if (configureProductProfile)
            {
                _robot.ConfigureProductModel(normalizedModel,
                    _robot.Profile.HardwareCode == "UNKNOWN" ? null : _robot.Profile.HardwareCode);
                _nodesWindow.ConfigureProductModel(normalizedModel, _liftMinimum, _liftMaximum);
                _nodesWindow.ConfigureTelemetryPerformance(_robot.Profile.IsMini);
            }
        }

        DateTimeOffset? warrantyEnd = details.WarrantyEnd;
        if (details.WarrantyStart is not null && details.WarrantyEnd is not null)
        {
            _warrantyStore.Save(new WarrantyRecord
            {
                RobotName = _connectedDevice?.Name ?? details.Name,
                StartDate = details.WarrantyStart.Value.LocalDateTime,
                EndDate = details.WarrantyEnd.Value.LocalDateTime
            });
        }
        if (warrantyEnd is null)
        {
            var warranty = _warrantyStore.Load(_connectedDevice?.Name ?? details.Name);
            if (warranty is not null) warrantyEnd = new DateTimeOffset(warranty.EndDate);
        }
        warrantyEnd ??= _serviceMetadata?.WarrantyEnd is DateTime serviceWarrantyEnd
            ? new DateTimeOffset(serviceWarrantyEnd) : null;
        var mileage = details.TotalMileage ?? _lastTotalMileageMeters ?? _serviceMetadata?.TotalMileage;
        var mileageUnit = details.TotalMileage is not null
            ? details.MileageUnit
            : _lastTotalMileageMeters is not null ? "m" : _serviceMetadata?.MileageUnit ?? "m";
        ApplyProductTooltip(
            string.IsNullOrWhiteSpace(normalizedModel) ? ProductNameHeaderText.Text : normalizedModel,
            warrantyEnd, mileage, mileageUnit);
        _nodesWindow.ApplyConnectivitySignals(_connectedDevice?.Rssi, details.WifiRssi, details.CellularRssi);
        _nodesWindow.ApplyLoraClientNumber(details.LoraClientNumber, "Mammotion Service");
        // Warranty/service data is shown on robot-tab hover instead of an automatic popup.
    }

    private void ShowWarrantyToast(string fallbackRobotName, DateTimeOffset warrantyEnd)
    {
        var key = _connectedIdentity?.StableKey ?? _connectedDevice?.Name ?? fallbackRobotName;
        if (string.IsNullOrWhiteSpace(key) || !_warrantyToastShown.Add(key)) return;
        var localEnd = warrantyEnd.ToLocalTime().Date;
        var today = DateTimeOffset.Now.Date;
        var days = (localEnd - today).Days;
        WarrantyToastEndText.Text = $"????????? ??: {localEnd:dd.MM.yyyy}";
        WarrantyToastRemainingText.Text = days >= 0 ? $"????????: {days} ????" : $"???????? ??????????? {Math.Abs(days)} ???? ?????";
        System.Windows.Media.Brush brush = new System.Windows.Media.SolidColorBrush(days switch
        {
            < 0 => System.Windows.Media.Color.FromRgb(255, 74, 91),     // red
            <= 30 => System.Windows.Media.Color.FromRgb(255, 138, 61),  // orange
            <= 90 => System.Windows.Media.Color.FromRgb(255, 214, 92),  // yellow
            _ => System.Windows.Media.Color.FromRgb(69, 212, 157)       // green
        });
        WarrantyToastBorder.BorderBrush = brush;
        WarrantyToastRemainingText.Foreground = brush;
        WarrantyToastPopup.IsOpen = true;
        _ = CloseWarrantyToastLaterAsync();
    }

    private async Task CloseWarrantyToastLaterAsync()
    {
        await Task.Delay(TimeSpan.FromSeconds(6));
        await Dispatcher.InvokeAsync(() => WarrantyToastPopup.IsOpen = false);
    }

    private void ApplyLocalProductTooltip()
    {
        DateTimeOffset? warrantyEnd = _serviceMetadata?.WarrantyEnd is DateTime serviceEnd
            ? new DateTimeOffset(serviceEnd) : null;
        if (warrantyEnd is null)
        {
            var warranty = _warrantyStore.Load(_connectedDevice?.Name ?? string.Empty);
            if (warranty is not null) warrantyEnd = new DateTimeOffset(warranty.EndDate);
        }
        var mileage = _lastTotalMileageMeters ?? _serviceMetadata?.TotalMileage;
        var unit = _lastTotalMileageMeters is not null ? "m" : _serviceMetadata?.MileageUnit ?? "m";
        ApplyProductTooltip(ProductNameHeaderText.Text, warrantyEnd, mileage, unit);
    }

    public object CreateWorkspaceServiceTooltipContent()
    {
        DateTimeOffset? warrantyEnd = _serverSelectedDetails?.WarrantyEnd;
        warrantyEnd ??= _serviceMetadata?.WarrantyEnd is DateTime serviceEnd ? new DateTimeOffset(serviceEnd) : null;
        if (warrantyEnd is null)
        {
            var warranty = _warrantyStore.Load(_connectedDevice?.Name ?? string.Empty);
            if (warranty is not null) warrantyEnd = new DateTimeOffset(warranty.EndDate);
        }
        var mileage = _lastTotalMileageMeters ?? _serviceMetadata?.TotalMileage;
        var unit = _lastTotalMileageMeters is not null ? "m" : _serviceMetadata?.MileageUnit ?? "m";
        var model = WorkspaceProductName;
        var panel = new StackPanel { MaxWidth = 390 };
        panel.Children.Add(new TextBlock
        {
            Text = _robot.IsConnected ? WorkspaceRobotName : "??????? ?????? ?? ??????????",
            FontSize = 15, FontWeight = FontWeights.Bold
        });
        panel.Children.Add(new TextBlock
        {
            Text = $"??????: {(string.IsNullOrWhiteSpace(model) ? "??? ??????" : model)}",
            Margin = new Thickness(0, 5, 0, 0), FontWeight = FontWeights.SemiBold
        });
        panel.Children.Add(new TextBlock
        {
            Text = $"FW: {(string.IsNullOrWhiteSpace(FirmwareHeaderText.Text) ? "-" : FirmwareHeaderText.Text)}",
            Margin = new Thickness(0, 3, 0, 0)
        });
        var warrantyValid = warrantyEnd is not null && warrantyEnd.Value.Date >= DateTimeOffset.Now.Date;
        panel.Children.Add(new TextBlock
        {
            Text = warrantyEnd is null ? "????????: ??? ??????" : $"???????? ??: {warrantyEnd.Value.ToLocalTime():dd.MM.yyyy}",
            Margin = new Thickness(0, 5, 0, 0),
            Foreground = warrantyEnd is null
                ? (System.Windows.Media.Brush)FindResource("MutedBrush")
                : (System.Windows.Media.Brush)FindResource(warrantyValid ? "AccentBrush" : "ErrorBrush")
        });
        panel.Children.Add(new TextBlock
        {
            Text = $"??????: {FormatMileage(mileage, unit)}",
            Margin = new Thickness(0, 3, 0, 0)
        });
        panel.Children.Add(new TextBlock
        {
            Text = $"?????????: {(_lastTotalWorkSeconds is null ? "-" : TimeSpan.FromSeconds(_lastTotalWorkSeconds.Value).TotalHours.ToString("0.0") + " ?")} � ????? ???: {(_lastBatteryCycles?.ToString() ?? "-")}",
            Margin = new Thickness(0, 3, 0, 0),
            Foreground = (System.Windows.Media.Brush)FindResource("MutedBrush")
        });
        return panel;
    }

    private void ApplyProductTooltip(string model, DateTimeOffset? warrantyEnd, double? mileage,
        string mileageUnit)
    {
        var tooltip = new StackPanel();
        tooltip.Children.Add(new TextBlock
        {
            Text = $"??????: {(string.IsNullOrWhiteSpace(model) ? "??? ??????" : model)}",
            FontWeight = FontWeights.SemiBold
        });
        var warrantyValid = warrantyEnd is not null && warrantyEnd.Value.Date >= DateTimeOffset.Now.Date;
        tooltip.Children.Add(new TextBlock
        {
            Text = warrantyEnd is null ? "????????: ??? ??????" : $"???????? ??: {warrantyEnd.Value:dd.MM.yyyy}",
            Margin = new Thickness(0, 4, 0, 0),
            Foreground = warrantyEnd is null
                ? (System.Windows.Media.Brush)FindResource("MutedBrush")
                : (System.Windows.Media.Brush)FindResource(warrantyValid ? "AccentBrush" : "ErrorBrush")
        });
        tooltip.Children.Add(new TextBlock
        {
            Text = $"Total Mileage: {FormatMileage(mileage, mileageUnit)}",
            Margin = new Thickness(0, 3, 0, 0),
            Foreground = (System.Windows.Media.Brush)FindResource("TextBrush")
        });
        if (_lastTotalWorkSeconds is not null || _lastBatteryCycles is not null)
            tooltip.Children.Add(new TextBlock
            {
                Text = $"?????????: {(_lastTotalWorkSeconds is null ? "-" : TimeSpan.FromSeconds(_lastTotalWorkSeconds.Value).TotalHours.ToString("0.0") + " ?")} � " +
                       $"????? ???: {(_lastBatteryCycles?.ToString() ?? "-")}",
                Margin = new Thickness(0, 3, 0, 0),
                Foreground = (System.Windows.Media.Brush)FindResource("MutedBrush")
            });
        ProductNameHeaderText.ToolTip = new System.Windows.Controls.ToolTip { Content = tooltip };
    }

    private static string FormatMileage(double? mileage, string unit)
    {
        if (mileage is null) return "??? ??????";
        if (unit.Contains("km", StringComparison.OrdinalIgnoreCase)) return $"{mileage:0.0} ??";
        return mileage >= 1000 ? $"{mileage / 1000d:0.0} ??" : $"{mileage:0.0} ?";
    }

    private static bool IsLoraOnlySnapshot(RobotSnapshot snapshot) =>
        !string.IsNullOrWhiteSpace(snapshot.LoraNumber) &&
        snapshot.SystemStatus is null && snapshot.ChargeState is null && snapshot.BatteryPercent is null &&
        snapshot.SensorStatus is null && snapshot.SelfCheckStatus is null && snapshot.VslamStatus is null &&
        snapshot.VioStatus is null && snapshot.InsStatus is null && snapshot.RtkStatus is null &&
        snapshot.PositionLevel is null && snapshot.GpsStars is null && snapshot.L2Stars is null &&
        snapshot.GnssR is null && snapshot.GnssBl1 is null && snapshot.GnssBl2 is null &&
        snapshot.GnssCl1 is null && snapshot.GnssCl2 is null && snapshot.RtkRobotSignal is null &&
        snapshot.RtkBaseSignal is null && snapshot.RtkConnectionStatus is null && snapshot.RtkMode is null &&
        snapshot.RtkAge is null && snapshot.RtkLatitudeStdRaw is null && snapshot.RtkLongitudeStdRaw is null &&
        snapshot.RtkDistributionStatus is null && snapshot.RtkTop4TotalMean is null && snapshot.RtkCoViewStars is null &&
        snapshot.RtkReset is null && snapshot.RtkRtcmReady is null && string.IsNullOrWhiteSpace(snapshot.RtkLoraInfo) &&
        string.IsNullOrWhiteSpace(snapshot.RtkMqttInfo) && string.IsNullOrWhiteSpace(snapshot.RtkScoreInfo) &&
        snapshot.VioX is null && snapshot.VioY is null && snapshot.VioHeading is null &&
        snapshot.VioBrightness is null && snapshot.VioDetectedFeatures is null && snapshot.VioTrackedFeatures is null &&
        snapshot.VioSurvivalDistance is null && snapshot.WifiConnected is null && snapshot.WifiRssi is null &&
        string.IsNullOrWhiteSpace(snapshot.WifiSsid) && snapshot.CellularConnected is null && snapshot.CellularRssi is null &&
        string.IsNullOrWhiteSpace(snapshot.CellularOperator) && snapshot.TotalMileageMeters is null &&
        snapshot.TotalWorkSeconds is null && snapshot.BatteryCycles is null && snapshot.WorkProgress is null &&
        snapshot.KnifeHeight is null && snapshot.CutterMode is null && snapshot.CutterRpm is null &&
        snapshot.BladeUsedSeconds is null && snapshot.BladeWarnSeconds is null && string.IsNullOrWhiteSpace(snapshot.Firmware) &&
        string.IsNullOrWhiteSpace(snapshot.HardwareProfile) && string.IsNullOrWhiteSpace(snapshot.LidarFirmware);

    private void ApplySnapshot(RobotSnapshot snapshot)
    {
        // LoRa register replies are partial configuration updates, not robot-state snapshots.
        // Applying them as a full state used to blank System/Wi-Fi/4G/RTK/VIO/LiDAR every
        // ~30 s until the next full report arrived.  Update LoRa only and keep the live state.
        if (IsLoraOnlySnapshot(snapshot))
        {
            _nodesWindow.ApplyLoraClientNumber(snapshot.LoraNumber,
                string.IsNullOrWhiteSpace(snapshot.LoraSource) ? "LoRa register" : snapshot.LoraSource);
            return;
        }

        if (!string.IsNullOrWhiteSpace(snapshot.HardwareProfile) && _connectedDevice is not null)
        {
            // A firmware report repeats the SAME hardware component on every status poll.
            // Re-running ApplyRobotIdentity in that hot path synchronously reloads charging
            // and discharge JSON, repopulates MamoSuite/Connect Checking, resets LoRa
            // widgets and rebuilds gauges/charts on the WPF dispatcher. That caused
            // measured >1100ms telemetry flushes while users were scrolling.
            // Normalize the component (e.g. LB2PMcuH5 -> LB2P) before comparison.
            var desired = RobotProfileCatalog.Resolve(_robot.Profile.ProductName, snapshot.HardwareProfile);
            if (!string.Equals(desired.HardwareCode, _robot.Profile.HardwareCode,
                    StringComparison.OrdinalIgnoreCase))
            {
                var product = _connectedIdentity?.ProductName;
                if (string.IsNullOrWhiteSpace(product) || product is "Unknown product" or "?????? ?? ???????")
                    product = ProductNameHeaderText.Text;
                if (product == "?????? ?? ???????") product = null;
                _robot.ConfigureProductModel(product, snapshot.HardwareProfile);
                ApplyRobotIdentity(_connectedDevice, _robot.Profile);
            }
        }
        // Only an actual status-bearing RX can refresh task evidence.
        // Partial LoRa/BMS/VIO snapshots must not erase state or fake freshness.
        if (snapshot.SystemStatus is { } receivedState)
        {
            _lastRobotSystemStatus = receivedState;
            _lastSystemStatusAt = DateTimeOffset.Now;
        }
        _lastRtkStatus = snapshot.RtkStatus;
        if (snapshot.WifiConnected.HasValue)
        {
            _workspaceWifiConnected = snapshot.WifiConnected;
            _lastRobotWifiReportedAt = DateTimeOffset.UtcNow;
        }
        if (!string.IsNullOrWhiteSpace(snapshot.WifiSsid))
        {
            _lastRobotWifiSsid = snapshot.WifiSsid;
            _lastRobotWifiReportedAt = DateTimeOffset.UtcNow;
        }
        _workspaceCellularConnected = snapshot.CellularConnected;
        _workspaceVioStatus = snapshot.VioQualityStatus;
        _workspaceLidarHealthy = string.IsNullOrWhiteSpace(snapshot.LidarFirmware) ? null : true;
        if (!string.IsNullOrWhiteSpace(snapshot.LoraNumber))
            _nodesWindow.ApplyLoraClientNumber(snapshot.LoraNumber,
                string.IsNullOrWhiteSpace(snapshot.LoraSource) ? "Robot state" : snapshot.LoraSource);
        _positioningTestSamples?.Add((DateTimeOffset.Now, snapshot.RtkStatus, snapshot.VioQualityStatus,
            snapshot.GnssR ?? snapshot.GpsStars, snapshot.GnssCl2 ?? snapshot.L2Stars));
        var metadataChanged = false;
        if (snapshot.TotalMileageMeters is { } totalMileage && _lastTotalMileageMeters != totalMileage)
        {
            _lastTotalMileageMeters = totalMileage;
            metadataChanged = true;
        }
        if (snapshot.TotalWorkSeconds is { } totalWork && _lastTotalWorkSeconds != totalWork)
        {
            _lastTotalWorkSeconds = totalWork;
            metadataChanged = true;
        }
        if (snapshot.BatteryCycles is { } batteryCycles && _lastBatteryCycles != batteryCycles)
        {
            _lastBatteryCycles = batteryCycles;
            metadataChanged = true;
        }
        if (metadataChanged)
        {
            if (_serverSelectedDetails is not null)
                ApplyServerRobotDetails(_serverSelectedDetails, configureProductProfile: false);
            else
                ApplyLocalProductTooltip();
        }
        _lastCutterRpm = snapshot.CutterRpm is { } snapshotCutterRpm && _robot.Profile.IsLuba3 &&
                         Math.Abs(snapshotCutterRpm) > 6000
            ? snapshotCutterRpm / 5d : snapshot.CutterRpm;
        if (snapshot.BatteryPercent is >= 0 and <= 100)
        {
            _lastRobotReportedSoc = snapshot.BatteryPercent.Value;
            _lastRobotReportedSocAt = DateTimeOffset.Now;
        }
        RobotStateText.Text = snapshot.SystemText;
        UpdateCurrentStateHeader(snapshot.SystemText);
        // UpdateConnectionHealth already propagates the workspace header once per
        // second; doing so again for every system snapshot causes redundant
        // parent-tab layout while the user is scrolling.
        SocText.Text = snapshot.BatteryPercent is null ? "- %" : $"{snapshot.BatteryPercent}%";
        var headerSatellites = snapshot.GnssR ?? snapshot.GpsStars;
        RtkText.Text = snapshot.RtkText + (headerSatellites is null ? string.Empty : $" � R {headerSatellites} sat");
        RtkHeaderIcon.Foreground = (System.Windows.Media.Brush)FindResource(snapshot.RtkStatus switch
        {
            4 => "AccentBrush",
            5 => "WarnBrush",
            null => "MutedBrush",
            _ => "ErrorBrush"
        });
        RtkHeaderIcon.ToolTip = $"RTK: {snapshot.RtkText}" +
                                (headerSatellites is null ? string.Empty : $"\nGNSS R: {headerSatellites}");
        RtkHeaderStatusText.Text = snapshot.RtkText;
        RtkHeaderStatusText.Foreground = RtkHeaderIcon.Foreground;
        WifiHeaderIcon.Foreground = (System.Windows.Media.Brush)FindResource(snapshot.WifiConnected switch
        {
            true => "AccentBrush", false => "ErrorBrush", null => "MutedBrush"
        });
        WifiHeaderIcon.ToolTip = snapshot.WifiConnected switch
        {
            true => $"Wi-Fi: ?????????{(string.IsNullOrWhiteSpace(snapshot.WifiSsid) ? string.Empty : $"\n{snapshot.WifiSsid}")}" +
                    (snapshot.WifiRssi is null ? string.Empty : $"\nRSSI {snapshot.WifiRssi} dBm"),
            false => "Wi-Fi: ?? ?????????",
            _ => "Wi-Fi: ??? ??????"
        };
        WifiHeaderStatusText.Text = snapshot.WifiConnected switch { true => "ON", false => "OFF", _ => "-" };
        WifiHeaderStatusText.Foreground = WifiHeaderIcon.Foreground;
        SetHeaderSignalDots(snapshot.WifiRssi, snapshot.WifiConnected == true, WifiHeaderIcon.Foreground,
            WifiSignalDot1, WifiSignalDot2, WifiSignalDot3);
        CellularHeaderIcon.Foreground = (System.Windows.Media.Brush)FindResource(snapshot.CellularConnected switch
        {
            true => "AccentBrush", false => "ErrorBrush", null => "MutedBrush"
        });
        CellularHeaderIcon.ToolTip = snapshot.CellularConnected switch
        {
            true => $"4G: ?????????{(string.IsNullOrWhiteSpace(snapshot.CellularOperator) ? string.Empty : $"\n{snapshot.CellularOperator}")}" +
                    (snapshot.CellularRssi is null ? string.Empty : $"\nRSSI {snapshot.CellularRssi} dBm"),
            false => "4G: ?? ?????????",
            _ => "4G: ??? ??????"
        };
        CellularHeaderStatusText.Text = snapshot.CellularConnected switch { true => "ON", false => "OFF", _ => "-" };
        CellularHeaderStatusText.Foreground = CellularHeaderIcon.Foreground;
        SetHeaderSignalDots(snapshot.CellularRssi, snapshot.CellularConnected == true,
            CellularHeaderIcon.Foreground, CellularSignalDot1, CellularSignalDot2, CellularSignalDot3);
        if (snapshot.WifiRssi is not null || snapshot.CellularRssi is not null)
            _nodesWindow.ApplyConnectivitySignals(_connectedDevice?.Rssi, snapshot.WifiRssi, snapshot.CellularRssi);
        VioHeaderIcon.Foreground = (System.Windows.Media.Brush)FindResource(snapshot.VioQualityStatus switch
        {
            null => "MutedBrush",
            0 => "ErrorBrush",
            1 => "WarnBrush",
            2 => "AccentBrush",
            _ => "ErrorBrush"
        });
        VioHeaderIcon.ToolTip = $"VIO/INS: {snapshot.VioText}";
        VioHeaderStatusText.Text = snapshot.VioQualityStatus switch
        {
            2 => "OK", 1 => "INIT", 0 or 3 => "FAIL", _ => "-"
        };
        VioHeaderStatusText.Foreground = VioHeaderIcon.Foreground;
        LidarHeaderIcon.Foreground = (System.Windows.Media.Brush)FindResource(!string.IsNullOrWhiteSpace(snapshot.LidarFirmware)
            ? "AccentBrush" : "MutedBrush");
        LidarHeaderIcon.ToolTip = string.IsNullOrWhiteSpace(snapshot.LidarFirmware)
            ? "LiDAR: ??? ??????" : $"LiDAR: ?????????\nFW {snapshot.LidarFirmware}";
        LidarHeaderStatusText.Text = string.IsNullOrWhiteSpace(snapshot.LidarFirmware) ? "-" : "OK";
        LidarHeaderStatusText.Foreground = LidarHeaderIcon.Foreground;
        CutterText.Text = _lastCutterRpm is null ? "- rpm" : $"{_lastCutterRpm:0.0} rpm";
        CutterText.ToolTip = _robot.Profile.IsLuba3 && snapshot.CutterRpm is { } rawCutterRpm
            ? $"LUBA 3: raw {rawCutterRpm:0.0} eRPM  {_lastCutterRpm:0.0} rpm" : null;
        FirmwareText.Text = snapshot.Firmware ?? "-";
        FirmwareHeaderText.Text = snapshot.Firmware ?? "-";
        if (snapshot.BatteryPercent is { } snapshotSoc) UpdateHeaderBattery(snapshotSoc, null, null);
        _nodesWindow.ApplySnapshot(snapshot);
        var movingNow = _lastWheelSpeedAbs is > 0.02 || _lastCutterRpm is > 100;
        // A partial packet without DeviceWorkState must not clear the work lock.
        // Relax READ ONLY only after an explicit non-working system-status RX,
        // never merely because a LoRa / BMS / VIO report omitted the status.
        if (snapshot.SystemStatus is { } actualStatus)
        {
            var activeWork = TaskEndStateVerifier.IsActiveJob(actualStatus) || movingNow;
            if (!activeWork && _robot.ReadOnlyFieldMode)
            {
                _robot.SetReadOnlyFieldMode(false);
                ServiceModeHeaderText.Text = "LIVE ON";
            }
            else if (activeWork && !_robot.ReadOnlyFieldMode && !_robot.IsPdtModeActive)
            {
                _robot.SetReadOnlyFieldMode(true);
                ServiceModeHeaderText.Text = "READ ONLY � LIVE ON";
            }
        }
        else if (movingNow && !_robot.ReadOnlyFieldMode && !_robot.IsPdtModeActive)
        {
            _robot.SetReadOnlyFieldMode(true);
            ServiceModeHeaderText.Text = "READ ONLY � LIVE ON";
        }
    }

    private void UpdateCurrentStateHeader(string reportedState)
    {
        // The raw firmware status remains available in telemetry/logs. The live UI always shows
        // a decoded operating state and never exposes an unexplained numeric "??? xx".
        var state = GetFriendlyRobotState();
        CurrentStateHeaderText.Text = state;
        CurrentStateHeaderText.ToolTip = _lastRobotSystemStatus is null
            ? "????????? ?????? ??? ?? ???????."
            : "????????? ?????????? ?? ?????????? ???????, BMS, ???????? ????? ? ???????? ?????.";
        CurrentStateHeaderText.Foreground = (System.Windows.Media.Brush)FindResource(
            state.Contains("????????", StringComparison.OrdinalIgnoreCase) ? "WarnBrush" : "AccentBrush");
        UpdateMainRobotStateUi();
    }

    private void ApplyBmsSnapshot(BmsSnapshot snapshot, DateTimeOffset time)
    {
        snapshot = ResolveSoc(snapshot);
        _lastBmsSampleAt = time;
        BmsVoltageText.Text = FormatBmsNumber(snapshot, "voltage", "V");
        BmsCurrentText.Text = FormatBmsNumber(snapshot, "current", "A");
        BmsLevelText.Text = FormatBmsNumber(snapshot, "level", "%");
        BmsCapacityText.Text = $"{FormatBmsNumber(snapshot, "capacity", "mAh")} / " +
                               FormatBmsNumber(snapshot, "design_cap", "mAh");
        BmsTemperatureText.Text = snapshot.TemperaturesText;
        BmsCyclesText.Text = snapshot.Value("cycle_times", " ??????");
        BmsCellsText.Text = snapshot.CellsText;
        BmsProtectionText.Text = "??????: " + snapshot.ProtectionText;

        if (double.TryParse(snapshot.Value("current"), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var current) &&
            double.TryParse(snapshot.Value("voltage"), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var voltage))
        {
            var chargeStateConfirmed = double.TryParse(snapshot.Value("charge_state"),
                System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture,
                out var chargeState) && chargeState > 0;
            _lastBmsChargeState = chargeStateConfirmed ? chargeState : 0;
            var mode = chargeStateConfirmed || current > 0.1 ? "??????????" :
                current < -0.1 ? "???????????" : "?????";
            var power = current * voltage;
            BmsModeText.Inlines.Clear();
            BmsModeText.Inlines.Add(new System.Windows.Documents.Run(mode));
            BmsModeText.Inlines.Add(new System.Windows.Documents.Run($" � {current:+0.0;-0.0;0.0} A")
                { Foreground = SignedGradientBrush(current, 5) });
            BmsModeText.Inlines.Add(new System.Windows.Documents.Run($" � {power:+0.0;-0.0;0.0} ??")
                { Foreground = SignedGradientBrush(power, 120) });
            BmsCurrentText.Foreground = SignedGradientBrush(current, 5);
            BmsVoltageText.Foreground = VoltageBrush(voltage);
            if ((chargeStateConfirmed || current > 0.1) &&
                RobotStateText.Text.StartsWith("??? ", StringComparison.Ordinal))
                RobotStateText.Text = "??????? (?? BMS)";
            _lastBmsCurrent = current;
            UpdateCurrentStateHeader(RobotStateText.Text);
        }

        var numeric = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in snapshot.Values)
        {
            if (double.TryParse(item.Value, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var value))
                numeric[item.Key] = value;
        }
        var temperatureValues = numeric.Where(item =>
                item.Key.Contains("temp", StringComparison.OrdinalIgnoreCase))
            .Select(item => Math.Abs(item.Value) > 150 && Math.Abs(item.Value) <= 1500
                ? item.Value / 10d : item.Value)
            .Where(value => value is >= -40 and <= 150).ToArray();
        BmsTemperatureText.Foreground = TemperatureBrush(temperatureValues.Length == 0
            ? null : temperatureValues.Max());
        if (numeric.TryGetValue("level", out var level)) _lastBmsLevel = level;
        if (_lastBmsLevel is not null)
        {
            var socText = $"{_lastBmsLevel:0.0}%";
            SocText.Text = socText;
            UpdateHeaderBattery(_lastBmsLevel.Value,
                numeric.TryGetValue("voltage", out var headerVoltage) ? headerVoltage : null,
                numeric.TryGetValue("current", out var headerCurrent) ? headerCurrent : null);
        }
        _nodesWindow.ApplyBmsSnapshot(snapshot, time);
        _ = ObserveChargingAsync(snapshot, time);
    }

    private static string FormatBmsNumber(BmsSnapshot snapshot, string key, string unit) =>
        snapshot.Values.TryGetValue(key, out var raw) &&
        double.TryParse(raw, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var value)
            ? $"{value:0.0} {unit}"
            : "-";

    private System.Windows.Media.Brush TemperatureBrush(double? value) => value switch
    {
        >= 50 => (System.Windows.Media.Brush)FindResource("ErrorBrush"),
        >= 40 => new SolidColorBrush(System.Windows.Media.Color.FromRgb(255, 138, 61)),
        >= 30 => (System.Windows.Media.Brush)FindResource("WarnBrush"),
        _ => (System.Windows.Media.Brush)FindResource("TextBrush")
    };

    private System.Windows.Media.Brush SignedGradientBrush(double value, double fullScale)
    {
        if (Math.Abs(value) < 0.004) return (System.Windows.Media.Brush)FindResource("TextBrush");
        var amount = Math.Clamp(Math.Abs(value) / Math.Max(0.001, fullScale), 0, 1);
        var start = value > 0 ? System.Windows.Media.Color.FromRgb(184, 243, 217)
            : System.Windows.Media.Color.FromRgb(255, 193, 199);
        var end = value > 0 ? System.Windows.Media.Color.FromRgb(22, 163, 111)
            : System.Windows.Media.Color.FromRgb(224, 41, 61);
        byte Mix(byte left, byte right) => (byte)Math.Round(left + (right - left) * amount);
        return new SolidColorBrush(System.Windows.Media.Color.FromRgb(Mix(start.R, end.R),
            Mix(start.G, end.G), Mix(start.B, end.B)));
    }

    private System.Windows.Media.Brush VoltageBrush(double voltage) => voltage switch
    {
        < 18 or > 29 => (System.Windows.Media.Brush)FindResource("ErrorBrush"),
        < 20 or > 27 => new SolidColorBrush(System.Windows.Media.Color.FromRgb(255, 138, 61)),
        _ => (System.Windows.Media.Brush)FindResource("AccentBrush")
    };

    private void UpdateHeaderBattery(double soc, double? voltage, double? current)
    {
        soc = Math.Clamp(soc, 0, 100);
        SocHeaderText.Text = $"{soc:0.0}%";
        HeaderVoltageText.Text = voltage is { } v && double.IsFinite(v) ? $"{v:0.0} V" : "- V";
        HeaderBatteryBorder.ToolTip = $"?????????? {(voltage is null ? "-" : $"{voltage:0.0}")} V\n" +
                                      $"??? {(current is null ? "-" : $"{current:0.0}")} A";
        var charging = IsChargingConfirmed();
        var color = charging
            ? System.Windows.Media.Color.FromRgb(69, 212, 157)
            : soc <= 15
                ? System.Windows.Media.Color.FromRgb(255, 107, 119)
                : soc <= 30
                    ? System.Windows.Media.Color.FromRgb(255, 182, 72)
                    : System.Windows.Media.Color.FromRgb(92, 169, 255);
        HeaderBatteryFill.Fill = new SolidColorBrush(color);
        SocHeaderText.Foreground = new SolidColorBrush(color);
        var usableBatteryWidth = Math.Max(1, (HeaderBatteryBorder.ActualWidth > 12 ? HeaderBatteryBorder.ActualWidth : 112) - 10);
        HeaderBatteryFill.BeginAnimation(FrameworkElement.WidthProperty, new DoubleAnimation
        {
            To = usableBatteryWidth * soc / 100,
            Duration = TimeSpan.FromMilliseconds(300),
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        });
        HeaderBatteryFill.BeginAnimation(UIElement.OpacityProperty, charging
            ? new DoubleAnimation(0.55, 1.0, TimeSpan.FromMilliseconds(650))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever
            }
            : null);
        if (!charging) HeaderBatteryFill.Opacity = 0.8;
    }

    private BmsSnapshot ResolveSoc(BmsSnapshot snapshot)
    {
        var values = new Dictionary<string, string>(snapshot.Values, StringComparer.OrdinalIgnoreCase);
        static bool TrySoc(IReadOnlyDictionary<string, string> source, string key, out double value)
        {
            value = default;
            if (!source.TryGetValue(key, out var raw)) return false;
            return double.TryParse(raw.Replace(',', '.'), System.Globalization.NumberStyles.Float,
                       System.Globalization.CultureInfo.InvariantCulture, out value) &&
                   value is >= 0 and <= 100;
        }

        var hasExplicitBatterySoc = TrySoc(values, "bat_level", out var bmsSoc);
        var hasBmsSoc = hasExplicitBatterySoc || TrySoc(values, "level", out bmsSoc);
        var statusIsFresh = _lastRobotReportedSoc is >= 0 and <= 100 &&
                            _lastRobotReportedSocAt is not null &&
                            DateTimeOffset.Now - _lastRobotReportedSocAt.Value < TimeSpan.FromSeconds(8);
        // record_bat_power_info_data.bat_level is the most explicit BMS value. If it is absent,
        // prefer the fresh device-state percentage over ambiguous generic fields (some firmware
        // families expose battery health=100 under a similarly named key).
        var resolved = hasExplicitBatterySoc ? bmsSoc : statusIsFresh ? _lastRobotReportedSoc : hasBmsSoc ? bmsSoc : null;
        if (resolved is null) return snapshot;

        if (hasBmsSoc) values["level_raw"] = bmsSoc.ToString("0.######",
            System.Globalization.CultureInfo.InvariantCulture);
        values["level"] = resolved.Value.ToString("0.######",
            System.Globalization.CultureInfo.InvariantCulture);
        values["level_source"] = hasExplicitBatterySoc ? "bat_level" : statusIsFresh ? "robot_state" : "battery_report";
        return new BmsSnapshot(snapshot.SessionId, values);
    }

    private async Task ObserveChargingAsync(BmsSnapshot snapshot, DateTimeOffset time)
    {
        try
        {
            await _chargingSessions.ObserveAsync(snapshot, time, _lastRobotSystemStatus, _lastStationTemperature);
        }
        catch (Exception error)
        {
            await Dispatcher.InvokeAsync(() =>
                _nodesWindow.SetChargingRecorderStatus($"?????? ?????? ??????: {error.Message}"));
        }
    }

    private void ChargingSessionOnChanged(ChargingSessionRecord session) =>
        _ = Dispatcher.BeginInvoke(new Action(() => _nodesWindow.ApplyChargingSession(session)));

    private void ApplyTelemetry(NodeTelemetrySnapshot snapshot, DateTimeOffset time)
    {
        // Update the small/core readouts first.  Rich charts and firmware cards live in
        // NodesWindow and are intentionally isolated below, so a renderer regression cannot
        // make working robot telemetry disappear from the whole workspace.
        switch (snapshot.Node)
        {
            case "wheel":
                _lastWheelSampleAt = time;
                _lastWheelSpeedAbs = new[] { "lfWMSpe", "rfWMSpe", "lbWMSpe", "rbWMSpe" }
                    .Select(key => Math.Abs(snapshot.Value(key) ?? 0))
                    .Max();
                UpdateCurrentStateHeader(RobotStateText.Text);
                break;
            case "cutting":
                _lastCutterSampleAt = time;
                var leftRpm = snapshot.Value("lKMSpe") ?? 0;
                var rightRpm = snapshot.Value("rKMSpe") ?? 0;
                _lastCutterRpm = Math.Max(Math.Abs(leftRpm), Math.Abs(rightRpm));
                CutterTestLiveText.Text = $"?????: {leftRpm:0.0} rpm � ??????: {rightRpm:0.0} rpm";
                UpdateCurrentStateHeader(RobotStateText.Text);
                break;
            case "lift":
                if (snapshot.Value("height") is { } height)
                {
                    if (_lastLiftHeightMm is not null && _lastLiftHeightAt is not null)
                    {
                        var seconds = Math.Max(0.001, (time - _lastLiftHeightAt.Value).TotalSeconds);
                        _lastLiftSpeedMmPerSecond = (height - _lastLiftHeightMm.Value) / seconds;
                    }
                    _lastLiftHeightMm = height;
                    _lastLiftHeightAt = time;
                    LiftActualHeightText.Text = $"??????????: {height:0.0} ??";
                }
                break;
        }

        _nodesWindow.ApplyTelemetry(snapshot, time);
        if (_telemetryUiConfirmedNodes.Add(snapshot.Node) && !IsAckOnlyTelemetry(snapshot))
        {
            var sample = string.Join("; ", snapshot.Values
                .Where(pair => !pair.Key.Equals("reply_received", StringComparison.OrdinalIgnoreCase))
                .Take(12)
                .Select(pair => $"{pair.Key}={pair.Value:0.###}"));
            CaptureUiMarker($"TELEMETRY UI LIVE � {snapshot.Node}", sample);
        }
    }

    private void ApplyStationTemperature(StationTemperatureSnapshot snapshot)
    {
        StationTemperatureText.Text = snapshot.DisplayText;
        StationTemperatureStatusText.Text = snapshot.Result is null
            ? "QC-????? ???????"
            : $"QC result: {snapshot.Result}";
        var raw = snapshot.Details.Trim().TrimEnd('\0').Replace(',', '.');
        if (double.TryParse(raw, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var temperature))
        {
            _lastStationTemperature = temperature;
            StationTemperatureText.Foreground = TemperatureBrush(temperature);
        }
        _nodesWindow.ApplyStationTemperature(snapshot);
    }

    private void ApplyLiftResponse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        const string marker = "height:";
        var markerIndex = text.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (markerIndex < 0) return;
        var valueStart = markerIndex + marker.Length;
        var valueEnd = text.IndexOfAny([' ', ',', ';', '\r', '\n'], valueStart);
        var value = valueEnd < 0 ? text[valueStart..] : text[valueStart..valueEnd];
        if (int.TryParse(value, out var height))
        {
            _lastLiftHeightMm = height;
            _lastLiftHeightAt = DateTimeOffset.Now;
            LiftActualHeightText.Text = $"??????????: {height} ??";
        }
    }

    private void StartAutomaticPolling()
    {
        _automaticPollingCancellation?.Cancel();
        _automaticPollingCancellation?.Dispose();
        _automaticPollingCancellation = new CancellationTokenSource();
        _automaticPollingTask = AutomaticPollingLoopAsync(_automaticPollingCancellation.Token);
    }

    private void StartSystemMonitoring()
    {
        _systemMonitoringCancellation?.Cancel();
        _systemMonitoringCancellation?.Dispose();
        _systemMonitoringCancellation = new CancellationTokenSource();
        _systemMonitoringTask = SystemMonitoringLoopAsync(_systemMonitoringCancellation.Token);
    }

    private async Task SystemMonitoringLoopAsync(CancellationToken cancellationToken)
    {
        // Initial service diagnostics are deliberately serialized after the first robot sync.
        // Mini produces a very dense notification stream; overlapping Communication/IMU/PDT
        // requests used to grow the request/UI queues and make every tab appear frozen.
        async Task<bool> Run(GuidedDiagnosticKind kind)
        {
            _prioritySystemDiagnosticPending = true;
            try
            {
                var result = await _robot.RunGuidedDiagnosticAsync(kind, cancellationToken);
                await Dispatcher.InvokeAsync(() => _nodesWindow.ApplyGuidedDiagnosticResult(result));
                return kind != GuidedDiagnosticKind.GnssAgc ||
                       result.Values.Values.Any(value => value != "-");
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception error)
            {
                await Dispatcher.InvokeAsync(() => _nodesWindow.ApplyGuidedDiagnosticFailure(kind, error.Message));
                return false;
            }
            finally { _prioritySystemDiagnosticPending = false; }
        }

        // Connection priority: isolate the transport, confirm PDT and obtain AGCL first.
        // Communication and IMU run later and can no longer interfere with PDT_INFO_RSP.
        var initialAgcOk = await Run(GuidedDiagnosticKind.GnssAgc);

        var now = DateTimeOffset.Now;
        var nextCommunication = now.AddSeconds(3);
        var nextImu = now.AddSeconds(6);
        var nextAgc = now.AddSeconds(10);
        if (initialAgcOk) nextAgc = now.AddMinutes(1);
        while (!cancellationToken.IsCancellationRequested && _robot.IsConnected)
        {
            now = DateTimeOffset.Now;
            // Repeated slow IMU/GNSS/communication diagnostics should not
            // pre-empt the frequent wheel/cutter RX during active mowing.
            // Explicit operator tests and the initial connection check remain.
            var activelyMoving =
                (_lastCutterRpm is > 100 &&
                 _lastCutterSampleAt is { } cutterAt && now - cutterAt < TimeSpan.FromSeconds(5)) ||
                (_lastWheelSpeedAbs is > 0.02 &&
                 _lastWheelSampleAt is { } wheelAt && now - wheelAt < TimeSpan.FromSeconds(5));
            if (_highSpeedTelemetry || activelyMoving)
            {
                await Task.Delay(1000, cancellationToken);
                continue;
            }
            GuidedDiagnosticKind? due = now >= nextCommunication ? GuidedDiagnosticKind.Communication
                : now >= nextImu ? GuidedDiagnosticKind.Imu
                : now >= nextAgc ? GuidedDiagnosticKind.GnssAgc : null;
            if (due is null)
            {
                await Task.Delay(250, cancellationToken);
                continue;
            }
            var succeeded = await Run(due.Value);
            now = DateTimeOffset.Now;
            switch (due.Value)
            {
                case GuidedDiagnosticKind.Communication:
                    nextCommunication = now.AddSeconds(_robot.Profile.IsMini ? 120 : 60); break;
                case GuidedDiagnosticKind.Imu:
                    nextImu = now.AddSeconds(_robot.Profile.IsMini ? 45 : 15); break;
                case GuidedDiagnosticKind.GnssAgc:
                    // Successful samples are refreshed every minute. If the short service
                    // window was missed, retry quickly until a complete L1/L2/L5 arrives.
                    nextAgc = succeeded ? now.AddMinutes(1) : now.AddSeconds(10); break;
            }
        }
    }

    private async Task StopSystemMonitoringAsync()
    {
        var cancellation = _systemMonitoringCancellation;
        var task = _systemMonitoringTask;
        _systemMonitoringCancellation = null;
        _systemMonitoringTask = null;
        cancellation?.Cancel();
        if (task is not null)
        {
            try { await task.WaitAsync(TimeSpan.FromSeconds(2)); }
            catch (OperationCanceledException) { }
            catch (TimeoutException) { }
        }
        cancellation?.Dispose();
    }

    private async Task AutomaticPollingLoopAsync(CancellationToken cancellationToken)
    {
        var mini = _robot.Profile.IsMini;
        var nextBmsPoll = DateTimeOffset.MinValue;
        var nextDetailedBmsPoll = DateTimeOffset.MinValue;
        var nextStationTemperaturePoll = DateTimeOffset.MinValue;
        var nextSnapshotPoll = DateTimeOffset.MinValue;
        BlePollingProfile? previousProfile = null;
        // Full factory PDT module checks are available explicitly from Electronics.
        // They can block motor RX for an entire request timeout; never auto-chain
        // them inside the live graph acquisition loop.
        try
        {
            while (!cancellationToken.IsCancellationRequested && _robot.IsConnected)
            {
                var mode = _bleWorkload.CurrentMode;
                if (mode == BleWorkloadMode.Live &&
                    (WorkspaceBusy || _prioritySystemDiagnosticPending || _highSpeedTelemetry))
                    mode = BleWorkloadMode.Service;
                var profile = BlePollingProfile.Create(mode, mini, _highSpeedTelemetry);
                if (previousProfile != profile)
                {
                    var now = DateTimeOffset.Now;
                    static DateTimeOffset Earlier(DateTimeOffset scheduled, DateTimeOffset candidate) =>
                        scheduled == DateTimeOffset.MinValue || scheduled > candidate ? candidate : scheduled;
                    nextBmsPoll = Earlier(nextBmsPoll, now + profile.BmsInterval);
                    nextDetailedBmsPoll = Earlier(nextDetailedBmsPoll, now + profile.DetailedBmsInterval);
                    nextSnapshotPoll = Earlier(nextSnapshotPoll, now + profile.SnapshotInterval);
                    nextStationTemperaturePoll = Earlier(nextStationTemperaturePoll,
                        now + profile.StationTemperatureInterval);
                    previousProfile = profile;
                    CaptureUiMarker($"BLE MODE � {profile.Mode.ToString().ToUpperInvariant()}",
                        $"loop={profile.LoopDelay.TotalMilliseconds:0}ms; BMS={profile.BmsInterval.TotalSeconds:0}s; " +
                        $"detailed={profile.DetailedBmsInterval.TotalSeconds:0}s; slowPdt={!profile.SuppressSlowPdt}");
                }

                if (!_nodesWindow.AutoPollEnabled)
                {
                    AutoPollStatusText.Text = "????????? ?????????????";
                    _nodesWindow.SetAutoPollStatus("????????? ?????????????");
                    await Task.Delay(1000, cancellationToken);
                    continue;
                }

                // Persistent error memory is a slow transaction. Do not interleave motor,
                // state or BMS writes until its delayed systemUpdateBuf response arrives.
                if (_robot.IsErrorHistoryReadActive)
                {
                    AutoPollStatusText.Text = "????????? ?????????????: ????? ??????? ??????.";
                    _nodesWindow.SetAutoPollStatus("??????? ?????????? ???????? ?????????????? ??? ??????? ??????");
                    await Task.Delay(250, cancellationToken);
                    continue;
                }

                if (_prioritySystemDiagnosticPending)
                {
                    AutoPollStatusText.Text = "???????????? ????? GNSS / ???????????.";
                    _nodesWindow.SetAutoPollStatus("?????? ???????????? ??????????????? ????? ??????");
                    await Task.Delay(180, cancellationToken);
                    continue;
                }

                AutoPollStatusText.Text = "????? ?????????? ???????????.";
                _nodesWindow.SetAutoPollStatus("????? ?????????? ???????????.");
                try
                {
                    // A motor sample is the first operation in every live poll cycle.
                    await _robot.RequestFastTelemetryPollAsync(cancellationToken, profile.LightweightMotorCycle);
                    if (DateTimeOffset.Now >= nextDetailedBmsPoll)
                    {
                        await _robot.RequestAutomaticDetailedBmsPollAsync(cancellationToken);
                        nextDetailedBmsPoll = DateTimeOffset.Now + profile.DetailedBmsInterval;
                        nextBmsPoll = DateTimeOffset.Now + profile.BmsInterval;
                    }
                    else if (DateTimeOffset.Now >= nextBmsPoll)
                    {
                        await _robot.RequestAutomaticBmsPollAsync(cancellationToken);
                        nextBmsPoll = DateTimeOffset.Now + profile.BmsInterval;
                    }
                    if (DateTimeOffset.Now >= nextSnapshotPoll)
                    {
                        await _robot.RequestSystemSnapshotAsync();
                        nextSnapshotPoll = DateTimeOffset.Now + profile.SnapshotInterval;
                    }
                    if (DateTimeOffset.Now >= nextStationTemperaturePoll)
                    {
                        // 130/9 returns only ACK on the tested H723. Do not repeat it as if
                        // independent charger V/I were available; retain manual probe.
                        await _robot.RequestStationTemperatureAsync(cancellationToken);
                        nextStationTemperaturePoll = DateTimeOffset.Now + profile.StationTemperatureInterval;
                    }
                    // Prioritise wheel/cutter measurements BEFORE potentially slow BMS,
                    // system and station reads, so graphs do not wait for a PDT timeout.

                    AutoPollStatusText.Text = _highSpeedTelemetry
                        ? $"SERVICE: {DateTime.Now:HH:mm:ss} � ?????? 2 ????/? � BMS {profile.BmsInterval.TotalSeconds:0} ?"
                        : $"{profile.Mode.ToString().ToUpperInvariant()}: {DateTime.Now:HH:mm:ss} � ?????? {(profile.LightweightMotorCycle ? "?? ???????" : "???????")} � BMS {profile.BmsInterval.TotalSeconds:0} ? � ?????? BMS {profile.DetailedBmsInterval.TotalSeconds:0} ?";
                    _nodesWindow.SetAutoPollStatus(
                        _highSpeedTelemetry
                            ? $"SERVICE � {DateTime.Now:HH:mm:ss} � ?????? 2 ????/?, STOP ???????? ???????????"
                            : $"{profile.Mode.ToString().ToUpperInvariant()} � {DateTime.Now:HH:mm:ss} � " +
                              $"BMS {profile.BmsInterval.TotalSeconds:0} ? � ??????????? {profile.DetailedBmsInterval.TotalSeconds:0} ?");
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception error)
                {
                    AutoPollStatusText.Text = $"?????? ??????????: {error.Message}";
                    _nodesWindow.SetAutoPollStatus($"?????? ??????????: {error.Message}");
                }

                await Task.Delay(profile.LoopDelay, cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Normal stop during disconnect or application close.
        }
    }

    private async Task StopAutomaticPollingAsync()
    {
        var cancellation = _automaticPollingCancellation;
        var task = _automaticPollingTask;
        _automaticPollingCancellation = null;
        _automaticPollingTask = null;
        cancellation?.Cancel();
        if (task is not null)
        {
            try { await task; }
            catch (OperationCanceledException) { }
        }
        cancellation?.Dispose();
        AutoPollStatusText.Text = "????????? ??????????";
        _nodesWindow.SetAutoPollStatus("????????? ??????????");
    }

    private void LogReceiverOnProgressChanged(long received, long? total) => Dispatcher.Invoke(() =>
    {
        LogProgress.IsIndeterminate = total is null or <= 0;
        if (total is > 0)
        {
            LogProgress.Value = received * 100d / total.Value;
            LogProgressText.Text = $"???????? {FormatBytes(received)} ?? {FormatBytes(total.Value)}";
            _nodesWindow.SetLogDownloadState(true, LogProgressText.Text, LogProgress.Value);
            _activeAiArchiveProgress?.Report(new AiWorkflowProgress(
                7 + LogProgress.Value * 0.14,
                "???????? ??????",
                $"{FormatBytes(received)} / {FormatBytes(total.Value)} � {LogProgress.Value:0}%"));
        }
        else
        {
            LogProgressText.Text = $"???????? {FormatBytes(received)}";
            _nodesWindow.SetLogDownloadState(true, LogProgressText.Text);
            _activeAiArchiveProgress?.Report(new AiWorkflowProgress(
                12, "???????? ??????", $"???????? {FormatBytes(received)}", true));
        }
    });

    private async Task RunUiActionAsync(Func<Task> action)
    {
        using var serviceTraffic = _bleWorkload.Enter(BleWorkloadMode.Service);
        try { await action(); }
        catch (Exception exception)
        {
            MessageBox.Show(OwnerWindow, exception.Message, "LUBA Service Lab", MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private async Task RunServiceRequestAsync(Func<Task> action)
    {
        using var serviceTraffic = _bleWorkload.Enter(BleWorkloadMode.Service);
        await action();
    }

    private async Task<T> RunServiceRequestAsync<T>(Func<Task<T>> action)
    {
        using var serviceTraffic = _bleWorkload.Enter(BleWorkloadMode.Service);
        return await action();
    }

    private static string? DetectLocalIpv4()
    {
        var candidates = NetworkInterface.GetAllNetworkInterfaces()
            .Where(adapter => adapter.OperationalStatus == OperationalStatus.Up &&
                              adapter.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(adapter => adapter.GetIPProperties().UnicastAddresses)
            .Select(address => address.Address)
            .Where(address => address.AddressFamily == AddressFamily.InterNetwork &&
                              !IPAddress.IsLoopback(address) && !address.ToString().StartsWith("169.254."))
            .ToList();
        return candidates.FirstOrDefault(IsPrivateIpv4)?.ToString() ?? candidates.FirstOrDefault()?.ToString();
    }

    private static bool IsPrivateIpv4(IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        return bytes[0] == 10 || bytes[0] == 192 && bytes[1] == 168 ||
               bytes[0] == 172 && bytes[1] is >= 16 and <= 31;
    }

    private static string FormatBytes(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB"];
        var value = (double)bytes;
        var index = 0;
        while (value >= 1024 && index < units.Length - 1) { value /= 1024; index++; }
        return $"{value:0.0} {units[index]}";
    }

    public async Task ShutdownAsync()
    {
        if (_isShuttingDown) return;
        _isShuttingDown = true;

        _connectionHealthTimer.Stop();
        _telemetryUiTimer.Stop();
        _reconnectCancellation?.Cancel();
        _complexScenarioCancellation?.Cancel();
        _stressTestCancellation?.Cancel();
        _liftCycleCancellation?.Cancel();
        _automaticPollingCancellation?.Cancel();
        _logCancellation?.Cancel();

        // A tab is a complete robot instance. Before destroying only this workspace,
        // stop actuator commands and restore temporary robot configuration where possible.
        try { await SafeStopStressActuatorsAsync(); }
        catch (Exception error) { Debug.WriteLine($"Workspace actuator stop: {error.Message}"); }
        try { await RestoreAutoMapLoraAsync(); }
        catch (Exception error) { Debug.WriteLine($"Workspace LoRa restore: {error.Message}"); }

        // The NodesWindow donates its Content to the robot workspace and stays hidden.
        // Close it before awaiting BLE cleanup so it cannot keep the WPF process alive.
        _nodesWindow.AllowClose();
        _nodesWindow.Close();

        try
        {
            await ShutdownResourcesAsync().WaitAsync(TimeSpan.FromSeconds(8));
        }
        catch (Exception error) when (error is TimeoutException or OperationCanceledException)
        {
            Debug.WriteLine($"Shutdown timeout: {error.Message}");
        }
        finally
        {
            WorkspaceHeaderChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private async Task ShutdownResourcesAsync()
    {
        try { await StopAutomaticPollingAsync().WaitAsync(TimeSpan.FromSeconds(2)); }
        catch (Exception error) { Debug.WriteLine($"Auto-poll shutdown: {error.Message}"); }
        try { await StopSystemMonitoringAsync().WaitAsync(TimeSpan.FromSeconds(2)); }
        catch (Exception error) { Debug.WriteLine($"System monitor shutdown: {error.Message}"); }

        _logCancellation?.Dispose();
        _logCancellation = null;
        _reconnectCancellation?.Dispose();
        _reconnectCancellation = null;

        try { await _chargingSessions.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2)); }
        catch (Exception error) { Debug.WriteLine($"Charging store shutdown: {error.Message}"); }
        try { await _capture.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2)); }
        catch (Exception error) { Debug.WriteLine($"Capture shutdown: {error.Message}"); }
        try { await _robot.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3)); }
        catch (Exception error) { Debug.WriteLine($"BLE shutdown: {error.Message}"); }
        _mammotionService.Dispose();
    }
}

