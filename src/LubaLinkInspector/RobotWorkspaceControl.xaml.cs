using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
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

public partial class RobotWorkspaceControl : System.Windows.Controls.UserControl
{
    public event EventHandler? WorkspaceHeaderChanged;
    private readonly UiSettingsStore _uiSettings = new();

    private Window OwnerWindow => Window.GetWindow(this) ?? System.Windows.Application.Current.MainWindow
        ?? throw new InvalidOperationException("Robot workspace is not attached to a window.");

    public string WorkspaceRobotName => _connectedDevice?.Name ?? "Новый робот";
    public string WorkspaceProductName => ProductNameHeaderText?.Text is { Length: > 0 } model && model != "—" ? model : string.Empty;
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

    private double? ResolveWorkspaceSoc()
    {
        if (_lastBmsLevel is >= 0 and <= 100) return _lastBmsLevel;
        if (_lastRobotReportedSoc is >= 0 and <= 100) return _lastRobotReportedSoc;
        return null;
    }

    private string GetFriendlyRobotState()
    {
        if (_stressStopUnconfirmed) return "ОСТАНОВКА НЕ ПОДТВЕРЖДЕНА";
        if (!_robot.IsConnected) return _reconnectInProgress ? "ПОДКЛЮЧЕНИЕ" : "ОТКЛЮЧЁН";
        if (IsChargingConfirmed()) return "ЗАРЯЖАЕТСЯ";
        var cutting = Math.Abs(_lastCutterRpm ?? 0) > 100 || _cuttersStartedByApp;
        var moving = Math.Abs(_lastWheelSpeedAbs ?? 0) > 0.01 || _wheelsStartedByApp;
        if (cutting && moving) return "РАБОТАЕТ · ДВИЖЕНИЕ И НОЖИ";
        if (cutting) return "РАБОТАЮТ НОЖИ";
        if (moving) return "ДВИЖЕНИЕ";
        // Official Mammotion DeviceWorkState / rpt_dev_status.sysStatus.
        // READY is 11, WORKING is 13; the old 3/4/5/7/8 table was incorrect.
        return _lastRobotSystemStatus switch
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
            null => "ПОДКЛЮЧЁН",
            _ => $"НЕИЗВЕСТНЫЙ РЕЖИМ · {_lastRobotSystemStatus}"
        };
    }

    private void UpdateMainRobotStateUi()
    {
        if (MainRobotStateText is null) return;
        var state = GetFriendlyRobotState();
        MainRobotStateText.Text = state;
        var brushKey = !_robot.IsConnected ? "MutedBrush" :
            state.Contains("НЕИЗВЕСТ", StringComparison.OrdinalIgnoreCase) || state.Contains("ПАУЗ", StringComparison.OrdinalIgnoreCase)
                ? "WarnBrush" :
            state.Contains("ОШИБ", StringComparison.OrdinalIgnoreCase) || state.Contains("АВАР", StringComparison.OrdinalIgnoreCase)
                ? "ErrorBrush" : "AccentBrush";
        var brush = (System.Windows.Media.Brush)FindResource(brushKey);
        MainRobotStateText.Foreground = brush;
        MainRobotStateDot.Fill = brush;
        MainRobotStateBorder.BorderBrush = brush;
        MainRobotStateBorder.ToolTip = _lastRobotSystemStatus is null
            ? "Ожидание системного статуса робота"
            : $"Mammotion DeviceWorkState: {_lastRobotSystemStatus}. Код проверяется по таблице состояний прошивки.";
        RefreshHeaderEndTaskAvailability();
    }

    private int _taskEndCommandBusy;

    private void RefreshHeaderEndTaskAvailability()
    {
        if (HeaderEndTaskButton is null) return;
        var now = DateTimeOffset.Now;
        var active = TaskEndStateVerifier.CanOfferHeaderAction(
            _robot.IsConnected, WorkspaceBusy, Volatile.Read(ref _taskEndCommandBusy) != 0,
            _lastRobotSystemStatus, _lastSystemStatusAt, now);
        HeaderEndTaskButton.IsEnabled = active;
        HeaderEndTaskButton.ToolTip = active
            ? $"Завершить текущее задание (state {_lastRobotSystemStatus}) через Navigation Controller 17."
            : !_robot.IsConnected ? "Недоступно: робот не подключён."
            : Volatile.Read(ref _taskEndCommandBusy) != 0 ? "END TASK уже выполняется."
            : _lastRobotSystemStatus == 11 ? "Задание завершено: READY (11)."
            : !TaskEndStateVerifier.IsActiveJob(_lastRobotSystemStatus)
                ? "Нет активного задания."
                : "Ожидается свежий статус задания или завершение другого сервисного теста.";
    }

    private async void HeaderEndTaskButton_Click(object sender, RoutedEventArgs e)
    {
        RefreshHeaderEndTaskAvailability();
        if (!HeaderEndTaskButton.IsEnabled) return;

        // END TASK запускается сразу после нажатия кнопки; доступность и pre-state проверки
        // сохраняются внутри EndCurrentTaskFromTestingAsync.
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(65));
        var progress = new Progress<string>(line =>
        {
            if (line.Contains("TX_WRITTEN", StringComparison.Ordinal) ||
                line.Contains("TASK_LIFECYCLE_RX", StringComparison.Ordinal) ||
                line.Contains("FINAL_VERDICT", StringComparison.Ordinal))
                StatusText.Text = "END TASK · " + line;
        });
        try
        {
            var variant = _robot.Profile.Capabilities.Lidar ? 16 : 2;
            var outcome = await EndCurrentTaskFromTestingAsync(
                new TaskEndTestingOptions(TaskEndTestingMode.Automatic,
                    TaskEndTestingReceiver.Navigation17, variant), progress, cancellation.Token);
            StatusText.Text = "END TASK · " + outcome;
            if (!outcome.StartsWith("TASK ENDED", StringComparison.Ordinal))
                MessageBox.Show(OwnerWindow,
                    outcome + "\n\nДля диагностики откройте журнал TESTING или capture.",
                    "END TASK · результат не подтверждён", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        catch (OperationCanceledException)
        {
            StatusText.Text = "END TASK · истекло время ожидания; проверьте состояние робота.";
        }
        catch (Exception error)
        {
            StatusText.Text = "END TASK ERROR · " + error.Message;
            MessageBox.Show(OwnerWindow, error.Message, "END TASK ERROR",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally { RefreshHeaderEndTaskAvailability(); }
    }

    private readonly BleRobotClient _robot = new();
    private readonly BleWorkloadController _bleWorkload = new();
    private int _parkingReturnPending;
    private volatile bool _parkingScenarioPolling;
    private readonly CaptureStore _capture = new();

    private void CaptureUiMarker(string summary, string? details = null)
    {
        _ = _capture.AppendAsync(new DiagnosticEvent(DateTimeOffset.Now, "UI", summary, string.Empty, details));
        if (summary.StartsWith("BLE LINK", StringComparison.Ordinal) ||
            summary.StartsWith("BLE RECONNECT", StringComparison.Ordinal) ||
            summary.StartsWith("BLE IDLE", StringComparison.Ordinal) ||
            summary.StartsWith("BLE FF02", StringComparison.Ordinal))
            _activeBmsDiscoveryCapture?.Note(summary + " · " + details);
    }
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
        Interval = TimeSpan.FromMilliseconds(100)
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
    private DateTimeOffset? _lastBmsCurrentSampleAt;
    private double? _lastBmsChargeState;
    private double? _lastSimpleChargeState;
    private double? _lastBmsLevel;
    private DateTimeOffset? _lastBmsSampleAt;
    private double? _lastRobotReportedSoc;
    private DateTimeOffset? _lastRobotReportedSocAt;
    private DateTimeOffset _lastPacketListUpdate = DateTimeOffset.MinValue;
    private double? _lastWheelSpeedAbs;
    private double? _lastWheelLinearSpeedAbs;
    private double? _lastCutterRpm;
    private DateTimeOffset? _lastWheelSampleAt;
    private DateTimeOffset? _lastCutterSampleAt;
    private int? _lastRobotSystemStatus;
    private bool? _workspaceWifiConnected;
    private string? _lastRobotWifiSsid;
    private DateTimeOffset? _lastRobotWifiReportedAt;
    private readonly ProtectedWifiCredentialStore _wifiPasswords = new();
    private CancellationTokenSource? _preferredWifiCheckCancellation;
    private bool _preferredWifiDeferred;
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
    private bool _stressStopUnconfirmed;
    private Task<bool>? _stressStopTask;
    private DateTimeOffset? _completeWheelStopEvidenceAt;
    private DateTimeOffset? _completeCutterStopEvidenceAt;
    private DateTimeOffset _lastPacketReceivedAt = DateTimeOffset.MinValue;
    private int? _lastRtkStatus;
    private int _unreadRobotNotifications;
    private CancellationTokenSource? _robotNotificationToastCancellation;
    private bool _robotNotificationToastShowing;
    private bool _robotNotificationToastClosing;
    private CancellationTokenSource? _reconnectCancellation;
    private Task? _reconnectTask;
    private bool _reconnectInProgress;
    private long _connectedRobotGeneration;
    private string? _loadedLocalErrorHistoryKey;
    private DateTimeOffset _lastWatchdogReconnectAt = DateTimeOffset.MinValue;
    private string? _autoMapOwnerLora;
    private bool _autoMapLoraChanged;
    private const int TelemetryStaleReconnectSeconds = 8; // retain the active-test watchdog
    private const int IdleTransportStaleReconnectSeconds = 30;
    private const int IdleBleLossGraceSeconds = 3;
    private const int IdleHeartbeatSeconds = 10;
    private const int IdleFf02VerifySeconds = 8;
    private long _idleBleGeneration = -1;
    private DateTimeOffset _idleBleSince;
    private DateTimeOffset? _idleObservedRaw;
    private DateTimeOffset _nextIdleHeartbeatAt;
    private DateTimeOffset? _idleFf02AttemptAt;
    private int _idleProbesWithoutRx;
    private CancellationTokenSource? _idleMaintenanceCancellation;
    private bool _idleMaintenanceInProgress;
    private bool CanMaintainIdleBle() => _connectedDevice is not null && _robot.IsConnected &&
        !_reconnectInProgress && !_manualDisconnectInProgress && !_isShuttingDown &&
        !BleSafetyCritical && !_prioritySystemDiagnosticPending && !_robot.IsErrorHistoryReadActive &&
        _bleWorkload.CurrentMode != BleWorkloadMode.Archive &&
        (!_bmsDiscoveryActive || _robot.DiscoveryRxWindowActive);
    private bool _bleWasEstablished;
    private DateTimeOffset? _bleLossSince;
    private bool BleSafetyCritical => WorkspaceBusy || _highSpeedTelemetry ||
        _parkingScenarioPolling || _stressStopUnconfirmed || _robot.ReadOnlyFieldMode;
    private bool _manualDisconnectInProgress;
    private bool _isShuttingDown;
    private double? _lastLiftHeightMm;
    private DateTimeOffset? _lastLiftHeightAt;
    private (DateTimeOffset At, double Amps)? _stressLiftDirect;
    private (DateTimeOffset At, double Raw)? _stressLiftRaw;
    private double _lastLiftSpeedMmPerSecond;
    private List<(DateTimeOffset Time, int? Rtk, int? Vio, int? Gps, int? L2)>? _positioningTestSamples;
    private readonly System.Windows.Threading.DispatcherTimer _connectionHealthTimer = new()
    {
        Interval = TimeSpan.FromSeconds(1)
    };

    public RobotWorkspaceControl()
    {
        InitializeComponent();
        AppVersionText.Text = $"v{typeof(RobotWorkspaceControl).Assembly.GetName().Version?.ToString(3) ?? "—"}";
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
            _wifiCredentialStorageWarning = "Windows не разрешила сохранить Wi-Fi пароль: " +
                                            error.GetType().Name;
        }
        DeviceList.ItemsSource = _visibleDevices;
        PacketGrid.ItemsSource = _packets;
        // The Notifications popup is a journal, like MamoSuite Error Code Prompt:
        // keep every robot event/occurrence, not only the currently-active set.
        ActiveErrorsList.ItemsSource = _robotNotifications;
        _nodesWindow.ConfigureWorkspace(BindIpBox.Text, LogFolderBox.Text, _packets);
        _nodesWindow.SetChargingSessions([]);
        // Install on the actual workspace control. NodesWindow's root Grid is
        // detached before it is hosted, so installing there restores zero
        // controls. The workspace control owns the live visual tree.
        _uiSettings.Install(this);
        if (workspace is FrameworkElement workspaceRoot)
            _uiSettings.Install(workspaceRoot);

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
                CaptureUiMarker("PDT_INFO PROFILE · UI UPDATE",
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
                var message = $"PARK ACK · type={ack.Type}, action={ack.Action}, result RAW={ack.ResultCode}, navState={ack.NavState}";
                CaptureUiMarker("PARK · NAV ACK CANDIDATE", message);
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
        _nodesWindow.WheelCommandChanged += UpdateWheelTestCommandAsync;
        _nodesWindow.StopWheelsRequested += StopWheelTestAsync;
        _nodesWindow.ErrorHistoryRequested += async () =>
        {
            _nodesWindow.ShowAndActivate(OwnerWindow, "history");
            await RefreshErrorHistoryAsync(showFailure: true);
        };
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
            key == "rain_auto"
                ? _robot.RunMamoSuiteServiceTestAsync(key, token)
                : RunServiceRequestAsync(() => _robot.RunMamoSuiteServiceTestAsync(key, token));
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
            if (!_robot.IsConnected) throw new InvalidOperationException("Робот не подключён по BLE.");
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
        _nodesWindow.BmsDiscoveryRequested += RunBmsDiscoveryFromTestingAsync;
        _nodesWindow.TestingEndTaskRequested += EndCurrentTaskFromTestingAsync;
        _nodesWindow.TestingCloudErrorHistoryRequested += (name, token) =>
            _mammotionService.GetCloudErrorHistoryAsync(name, token);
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
                CaptureUiMarker("UI PERFORMANCE · slow health timer",
                    $"WPF health/connection/header refresh {elapsed.TotalMilliseconds:0} ms");
            }
        };
        _connectionHealthTimer.Start();
        _telemetryUiTimer.Tick += (_, _) =>
        {
            FlushPendingTelemetryToUiSafely();
            _nodesWindow.TickChargingUiClock(DateTimeOffset.Now);
        };
        _telemetryUiTimer.Start();
        UpdateConnectionHealth();
        HighlightNavigation("monitor");
        Loaded += RobotWorkspaceControl_Loaded;
    }

    private bool _bmsDiscoveryActive;
    private bool _bmsDiscoverySessionRunning;
    private BmsDiscoveryCapture? _activeBmsDiscoveryCapture;

    private async Task RunBmsDiscoveryFromTestingAsync(int channel, int seconds,
        BmsDiscoveryCapture capture, IProgress<string> progress, CancellationToken token)
    {
        var generation = Interlocked.Read(ref _connectedRobotGeneration);
        bool SameWorkspace() => generation == Interlocked.Read(ref _connectedRobotGeneration);
        string? SafetyBlocker()
        {
            if (!SameWorkspace()) return "Robot / workspace changed";
            if (WorkspaceBusy || _highSpeedTelemetry || _parkingScenarioPolling ||
                _stressStopUnconfirmed || _robot.ReadOnlyFieldMode)
                return "Workshop / actuator / field mode active";
            if (_robot.IsConnected && _lastRobotSystemStatus is { } state && state is not (11 or 15))
                return $"DeviceWorkState={state}";
            var now = DateTimeOffset.Now;
            if (_lastWheelSampleAt is { } wheelAt && now - wheelAt < TimeSpan.FromSeconds(10) &&
                Math.Abs(_lastWheelSpeedAbs ?? 0) >= 0.02) return "Wheel motion";
            if (_lastCutterSampleAt is { } cutterAt && now - cutterAt < TimeSpan.FromSeconds(10) &&
                Math.Abs(_lastCutterRpm ?? 0) >= 100) return "Cutter motion";
            return null;
        }
        string? Blocker()
        {
            if (!_robot.IsConnected || !SameWorkspace())
                return "BLE disconnected / connection changed";
            if (!_robot.SupportsBmsDiscovery)
                return $"Unsupported profile: {_robot.Profile.ProductName} / {_robot.Profile.HardwareCode}";
            if (WorkspaceBusy || _highSpeedTelemetry || _parkingScenarioPolling)
                return "Another workshop / motor test is active";
            var now = DateTimeOffset.Now;
            if (_lastWheelSampleAt is { } wheelAt && now - wheelAt < TimeSpan.FromSeconds(10) &&
                Math.Abs(_lastWheelSpeedAbs ?? 0) >= 0.02)
                return $"Wheel motion detected: {_lastWheelSpeedAbs:0.000}";
            if (_lastCutterSampleAt is { } cutterAt && now - cutterAt < TimeSpan.FromSeconds(10) &&
                Math.Abs(_lastCutterRpm ?? 0) >= 100)
                return $"Cutter motion detected: {_lastCutterRpm:0} rpm";
            return null;
        }
        void Note(string line) { capture.Note(line); progress.Report(line); }
        string? SendBlocker() => Blocker() ??
            (_lastRobotSystemStatus is not (11 or 15)
                ? $"DeviceWorkState={_lastRobotSystemStatus?.ToString() ?? "unknown"}"
                : _robot.ReadOnlyFieldMode ? "Read-only field mode / active job" : null);
        bool SafeIdle() => SendBlocker() is null;
        if (_bmsDiscoverySessionRunning) throw new InvalidOperationException("Discovery already running.");
        Note($"PROFILE · {_robot.Profile.ProductName} / {_robot.Profile.HardwareCode} · FW {FirmwareHeaderText.Text} · state={_lastRobotSystemStatus?.ToString() ?? "unknown"}");
        if (Blocker() is { } initialBlocker) throw new InvalidOperationException(initialBlocker);
        _bmsDiscoverySessionRunning = true;
        _bmsDiscoveryActive = true;
        _activeBmsDiscoveryCapture = capture;
        try
        {
            Note("Background polling paused · cancelling and draining existing requests");
            _preferredWifiCheckCancellation?.Cancel();
            _preferredWifiDeferred = true;
            await StopAutomaticPollingAsync();
            await StopSystemMonitoringAsync();
            // Restart in paused state so a genuine safety-state change can restore monitoring.
            StartAutomaticPolling();
            StartSystemMonitoring();
            // An in-flight automatic diagnostic is transient contention, not a failed
            // safety check. Pause new work and wait for the existing transaction.
            var drainDeadline = DateTimeOffset.UtcNow.AddSeconds(45);
            while (_prioritySystemDiagnosticPending || _robot.IsErrorHistoryReadActive)
            {
                token.ThrowIfCancellationRequested();
                if (Blocker() is { } blocker) throw new InvalidOperationException(blocker);
                if (DateTimeOffset.UtcNow >= drainDeadline)
                    throw new InvalidOperationException("Preflight: existing diagnostic still busy; retry after it completes.");
                await Task.Delay(250, token);
            }
            await Task.Delay(500, token);
            var requestedAt = DateTimeOffset.Now;
            Note("PREFLIGHT · requesting fresh DeviceWorkState");
            await _robot.RequestTaskStateOnlyAsync(token);
            for (var i = 0; i < 40 &&
                 !(_lastSystemStatusAt is { } rx && rx >= requestedAt); i++)
            {
                token.ThrowIfCancellationRequested();
                if (Blocker() is { } blocker) throw new InvalidOperationException(blocker);
                await Task.Delay(250, token);
            }
            if (_lastSystemStatusAt is not { } fresh || fresh < requestedAt)
                throw new InvalidOperationException("Preflight: no fresh DeviceWorkState RX after request; retry.");
            Note($"PREFLIGHT RX · state={_lastRobotSystemStatus} · readOnly={_robot.ReadOnlyFieldMode} · wheel={_lastWheelSpeedAbs?.ToString("0.000") ?? "N/A"} · cutter={_lastCutterRpm?.ToString("0") ?? "N/A"}");
            if (!SafeIdle())
                throw new InvalidOperationException(Blocker() ??
                    $"Preflight blocked: state={_lastRobotSystemStatus}, readOnly={_robot.ReadOnlyFieldMode}; requires READY(11) or CHARGING(15), no active job.");
            await _robot.RunBmsDiscoveryAsync(channel, seconds, capture, progress, SendBlocker,
                SafetyBlocker, SameWorkspace, () => _reconnectInProgress,
                () =>
                {
                    // Only the passive listener remains after an idle/model/actuator change.
                    // Resume normal telemetry and safety monitoring immediately.
                    _bmsDiscoveryActive = false;
                }, token);
        }
        finally
        {
            _bmsDiscoveryActive = false;
            _bmsDiscoverySessionRunning = false;
            _activeBmsDiscoveryCapture = null;
            if (SameWorkspace() && _robot.IsConnected && !_reconnectInProgress)
                ResumeDeferredRobotWifiCheck();
            capture.Note("Workspace polling restored");
        }
    }

    private async Task<string> EndCurrentTaskFromTestingAsync(
        TaskEndTestingOptions options, IProgress<string> trace, CancellationToken cancellationToken)
    {
        // One END TASK can be in flight for each workspace, shared by the
        // TESTING tab and the top-row shortcut. Never duplicate a send.
        if (Interlocked.CompareExchange(ref _taskEndCommandBusy, 1, 0) != 0)
            return "BUSY · END TASK уже выполняется.";
        RefreshHeaderEndTaskAvailability();
        try { return await RunEndTaskCoreAsync(options, trace, cancellationToken); }
        finally
        {
            Interlocked.Exchange(ref _taskEndCommandBusy, 0);
            RefreshHeaderEndTaskAvailability();
        }
    }

    private async Task<string> RunEndTaskCoreAsync(
        TaskEndTestingOptions options, IProgress<string> trace, CancellationToken cancellationToken)
    {
        void Record(string stage, string detail)
        {
            var line = $"{DateTimeOffset.Now:HH:mm:ss.fff} | {stage} | {detail}";
            CaptureUiMarker("TESTING END TASK · " + stage, detail);
            trace.Report(line);
        }

        if (!_robot.IsConnected) return "BLE LOST · подключите робота.";
        if (WorkspaceBusy)
            throw new InvalidOperationException("END TASK недоступен во время других сервисных испытаний.");

        var generation = Interlocked.Read(ref _connectedRobotGeneration);
        bool SameRobot() => _robot.IsConnected &&
            generation == Interlocked.Read(ref _connectedRobotGeneration);
        Record("PROFILE_RESOLVED", $"session={generation}; model={_robot.Profile.ProductName}; " +
            $"hardwareProfile={_robot.Profile.HardwareCode}; firmware={FirmwareHeaderText.Text}; " +
            $"mode={options.Mode}; selectedReceiver={options.Receiver}");

        var prePoll = DateTimeOffset.Now;
        Record("PRE_STATE_POLL", $"requestAt={prePoll:O}");
        await _robot.RequestTaskStateOnlyAsync(cancellationToken);
        for (var i = 0; i < 16 && SameRobot() &&
             !(_lastSystemStatusAt is { } rx && rx > prePoll); i++)
            await Task.Delay(250, cancellationToken);
        if (!SameRobot()) return "BLE LOST · статус до команды неизвестен.";
        if (_lastSystemStatusAt is not { } freshAt || freshAt <= prePoll)
        {
            Record("BLOCKED", "NO DATA · no fresh DeviceWorkState");
            return "NO DATA · нет свежего DeviceWorkState; команда не отправлена.";
        }

        var before = _lastRobotSystemStatus;
        Record("PRE_STATE_RX", $"state={before}; rx={freshAt:O}; " +
            $"wheel={_lastWheelSpeedAbs?.ToString("0.000") ?? "NO DATA"}; " +
            $"cutter={_lastCutterRpm?.ToString("0") ?? "NO DATA"}");
        if (!TaskEndStateVerifier.IsActiveJob(before))
        {
            Record("BLOCKED", $"NO ACTIVE TASK · status={before}");
            return $"NO ACTIVE TASK · статус {before}, команда не отправлена.";
        }

        var reset = options.Mode == TaskEndTestingMode.PausedAutoMapReset ||
                    (options.Mode == TaskEndTestingMode.Automatic &&
                     TaskEndStateVerifier.UseAutoMapReset(before));
        if (reset && !TaskEndStateVerifier.UseAutoMapReset(before))
        {
            Record("BLOCKED", $"Auto Map PDT Reset requires paused mapping 46, actual={before}");
            return "BLOCKED · MamoSuite Auto Map Reset предназначен только для state 46.";
        }
        if (reset && (_lastWheelSpeedAbs is > 0.02 || _lastCutterRpm is > 100))
        {
            Record("BLOCKED", "PDT reset during active motor movement");
            return "BLOCKED · колёса/ножи ещё движутся.";
        }

        var receiver = options.Receiver == TaskEndTestingReceiver.Navigation17 ? 17 : 1;
        var commandAt = DateTimeOffset.Now;
        Task<RobotTaskControlAck?>? pendingAck = null;
        Record("COMMAND_SELECTED", reset
            ? $"MamoSuite PdtTestReq action=0; variant={options.ResetVariant}; receiver=13"
            : $"LubaMsg type=240 sender=7 receiver={receiver}; MctlNav field37; NavTaskCtrl type=1/action=4");
        try
        {
            if (reset)
            {
                Record("TX_DISPATCH", $"Auto Map Reset · {options.ResetVariant}");
                await _robot.ResetAutoMapRunAsync((AutoMapRunVariant)options.ResetVariant, cancellationToken);
            }
            else
            {
                // An ACK is optional and often absent: begin post-state polling
                // immediately after the physical BLE write, not 9 seconds later.
                pendingAck = await _robot.BeginEndTaskTestingAsync(
                    options.Receiver == TaskEndTestingReceiver.Navigation17,
                    cancellationToken, allowReadOnlyForTaskEnd: true);
                Record("TX_WRITTEN", $"receiver={receiver}; action=4; ACK monitoring independent");
            }
        }
        catch (InvalidOperationException) when (!SameRobot())
        {
            return "BLE LOST · результат TX неизвестен.";
        }
        if (!SameRobot()) return "BLE LOST · post-state не подтверждён.";

        var evidence = new TaskEndStateEvidence(commandAt);
        for (var attempt = 0; attempt < 18; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!SameRobot()) return "BLE LOST · post-state неизвестен.";
            var requestTime = DateTimeOffset.Now;
            try { await _robot.RequestTaskStateOnlyAsync(cancellationToken); }
            catch (InvalidOperationException) when (!SameRobot())
            { return "BLE LOST · post-state неизвестен."; }
            for (var n = 0; n < 4 && SameRobot() &&
                 !(_lastSystemStatusAt is { } rx && rx > requestTime); n++)
                await Task.Delay(200, cancellationToken);
            if (!SameRobot()) return "BLE LOST · post-state неизвестен.";
            if (_lastSystemStatusAt is { } received && received > requestTime)
            {
                evidence.Observe(received, _lastRobotSystemStatus);
                Record("TASK_LIFECYCLE_RX", $"sample={attempt + 1}; " +
                    $"state={_lastRobotSystemStatus}; rx={received:O}; " +
                    $"readyStreak={evidence.ConsecutiveReadyReports}");
                if (evidence.ConfirmedEnded)
                {
                    var ack = pendingAck?.IsCompletedSuccessfully == true ? pendingAck.Result : null;
                    Record("NAV_ACK_RAW", reset ? "PDT ACK not verified" :
                        ack is null ? "NO ACK / PENDING" :
                        $"type={ack.Type}; action={ack.Action}; RAW result={ack.ResultCode}; nav={ack.NavState}");
                    var outcome = TaskEndStateVerifier.VerifiedOutcome(true, ack is not null, reset);
                    Record("FINAL_VERDICT", $"state={before}->11; two fresh READY; {outcome}");
                    return $"{outcome} · {before} → READY 11, два свежих RX. " +
                           "Физический STOP и исчезновение job ID отдельно не подтверждались.";
                }
            }
            await Task.Delay(250, cancellationToken);
        }
        var finalAck = pendingAck is null ? null : await pendingAck;
        Record("NAV_ACK_RAW", reset ? "PDT Reset ACK not verified" :
            finalAck is null ? "NO ACK" :
            $"type={finalAck.Type}; action={finalAck.Action}; RAW result={finalAck.ResultCode}; nav={finalAck.NavState}");
        Record("FINAL_VERDICT", $"INCONCLUSIVE · state={before}→{_lastRobotSystemStatus}; " +
                               $"readyStreak={evidence.ConsecutiveReadyReports}");
        return $"INCONCLUSIVE · state {before} → {_lastRobotSystemStatus?.ToString() ?? "NO DATA"}; " +
               "задание не подтверждено завершённым, автоповторов нет.";
    }

    private async Task<MamoSuiteEndpointProbeResult> ProbeMamoSuiteEndpointAsync(
        string path, CancellationToken cancellationToken)
    {
        var deviceName = _connectedDevice?.Name ?? _connectedIdentity?.RobotName;
        if (string.IsNullOrWhiteSpace(deviceName))
            throw new InvalidOperationException("Сначала подключите робота по BLE.");
        return await _mammotionService.ProbeMamoSuiteReadEndpointAsync(
            deviceName, path, cancellationToken);
    }

    private async Task StartAutoMapRunAsync(AutoMapRunRequest request)
    {
        EnsureStressStopConfirmed();
        if (!_robot.IsConnected) throw new InvalidOperationException("Сначала подключите робот по BLE.");
        if (_lastRobotSystemStatus == 4)
            throw new InvalidOperationException(
                "Робот находится в режиме «Пауза / возврат». Сначала завершите или сбросьте остаточное задание на роботе, затем повторите запуск Auto Map Run.");
        if (!IsChargingConfirmed())
            throw new InvalidOperationException(
                "Auto Map Run запускается со станции: установите робот на зарядные контакты и дождитесь подтверждения зарядки.");
        if (_lastRtkStatus != 4 && request.Variant == AutoMapRunVariant.OutdoorRtk)
            throw new InvalidOperationException(
                "RTK не готова: для наружного Auto Map Run требуется статус FIX и связь с опорной станцией.");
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
                    throw new InvalidOperationException("Не удалось получить LoRa владельца либо не указан номер сервисной RTK.");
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
        ServerStatusText.Text = "Автоматический вход в Mammotion Service…";
        await ConnectServerAsync(saved.Username, saved.Password, saveCredentials: false, automatic: true);
    }

    private (WpfButton Button, string Icon, string Label)[] NavigationItems =>
    [
        (NavMonitorButton, "⌂", "Главный экран"),
        (NavTestingButton, "⚗", "TESTING"),
        (NavParkingChargeButton, "▣", "Парковка и начало зарядки"),
        (NavStressButton, "⚙", "Стресс-тест"),
        (NavChargingButton, "⚡", "Тест зарядки"),
        (NavDischargeButton, "▾", "Тест разрядки"),
        (NavWheelButton, "◉", "Тест колёс"),
        (NavCuttingButton, "✣", "Тест ножей"),
        (NavLiftButton, "↕", "Тест подъёма"),
        (NavPositioningButton, "⌖", "Позиционирование"),
        (NavSystemsButton, "▦", "Электроника"),
        // Dedicated MamoSuite catalog page is temporarily hidden; service tests are integrated into Electronics.
        (NavErrorsButton, "⚠", "История ошибок"),
        (NavForensicButton, "⌕", "Forensic Lab"),
        (NavLogsButton, "✦", "ChatGPT логи")
    ];

    private void MenuToggleButton_Click(object sender, RoutedEventArgs e)
    {
        _navigationCollapsed = !_navigationCollapsed;
        NavigationColumn.Width = new GridLength(_navigationCollapsed ? 66 : 220);
        MenuToggleButton.Content = _navigationCollapsed ? "☰" : "☰  Свернуть меню";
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
            RobotWifiStatusText.Text = "Нет BLE-подключения к роботу. Доступные сети компьютера не используются.";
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
        RobotWifiStatusText.Text = "Запрос сканирования Wi-Fi отправлен роботу по BLE…";
        try
        {
            var networks = await _robot.ScanRobotWifiAsync();
            RobotWifiNetworksList.ItemsSource = networks;
            RobotWifiStatusText.Text = networks.Count == 0
                ? "Робот ответил, но не обнаружил Wi-Fi сетей."
                : $"Робот обнаружил {networks.Count} сетей. Выберите сеть 2.4 GHz.";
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
        RobotWifiConnectButton.IsEnabled = selected is { IsSupportedBand: true } && CanConfigureRobotWifi();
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
            ? $"{selected.Ssid}: сеть 5 GHz недоступна для робота. Выберите 2.4 GHz."
            : !CanConfigureRobotWifi()
            ? "Подключение отложено: робот выполняет задание или движется. На зарядке кнопка станет доступна."
            : $"Выбрана {selected.Ssid} · {selected.BandLabel}. " +
              (knownPassword ? "Пароль подставлен автоматически."
               : selected.HasPassword ? "Введите пароль." : "Сеть без пароля.");
        if (workshop && _wifiCredentialStorageWarning is not null)
            RobotWifiStatusText.Text += " " + _wifiCredentialStorageWarning;
    }

    private void RobotWifiForgetPasswordButton_Click(object sender, RoutedEventArgs e)
    {
        if (RobotWifiNetworksList.SelectedItem is not RobotWifiNetwork selected) return;
        _wifiPasswords.Forget(selected.Ssid);
        RobotWifiPasswordBox.Clear();
        RobotWifiForgetPasswordButton.IsEnabled = false;
        RobotWifiStatusText.Text = $"Пароль сети «{selected.Ssid}» удалён из хранилища приложения.";
    }

    private async void RobotWifiConnectButton_Click(object sender, RoutedEventArgs e)
    {
        if (RobotWifiNetworksList.SelectedItem is not RobotWifiNetwork selected ||
            !selected.IsSupportedBand || !CanConfigureRobotWifi()) return;
        var password = RobotWifiPasswordBox.Password;
        if (selected.HasPassword && password.Length < 8)
        {
            RobotWifiStatusText.Text = "Введите пароль Wi-Fi (не меньше 8 символов).";
            return;
        }
        RobotWifiConnectButton.IsEnabled = false;
        RobotWifiScanButton.IsEnabled = false;
        RobotWifiStatusText.Text = $"Подключаю робот к «{selected.Ssid}»…";
        try
        {
            // Persist before network I/O, even if the mower's acknowledgement times out.
            if (selected.HasPassword && RobotWifiRememberPasswordCheck.IsChecked == true)
            {
                try { _wifiPasswords.Save(selected.Ssid, password); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException
                                              or System.Security.Cryptography.CryptographicException)
                {
                    _wifiCredentialStorageWarning = "Windows не разрешила сохранить Wi-Fi пароль: " +
                                                    error.GetType().Name;
                }
            }
            var result = await _robot.ConnectRobotWifiAsync(
                selected.Ssid, password, selected.HasPassword,
                allowReadOnlyWhenDocked: _robot.ReadOnlyFieldMode && HasFreshDockEvidence());
            if (!result.IsSuccess)
            {
                RobotWifiStatusText.Text = result.Description;
                return;
            }

            // The ESP connection response confirms the attempt, not independently
            // that the full current robot snapshot already reports the new SSID.
            RobotWifiStatusText.Text = "ESP подтвердил Wi-Fi. Проверяю состояние робота…";
            await _robot.RequestSystemSnapshotAsync();
            await Task.Delay(900);
            if (_workspaceWifiConnected == true &&
                string.Equals(_lastRobotWifiSsid, selected.Ssid, StringComparison.Ordinal))
                RobotWifiStatusText.Text = $"ПОДКЛЮЧЕНО · «{selected.Ssid}» · подтверждено состоянием робота.";
            else
                RobotWifiStatusText.Text = $"ESP сообщил CONNECT_SUCCESS для «{selected.Ssid}». " +
                    "Новый SSID пока не подтверждён общим состоянием — перепроверьте через Mammotion App.";
        }
        catch (Exception error)
        {
            RobotWifiStatusText.Text = $"Подключение: {error.Message}";
        }
        finally
        {
            // Retain the entered password for retry, and re-populate it on next scan.
            password = string.Empty;
            RobotWifiScanButton.IsEnabled = _robot.IsConnected;
            RobotWifiConnectButton.IsEnabled = CanConfigureRobotWifi() && selected.IsSupportedBand;
        }
    }

    private bool CanConfigureRobotWifi() =>
        _robot.IsConnected && !_bmsDiscoveryActive && !WorkspaceBusy &&
        (_lastRobotSystemStatus is not (13 or 14 or 19 or 20 or 39 or 45 or 46 or 47) ||
         _lastRobotSystemStatus == 19 && HasFreshDockEvidence()) &&
        _lastWheelSpeedAbs is not > 0.02 && _lastCutterRpm is not > 100 &&
        (!_robot.ReadOnlyFieldMode || HasFreshDockEvidence());

    private void RefreshRobotWifiConnectAvailability()
    {
        if (!RobotWifiPopup.IsOpen || RobotWifiNetworksList.SelectedItem is not RobotWifiNetwork selected)
            return;
        RobotWifiConnectButton.IsEnabled = selected.IsSupportedBand && CanConfigureRobotWifi();
    }

    private void ResumeDeferredRobotWifiCheck()
    {
        if (!_preferredWifiDeferred || !CanConfigureRobotWifi()) return;
        _preferredWifiDeferred = false;
        BeginPreferredRobotWifiCheck(Interlocked.Read(ref _connectedRobotGeneration));
    }

    private void BeginPreferredRobotWifiCheck(long generation)
    {
        if (_bmsDiscoveryActive) { _preferredWifiDeferred = true; return; }
        _preferredWifiDeferred = false;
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
        bool IsBusy() => !CanConfigureRobotWifi();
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
                Report($"Wi-Fi проверен: робот уже подключён к «{WorkshopWifiSettings.Ssid}».");
                return;
            }
            // Some firmware replies with no SSID even while radio telemetry says
            // Wi-Fi is ON. A missing/empty network-info reply cannot prove that
            // the workshop SSID is already associated. Continue to the mower's
            // own scan; never infer association from a nearby access point.
            if (IsBusy())
            {
                _preferredWifiDeferred = true;
                Report($"Wi-Fi отличается от «{WorkshopWifiSettings.Ssid}». " +
                       "Робот занят; попытка возобновится после остановки или подтверждения зарядки.");
                return;
            }

            Report($"Wi-Fi: ищу «{WorkshopWifiSettings.Ssid}» сканированием робота…");
            var networks = await _robot.ScanRobotWifiAsync(token);
            if (!IsCurrent()) return;
            var target = networks.FirstOrDefault(n =>
                string.Equals(n.Ssid, WorkshopWifiSettings.Ssid, StringComparison.Ordinal));
            if (target is null)
            {
                Report($"Wi-Fi: «{WorkshopWifiSettings.Ssid}» не найдена роботом, сеть не изменена.");
                return;
            }
            if (!target.IsSupportedBand || !target.HasPassword)
            {
                Report($"Wi-Fi: «{WorkshopWifiSettings.Ssid}» недоступна как защищённая сеть 2.4 GHz.");
                return;
            }
            if (IsBusy())
            {
                _preferredWifiDeferred = true;
                Report("Wi-Fi: робот изменил состояние во время поиска; подключение отложено.");
                return;
            }

            Report($"Wi-Fi: подключаю робот к «{WorkshopWifiSettings.Ssid}»…");
            var result = await _robot.ConnectRobotWifiAsync(
                WorkshopWifiSettings.Ssid, WorkshopWifiSettings.InitialPassword, true, token,
                allowReadOnlyWhenDocked: _robot.ReadOnlyFieldMode && HasFreshDockEvidence());
            if (!IsCurrent()) return;
            if (!result.IsSuccess)
            {
                Report($"Wi-Fi: переключение не удалось. {result.Description}");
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
                Report($"Wi-Fi: робот подключён к «{WorkshopWifiSettings.Ssid}», SSID подтверждён.");
                return;
            }
            Report("Wi-Fi: команда принята, но фактический SSID пока не подтверждён.");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error)
        {
            // Do not record credentials, outgoing protobuf frames, or their contents.
            Report($"Автопроверка Wi-Fi не завершена ({error.GetType().Name}).");
        }
        finally
        {
            if (ReferenceEquals(_preferredWifiCheckCancellation, cancellation))
                _preferredWifiCheckCancellation = null;
            cancellation.Dispose();
        }
    }

    private async void WorkspaceNavigationButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not WpfButton button || button.Tag is not string mode) return;
        HighlightNavigation(mode);
        if (mode == "parking")
        {
            var scenario = new ComplexScenarioRequest(
                ComplexScenarioKind.ParkingCharge, "Парковка и начало зарядки");
            await _nodesWindow.StartDedicatedComplexScenarioAsync(scenario);
            return;
        }
        _nodesWindow.ShowAndActivate(OwnerWindow, mode);
    }

    private void HighlightNavigation(string mode)
    {
        if (mode is "battery" or "bms") mode = "systems";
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

    private void ScanButton_Click(object sender, RoutedEventArgs e)
    {
        _visibleDevices.Clear();
        _visibleAddresses.Clear();
        _serverModelLookupRequested.Clear();
        _robot.StartScan();
    }

    private async void ConnectButton_Click(object sender, RoutedEventArgs e)
    {
        // A lost BLE link still owns this workspace while automatic reconnect
        // is running. Let the operator release it without closing the tab.
        if (_robot.IsConnected || _connectedDevice is not null || _reconnectInProgress)
        {
            await DisconnectRobotAsync();
            return;
        }
        if (DeviceList.SelectedItem is not BleDeviceItem device)
        {
            MessageBox.Show(OwnerWindow, "Выберите робота в списке.", "LUBA Service Lab");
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
            RobotNameHeaderText.ToolTip = $"BLE-имя подключённого робота: {device.Name}";
            ApplyConnectedRobotMetadata(device.Name, null);
            ApplyRobotIdentity(device, _robot.Profile);
            LoadRobotNotificationHistory();
            _nodesWindow.ConfigureTelemetryPerformance(_robot.Profile.IsMini);
            await _robot.ConnectAsync(device);
            // Start only after BLE connection is fully established. The first attempt
            // is 15 seconds after the real connection, then retries until module data appears.
            _nodesWindow.StartConnectionModulesAutoRefresh();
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
            if (!working)
                _ = InitializeServiceCapabilitiesAndRefreshConnectivityAsync(connectionGeneration);
            else
                _ = RefreshConnectivityModulesAfterConnectAsync(connectionGeneration);
            _nodesWindow.SetErrorHistoryStatus(
                "Локальный архив сохранён. Облачная история запрашивается через Mammotion Service.");
            UpdateConnectionHealth();
        });
    }

    private void ApplyConnectedRobotMetadata(string robotName, MammotionServiceMetadata? serviceMetadata)
    {
        var normalizedModel = ResolveBestDisplayProductName(
            serviceMetadata?.ProductModelName,
            _connectedDevice?.ProductModelName,
            _robot.Profile.ProductName);
        if (serviceMetadata is not null) serviceMetadata = serviceMetadata with { ProductModelName = normalizedModel };
        if (!string.IsNullOrWhiteSpace(normalizedModel) && _connectedDevice is not null)
        {
            _connectedDevice.ProductModelName = normalizedModel;
            _robotModelCache.Save(_connectedDevice.Address, robotName, normalizedModel);
        }
        _serverSelectedDetails = null;
        ServerRobotDetailsText.Text = $"Запрашиваю сервисную карточку {robotName}…";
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
            ? _robot.Profile.ProductName : "Модель не найдена");
        ProductNameHeaderText.ToolTip = serviceMetadata?.ProductModelName is null
            ? "Product Name отсутствует в локальных данных Mammotion Kit для этого робота."
            : $"Product Name из локального ответа Mammotion Kit\n{serviceMetadata.Source}";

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
            MessageBox.Show(OwnerWindow, "Сначала выберите или подключите робота.", "Получение модели",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var metadata = await Task.Run(() => MammotionKitMetadataReader.TryRead(robotName));
        ApplyConnectedRobotMetadata(robotName, metadata);
        if (_connectedDevice is not null) ApplyRobotIdentity(_connectedDevice, _robot.Profile);
        if (_connectedDevice is not null && _mammotionService.IsAuthenticated)
            await RefreshMatchingServerRobotAsync();
        if (ProductNameHeaderText.Text == "Модель не найдена")
            MessageBox.Show(OwnerWindow,
                "Product Model Name не найден. Проверьте сервисную авторизацию и точное BLE-имя подключённого робота.",
                "Модель не найдена", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private static string ResolveBestDisplayProductName(params string?[] candidates)
    {
        var normalized = RobotProfileCatalog.SelectBestProductName(candidates);
        if (!string.IsNullOrWhiteSpace(normalized) &&
            !normalized.Equals("Unknown product", StringComparison.OrdinalIgnoreCase) &&
            !normalized.Equals("Mammotion mower", StringComparison.OrdinalIgnoreCase))
            return normalized;

        return normalized ?? "Модель не подтверждена";
    }

    private void ApplyRobotIdentity(BleDeviceItem device, RobotProfile profile)
    {
        var displayProductName = ResolveBestDisplayProductName(
            _serviceMetadata?.ProductModelName,
            device.ProductModelName,
            profile.ProductName);
        _connectedIdentity = RobotIdentity.Create(device.Name, displayProductName,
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
            var trustedName = ResolveBestDisplayProductName(
                _serviceMetadata?.ProductModelName,
                _connectedDevice?.ProductModelName,
                profile.ProductName);
            // Keep the most complete confirmed label. A cached or server label must
            // never replace a verified model with a shorter or contradictory value.
            ProductNameHeaderText.Text = trustedName;
            ApplyLocalProductTooltip();
        }
        _liftMinimum = 25;
        _liftMaximum = 70;
        ProfileHeaderText.Text = profile.HardwareCode;
        ProfileHeaderText.ToolTip = $"Аппаратный профиль: {profile.HardwareCode}. Это не коммерческое название модели.";
        ProfileHeaderText.Foreground = (System.Windows.Media.Brush)FindResource(
            profile.HardwareCode == "UNKNOWN" ? "WarnBrush" : "AccentBrush");
        NavSystemsButton.IsEnabled = true;
        NavSystemsButton.ToolTip = "Параметры MCU, IMU, памяти, камер и связи в реальном времени";
        LidarHeaderIcon.Foreground = (System.Windows.Media.Brush)FindResource(
            profile.Capabilities.Lidar ? "AccentBrush" : "MutedBrush");
        LidarHeaderIcon.ToolTip = profile.Capabilities.Lidar
            ? "LiDAR поддерживается текущей моделью"
            : "LiDAR не заявлен для текущей модели";
    }

    private async Task LoadSavedErrorHistoryAsync(RobotIdentity identity, long generation)
    {
        var savedErrors = await Task.Run(() => _errorHistoryStore.LoadFor(identity));
        if (savedErrors.Entries.Count == 0 ||
            generation != Interlocked.Read(ref _connectedRobotGeneration)) return;
        await Dispatcher.InvokeAsync(() =>
        {
            // Never let a late per-robot BLE cache replace a newer cloud result
            // or overwrite another connected robot's history.
            if (_hasErrorHistory || !_robot.IsConnected ||
                !string.Equals(_connectedDevice?.Name, identity.RobotName,
                    StringComparison.OrdinalIgnoreCase)) return;
            _nodesWindow.ApplyErrorHistory(savedErrors);
        });
    }

    private void RobotOnProfileChanged(RobotProfile profile) => _ = Dispatcher.BeginInvoke(new Action(() =>
    {
        if (_connectedDevice is not null) ApplyRobotIdentity(_connectedDevice, profile);
        StatusText.Text = $"Профиль определён: {profile.DisplayName} · " +
                          $"LiDAR: {(profile.Capabilities.Lidar ? "да" : "нет")}";
    }));

    private async Task InitializeServiceCapabilitiesAndRefreshConnectivityAsync(long generation)
    {
        try
        {
            // Service mode owns the BLE service lane during startup. Wait for it to
            // finish before requesting PDT_INFO, otherwise the automatic probe can
            // be lost while the manual button still works later.
            await InitializeServiceCapabilitiesAsync();
            await Task.Delay(500);
            await RefreshConnectivityModulesAfterConnectAsync(generation);
        }
        catch (Exception error)
        {
            if (generation == Interlocked.Read(ref _connectedRobotGeneration))
                Debug.WriteLine($"Automatic connectivity modules refresh: {error.Message}");
        }
    }

    private async Task InitializeServiceCapabilitiesAsync()
    {
        Exception? lastError = null;
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            if (_bmsDiscoveryActive) return;
            await Dispatcher.InvokeAsync(() =>
            {
                StatusText.Text = $"Инициализация {_robot.Profile.HardwareCode}: PDT {attempt}/3…";
                ServiceModeHeaderText.Text = $"PDT {attempt}/3 · LIVE ON";
            });
            try
            {
                await _robot.EnterServiceModeAsync();
                await Dispatcher.InvokeAsync(() =>
                {
                    StatusText.Text = $"Инициализация завершена · {_robot.Profile.DisplayName}";
                    ServiceModeHeaderText.Text = "PDT ON · LIVE ON";
                });
                if (!_bmsDiscoveryActive && _robot.Profile.Capabilities.Lidar)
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
            StatusText.Text = $"BLE и монитор доступны; PDT будет повторён при запуске теста: {lastError?.Message}";
            ServiceModeHeaderText.Text = "PDT RETRY · LIVE ON";
        });
    }

    private async Task RunGuidedDiagnosticAsync(GuidedDiagnosticKind kind)
    {
        if (!_robot.IsConnected)
        {
            _nodesWindow.ApplyGuidedDiagnosticFailure(kind, "Сначала подключите робота по BLE.");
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
                StatusText.Text = "AGCL: приостанавливаю телеметрию и включаю PDT…";
                await StopAutomaticPollingAsync();
            }
            var result = await _robot.RunGuidedDiagnosticAsync(kind);
            _nodesWindow.ApplyGuidedDiagnosticResult(result);
            StatusText.Text = $"{result.Title}: {(result.Passed ? "PASS" : "FAIL")} · {result.Summary}";
        }
        catch (Exception error)
        {
            _nodesWindow.ApplyGuidedDiagnosticFailure(kind, error.Message);
            StatusText.Text = $"Сервисный тест не завершён: {error.Message}";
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
        _nodesWindow.StopConnectionModulesAutoRefresh();
        _idleMaintenanceCancellation?.Cancel();
        _idleBleGeneration = -1;
        _bleWasEstablished = false;
        _bleLossSince = null;
        try
        {
        _reconnectCancellation?.Cancel();
        Interlocked.Increment(ref _connectedRobotGeneration);
        if (_reconnectTask is { } reconnectTask)
        {
            try { await reconnectTask; }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                StatusText.Text = $"Ожидание BLE остановлено: {error.Message}";
            }
            _reconnectTask = null;
        }
        _preferredWifiCheckCancellation?.Cancel();
        _preferredWifiDeferred = false;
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
        _lastBmsCurrentSampleAt = null;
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
        _lastWheelLinearSpeedAbs = null;
        _lastCutterRpm = null;
        _lastPacketReceivedAt = DateTimeOffset.MinValue;
        Interlocked.Increment(ref _connectedRobotGeneration);
        _connectedDevice = null;
        _connectedIdentity = null;
        _hasErrorHistory = false;
        _latestRobotErrorHistory = null;
        _latestCloudErrorHistory = null;
        _loadedLocalErrorHistoryKey = null;
        _activeErrors.Clear();
        _currentRobotAlerts.Clear();
        _currentRobotNotificationAlerts.Clear();
        _packets.Clear();
        _chargingSessions.ObservationEnabled = true;
        _nodesWindow.ResetLiveTelemetry();
        _nodesWindow.SetChargingSessions([]);
        RobotNameHeaderText.Text = "—";
        ProductNameHeaderText.Text = "—";
        FirmwareHeaderText.Text = "—";
        SocHeaderText.Text = "— %";
        HeaderVoltageText.Text = "— V";
        HeaderBatteryFill.BeginAnimation(FrameworkElement.WidthProperty, null);
        HeaderBatteryFill.BeginAnimation(UIElement.OpacityProperty, null);
        HeaderBatteryFill.Width = 0;
        HeaderBatteryFill.Opacity = 0.8;
        HeaderBatteryFill.Fill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(83, 100, 122));
        HeaderBatteryBorder.ToolTip = "Напряжение — V\nТок — A";
        BleHeaderIcon.Foreground = WifiHeaderIcon.Foreground = CellularHeaderIcon.Foreground =
            VioHeaderIcon.Foreground = LidarHeaderIcon.Foreground =
            RtkHeaderIcon.Foreground = (System.Windows.Media.Brush)FindResource("MutedBrush");
        BleHeaderIcon.ToolTip = "Bluetooth: не подключён";
        WifiHeaderIcon.ToolTip = "Wi‑Fi: нет данных";
        CellularHeaderIcon.ToolTip = "4G: нет данных";
        VioHeaderIcon.ToolTip = "VIO: нет данных";
        LidarHeaderIcon.ToolTip = "LiDAR: нет данных";
        RtkHeaderIcon.ToolTip = "RTK: нет данных";
        ResetHeaderSignalIndicators();
        BleHeaderStatusText.Text = "OFF";
        CurrentStateHeaderText.Text = "Нет данных";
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
        _preferredWifiDeferred = false;
        _lastRobotReportedSoc = null;
        _lastRobotReportedSocAt = null;
        _lastBmsLevel = null;
        _lastBmsCurrent = null;
        _lastBmsCurrentSampleAt = null;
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
        _lastWheelLinearSpeedAbs = null;
        _lastCutterRpm = null;
        _lastRtkStatus = null;
        _lastPacketReceivedAt = DateTimeOffset.MinValue;
        _packets.Clear();
        _activeErrors.Clear();
        _currentRobotAlerts.Clear();
        _currentRobotNotificationAlerts.Clear();
        _hasErrorHistory = false;
        _latestRobotErrorHistory = null;
        _latestCloudErrorHistory = null;
        _loadedLocalErrorHistoryKey = null;
        _chargingSessions.ObservationEnabled = true;
        _nodesWindow.ResetLiveTelemetry();
        RobotNameHeaderText.Text = "—";
        ProductNameHeaderText.Text = "—";
        ProductNameHeaderText.ToolTip = "Модель будет обновлена после восстановления связи с роботом.";
        FirmwareHeaderText.Text = "—";
        ProfileHeaderText.Text = "—";
        ServerRobotDetailsText.Text = "BLE-связь потеряна; карточка робота очищена до переподключения.";
        SocHeaderText.Text = "— %";
        HeaderVoltageText.Text = "— V";
        HeaderBatteryFill.BeginAnimation(FrameworkElement.WidthProperty, null);
        HeaderBatteryFill.BeginAnimation(UIElement.OpacityProperty, null);
        HeaderBatteryFill.Width = 0;
        HeaderBatteryFill.Opacity = 0.8;
        HeaderBatteryFill.Fill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(83, 100, 122));
        HeaderBatteryBorder.ToolTip = "Напряжение — V\nТок — A";
        BleHeaderIcon.Foreground = WifiHeaderIcon.Foreground = CellularHeaderIcon.Foreground =
            VioHeaderIcon.Foreground = LidarHeaderIcon.Foreground =
            RtkHeaderIcon.Foreground = (System.Windows.Media.Brush)FindResource("MutedBrush");
        WifiHeaderIcon.ToolTip = "Wi‑Fi: нет данных";
        CellularHeaderIcon.ToolTip = "4G: нет данных";
        VioHeaderIcon.ToolTip = "VIO: нет данных";
        LidarHeaderIcon.ToolTip = "LiDAR: нет данных";
        RtkHeaderIcon.ToolTip = "RTK: нет данных";
        ResetHeaderSignalIndicators();
        BleHeaderStatusText.Text = "OFF";
        CurrentStateHeaderText.Text = "Нет подключения";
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
        // Navigation is UI-only. Manual/automatic retrieval happens via Mammotion
        // Service for the *currently connected* BLE robot, never a typed remote name.
        if (!_hasErrorHistory)
            _nodesWindow.SetErrorHistoryStatus(_robot.IsConnected
                ? "История ещё не загружена. Нажмите «Получить с сервера» либо дождитесь облачного обновления."
                : "Подключите робота по BLE для получения облачной истории его ошибок.");
        await Task.CompletedTask;
    }

    private int _cloudErrorHistoryRequestId;
    private RobotErrorHistorySnapshot? _latestRobotErrorHistory;
    private RobotErrorHistorySnapshot? _latestCloudErrorHistory;

    private static RobotErrorHistorySnapshot BuildCloudErrorSnapshot(MammotionCloudErrorHistory cloud)
    {
        var events = cloud.Entries.Select(entry =>
        {
            if (!int.TryParse(entry.Code, System.Globalization.NumberStyles.Integer,
                    System.Globalization.CultureInfo.InvariantCulture, out var code))
                throw new InvalidOperationException($"Сервер вернул нечисловой код ошибки: {entry.Code}");
            var reference = ErrorCatalog.Lookup(code);
            return new RobotErrorOccurrence(
                entry.ParsedTime, code,
                entry.Description is "" or "—" ? reference.Name : entry.Description,
                entry.Solution, reference.Node, Source: "MAMMOTION_CLOUD");
        }).OrderByDescending(entry => entry.Time ?? DateTimeOffset.MinValue).ToArray();
        return new RobotErrorHistorySnapshot(
            events, events.Length, null, [], SourceLabel: "MAMMOTION_CLOUD");
    }

    private async Task RefreshErrorHistoryAsync(bool showFailure)
    {
        if (!_robot.IsConnected || _connectedDevice is null)
        {
            _nodesWindow.SetErrorHistoryStatus(
                "Подключите робота по BLE. История будет получена с Mammotion Service по его имени.", true);
            return;
        }

        var generation = Interlocked.Read(ref _connectedRobotGeneration);
        await RefreshCombinedErrorHistoryAsync(_connectedDevice.Name, showFailure, generation);
    }

    private static RobotErrorHistorySnapshot MergeErrorHistorySources(
        RobotErrorHistorySnapshot? robot,
        RobotErrorHistorySnapshot? cloud)
    {
        var merged = new Dictionary<(int Code, long? Timestamp), RobotErrorOccurrence>();

        void Add(IEnumerable<RobotErrorOccurrence> entries, bool preferExisting)
        {
            foreach (var entry in entries.Where(item => item.Code != 0))
            {
                var timestamp = entry.RawTimestamp ?? entry.Time?.ToUnixTimeSeconds();
                var key = (Math.Abs(entry.Code), timestamp);
                if (!merged.TryGetValue(key, out var existing))
                {
                    merged[key] = entry with { Code = Math.Abs(entry.Code) };
                    continue;
                }

                var existingIsUnknown = existing.Name.StartsWith("Unknown error", StringComparison.OrdinalIgnoreCase);
                var entryIsUnknown = entry.Name.StartsWith("Unknown error", StringComparison.OrdinalIgnoreCase);
                var selected = preferExisting || !existingIsUnknown && entryIsUnknown ? existing : entry;
                var source = existing.Source.Equals(entry.Source, StringComparison.OrdinalIgnoreCase)
                    ? existing.Source
                    : "ROBOT_MEMORY+MAMMOTION_CLOUD";
                merged[key] = selected with { Code = Math.Abs(selected.Code), Source = source };
            }
        }

        Add(robot?.Entries ?? Array.Empty<RobotErrorOccurrence>(), preferExisting: true);
        Add(cloud?.Entries ?? Array.Empty<RobotErrorOccurrence>(), preferExisting: false);

        var entries = merged.Values
            .OrderByDescending(item => item.Time ?? DateTimeOffset.MinValue)
            .ThenBy(item => item.Code)
            .ToArray();
        return new RobotErrorHistorySnapshot(
            entries,
            robot?.DeclaredCount,
            robot?.FormatVersion,
            robot?.RawValues ?? Array.Empty<long>(),
            robot?.TotalEventCounter,
            robot?.BufferLength,
            SourceLabel: robot is not null && cloud is not null
                ? "ROBOT_MEMORY+MAMMOTION_CLOUD"
                : robot is not null ? "ROBOT_MEMORY" : "MAMMOTION_CLOUD");
    }

    private async Task RefreshCombinedErrorHistoryAsync(
        string exactDeviceName, bool showFailure, long expectedConnectionGeneration)
    {
        if (!_robot.IsConnected ||
            expectedConnectionGeneration != Interlocked.Read(ref _connectedRobotGeneration) ||
            !string.Equals(_connectedDevice?.Name, exactDeviceName, StringComparison.OrdinalIgnoreCase))
            return;

        _nodesWindow.SetErrorHistoryLoading(
            $"Mammotion Service + Robot memory — loading errors for {exactDeviceName}.");

        RobotErrorHistorySnapshot? robot = null;
        MammotionCloudErrorHistory? cloud = null;
        Exception? robotError = null;
        Exception? cloudError = null;

        var robotTask = Task.Run(async () =>
        {
            // The first BLE request can be acknowledged before the robot has
            // assembled the complete persistent-memory page. Retry empty/failed
            // responses and keep the richest snapshot received from the robot.
            for (var attempt = 1; attempt <= 3; attempt++)
            {
                try
                {
                    if (!_robot.IsConnected || expectedConnectionGeneration != Interlocked.Read(ref _connectedRobotGeneration))
                        return;
                    var candidate = await _robot.RequestErrorHistoryAsync();
                    if (robot is null || candidate.Entries.Count > robot.Entries.Count)
                        robot = candidate;
                    if (candidate.Entries.Count > 0) return;
                    robotError = new InvalidOperationException("Robot returned an empty error-history page.");
                }
                catch (Exception error)
                {
                    robotError = error;
                }

                if (attempt < 3)
                    await Task.Delay(TimeSpan.FromMilliseconds(750 * attempt));
            }
        });
        var cloudTask = Task.Run(async () =>
        {
            try
            {
                using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(35));
                cloud = await _mammotionService.GetCloudErrorHistoryAsync(exactDeviceName,
                    cancellation.Token);
            }
            catch (Exception error) { cloudError = error; }
        });
        await Task.WhenAll(robotTask, cloudTask);

        if (expectedConnectionGeneration != Interlocked.Read(ref _connectedRobotGeneration) ||
            !_robot.IsConnected ||
            !string.Equals(_connectedDevice?.Name, exactDeviceName, StringComparison.OrdinalIgnoreCase))
            return;

        if (robot is null && cloud is null)
        {
            var message = $"Robot memory: {robotError?.Message ?? "no response"}; " +
                          $"Mammotion Service: {cloudError?.Message ?? "no response"}";
            _nodesWindow.SetErrorHistoryStatus(message, true);
            if (showFailure)
                MessageBox.Show(OwnerWindow, message, "Error history", MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            return;
        }

        var cloudSnapshot = cloud is null ? null : BuildCloudErrorSnapshot(cloud);
        _latestRobotErrorHistory = robot;
        _latestCloudErrorHistory = cloudSnapshot;
        var combined = MergeErrorHistorySources(robot, cloudSnapshot);
        _hasErrorHistory = true;
        _nodesWindow.ApplyErrorHistory(combined);

        var sourceStatus = robot is not null && cloud is not null
            ? $"Robot memory + Mammotion Service: {combined.Entries.Count} unique errors"
            : robot is not null
                ? $"Robot memory: {combined.Entries.Count} errors; server unavailable"
                : $"Mammotion Service: {combined.Entries.Count} errors; robot memory unavailable";
        _nodesWindow.SetErrorHistoryStatus(sourceStatus, robot is null || cloud is null);
    }

    private async Task RefreshCloudErrorHistoryAsync(
        string exactDeviceName, bool showFailure, long expectedConnectionGeneration)
    {
        if (!_robot.IsConnected ||
            expectedConnectionGeneration != Interlocked.Read(ref _connectedRobotGeneration) ||
            !string.Equals(_connectedDevice?.Name, exactDeviceName, StringComparison.OrdinalIgnoreCase))
            return;
        var requestId = Interlocked.Increment(ref _cloudErrorHistoryRequestId);
        _nodesWindow.SetErrorHistoryLoading(
            $"Mammotion Service · запрашиваю облачную историю {exactDeviceName}…");
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(35));
        try
        {
            var cloud = await _mammotionService.GetCloudErrorHistoryAsync(exactDeviceName,
                cancellation.Token);
            // Ignore responses for a disconnected or switched robot, including
            // manual lookups. The BLE-selected robot determines the server key.
            if (requestId != Volatile.Read(ref _cloudErrorHistoryRequestId) ||
                expectedConnectionGeneration != Interlocked.Read(ref _connectedRobotGeneration) ||
                !_robot.IsConnected ||
                !string.Equals(_connectedDevice?.Name, exactDeviceName,
                    StringComparison.OrdinalIgnoreCase))
                return;
            var snapshot = BuildCloudErrorSnapshot(cloud);
            _hasErrorHistory = true;
            _nodesWindow.ApplyErrorHistory(snapshot);
        }
        catch (OperationCanceledException)
        {
            if (requestId != Volatile.Read(ref _cloudErrorHistoryRequestId) ||
                expectedConnectionGeneration != Interlocked.Read(ref _connectedRobotGeneration)) return;
            _nodesWindow.SetErrorHistoryStatus(
                "Mammotion Service · тайм-аут чтения истории текущего робота.", true);
        }
        catch (Exception error)
        {
            if (requestId != Volatile.Read(ref _cloudErrorHistoryRequestId) ||
                expectedConnectionGeneration != Interlocked.Read(ref _connectedRobotGeneration)) return;
            _nodesWindow.SetErrorHistoryStatus(
                "Mammotion Service · " + error.Message, true);
            if (showFailure)
                MessageBox.Show(OwnerWindow, error.Message,
                    "Ошибка облачной истории", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async Task RefreshConnectivityModulesAfterConnectAsync(long generation)
    {
        if (!_robot.IsConnected) return;

        // Let the initial SYNC/SNAPSHOT RX burst settle before sending PDT_INFO.
        // Keep retrying while this exact connection is alive: some LUBA 2X units
        // do not answer the first service probe although the BLE link is healthy.
        await Task.Delay(750);
        var attempt = 0;
        while (generation == Interlocked.Read(ref _connectedRobotGeneration) &&
               _robot.IsConnected)
        {
            attempt++;
            try
            {
                await RunServiceRequestAsync(() => _robot.RequestConnectivityCheckAsync());
                if (generation != Interlocked.Read(ref _connectedRobotGeneration) ||
                    !_robot.IsConnected) return;

                await Dispatcher.InvokeAsync(() =>
                {
                    StatusText.Text = $"Связь и модули обновлены при подключении (попытка {attempt})";
                    ServiceModeHeaderText.Text = "PDT INFO · LIVE ON";
                });
                return;
            }
            catch (Exception error)
            {
                if (generation != Interlocked.Read(ref _connectedRobotGeneration) ||
                    !_robot.IsConnected) return;

                var delaySeconds = Math.Min(15, 2 + attempt);
                await Dispatcher.InvokeAsync(() =>
                {
                    StatusText.Text = $"Связь и модули: ожидание данных (попытка {attempt})";
                    ServiceModeHeaderText.Text = "PDT INFO · ОПРОС";
                });
                Debug.WriteLine($"Connectivity modules refresh attempt {attempt}: {error.Message}");
                await Task.Delay(TimeSpan.FromSeconds(delaySeconds));
            }
        }
    }

    private async Task RefreshErrorHistoryAfterConnectAsync(long generation)
    {
        try
        {
            // The first connection can expose robot memory before Mammotion Service
            // has finished returning the cloud history. Keep the two-source load alive
            // and retry the missing source automatically instead of requiring a button click.
            await Task.Delay(1500);
            var name = _connectedDevice?.Name;
            if (string.IsNullOrWhiteSpace(name)) return;

            Exception? lastError = null;
            for (var attempt = 1; attempt <= 4; attempt++)
            {
                if (generation != Interlocked.Read(ref _connectedRobotGeneration) ||
                    !_robot.IsConnected ||
                    !string.Equals(_connectedDevice?.Name, name, StringComparison.OrdinalIgnoreCase))
                    return;

                try
                {
                    await RefreshCombinedErrorHistoryAsync(name, showFailure: false, generation);

                    // A partial result is useful, but it is not the completed automatic
                    // load. Retry while one of the two sources is still unavailable.
                    if (_latestRobotErrorHistory is not null &&
                        _latestCloudErrorHistory is not null)
                        return;
                }
                catch (Exception error)
                {
                    lastError = error;
                }

                if (attempt < 4)
                {
                    _nodesWindow.SetErrorHistoryStatus(
                        $"История загружена не полностью, повторяю автоматический запрос ({attempt}/3)…");
                    await Task.Delay(TimeSpan.FromSeconds(2 * attempt));
                }
            }

            if (lastError is not null &&
                generation == Interlocked.Read(ref _connectedRobotGeneration))
                _nodesWindow.SetErrorHistoryStatus(
                    "Автоматическая загрузка истории завершилась частично: " + lastError.Message, true);
        }
        catch (Exception error)
        {
            if (generation == Interlocked.Read(ref _connectedRobotGeneration))
                _nodesWindow.SetErrorHistoryStatus(
                    "Автоматическая загрузка истории не завершена: " + error.Message, true);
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
        EnsureStressStopConfirmed();
        CaptureUiMarker("ACTUATOR REQUEST · LIFT", $"target={height} mm; connected={_robot.IsConnected}");
        if (!_robot.IsConnected)
        {
            CaptureUiMarker("ACTUATOR BLOCKED · LIFT", "BLE disconnected");
            throw new InvalidOperationException("Сначала подключитесь к роботу.");
        }
        if (_lastRobotSystemStatus is 3 or 4 or 5 or 7 or 8)
        {
            CaptureUiMarker("ACTUATOR BLOCKED · LIFT",
                $"work/motion state · status={_lastRobotSystemStatus}; wheel={_lastWheelSpeedAbs:0.000}; cutter={_lastCutterRpm:0}");
            throw new InvalidOperationException("Робот движется или выполняет рабочее задание. Тест подъёма заблокирован.");
        }
        if (_robot.ReadOnlyFieldMode)
        {
            CaptureUiMarker("ACTUATOR MODE RELEASE · LIFT",
                "operator requested service actuator control");
            _robot.SetReadOnlyFieldMode(false);
            ServiceModeHeaderText.Text = "SERVICE · ACTUATOR";
        }
        CaptureUiMarker("ACTUATOR DISPATCH · LIFT", $"calling SetLiftHeightAsync / liftMotorSet {height}");
        await _robot.SetLiftHeightAsync(height);
    }

    private async Task StartLiftCycleAsync(int cycles, int pauseSeconds, int stepMillimeters)
    {
        EnsureStressStopConfirmed();
        if (!_robot.IsConnected)
        {
            MessageBox.Show(OwnerWindow, "Сначала подключитесь к роботу.", "Тест подъёма");
            return;
        }
        if (_lastRobotSystemStatus is 3 or 4 or 5 or 7 or 8)
        {
            CaptureUiMarker("ACTUATOR BLOCKED · LIFT CYCLE",
                $"charging/work/motion · status={_lastRobotSystemStatus}; wheel={_lastWheelSpeedAbs:0.000}; cutter={_lastCutterRpm:0}");
            MessageBox.Show(OwnerWindow, "Тест подъёма недоступен во время штатного задания робота.",
                "Тест подъёма", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (_robot.ReadOnlyFieldMode)
        {
            CaptureUiMarker("ACTUATOR MODE RELEASE · LIFT CYCLE",
                "operator requested service actuator control");
            _robot.SetReadOnlyFieldMode(false);
            ServiceModeHeaderText.Text = "SERVICE · ACTUATOR";
        }

        await StopLiftCycleAsync();
        _liftCycleCancellation = new CancellationTokenSource();
        _highSpeedTelemetry = true;
        var cancellationToken = _liftCycleCancellation.Token;
        _nodesWindow.SetLiftCycleState(true,
            $"Тест запущен · циклов {cycles} · шаг {stepMillimeters} мм · пауза {pauseSeconds} с");
        try
        {
            // First establish the top reference point before counting cycle 1.
            _nodesWindow.SetLiftCycleState(true,
                $"Подготовка: выход на максимальную высоту {_liftMaximum} мм…");
            await _robot.SetLiftHeightAsync(_liftMaximum);
            await WaitForLiftTargetAsync(0, 1, 0, "Вверх", _liftMaximum, 0, 1, cancellationToken);
            await Task.Delay(TimeSpan.FromSeconds(pauseSeconds), cancellationToken);

            for (var cycle = 1; cycle <= cycles; cycle++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var downHeights = BuildLiftHeights(_liftMaximum, _liftMinimum, stepMillimeters).ToArray();
                var upHeights = BuildLiftHeights(_liftMinimum, _liftMaximum, stepMillimeters).Skip(1).ToArray();
                var points = downHeights.Concat(upHeights).ToArray();

                for (var point = 0; point < points.Length; point++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var height = points[point];
                    var direction = height <= _liftMinimum ? "Вниз" : "Вверх";
                    _nodesWindow.SetLiftCycleState(true,
                        $"Цикл {cycle}/{cycles}: {direction} · {height} мм · точка {point + 1}/{points.Length}");
                    await _robot.SetLiftHeightAsync(height);
                    await WaitForLiftTargetAsync(0, 1, cycle, direction, height, point, points.Length, cancellationToken);
                    await Task.Delay(TimeSpan.FromSeconds(pauseSeconds), cancellationToken);
                }
            }
            _nodesWindow.SetLiftCycleState(false,
                $"PASS · выполнено {cycles} циклов. Проверьте графики времени хода и нагрузки.");
        }
        catch (OperationCanceledException)
        {
            _nodesWindow.SetLiftCycleState(false, "Тест остановлен оператором.");
        }
        catch (Exception error)
        {
            _nodesWindow.SetLiftCycleState(false, $"FAIL · цикл прерван: {error.Message}", true);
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
        EnsureStressStopConfirmed();
        CaptureUiMarker("ACTUATOR REQUEST · CUTTING",
            $"connected={_robot.IsConnected}; status={_lastRobotSystemStatus?.ToString() ?? "null"}; " +
            $"soc={_lastBmsLevel?.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) ?? "null"}; " +
            $"bmsCurrent={_lastBmsCurrent?.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) ?? "null"}; " +
            $"chargeState={_lastBmsChargeState?.ToString("0", System.Globalization.CultureInfo.InvariantCulture) ?? "null"}; " +
            $"wheelSpeed={_lastWheelSpeedAbs?.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) ?? "null"}");
        if (!_robot.IsConnected)
        {
            CaptureUiMarker("ACTUATOR BLOCKED · CUTTING", "BLE disconnected");
            MessageBox.Show(OwnerWindow, "Сначала подключитесь к роботу.", "LUBA Service Lab");
            return;
        }
        // v0.41.2: do not block actuator TX on UI snapshot age. Read-only polling can lag
        // behind the BLE stream even while the robot is answering wheelShow/knifeShow normally.
        // Physical confirmation happens AFTER the command from matching PDT telemetry.
        if (_lastRobotSystemStatus is 3 or 4 or 5 or 7 or 8)
        {
            CaptureUiMarker("ACTUATOR BLOCKED · CUTTING",
                $"movement/work state · status={_lastRobotSystemStatus}; wheelSpeed={_lastWheelSpeedAbs:0.000}");
            MessageBox.Show(OwnerWindow, "Обнаружено движение или рабочий/возвратный режим робота. Тест ножей заблокирован.",
                "Запуск заблокирован", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (_robot.ReadOnlyFieldMode)
        {
            CaptureUiMarker("ACTUATOR MODE RELEASE · CUTTING",
                "operator requested service actuator control");
            _robot.SetReadOnlyFieldMode(false);
            ServiceModeHeaderText.Text = "SERVICE · ACTUATOR";
        }
        CutterTestStatusText.Text = "Команда запуска принята UI · отправляю knifeSet…";
        _nodesWindow.SetCuttingRunState(false, "Команда запуска принята UI · отправляю knifeSet…");
        try
        {
            CaptureUiMarker("ACTUATOR DISPATCH · CUTTING", "calling StartCuttingMotorTestAsync / knifeSet");
            await _robot.StartCuttingMotorTestAsync();
            _cuttersStartedByApp = true;
            _highSpeedTelemetry = true;
            StartCuttersButton.IsEnabled = false;
            StopCuttersButton.IsEnabled = true;
            CutterTestStatusText.Text = "НОЖИ ЗАПУЩЕНЫ · работают до ручной остановки";
            CutterTestStatusText.Foreground = (System.Windows.Media.Brush)FindResource("ErrorBrush");
            _nodesWindow.SetCuttingRunState(true, "НОЖИ ЗАПУЩЕНЫ · работают до ручной остановки");
        }
        catch (Exception error)
        {
            _cuttersStartedByApp = false;
            UpdateHighSpeedTelemetryMode();
            StartCuttersButton.IsEnabled = true;
            StopCuttersButton.IsEnabled = false;
            CutterTestStatusText.Text = "ЗАПУСК НЕ ПОДТВЕРЖДЁН — ножи остановлены";
            CutterTestStatusText.Foreground = (System.Windows.Media.Brush)FindResource("ErrorBrush");
            _nodesWindow.SetCuttingRunState(false, "ЗАПУСК НЕ ПОДТВЕРЖДЁН — ножи остановлены", true);
            MessageBox.Show(OwnerWindow, error.Message, "Не удалось запустить ножи", MessageBoxButton.OK,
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
                CutterTestStatusText.Text = $"Не удалось подтвердить остановку: {error.Message}";
                CutterTestStatusText.Foreground = (System.Windows.Media.Brush)FindResource("ErrorBrush");
                _nodesWindow.SetCuttingRunState(true,
                    $"Не удалось подтвердить остановку: {error.Message}", true);
                return;
            }
        }
        _cuttersStartedByApp = false;
        UpdateHighSpeedTelemetryMode();
        StartCuttersButton.IsEnabled = true;
        StopCuttersButton.IsEnabled = false;
        CutterTestStatusText.Text = "Режущие моторы остановлены";
        CutterTestStatusText.Foreground = (System.Windows.Media.Brush)FindResource("AccentBrush");
        _nodesWindow.SetCuttingRunState(false, "Режущие моторы остановлены");
    }

    private async Task StartWheelTestAsync(double signedSpeed)
    {
        EnsureStressStopConfirmed();
        CaptureUiMarker("ACTUATOR REQUEST · WHEELS",
            $"speed={signedSpeed:0.0}; connected={_robot.IsConnected}; status={_lastRobotSystemStatus?.ToString() ?? "null"}; " +
            $"soc={_lastBmsLevel?.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) ?? "null"}; " +
            $"bmsCurrent={_lastBmsCurrent?.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) ?? "null"}; " +
            $"chargeState={_lastBmsChargeState?.ToString("0", System.Globalization.CultureInfo.InvariantCulture) ?? "null"}");
        if (!_robot.IsConnected)
        {
            CaptureUiMarker("ACTUATOR BLOCKED · WHEELS", "BLE disconnected");
            MessageBox.Show(OwnerWindow, "Сначала подключитесь к роботу.", "LUBA Service Lab");
            return;
        }
        // v0.41.2: stale UI timestamps are not a safety interlock. The command is followed
        // by direct wheelShow confirmation, so a delayed dispatcher snapshot must not suppress TX.
        if (_lastRobotSystemStatus is 3 or 4 or 5 or 7 or 8)
        {
            CaptureUiMarker("ACTUATOR BLOCKED · WHEELS",
                $"work/return state · status={_lastRobotSystemStatus}");
            MessageBox.Show(OwnerWindow, "Робот находится в рабочем или возвратном режиме.",
                "Запуск заблокирован", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (_robot.ReadOnlyFieldMode)
        {
            CaptureUiMarker("ACTUATOR MODE RELEASE · WHEELS",
                "operator requested service actuator control");
            _robot.SetReadOnlyFieldMode(false);
            ServiceModeHeaderText.Text = "SERVICE · ACTUATOR";
        }

        var direction = signedSpeed > 0 ? "вперёд" : "назад";
        var commandGeneration = Volatile.Read(ref _wheelTestCommandGeneration);
        // NodesWindow already showed the actuator safety confirmation. Do not ask twice.
        _nodesWindow.SetWheelRunState(false, "Команда запуска принята UI · отправляю wheelSet…");
        try
        {
            CaptureUiMarker("ACTUATOR DISPATCH · WHEELS",
                $"calling StartWheelMotorTestAsync / wheelSet {signedSpeed:0.0} 0");
            var droppedTx = _robot.PrepareActuatorCommand("перед запуском колёс");
            CaptureUiMarker("ACTUATOR TX QUEUE · WHEELS", $"droppedNonCritical={droppedTx}");
            using var startCancellation = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            _wheelStartCancellation = startCancellation;
            try { await _robot.StartWheelMotorTestAsync(signedSpeed, startCancellation.Token); }
            finally { _wheelStartCancellation = null; }
            _wheelsStartedByApp = true;
            _currentWheelTestSpeed = signedSpeed;
            _highSpeedTelemetry = true;
            _nodesWindow.SetWheelRunState(true,
                $"КОЛЁСА ЗАПУЩЕНЫ {direction.ToUpperInvariant()} · скорость {Math.Abs(signedSpeed):0.0}");
            _nodesWindow.SetWheelCommandDirection(signedSpeed);
        }
        catch (Exception error)
        {
            _wheelsStartedByApp = false;
            UpdateHighSpeedTelemetryMode();
            if (commandGeneration != Volatile.Read(ref _wheelTestCommandGeneration)) return;
            _nodesWindow.SetWheelRunState(false, "ЗАПУСК НЕ ПОДТВЕРЖДЁН — колёса остановлены", true);
            MessageBox.Show(OwnerWindow, error.Message, "Не удалось запустить колёса", MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private async Task StopWheelTestAsync()
    {
        Interlocked.Increment(ref _wheelTestCommandGeneration);
        _wheelTransitionCancellation?.Cancel();
        _wheelStartCancellation?.Cancel();
        if ((_wheelsStartedByApp || _wheelTransitionCancellation is not null || _wheelStartCancellation is not null) && _robot.IsConnected)
        {
            try
            {
                await _robot.StopWheelMotorsImmediatelyAsync();
            }
            catch (Exception error)
            {
                _nodesWindow.SetWheelRunState(true,
                    $"Не удалось подтвердить остановку: {error.Message}", true);
                return;
            }
        }
        _wheelsStartedByApp = false;
        _currentWheelTestSpeed = 0;
        UpdateHighSpeedTelemetryMode();
        _nodesWindow.SetWheelRunState(false, "Колёсные моторы остановлены");
    }

    private double _currentWheelTestSpeed;
    private int _wheelTestCommandGeneration;
    private readonly SemaphoreSlim _wheelTestCommandGate = new(1, 1);
    private CancellationTokenSource? _wheelTransitionCancellation;
    private CancellationTokenSource? _wheelStartCancellation;

    private async Task UpdateWheelTestCommandAsync(double signedSpeed)
    {
        var generation = Volatile.Read(ref _wheelTestCommandGeneration);
        await _wheelTestCommandGate.WaitAsync();
        try
        {
            if (generation != Volatile.Read(ref _wheelTestCommandGeneration) || !_wheelsStartedByApp)
                return;
            if (Math.Sign(signedSpeed) != Math.Sign(_currentWheelTestSpeed))
            {
                // Reversing under load would jerk the chassis. Stop first, then
                // start the verified four-wheel test in the other direction.
                await _robot.StopWheelMotorsImmediatelyAsync();
                _wheelsStartedByApp = false;
                _currentWheelTestSpeed = 0;
                var transition = new CancellationTokenSource();
                _wheelTransitionCancellation = transition;
                await Task.Delay(350, transition.Token);
                if (generation != Volatile.Read(ref _wheelTestCommandGeneration)) return;
                var droppedTx = _robot.PrepareActuatorCommand("перед реверсом колёс");
                CaptureUiMarker("ACTUATOR TX QUEUE · WHEELS", $"direction reversal; droppedNonCritical={droppedTx}");
                await _robot.StartWheelMotorTestAsync(signedSpeed, transition.Token);
                if (generation != Volatile.Read(ref _wheelTestCommandGeneration))
                {
                    await _robot.StopWheelMotorsImmediatelyAsync();
                    return;
                }
                _wheelsStartedByApp = true;
            }
            else
            {
                await _robot.UpdateWheelMotorTestSpeedAsync(signedSpeed);
            }
            _currentWheelTestSpeed = signedSpeed;
            _nodesWindow.SetWheelRunState(true,
                $"КОЛЁСА ЗАПУЩЕНЫ {(signedSpeed > 0 ? "ВПЕРЁД" : "НАЗАД")} · скорость {Math.Abs(signedSpeed):0.0}");
            _nodesWindow.SetWheelCommandDirection(signedSpeed);
        }
        catch (Exception error)
        {
            try { await _robot.StopWheelMotorsImmediatelyAsync(); } catch { }
            _wheelsStartedByApp = false;
            _currentWheelTestSpeed = 0;
            _nodesWindow.SetWheelRunState(false, $"Изменение движения не выполнено: {error.Message}", true);
        }
        finally
        {
            _wheelTransitionCancellation?.Dispose();
            _wheelTransitionCancellation = null;
            _wheelTestCommandGate.Release();
        }
    }

    private async Task StartDischargeLoadAsync(DischargeLoadOptions options)
    {
        EnsureStressStopConfirmed();
        if (!_robot.IsConnected)
            throw new InvalidOperationException("Сначала подключитесь к роботу.");

        await StopDischargeLoadAsync();
        try
        {
            await _chargingSessions.CompleteActiveAsync("Завершено: запущен тест разрядки");
            _chargingSessions.ObservationEnabled = false;
            _nodesWindow.SetChargingSuppressed(true);
            await _robot.StartDischargeLoadAsync(options);
            _cuttersStartedByApp = options.CuttingMotors;
            _wheelsStartedByApp = options.Wheels;
            _highSpeedTelemetry = options.CuttingMotors || options.Wheels || options.LiftMechanism;
            if (options.CuttingMotors)
                _nodesWindow.SetCuttingRunState(true, "НОЖИ ЗАПУЩЕНЫ · тест разрядки");
            if (options.Wheels)
                _nodesWindow.SetWheelRunState(true,
                    $"КОЛЁСА ЗАПУЩЕНЫ · тест разрядки · скорость {options.WheelSpeed:0.0}");

            if (options.LiftMechanism)
            {
                _liftCycleCancellation = new CancellationTokenSource();
                _dischargeLiftTask = RunDischargeLiftLoadAsync(_liftCycleCancellation.Token);
                _nodesWindow.SetLiftCycleState(true,
                    $"Подъём: прогон {_liftMaximum} → {_liftMinimum} мм по фактическому положению");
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
            throw new InvalidOperationException("Колёсные моторы не включены в текущий тест.");
        await _robot.UpdateWheelMotorTestSpeedAsync(speed);
        _nodesWindow.SetWheelRunState(true,
            $"КОЛЁСА РАБОТАЮТ · тест разрядки · скорость изменена на {speed:0.0}");
    }

    private async Task RunDischargeLiftLoadAsync(CancellationToken cancellationToken)
    {
        try
        {
            var atMaximum = _lastLiftHeightMm is { } height &&
                _lastLiftHeightAt is { } at && DateTimeOffset.Now - at < TimeSpan.FromSeconds(3) &&
                Math.Abs(height - _liftMaximum) <= 3;
            var target = atMaximum ? _liftMinimum : _liftMaximum;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var commandAt = DateTimeOffset.Now;
                await _robot.SetLiftHeightAsync(target);
                await WaitForDischargeLiftTargetAsync(target, commandAt, cancellationToken);
                target = target == _liftMinimum ? _liftMaximum : _liftMinimum;
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception error)
        {
            await Dispatcher.InvokeAsync(new Action(() =>
                _nodesWindow.SetLiftCycleState(false, $"Подъём исключён из нагрузки: {error.Message}", true)));
        }
        finally
        {
            // Hold the observed position when stopping or losing telemetry.
            if (_robot.IsConnected && _lastLiftHeightMm is { } height &&
                _lastLiftHeightAt is { } at && DateTimeOffset.Now - at < TimeSpan.FromSeconds(3))
            {
                try { await _robot.SetLiftHeightAsync((int)Math.Round(height)); } catch { }
            }
        }
    }

    private async Task WaitForDischargeLiftTargetAsync(int target, DateTimeOffset commandAt,
        CancellationToken cancellationToken)
    {
        var lastStatusAt = DateTimeOffset.MinValue;
        var lastProbeAt = DateTimeOffset.MinValue;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!_robot.IsConnected)
                throw new InvalidOperationException("связь с роботом потеряна");
            if (_lastLiftHeightMm is { } height && _lastLiftHeightAt is { } at &&
                at >= commandAt && DateTimeOffset.Now - at < TimeSpan.FromSeconds(3) &&
                Math.Abs(height - target) <= 3)
                return;
            if (DateTimeOffset.Now - lastStatusAt >= TimeSpan.FromSeconds(1))
            {
                var observed = _lastLiftHeightMm is { } actual && _lastLiftHeightAt is { } received &&
                    DateTimeOffset.Now - received < TimeSpan.FromSeconds(3)
                    ? $"{actual:0} мм" : "нет свежего положения";
                _nodesWindow.SetLiftCycleState(true,
                    $"Подъём к {target} мм · фактически {observed}");
                lastStatusAt = DateTimeOffset.Now;
            }
            if ((_lastLiftHeightAt is null || DateTimeOffset.Now - _lastLiftHeightAt >
                    TimeSpan.FromSeconds(3)) &&
                DateTimeOffset.Now - lastProbeAt >= TimeSpan.FromSeconds(5))
            {
                lastProbeAt = DateTimeOffset.Now;
                try { await _robot.RequestFirmwarePdtProbeAsync("pdtinfo:4", cancellationToken); }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                catch (Exception probeError)
                {
                    _nodesWindow.SetLiftCycleState(true,
                        $"Подъём к {target} мм · DriverBoard: {probeError.Message}");
                }
            }
            await Task.Delay(250, cancellationToken);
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
        _nodesWindow.SetLiftCycleState(false, "Циклическая нагрузка подъёма остановлена");

        await StopWheelTestAsync();
        await StopCuttingTestAsync();
        _chargingSessions.ObservationEnabled = true;
        _nodesWindow.SetChargingSuppressed(false);
        UpdateHighSpeedTelemetryMode();
    }

    private async Task StartStressTestAsync(StressTestRequest request)
    {
        if (_stressStopUnconfirmed)
            throw new InvalidOperationException("ОСТАНОВКА НЕ ПОДТВЕРЖДЕНА. Нажмите STOP на роботе и подтвердите остановку повторной проверкой.");
        if (_stressTestCancellation is not null)
            throw new InvalidOperationException("Stress Test уже выполняется.");
        if (_reconnectInProgress || _manualDisconnectInProgress)
            throw new InvalidOperationException("Дождитесь завершения подключения BLE перед стресс-тестом.");
        if (!_robot.IsConnected)
            throw new InvalidOperationException("Сначала подключитесь к роботу.");
        if (_lastBmsSampleAt is null || DateTimeOffset.Now - _lastBmsSampleAt.Value > TimeSpan.FromSeconds(10) ||
            _lastBmsCurrentSampleAt is null || DateTimeOffset.Now - _lastBmsCurrentSampleAt.Value > TimeSpan.FromSeconds(10))
            throw new InvalidOperationException("Нет свежих измерений тока BMS. Дождитесь обновления батареи перед запуском.");
        if (_lastRobotSystemStatus is 3 or 4 or 5 or 7 or 8)
            throw new InvalidOperationException("Робот находится в рабочем/возвратном режиме. Сначала остановите штатную работу.");
        if (_wheelsStartedByApp || _cuttersStartedByApp || _lastWheelSpeedAbs is > 0.05 || _lastCutterRpm is > 100)
            throw new InvalidOperationException("Остановите все моторы перед стендовой калибровкой.");
        if (_lastBmsChargeState is >= 1 || _lastBmsCurrent is > 0.1)
            throw new InvalidOperationException("Калибровка доступна только вне зарядки, при разряде BMS.");

        await StopDischargeLoadAsync();
        _stressTestCancellation = new CancellationTokenSource();
        var token = _stressTestCancellation.Token;
        var startedAt = DateTimeOffset.Now;
        var seed = unchecked((int)(startedAt.UtcTicks ^ _connectedRobotGeneration));
        _nodesWindow.BeginStressTest(request, _capture.CurrentPath);
        var currentCalibration = new LubaLinkInspector.Services.BenchCurrentEstimator();
        _nodesWindow.SetStressCurrentCalibration(currentCalibration);
        _nodesWindow.RecordStressCommand("SEED", seed.ToString(System.Globalization.CultureInfo.InvariantCulture), 0);
        if (request.Wheels)
            _nodesWindow.RecordStressCommand("PROFILE LIMITATION",
                "Текущий подтверждённый PDT API задаёт общий speed command для колёс; независимые Left/Right commands не имитируются.", 0);
        if (request.CuttingMotors)
            _nodesWindow.RecordStressCommand("PROFILE LIMITATION",
                "Для ножей подтверждены только ON/OFF команды; LOW/MID/HIGH не подменяются выдуманным RPM target.", 0);
        _chargingSessions.ObservationEnabled = false;
        _nodesWindow.SetChargingSuppressed(true);
        _highSpeedTelemetry = true;

        var cuttersRunning = false;
        var wheelsRunning = false;
        var currentWheelPercent = 0d;
        var currentWheelDirection = 0;
        var currentCutterPercent = 0d;
        var phaseIndex = 0;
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
                currentWheelDirection = 0;
                _nodesWindow.RecordStressCommand("MOTOR STOP", "wheels=0%", CalculateLoad(), 0);
                return;
            }
            var signedSpeed = Math.Clamp(limited / 100.0 * 1.2, 0.2, 1.2) * Math.Sign(percent == 0 ? 1 : percent);
            var requestedDirection = Math.Sign(signedSpeed);
            if (wheelsRunning && currentWheelDirection != 0 && requestedDirection != currentWheelDirection)
            {
                await _robot.StopWheelMotorsImmediatelyAsync();
                wheelsRunning = false;
                _wheelsStartedByApp = false;
                currentWheelPercent = 0;
                currentWheelDirection = 0;
                _nodesWindow.RecordStressCommand("DIRECTION CHANGE", "wheels STOP · neutral dwell 1 s", CalculateLoad(), 0);
                await Task.Delay(TimeSpan.FromSeconds(1), token);
                CheckSafety();
            }
            if (!wheelsRunning)
            {
                await _robot.StartWheelMotorTestAsync(signedSpeed);
                wheelsRunning = true;
                _wheelsStartedByApp = true;
            }
            else await _robot.UpdateWheelMotorTestSpeedAsync(signedSpeed);
            currentWheelPercent = Math.CopySign(limited, percent);
            currentWheelDirection = requestedDirection;
            _nodesWindow.SetWheelRunState(true, $"STRESS · wheels {currentWheelPercent:+0;-0;0}%");
            _nodesWindow.RecordStressCommand(peak ? "MOTOR PEAK" : "MOTOR LOAD",
                $"wheel command {currentWheelPercent:+0;-0;0}% · speed command {signedSpeed:+0.00;-0.00;0.00}",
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
                _nodesWindow.SetCuttingRunState(true, "STRESS · cutters ON");
                _nodesWindow.RecordStressCommand(peak ? "CUTTING PEAK" : "CUTTING START",
                    "cutting command ON (protocol has no verified variable RPM command)", CalculateLoad(), cutterCommandPercent: 100);
            }
            else if (!enabled && cuttersRunning)
            {
                await _robot.StopCuttingMotorsImmediatelyAsync();
                cuttersRunning = false;
                _cuttersStartedByApp = false;
                currentCutterPercent = 0;
                _nodesWindow.SetCuttingRunState(false, "STRESS · cutters OFF");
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
                _nodesWindow.SuppressStressActuatorGroup("WHEEL", $"Команда привода: {error.Message}");
                try { await _robot.StopWheelMotorsImmediatelyAsync(); }
                catch (Exception stopError)
                {
                    _nodesWindow.RecordStressAnomaly("wheel-stop-unconfirmed", "SAFETY",
                        $"Не подтверждена остановка колёс: {stopError.Message}", "CRITICAL");
                    throw new InvalidOperationException("Wheel STOP cannot be confirmed", stopError);
                }
                wheelsRunning = false;
                _wheelsStartedByApp = false;
                currentWheelPercent = 0;
                currentWheelDirection = 0;
                _nodesWindow.SetWheelRunState(false, "STRESS · wheel group isolated");
            }
        }

        async Task TrySetCuttersAsync(bool enabled, bool peak = false)
        {
            try { await SetCuttersAsync(enabled, peak); }
            catch (OperationCanceledException) { throw; }
            catch (Exception error)
            {
                _nodesWindow.SuppressStressActuatorGroup("CUTTING", $"Команда ножей: {error.Message}");
                try { await _robot.StopCuttingMotorsImmediatelyAsync(); }
                catch (Exception stopError)
                {
                    _nodesWindow.RecordStressAnomaly("cutter-stop-unconfirmed", "SAFETY",
                        $"Не подтверждена остановка ножей: {stopError.Message}", "CRITICAL");
                    throw new InvalidOperationException("Cutting STOP cannot be confirmed", stopError);
                }
                cuttersRunning = false;
                _cuttersStartedByApp = false;
                currentCutterPercent = 0;
                _nodesWindow.SetCuttingRunState(false, "STRESS · cutter group isolated");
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
                throw new InvalidOperationException("COMM LOSS: BLE-соединение потеряно.");
            if (_lastBmsSampleAt is null || DateTimeOffset.Now - _lastBmsSampleAt.Value > TimeSpan.FromSeconds(10))
                throw new InvalidOperationException("BMS telemetry stale >10 s.");
            var diagnosticFault = _nodesWindow.GetStressSafetyFault();
            if (!string.IsNullOrWhiteSpace(diagnosticFault))
                throw new InvalidOperationException(diagnosticFault);
        }

        // A full ten-second observation window, never just the first 2 BMS packets.
        // After each motor group starts, allow a three-second mechanical/electrical
        // settling period before opening that window. Only DISTINCT fresh RX values
        // received within the 10 s window count. Negative BMS current means discharge.
        async Task<double> AverageFreshBmsAsync(string stage, bool afterMotorStart = false)
        {
            if (afterMotorStart)
            {
                _nodesWindow.ShowStressCalibrationStage(stage + " · стабилизация 3 с");
                var settlingEnd = DateTimeOffset.Now.AddSeconds(3);
                while (DateTimeOffset.Now < settlingEnd)
                {
                    CheckSafety();
                    await Task.Delay(150, token);
                }
            }

            if (afterMotorStart)
                _nodesWindow.BeginStressDirectMotorCurrentSampling();
            try
            {
                const int minimumDistinctSamples = 2;
                var values = new List<double>();
                var windowStart = DateTimeOffset.Now;
                var windowEnd = windowStart.AddSeconds(10);
                var lastSample = _lastBmsCurrentSampleAt ?? DateTimeOffset.MinValue;
                _nodesWindow.ShowStressCalibrationStage(stage + " · средний ток за 10 с");
                while (DateTimeOffset.Now < windowEnd)
                {
                    CheckSafety();
                    if (_lastBmsCurrentSampleAt is { } sampleAt && sampleAt > lastSample &&
                        sampleAt >= windowStart &&
                        _lastBmsCurrent is { } current && double.IsFinite(current))
                    {
                        if (current > 0.1 || _lastBmsChargeState is > 0)
                            throw new InvalidOperationException("BMS показывает зарядку во время калибровки.");
                        lastSample = sampleAt;
                        values.Add(current);
                    }
                    await Task.Delay(150, token);
                }
                if (values.Count < minimumDistinctSamples)
                    throw new InvalidOperationException(
                        $"BMS: за 10 с получено только {values.Count} свежих замеров ({stage}). Калибровка отменена.");
                return values.Average();
            }
            finally
            {
                if (afterMotorStart)
                    _nodesWindow.EndStressDirectMotorCurrentSampling();
            }
        }

        async Task ConfirmCalibrationStopAsync(bool wheels, DateTimeOffset requestedAt)
        {
            var deadline = System.Diagnostics.Stopwatch.StartNew();
            while (deadline.Elapsed < TimeSpan.FromSeconds(8))
            {
                CheckSafety();
                if (wheels
                    ? _lastWheelSampleAt > requestedAt && _lastWheelSpeedAbs is >= 0 and <= 0.02
                    : _lastCutterSampleAt > requestedAt && _lastCutterRpm is >= 0 and <= 100)
                    return;
                await Task.Delay(150, token);
            }
            throw new InvalidOperationException(wheels
                ? "Калибровка: не подтверждена остановка колёс."
                : "Калибровка: не подтверждена остановка ножей.");
        }

        async Task<IReadOnlyDictionary<string, double>> ProbeDirectCurrentAsync(string stage)
        {
            _nodesWindow.ShowStressCalibrationStage(stage + " · прямой ток, 5 с");
            _nodesWindow.BeginStressDirectMotorCurrentSampling();
            try
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                while (clock.Elapsed < TimeSpan.FromSeconds(5))
                {
                    CheckSafety();
                    await Task.Delay(150, token);
                }
            }
            finally
            {
                _nodesWindow.EndStressDirectMotorCurrentSampling();
            }
            return _nodesWindow.GetStressCalibratedDirectMotorCurrents();
        }

        try
        {
            // Capture a short baseline before sending any actuator command.
            var prepareDuration = TimeSpan.FromSeconds(Math.Min(3, Math.Max(1.5, request.Duration.TotalSeconds * 0.03)));
            var prepareEnd = startedAt + prepareDuration;
            while (DateTimeOffset.Now < prepareEnd)
            {
                CheckSafety();
                var elapsed = DateTimeOffset.Now - startedAt;
                UpdateStage(elapsed);
                _nodesWindow.UpdateStressProgress(elapsed, request.Duration, 0, 0, "PREPARE · baseline telemetry");
                await Task.Delay(500, token);
            }

            // The verified PDT commands operate all four wheels / both cutters as groups.
            // The BMS delta belongs ONLY to the corresponding group, never one motor.
            var idleSigned = await AverageFreshBmsAsync("Покой BMS");
            currentCalibration.SetIdle(idleSigned);
            _nodesWindow.RecordStressCommand("CURRENT CAL BASELINE",
                $"signed BMS {idleSigned:+0.000;-0.000;0.000} A · motors OFF", 0);

            if (request.Wheels && !_nodesWindow.IsStressActuatorGroupSuppressed("WHEEL"))
            {
                var maxSpeed = request.MaximumWheelPercent / 100d * 1.2;
                CheckSafety();
                await TrySetWheelsAsync(request.MaximumWheelPercent);
                var directWheelsAvailable = false;
                if (wheelsRunning && !_nodesWindow.IsStressActuatorGroupSuppressed("WHEEL"))
                {
                    var direct = await ProbeDirectCurrentAsync("Колёса");
                    var rawWheelsAvailable = currentCalibration.SelectWheelRawSources(direct);
                    double? left = direct.TryGetValue("wheel_left", out var leftAmps) ? leftAmps : null;
                    double? right = direct.TryGetValue("wheel_right", out var rightAmps) ? rightAmps : null;
                    directWheelsAvailable = rawWheelsAvailable ||
                        (left.HasValue && right.HasValue &&
                         !new[] { "lf", "rf", "lb", "rb" }.Any(key => direct.ContainsKey("raw_" + key)));
                    if (directWheelsAvailable)
                        currentCalibration.AddWheelGroup(Math.Abs(currentWheelPercent) / 100d * 1.2,
                            null, left, right);
                    _nodesWindow.RecordStressCommand("CURRENT PROBE WHEELS",
                        $"L/R direct A: {left?.ToString("0.000") ?? "N/A"}/{right?.ToString("0.000") ?? "N/A"} · " +
                        $"RAW: {string.Join(", ", direct.Where(p => p.Key.StartsWith("raw_")).Select(p => $"{p.Key}={p.Value:0.000}"))} · skip BMS={directWheelsAvailable}",
                        CalculateLoad());
                }
                await TrySetWheelsAsync(0);
                await ConfirmCalibrationStopAsync(true, DateTimeOffset.Now);
                var wheelSpeeds = new[] { 0.30, 0.60, 0.90, maxSpeed }
                    .Where(speed => speed <= maxSpeed + 0.001)
                    .Distinct()
                    .OrderBy(speed => speed);
                foreach (var speed in wheelSpeeds)
                {
                    if (directWheelsAvailable) break;
                    CheckSafety();
                    _nodesWindow.ShowStressCalibrationStage($"Колёсная группа · {speed:0.00} м/с");
                    await TrySetWheelsAsync(speed / 1.2 * 100);
                    if (!wheelsRunning || _nodesWindow.IsStressActuatorGroupSuppressed("WHEEL")) break;
                    var observedCommandSpeed = Math.Abs(currentWheelPercent) / 100d * 1.2;
                    var signedCurrent = await AverageFreshBmsAsync(
                        $"Колёса {observedCommandSpeed:0.00} м/с", afterMotorStart: true);
                    var directWheelCurrents = _nodesWindow.GetStressCalibratedDirectMotorCurrents();
                    double? directLeft = directWheelCurrents.TryGetValue("wheel_left", out var leftSideAmps)
                        ? leftSideAmps : null;
                    double? directRight = directWheelCurrents.TryGetValue("wheel_right", out var rightSideAmps)
                        ? rightSideAmps : null;
                    currentCalibration.AddWheelGroup(observedCommandSpeed, signedCurrent,
                        directLeft, directRight);
                    _nodesWindow.RecordStressCommand("CURRENT CAL WHEELS",
                        $"speed {observedCommandSpeed:0.00} m/s · 3 s settling + 10 s average · " +
                        $"direct side A L/R {(directLeft is { } dl ? (-Math.Abs(dl)).ToString("0.000", CultureInfo.InvariantCulture) : "N/A")}/" +
                        $"{(directRight is { } dr ? (-Math.Abs(dr)).ToString("0.000", CultureInfo.InvariantCulture) : "N/A")} · " +
                        $"BMS fallback group {-currentCalibration.WheelBmsGroupAmps(observedCommandSpeed)!.Value:0.000} A", CalculateLoad());
                    await TrySetWheelsAsync(0);
                    await ConfirmCalibrationStopAsync(true, DateTimeOffset.Now);
                }
                await TrySetWheelsAsync(0);
            }
            if (request.CuttingMotors && !_nodesWindow.IsStressActuatorGroupSuppressed("CUTTING"))
            {
                CheckSafety();
                _nodesWindow.ShowStressCalibrationStage("Ножи · групповое потребление");
                await TrySetCuttersAsync(true);
                if (cuttersRunning && !_nodesWindow.IsStressActuatorGroupSuppressed("CUTTING"))
                {
                    var directKnifeCurrents = await ProbeDirectCurrentAsync("Ножи");
                    if (!directKnifeCurrents.ContainsKey("knife_left") && directKnifeCurrents.ContainsKey("raw_knife_left"))
                        currentCalibration.SelectRawSource("knife_l");
                    if (!directKnifeCurrents.ContainsKey("knife_right") && directKnifeCurrents.ContainsKey("raw_knife_right"))
                        currentCalibration.SelectRawSource("knife_r");
                    double? directLeft = directKnifeCurrents.TryGetValue("knife_left", out var leftKnifeAmps)
                        ? leftKnifeAmps : null;
                    double? directRight = directKnifeCurrents.TryGetValue("knife_right", out var rightKnifeAmps)
                        ? rightKnifeAmps : null;
                    var leftAvailable = directLeft.HasValue || directKnifeCurrents.ContainsKey("raw_knife_left");
                    var rightAvailable = directRight.HasValue || directKnifeCurrents.ContainsKey("raw_knife_right");
                    double? signedCurrent = leftAvailable && rightAvailable ? null
                        : await AverageFreshBmsAsync("Оба ножа · BMS", afterMotorStart: true);
                    currentCalibration.SetCuttingGroup(signedCurrent, directLeft, directRight);
                    _nodesWindow.RecordStressCommand("CURRENT CAL CUTTING",
                        $"both cutters · direct probe 5 s · direct A L/R " +
                        $"{(directLeft is { } dl ? (-Math.Abs(dl)).ToString("0.000", CultureInfo.InvariantCulture) : "N/A")}/" +
                        $"{(directRight is { } dr ? (-Math.Abs(dr)).ToString("0.000", CultureInfo.InvariantCulture) : "N/A")} · " +
                        $"RAW L/R: {string.Join(", ", directKnifeCurrents.Where(p => p.Key.StartsWith("raw_")).Select(p => $"{p.Key}={p.Value:0.000}"))} · " +
                        $"BMS fallback group {(-currentCalibration.CuttingBmsGroupAmps)?.ToString("0.000") ?? "not needed"} A", CalculateLoad());
                }
                await TrySetCuttersAsync(false);
                await ConfirmCalibrationStopAsync(false, DateTimeOffset.Now);
            }
            if (request.Lift && !_nodesWindow.IsStressActuatorGroupSuppressed("LIFT"))
            {
                CheckSafety();
                if (_lastLiftHeightMm is not { } startHeight ||
                    _lastLiftHeightAt is not { } heightAt ||
                    DateTimeOffset.Now - heightAt > TimeSpan.FromSeconds(3) ||
                    startHeight < _liftMinimum - 1 || startHeight > _liftMaximum + 1)
                    throw new InvalidOperationException("Калибровка подъёма: нет свежего положения в рабочем диапазоне.");
                var target = Math.Clamp((int)Math.Round(startHeight +
                    (startHeight < (_liftMinimum + _liftMaximum) / 2d ? 20 : -20)),
                    _liftMinimum, _liftMaximum);
                _nodesWindow.ShowStressCalibrationStage("Подъём · проверка тока в движении");
                var commandAt = DateTimeOffset.Now;
                var lastBmsAt = commandAt;
                var bmsSamples = new List<double>();
                var hasDirect = false;
                var hasRaw = false;
                var reached = false;
                await _robot.SetLiftHeightAsync(target);
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var bestDistance = Math.Abs(startHeight - target);
                var lastProgress = TimeSpan.MinValue;
                var lastPositionSample = commandAt;
                var stableSamples = 0;
                var extendedWaitLogged = false;
                var stopReason = "достигнут предельный срок 14 с";
                while (clock.Elapsed < TimeSpan.FromSeconds(14))
                {
                    CheckSafety();
                    var elapsed = clock.Elapsed;
                    var positionAge = DateTimeOffset.Now - (_lastLiftHeightAt ?? commandAt);
                    if (_lastLiftHeightAt is { } positionAt && positionAt > lastPositionSample &&
                        positionAge <= TimeSpan.FromSeconds(2) && _lastLiftHeightMm is { } height)
                    {
                        lastPositionSample = positionAt;
                        var distance = Math.Abs(height - target);
                        if (bestDistance - distance >= 0.25)
                        {
                            bestDistance = distance;
                            lastProgress = elapsed;
                        }
                        stableSamples = distance <= 1 && Math.Abs(_lastLiftSpeedMmPerSecond) <= 0.8
                            ? stableSamples + 1 : 0;
                        reached = stableSamples >= 2;
                    }
                    if (reached) break;
                    if (elapsed >= TimeSpan.FromSeconds(8))
                    {
                        if (positionAge > TimeSpan.FromSeconds(2) ||
                            lastProgress == TimeSpan.MinValue || elapsed - lastProgress > TimeSpan.FromSeconds(2))
                        {
                            stopReason = positionAge > TimeSpan.FromSeconds(2)
                                ? "нет свежего положения" : "нет подтверждённого продвижения к цели";
                            break;
                        }
                        if (!extendedWaitLogged)
                        {
                            extendedWaitLogged = true;
                            _nodesWindow.RecordStressCommand("CURRENT CAL LIFT WAIT",
                                $"Цель {target} мм · факт {_lastLiftHeightMm:0.0} мм · движение подтверждено", 0);
                        }
                    }
                    if (_stressLiftDirect is { } direct && direct.At > commandAt &&
                        Math.Abs(direct.Amps) > 0.05 && !reached)
                        hasDirect = true;
                    if (_stressLiftRaw is { } raw && raw.At > commandAt && raw.Raw > 0.05 && !reached)
                        hasRaw = true;
                    if (_lastLiftHeightAt is { } motionAt && motionAt > commandAt &&
                        DateTimeOffset.Now - motionAt < TimeSpan.FromSeconds(1) &&
                        Math.Abs(_lastLiftSpeedMmPerSecond) >= 0.2 &&
                        _lastBmsCurrentSampleAt is { } sampleAt && sampleAt > lastBmsAt &&
                        _lastBmsCurrent is { } amps && double.IsFinite(amps) && amps <= 0.1)
                    {
                        lastBmsAt = sampleAt;
                        bmsSamples.Add(amps);
                    }
                    await Task.Delay(100, token);
                }
                if (!reached)
                {
                    var sampleAge = _lastLiftHeightAt is { } lastRx
                        ? (DateTimeOffset.Now - lastRx).TotalSeconds.ToString("0.0") + " с" : "нет данных";
                    throw new InvalidOperationException(
                        $"Калибровка подъёма: {stopReason}; цель {target} мм, " +
                        $"факт {_lastLiftHeightMm:0.0} мм, скорость {_lastLiftSpeedMmPerSecond:+0.0;-0.0;0.0} мм/с, " +
                        $"возраст RX {sampleAge}, ожидание {clock.Elapsed.TotalSeconds:0.0} с.");
                }
                if (!hasDirect && !hasRaw && bmsSamples.Count >= 2)
                    currentCalibration.SetLiftBmsSample(bmsSamples.Average());
                if (!hasDirect && hasRaw) currentCalibration.SelectRawSource("lift");
                _nodesWindow.RecordStressCommand("CURRENT CAL LIFT",
                    hasDirect ? "прямой ток" : hasRaw ? "RAW · оценка BMS не требуется" :
                    bmsSamples.Count >= 2 ? "оценка BMS в движении" : "нет данных", 0);
            }
            currentCalibration.SetStatus(currentCalibration.HasSamples
                ? "ОЦЕНКА BMS: колёсная и ножевая группы · пауза 3 с, среднее 10 с"
                : "Недостаточно замеров для оценки групповых токов");
            _nodesWindow.RecordStressCommand("CURRENT CAL COMPLETE", currentCalibration.Status, 0);
            wheelsRunning = false;
            cuttersRunning = false;
            currentWheelPercent = 0;
            currentWheelDirection = 0;
            currentCutterPercent = 0;
            startedAt = DateTimeOffset.Now;
            _nodesWindow.MarkStressMainLoadStarted();

            // No early shared "StartDischargeLoad": each group is commanded independently,
            // so a recoverable group fault cannot abort an otherwise healthy workshop session.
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
                    $"{stage.Stage} · phase {phaseIndex + 1}");

                // One bounded command window per phase; no hidden randomized peak loop.
                if (elapsed.TotalSeconds >= phaseIndex * 7 || phaseIndex == 0)
                {
                    var plan = LubaLinkInspector.Services.BenchStressPlanner.At(elapsed, request.Duration, phaseIndex,
                        request.MaximumWheelPercent, request.Wheels, request.CuttingMotors, request.Lift,
                        request.PeakLoadEnabled);
                    if (request.Wheels)
                    {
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
                            $"target {target} mm · workshop {plan.Stage}", CalculateLoad(), liftTarget: target);
                    }
                    phaseIndex++;
                }
                await Task.Delay(500, token);
            }
            if (!await SafeStopStressActuatorsAsync())
                throw new InvalidOperationException("ОСТАНОВКА НЕ ПОДТВЕРЖДЕНА — нажмите физический STOP.");
            _nodesWindow.UpdateStressStageProgress(request.Duration, request.Duration, "COMPLETE", 6, "—");
            await _nodesWindow.CompleteStressTestAsync(false, "Заданная длительность завершена.");
        }
        catch (OperationCanceledException)
        {
            var safetyFault = _nodesWindow.GetStressSafetyFault();
            var stopped = await SafeStopStressActuatorsAsync();
            await _nodesWindow.CompleteStressTestAsync(true, safetyFault is null
                ? stopped ? "Тест остановлен вручную." : "ОСТАНОВКА НЕ ПОДТВЕРЖДЕНА — нажмите физический STOP."
                : $"Safety fail-stop: {safetyFault}");
        }
        catch (Exception error)
        {
            _nodesWindow.RecordStressAnomaly("stress-abort", "SAFETY", error.Message, "CRITICAL");
            var stopped = await SafeStopStressActuatorsAsync();
            await _nodesWindow.CompleteStressTestAsync(true, $"Safety fail-stop: {error.Message}" +
                (stopped ? "" : " · ОСТАНОВКА НЕ ПОДТВЕРЖДЕНА — нажмите физический STOP."));
        }
        finally
        {
            _stressTestCancellation?.Dispose();
            _stressTestCancellation = null;
            _stressStopTask = null;
            _chargingSessions.ObservationEnabled = true;
            _nodesWindow.SetChargingSuppressed(false);
            UpdateHighSpeedTelemetryMode();
        }
    }

    private async Task StopStressTestAsync()
    {
        _stressTestCancellation?.Cancel();
        if (_stressTestCancellation is null && _stressStopTask?.IsCompleted == true)
            _stressStopTask = null;
        await SafeStopStressActuatorsAsync();
    }

    private void EnsureStressStopConfirmed()
    {
        if (_stressStopUnconfirmed)
            throw new InvalidOperationException("ОСТАНОВКА НЕ ПОДТВЕРЖДЕНА — нажмите физический STOP.");
    }

    private Task<bool> SafeStopStressActuatorsAsync() =>
        _stressStopTask ??= VerifyStressStopAsync();

    private async Task<bool> VerifyStressStopAsync()
    {
        _stressStopUnconfirmed = true;
        var deadline = System.Diagnostics.Stopwatch.StartNew();
        var requestedAt = DateTimeOffset.Now;
        var sent = false;
        StatusText.Text = "ОСТАНОВКА НЕ ПОДТВЕРЖДЕНА — нажмите физический STOP.";
        do
        {
            if (_robot.IsConnected)
            {
                if (!sent)
                {
                    requestedAt = DateTimeOffset.Now;
                    var wheels = false;
                    var cutters = false;
                    try { await _robot.StopWheelMotorsImmediatelyAsync(); wheels = true; } catch { }
                    try { await _robot.StopCuttingMotorsImmediatelyAsync(); cutters = true; } catch { }
                    if (_lastLiftHeightMm is { } holdHeight && _lastLiftHeightAt is { } liftAt &&
                        DateTimeOffset.Now - liftAt <= TimeSpan.FromSeconds(2))
                        try { await _robot.SetLiftHeightAsync((int)Math.Round(holdHeight, MidpointRounding.AwayFromZero)); } catch { }
                    sent = wheels && cutters;
                }
                var now = DateTimeOffset.Now;
                if (sent && _completeWheelStopEvidenceAt is { } wheelAt && wheelAt > requestedAt &&
                    now - wheelAt <= TimeSpan.FromSeconds(3) &&
                    _completeCutterStopEvidenceAt is { } cutterAt && cutterAt > requestedAt &&
                    now - cutterAt <= TimeSpan.FromSeconds(3) &&
                    _lastLiftHeightAt is { } liftEvidence && liftEvidence > requestedAt &&
                    now - liftEvidence <= TimeSpan.FromSeconds(3) && Math.Abs(_lastLiftSpeedMmPerSecond) <= 0.8)
                {
                    _stressStopUnconfirmed = false;
                    break;
                }
            }
            else
            {
                sent = false;
                if (!_isShuttingDown && !_reconnectInProgress)
                    BeginAutomaticReconnect(true, "Восстановление связи для подтверждения STOP");
            }
            if (_isShuttingDown) break;
            await Task.Delay(250);
        }
        while (deadline.Elapsed < TimeSpan.FromSeconds(30));
        if (!_stressStopUnconfirmed)
        {
            _wheelsStartedByApp = false;
            _cuttersStartedByApp = false;
            _nodesWindow.SetWheelRunState(false, "STRESS · wheels stopped");
            _nodesWindow.SetCuttingRunState(false, "STRESS · cutters stopped");
        }
        else
        {
            if (_reconnectInProgress) _reconnectCancellation?.Cancel();
            StatusText.Text = "ОСТАНОВКА НЕ ПОДТВЕРЖДЕНА — нажмите физический STOP.";
            _nodesWindow.SetWheelRunState(true, StatusText.Text, true);
            _nodesWindow.SetCuttingRunState(true, StatusText.Text, true);
        }
        UpdateHighSpeedTelemetryMode();
        return !_stressStopUnconfirmed;
    }

    private async Task StartComplexScenarioAsync(ComplexScenarioRequest request)
    {
        EnsureStressStopConfirmed();
        if (_complexScenarioCancellation is not null)
            throw new InvalidOperationException("Другой комплексный сценарий уже выполняется.");
        if (!_robot.IsConnected)
            throw new InvalidOperationException("Сначала подключитесь к роботу.");
        var motorScenario = request.Kind is ComplexScenarioKind.CuttingStartStop or
            ComplexScenarioKind.WheelDynamics or ComplexScenarioKind.PowerStability or ComplexScenarioKind.LiftCycle;
        if (motorScenario)
        {
            if (_cuttersStartedByApp || _wheelsStartedByApp)
                throw new InvalidOperationException("Сначала остановите ранее запущенные моторы.");
            // Do not reject every complex test merely because the background BMS poll was
            // delayed. Wake PDT and explicitly obtain a fresh safety sample first.
            try
            {
                _highSpeedTelemetry = true;
                await _robot.EnterServiceModeAsync();
                await _robot.RequestDiagnosticAsync(SafeDiagnosticCommand.Battery);
                await Task.Delay(650);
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
        _parkingScenarioPolling = request.Kind == ComplexScenarioKind.ParkingCharge;
        UpdateHighSpeedTelemetryMode();
        var verdict = "PASS";
        var conclusion = "Автоматический алгоритм выполнен полностью; незавершённых этапов нет.";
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
                    var parkingTargetsMet = await RunParkingComplexScenarioAsync(request, steps.Count, token);
                    verdict = parkingTargetsMet ? "PASS" : "INCONCLUSIVE";
                    conclusion = parkingTargetsMet
                        ? "Все циклы: док → OEM выезд → PARK → повторный док и устойчивая зарядка. Измеренные пороги выезда выполнены."
                        : "OEM парковка завершена, но измеренная дистанция или скорость выезда не соответствовала выбранному контролю. См. этапы и RX.";
                    break;
                case ComplexScenarioKind.PowerStability:
                    await RunPowerComplexScenarioAsync(steps.Count, token);
                    break;
                case ComplexScenarioKind.PositionRecovery:
                    conclusion = await RunPositionComplexScenarioAsync(request, steps.Count, token);
                    break;
                case ComplexScenarioKind.ControllerStability:
                    await RunControllerComplexScenarioAsync(steps.Count, token);
                    conclusion = "Проведён непрерывный высокочастотный опрос контроллеров. Пропуски телеметрии и ответы модулей сохранены в протоколе.";
                    break;
                case ComplexScenarioKind.LiftCycle:
                    await RunLiftCycleComplexScenarioAsync(request, steps.Count, token);
                    conclusion = $"Выполнен циклический прогон подъёма {request.LiftMinimum}–{request.LiftMaximum} мм: " +
                                 $"{request.LiftCycles} циклов, шаг {request.LiftStep} мм. Положение, время движения, питание и расчётная нагрузка сохранены на общей шкале.";
                    break;
            }
        }
        catch (OperationCanceledException)
        {
            verdict = "ОТМЕНЁН";
            conclusion = request.Kind == ComplexScenarioKind.ParkingCharge
                ? "Мониторинг PARK отменён. Штатное OEM-движение может продолжаться автономно: проверьте робот и остановите его штатными средствами при необходимости."
                : "Сценарий остановлен оператором. Сервисные моторные команды остановлены.";
        }
        catch (ParkingPreflightException error)
        {
            verdict = "INCONCLUSIVE";
            conclusion = $"Парковка не запущена: {error.Message}";
            _nodesWindow.AddComplexScenarioEvent(conclusion);
            CaptureUiMarker("PARK · INCONCLUSIVE PRECHECK", error.Message);
        }
        catch (Exception error)
        {
            verdict = "FAIL";
            conclusion = $"Сценарий прерван на активном этапе: {error.Message}";
            _nodesWindow.AddComplexScenarioEvent(conclusion);
            CaptureUiMarker("PARK / COMPLEX · FAILURE", error.Message);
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
            _parkingScenarioPolling = false;
            if (request.Kind == ComplexScenarioKind.ParkingCharge)
                _robot.FinishParkingNavigation();
            UpdateHighSpeedTelemetryMode();
            await _nodesWindow.CompleteComplexScenarioAsync(verdict, conclusion);
        }
    }

    private static IReadOnlyList<string> ComplexScenarioSteps(ComplexScenarioRequest request)
    {
        if (request.Kind == ComplexScenarioKind.LiftCycle)
        {
            var liftSteps = new List<string> { "Фоновая телеметрия подъёмного механизма" };
            for (var cycle = 1; cycle <= request.LiftCycles; cycle++)
            {
                liftSteps.Add($"Цикл {cycle}: опускание {request.LiftMaximum} → {request.LiftMinimum} мм");
                liftSteps.Add($"Цикл {cycle}: подъём {request.LiftMinimum} → {request.LiftMaximum} мм");
            }
            liftSteps.Add("Финальная стабилизация и контроль положения");
            return liftSteps;
        }
        return request.Kind switch
        {
        ComplexScenarioKind.CuttingStartStop =>
        ["Фоновая телеметрия", "Первый пуск и разгон", "Установившиеся обороты", "Остановка и выбег", "Повторный пуск", "Финальное восстановление"],
        ComplexScenarioKind.WheelDynamics =>
        ["Фоновая телеметрия", "Малая скорость вперёд", "Средняя скорость вперёд", "Максимальная тестовая скорость", "Остановка", "Реверс", "Финальное восстановление"],
        ComplexScenarioKind.ParkingCharge => BuildParkingSteps(request),
        ComplexScenarioKind.PowerStability =>
        ["Фоновая телеметрия", "Нагрузка колёс", "Восстановление", "Нагрузка ножей", "Восстановление", "Совместная нагрузка", "Финальное восстановление"],
        ComplexScenarioKind.PositionRecovery =>
        ["Исходное состояние RTK / VIO / LiDAR", "Безопасная привязка тестовой RTK", "Получение RTK FIX", "Стабильность FIX и VIO", "Проверка LiDAR", "Возврат LoRa клиента"],
        _ => ["Базовый интервал", "Высокочастотный опрос", "Контроль пропусков", "Повторный опрос", "Итоговая стабилизация"]
        };
    }

    private static IReadOnlyList<string> BuildParkingSteps(ComplexScenarioRequest request)
    {
        var steps = new List<string>(request.ParkingCycles * 7);
        for (var cycle = 1; cycle <= request.ParkingCycles; cycle++)
        {
            if (request.ParkingStartPosition == ParkingStartPosition.Docked)
            {
                steps.Add($"Цикл {cycle}: исходный подтверждённый док / зарядка");
                steps.Add($"Цикл {cycle}: сервисная команда выезда со станции");
                steps.Add($"Цикл {cycle}: подтверждение выезда и снятия charging state");
            }
            else
            {
                steps.Add($"Цикл {cycle}: исходное положение перед станцией");
                steps.Add($"Цикл {cycle}: очистка состояния робота перед PARK");
            }
            steps.Add($"Цикл {cycle}: автоматическая команда возврата на станцию");
            steps.Add($"Цикл {cycle}: подтверждение возвратного движения");
            steps.Add($"Цикл {cycle}: контакт со станцией");
            steps.Add($"Цикл {cycle}: стабильная зарядка {request.ParkingChargeStabilitySeconds} с");
        }
        return steps;
    }

    private async Task RunLiftCycleComplexScenarioAsync(ComplexScenarioRequest request, int count,
        CancellationToken token)
    {
        await RunComplexStageAsync(0, count, "Снимаю исходное положение, ток BMS и температуру", 3, token);

        // Establish a deterministic starting point before the first cycle.
        // The configured pause is intentionally applied after the maximum height
        // is physically confirmed, not before the test starts.
        _nodesWindow.UpdateComplexScenarioStep(0, "ВЫПОЛНЯЕТСЯ",
            $"Начальный подъём к максимуму {request.LiftMaximum} мм · ожидаю подтверждение", 10);
        await _robot.SetLiftHeightAsync(request.LiftMaximum);
        await WaitForLiftTargetAsync(0, count, 0, "начальный подъём", request.LiftMaximum, 0, 1, token);
        if (request.LiftPauseSeconds > 0)
            await Task.Delay(TimeSpan.FromSeconds(request.LiftPauseSeconds), token);
        _nodesWindow.UpdateComplexScenarioStep(0, "PASS",
            $"Начальная максимальная точка {request.LiftMaximum} мм подтверждена · пауза выдержана", 100);

        var index = 1;
        for (var cycle = 1; cycle <= request.LiftCycles; cycle++)
        {
            await RunLiftSweepStageAsync(index++, count, cycle, request.LiftMaximum, request.LiftMinimum,
                request.LiftStep, request.LiftPauseSeconds, token);
            await RunLiftSweepStageAsync(index++, count, cycle, request.LiftMinimum, request.LiftMaximum,
                request.LiftStep, request.LiftPauseSeconds, token);
        }
        _nodesWindow.UpdateComplexScenarioStep(index, "ВЫПОЛНЯЕТСЯ",
            $"Финальная команда {request.LiftMinimum} мм · ожидаю фактическую стабилизацию", index * 100d / count);
        try
        {
            await _robot.SetLiftHeightAsync(request.LiftMinimum);
            await WaitForLiftTargetAsync(index, count, request.LiftCycles, "финальная стабилизация",
                request.LiftMinimum, 0, 1, token);
            _nodesWindow.UpdateComplexScenarioStep(index, "PASS",
                $"Финальное положение {request.LiftMinimum} мм подтверждено фактической телеметрией", 100);
        }
        catch
        {
            _nodesWindow.UpdateComplexScenarioStep(index, token.IsCancellationRequested ? "ОТМЕНЁН" : "FAIL",
                $"Финальное положение {request.LiftMinimum} мм не подтверждено", index * 100d / count);
            throw;
        }
    }

    private async Task RunLiftSweepStageAsync(int index, int count, int cycle, int from, int to, int step,
        int pauseSeconds, CancellationToken token)
    {
        var direction = to > from ? "подъём" : "опускание";
        var heights = BuildLiftHeights(from, to, step).ToArray();
        _nodesWindow.UpdateComplexScenarioStep(index, "ВЫПОЛНЯЕТСЯ",
            $"Цикл {cycle}: {direction} {from} → {to} мм", index * 100d / count);
        try
        {
            for (var point = 0; point < heights.Length; point++)
            {
                token.ThrowIfCancellationRequested();
                var height = heights[point];
                await _robot.SetLiftHeightAsync(height);
                _nodesWindow.UpdateComplexScenarioStep(index, "ВЫПОЛНЯЕТСЯ",
                    $"Цикл {cycle}: {direction} · команда {height} мм · ожидаю фактическое положение · точка {point + 1}/{heights.Length}",
                    (index + (point + 1d) / heights.Length) * 100d / count);
                await WaitForLiftTargetAsync(index, count, cycle, direction, height, point, heights.Length, token);
                if (pauseSeconds > 0) await Task.Delay(TimeSpan.FromSeconds(pauseSeconds), token);
            }
            _nodesWindow.UpdateComplexScenarioStep(index, "PASS",
                $"Цикл {cycle}: {direction} завершено · достигнута команда {to} мм", (index + 1d) * 100d / count);
        }
        catch
        {
            _nodesWindow.UpdateComplexScenarioStep(index, token.IsCancellationRequested ? "ОТМЕНЁН" : "FAIL",
                $"Цикл {cycle}: {direction} прервано", index * 100d / count);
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
            _nodesWindow.UpdateComplexScenarioStep(index, "ВЫПОЛНЯЕТСЯ",
                $"Цикл {cycle}: {direction} · задано {target} мм · фактически " +
                $"{(actual is null ? "нет данных" : actual.Value.ToString("0.0") + " мм")} · " +
                $"скорость {_lastLiftSpeedMmPerSecond:0.0} мм/с · подтверждение {stableSamples}/3",
                (index + (point + Math.Min(1d, (DateTimeOffset.Now - started).TotalSeconds / 60d)) /
                    Math.Max(1, pointCount)) * 100d / count);
            if (stableSamples >= 3) return;
            await Task.Delay(250, token);
        }
        throw new TimeoutException($"Подъёмный механизм не подтвердил {target} мм: фактически " +
                                   $"{(_lastLiftHeightMm is null ? "нет данных" : _lastLiftHeightMm.Value.ToString("0.0") + " мм")}.");
    }

    private async Task RunCuttingComplexScenarioAsync(int count, CancellationToken token)
    {
        await RunComplexStageAsync(0, count, "Снимаю фоновые значения BMS и моторов", 4, token);
        await RunComplexStageAsync(1, count, "Команда запуска ножей и измерение пускового процесса", 7, token,
            async () =>
            {
                await _robot.StartCuttingMotorTestAsync();
                _cuttersStartedByApp = true;
                _nodesWindow.SetCuttingRunState(true, "Комплексный тест · первый пуск");
            });
        await RunComplexStageAsync(2, count, "Измеряю стабильность оборотов и нагрузки", 8, token);
        await RunComplexStageAsync(3, count, "Команда остановки и измерение выбега", 6, token,
            async () =>
            {
                await _robot.StopCuttingMotorsImmediatelyAsync();
                _cuttersStartedByApp = false;
            });
        await RunComplexStageAsync(4, count, "Повторный пуск для сравнения", 8, token,
            async () =>
            {
                await _robot.StartCuttingMotorTestAsync();
                _cuttersStartedByApp = true;
            });
        await RunComplexStageAsync(5, count, "Останавливаю ножи и фиксирую восстановление питания", 7, token,
            async () =>
            {
                await _robot.StopCuttingMotorsImmediatelyAsync();
                _cuttersStartedByApp = false;
            });
    }

    private async Task RunWheelComplexScenarioAsync(int count, CancellationToken token)
    {
        await RunComplexStageAsync(0, count, "Снимаю фоновые значения BMS и четырёх приводов", 4, token);
        await RunComplexStageAsync(1, count, "Пуск вперёд · скорость 0.3", 6, token,
            async () => { await _robot.StartWheelMotorTestAsync(0.3); _wheelsStartedByApp = true; });
        await RunComplexStageAsync(2, count, "Ступень скорости 0.6", 6, token,
            () => _robot.UpdateWheelMotorTestSpeedAsync(0.6));
        await RunComplexStageAsync(3, count, "Ступень скорости 1.0", 6, token,
            () => _robot.UpdateWheelMotorTestSpeedAsync(1.0));
        await RunComplexStageAsync(4, count, "Остановка и оценка реакции", 5, token,
            async () => { await _robot.StopWheelMotorsImmediatelyAsync(); _wheelsStartedByApp = false; });
        await RunComplexStageAsync(5, count, "Реверс · скорость 0.5", 7, token,
            async () => { await _robot.StartWheelMotorTestAsync(-0.5); _wheelsStartedByApp = true; });
        await RunComplexStageAsync(6, count, "Финальная остановка и восстановление", 6, token,
            async () => { await _robot.StopWheelMotorsImmediatelyAsync(); _wheelsStartedByApp = false; });
    }

    private async Task RunPowerComplexScenarioAsync(int count, CancellationToken token)
    {
        await RunComplexStageAsync(0, count, "Фоновое напряжение и потребление", 5, token);
        await RunComplexStageAsync(1, count, "Колёсная нагрузка 0.6", 9, token,
            async () => { await _robot.StartWheelMotorTestAsync(0.6); _wheelsStartedByApp = true; });
        await RunComplexStageAsync(2, count, "Остановка колёс и восстановление напряжения", 5, token,
            async () => { await _robot.StopWheelMotorsImmediatelyAsync(); _wheelsStartedByApp = false; });
        await RunComplexStageAsync(3, count, "Нагрузка режущих моторов", 9, token,
            async () => { await _robot.StartCuttingMotorTestAsync(); _cuttersStartedByApp = true; });
        await RunComplexStageAsync(4, count, "Остановка ножей и восстановление", 5, token,
            async () => { await _robot.StopCuttingMotorsImmediatelyAsync(); _cuttersStartedByApp = false; });
        await RunComplexStageAsync(5, count, "Совместная нагрузка колёс и ножей", 12, token,
            async () =>
            {
                await _robot.StartDischargeLoadAsync(new DischargeLoadOptions(true, true, false, 0.6));
                _wheelsStartedByApp = true;
                _cuttersStartedByApp = true;
            });
        await RunComplexStageAsync(6, count, "Остановка всех нагрузок и финальное восстановление", 8, token,
            SafeStopComplexActuatorsAsync);
    }

    private async Task<ParkingStartPosition> DetectParkingStartPositionAsync(CancellationToken token)
    {
        var deadline = DateTimeOffset.Now.AddSeconds(8);
        var nextProbe = DateTimeOffset.MinValue;
        while (DateTimeOffset.Now < deadline)
        {
            token.ThrowIfCancellationRequested();
            if (!_robot.IsConnected)
                throw new ParkingPreflightException("BLE отключён перед автоматическим определением положения робота.");

            var dockSource = FreshDockEvidenceSource();
            if (dockSource is not null)
            {
                _nodesWindow.AddComplexScenarioEvent(
                    $"Автоопределение старта: робот на станции · {dockSource}");
                return ParkingStartPosition.Docked;
            }

            if (_lastBmsSampleAt is { } bmsAt &&
                DateTimeOffset.Now - bmsAt <= TimeSpan.FromSeconds(12) &&
                _lastBmsChargeState is 0)
            {
                _nodesWindow.AddComplexScenarioEvent(
                    "Автоопределение старта: bat_charge_state = 0 · робот вне станции");
                return ParkingStartPosition.OutsideStation;
            }

            // Fresh telemetry without an explicit bat_charge_state is not enough to
            // decide that PARK may be sent. Keep probing instead of guessing.

            if (DateTimeOffset.Now >= nextProbe)
            {
                nextProbe = DateTimeOffset.Now.AddSeconds(2);
                await _robot.RequestSystemSnapshotAsync();
                await _robot.RequestAutomaticBmsPollAsync(token);
            }
            await Task.Delay(250, token);
        }

        _nodesWindow.AddComplexScenarioEvent(
            $"Автоопределение старта: bat_charge_state не подтверждён " +
            $"(значение={_lastBmsChargeState?.ToString() ?? "нет данных"}); парковка заблокирована");
        throw new ParkingPreflightException(
            $"Нельзя определить положение по bat_charge_state: " +
            $"{_lastBmsChargeState?.ToString() ?? "нет данных"}. " +
            "Ожидалось 1/2 для станции или 0 для внешнего положения.");
    }

    private async Task ConfirmInitialParkingDockAsync(int index, int count, int cycle,
        CancellationToken token)
    {
        var started = DateTimeOffset.Now;
        var deadline = started.AddSeconds(45);
        var nextProbe = started;
        var details = $"Цикл {cycle}: проверка исходного дока/зарядки (DeviceWorkState 15 / BMS)";
        _nodesWindow.UpdateComplexScenarioStep(index, "ВЫПОЛНЯЕТСЯ", details, index * 100d / count);
        CaptureUiMarker("PARK · DOCK PRECHECK", $"cycle={cycle}; status={_lastRobotSystemStatus}; " +
            $"stateRx={_lastSystemStatusAt:O}; bmsRx={_lastBmsSampleAt:O}");
        while (DateTimeOffset.Now < deadline)
        {
            token.ThrowIfCancellationRequested();
            if (!_robot.IsConnected)
                throw new ParkingPreflightException("BLE отключён перед началом парковочного теста.");
            var source = FreshDockEvidenceSource();
            if (source is not null)
            {
                var message = $"Цикл {cycle}: док подтверждён по {source}";
                _nodesWindow.UpdateComplexScenarioStep(index, "PASS", message, (index + 1d) * 100d / count);
                CaptureUiMarker("PARK · DOCK CONFIRMED", message);
                _nodesWindow.AddComplexScenarioEvent(message);
                return;
            }
            if (DateTimeOffset.Now >= nextProbe)
            {
                nextProbe = DateTimeOffset.Now.AddSeconds(3);
                try
                {
                    await _robot.RequestSystemSnapshotAsync();
                    await _robot.RequestAutomaticBmsPollAsync(token);
                    CaptureUiMarker("PARK · STATE + BMS POLL TX", $"cycle={cycle}");
                }
                catch (Exception error) when (error is not OperationCanceledException)
                {
                    CaptureUiMarker("PARK · STATE POLL ERROR", error.Message);
                }
            }
            await Task.Delay(350, token);
        }
        var evidence = $"status={_lastRobotSystemStatus?.ToString() ?? "NO DATA"};" +
            $" statusRx={_lastSystemStatusAt:O}; chargeState={_lastBmsChargeState};" +
            $" BMS_current={_lastBmsCurrent}; bmsRx={_lastBmsSampleAt:O}";
        _nodesWindow.UpdateComplexScenarioStep(index, "INCONCLUSIVE",
            $"Не хватает подтверждения дока; {evidence}", index * 100d / count);
        throw new ParkingPreflightException(
            $"нет свежего признака дока или зарядки за 45 с ({evidence}). " +
            "Для нулевого тока нужен свежий BMS charge_state зарядки. " +
            "Проверьте физические контакты, отчет SystemStatus/BMS и журнал RX.");
    }

    private async Task PrepareRobotForParkingReturnAsync(CancellationToken token)
    {
        var requestedAt = DateTimeOffset.Now;
        CaptureUiMarker("PARK · PRE-RETURN STATE POLL", "Запрашиваю свежий системный статус перед очисткой состояния.");
        await _robot.RequestTaskStateOnlyAsync(token);
        for (var i = 0; i < 16 && !(_lastSystemStatusAt is { } rx && rx > requestedAt); i++)
            await Task.Delay(250, token);

        if (!_robot.IsConnected)
            throw new ParkingPreflightException("BLE отключён при очистке состояния перед PARK.");
        if (_lastSystemStatusAt is not { } freshAt || freshAt <= requestedAt)
            throw new ParkingPreflightException("Нет свежего DeviceWorkState перед PARK; команда очистки не отправлена.");

        var before = _lastRobotSystemStatus;
        var wheelMoving = _lastWheelSpeedAbs is > 0.02;
        CaptureUiMarker("PARK · PRE-RETURN STATE RX",
            $"state={before}; rx={freshAt:O}; wheel={_lastWheelSpeedAbs?.ToString("0.000") ?? "NO DATA"}");

        if (!TaskEndStateVerifier.IsActiveJob(before))
        {
            CaptureUiMarker("PARK · PRE-RETURN RESET SKIPPED", $"state={before}; активное задание не обнаружено.");
            return;
        }
        if (wheelMoving)
            throw new ParkingPreflightException($"Очистка состояния заблокирована: колёса ещё движутся (speed={_lastWheelSpeedAbs:0.000}).");

        var autoMapReset = TaskEndStateVerifier.UseAutoMapReset(before);
        if (autoMapReset)
        {
            var variant = (AutoMapRunVariant)(_robot.Profile.Capabilities.Lidar ? 16 : 2);
            CaptureUiMarker("PARK · PRE-RETURN RESET TX", $"Auto Map PDT Reset; state={before}; variant={variant}");
            await _robot.ResetAutoMapRunAsync(variant, token);
        }
        else
        {
            CaptureUiMarker("PARK · PRE-RETURN RESET TX", $"NavTaskCtrl action=4; state={before}; receiver=17");
            await _robot.BeginEndTaskTestingAsync(
                directNavigationReceiver: true,
                cancellationToken: token,
                allowReadOnlyForTaskEnd: true);
        }

        var resetAt = DateTimeOffset.Now;
        for (var attempt = 0; attempt < 16; attempt++)
        {
            token.ThrowIfCancellationRequested();
            await _robot.RequestTaskStateOnlyAsync(token);
            for (var n = 0; n < 4 && !(_lastSystemStatusAt is { } rx && rx > resetAt); n++)
                await Task.Delay(200, token);
            if (_lastSystemStatusAt is { } postAt && postAt > resetAt &&
                !TaskEndStateVerifier.IsActiveJob(_lastRobotSystemStatus))
            {
                CaptureUiMarker("PARK · PRE-RETURN RESET RX",
                    $"state={_lastRobotSystemStatus}; rx={postAt:O}; старое состояние очищено.");
                return;
            }
            await Task.Delay(250, token);
        }

        throw new ParkingPreflightException(
            $"Робот не подтвердил очистку состояния перед PARK: state={_lastRobotSystemStatus?.ToString() ?? "NO DATA"}.");
    }

    private async Task<int> RunParkingFromOutsideStationAsync(
        ComplexScenarioRequest request, int index, int count, int cycle, CancellationToken token)
    {
        var stageIndex = index;
        await RunComplexStageAsync(stageIndex++, count,
            $"Цикл {cycle}: проверяю робота перед станцией", 1, token,
            () =>
            {
                if (HasDockEvidenceAfter(DateTimeOffset.UtcNow.AddSeconds(-2)))
                    throw new ParkingPreflightException(
                        "Выбрано положение «перед станцией», но робот всё ещё определяется как установленный на контактах.");
                if (!ParkingDockEvidence.ConfirmedOutside(
                        DateTimeOffset.UtcNow, _lastBmsChargeState, _lastBmsSampleAt))
                    throw new ParkingPreflightException(
                        $"PARK заблокирован: свежий bat_charge_state = 0 не подтверждён " +
                        $"(значение={_lastBmsChargeState?.ToString() ?? "нет данных"}; " +
                        $"BMS RX={_lastBmsSampleAt:O}).");
                _nodesWindow.AddComplexScenarioEvent(
                    $"{DateTimeOffset.Now:HH:mm:ss.fff} · цикл {cycle} · bat_charge_state = 0 подтверждён, старт вне станции");
                return Task.CompletedTask;
            });

        await RunComplexStageAsync(stageIndex++, count,
            $"Цикл {cycle}: очищаю состояние робота перед PARK", 1, token,
            () => PrepareRobotForParkingReturnAsync(token));

        var parkRequestedAt = DateTimeOffset.Now;
        Volatile.Write(ref _parkingReturnPending, 1);
        await RunComplexStageAsync(stageIndex++, count,
            $"Цикл {cycle}: отправляю PARK из положения перед станцией", 1, token,
            async () =>
            {
                if (!_robot.IsConnected)
                    throw new InvalidOperationException("Нет BLE-связи перед командой PARK.");
                parkRequestedAt = DateTimeOffset.Now;
                await _robot.ReturnToDockAsync();
                _nodesWindow.AddComplexScenarioEvent(
                    $"{parkRequestedAt:HH:mm:ss.fff} · цикл {cycle} · PARK TX отправлен из внешнего положения");
            });

        var movementStageIndex = stageIndex++;
        var contactStageIndex = stageIndex++;
        await WaitForParkingContactWithReparkAsync(
            cycle, count, movementStageIndex, contactStageIndex, parkRequestedAt, token);

        var stableSince = DateTimeOffset.MinValue;
        await WaitForParkingConditionAsync(stageIndex++, count,
            $"Цикл {cycle}: стабильная зарядка {request.ParkingChargeStabilitySeconds} с",
            () =>
            {
                if (!HasDockEvidenceAfter(parkRequestedAt))
                {
                    stableSince = DateTimeOffset.MinValue;
                    return false;
                }
                if (stableSince == DateTimeOffset.MinValue) stableSince = DateTimeOffset.Now;
                return DateTimeOffset.Now - stableSince >=
                       TimeSpan.FromSeconds(request.ParkingChargeStabilitySeconds);
            }, TimeSpan.FromSeconds(request.ParkingChargeStabilitySeconds + 120), token);

        _nodesWindow.UpdateComplexScenarioStep(index - 1, "PASS",
            $"Цикл {cycle}: возврат из внешнего положения и зарядка подтверждены",
            index * 100d / count);
        Volatile.Write(ref _parkingReturnPending, 0);
        return stageIndex;
    }

    private async Task WaitForParkingContactWithReparkAsync(
        int cycle, int count, int movementStageIndex, int contactStageIndex,
        DateTimeOffset parkRequestedAt, CancellationToken token)
    {
        var deadline = DateTimeOffset.Now + TimeSpan.FromMinutes(3);
        var sawReturnWheelMotion = false;
        var dockSeenAt = DateTimeOffset.MinValue;
        var outsideSeenAt = DateTimeOffset.MinValue;
        var reparkCount = 0;

        while (DateTimeOffset.Now < deadline)
        {
            token.ThrowIfCancellationRequested();
            var now = DateTimeOffset.Now;
            var returning = ParkingDockEvidence.ObservedReturningAfter(
                parkRequestedAt, now, _lastRobotSystemStatus, _lastSystemStatusAt);
            sawReturnWheelMotion |= _lastWheelSampleAt > parkRequestedAt &&
                                    _lastWheelLinearSpeedAbs is > 0.03;

            if (dockSeenAt == DateTimeOffset.MinValue &&
                ((returning && sawReturnWheelMotion) || HasDockEvidenceAfter(parkRequestedAt)))
            {
                dockSeenAt = now;
                _nodesWindow.UpdateComplexScenarioStep(
                    movementStageIndex, "PASS",
                    $"Цикл {cycle}: возвратное движение подтверждено; ожидаю контакт со станцией",
                    (movementStageIndex + 1d) * 100d / count);
            }

            if (dockSeenAt != DateTimeOffset.MinValue)
            {
                if (HasDockEvidenceAfter(dockSeenAt))
                {
                    outsideSeenAt = DateTimeOffset.MinValue;
                    _nodesWindow.UpdateComplexScenarioStep(
                        contactStageIndex, reparkCount == 0 ? "ВЫПОЛНЯЕТСЯ" : "ПЕРЕПАРКОВКА",
                        reparkCount == 0
                            ? $"Цикл {cycle}: контакт подтверждён, проверяю удержание на станции"
                            : $"Цикл {cycle}: контакт подтверждён после перепарковки (попыток: {reparkCount})",
                        (contactStageIndex + 1d) * 100d / count);
                }
                else if (ParkingDockEvidence.ConfirmedOutside(now, _lastBmsChargeState, _lastBmsSampleAt))
                {
                    outsideSeenAt = outsideSeenAt == DateTimeOffset.MinValue ? now : outsideSeenAt;
                    var retryStarted = ParkingDockEvidence.ObservedReturningAfter(
                        dockSeenAt, now, _lastRobotSystemStatus, _lastSystemStatusAt) ||
                        (_lastWheelSampleAt > dockSeenAt && _lastWheelLinearSpeedAbs is > 0.03);
                    if (retryStarted)
                    {
                        reparkCount++;
                        dockSeenAt = DateTimeOffset.MinValue;
                        outsideSeenAt = DateTimeOffset.MinValue;
                        _nodesWindow.UpdateComplexScenarioStep(
                            contactStageIndex, "ПЕРЕПАРКОВКА",
                            $"Цикл {cycle}: робот вышел со станции — ПЕРЕПАРКОВКА ({reparkCount})",
                            (contactStageIndex + 1d) * 100d / count);
                    }
                    else if (now - outsideSeenAt >= TimeSpan.FromSeconds(15))
                    {
                        var message = $"Цикл {cycle}: робот остановился вне станции; перепарковка не началась (попыток: {reparkCount})";
                        _nodesWindow.UpdateComplexScenarioStep(contactStageIndex, "FAIL", message,
                            (contactStageIndex + 1d) * 100d / count);
                        throw new InvalidOperationException(message);
                    }
                }
            }

            await Task.Delay(250, token);
        }

        var timeout = $"Цикл {cycle}: контакт со станцией не подтверждён за 3 минуты (перепарковок: {reparkCount})";
        _nodesWindow.UpdateComplexScenarioStep(contactStageIndex, "FAIL", timeout,
            (contactStageIndex + 1d) * 100d / count);
        throw new TimeoutException(timeout);
    }

    private async Task<bool> RunParkingComplexScenarioAsync(ComplexScenarioRequest request, int count, CancellationToken token)
    {
        var index = 0;
        var allTargetsMet = true;
        request = request with
        {
            ParkingStartPosition = await DetectParkingStartPositionAsync(token)
        };
        for (var cycle = 1; cycle <= request.ParkingCycles; cycle++)
        {
            token.ThrowIfCancellationRequested();
            if (request.ParkingStartPosition == ParkingStartPosition.OutsideStation)
            {
                index = await RunParkingFromOutsideStationAsync(request, index, count, cycle, token);
                continue;
            }
            await ConfirmInitialParkingDockAsync(index++, count, cycle, token);
            if (!_robot.IsConnected)
                throw new InvalidOperationException("Нет BLE-связи перед выездом со станции.");

            // Workshop exit: continuous wheel command, stopped by integrated fresh WLine RX.
            var undockRequestedAt = DateTimeOffset.MinValue;
            await RunComplexStageAsync(index++, count,
                $"Цикл {cycle}: выезд колёсами до {request.ParkingExitDistanceMeters:0.0} м", 1, token,
                () =>
                {
                    undockRequestedAt = DateTimeOffset.Now;
                    CaptureUiMarker("PARK · WHEEL EXIT START", $"cycle={cycle}; target={request.ParkingExitDistanceMeters:0.00}m; speed={request.ParkingExitSpeed:0.00}; nominal_seconds={request.ParkingExitDistanceMeters / request.ParkingExitSpeed:0.00}");
                    _nodesWindow.AddComplexScenarioEvent(
                        $"{undockRequestedAt:HH:mm:ss.fff} · цикл {cycle} · расчёт {request.ParkingExitDistanceMeters / request.ParkingExitSpeed:0.0} с по заданной скорости; контролирую реальный WLine");
                    return Task.CompletedTask;
                });

            _nodesWindow.UpdateComplexScenarioStep(index, "ВЫПОЛНЯЕТСЯ",
                $"Цикл {cycle}: наблюдаю подтверждённый выезд, новые SystemStatus/BMS/Wheel RX",
                index * 100d / count);
            var sawOffDock = false;
            var exitMotion = new ParkingExitMotionTracker(undockRequestedAt);
            var exitPhaseClock = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                var lastProgressAt = DateTimeOffset.UtcNow;
                var driveElapsed = TimeSpan.Zero;
                _wheelsStartedByApp = true;
                await _robot.DriveParkingExitWheelsAsync(request.ParkingExitSpeed,
                    request.ParkingExitDistanceMeters, (driveStartedAt, elapsed) =>
                    {
                        driveElapsed = elapsed;
                        exitMotion.Observe(_lastWheelSampleAt, _lastWheelLinearSpeedAbs);
                        if (exitMotion.Samples > 0 && _lastWheelSampleAt is { } sampleAt &&
                            sampleAt > lastProgressAt && _lastWheelLinearSpeedAbs is > 0.01)
                            lastProgressAt = sampleAt;
                        CaptureUiMarker("PARK · DRIVE METRIC",
                            $"cycle={cycle}; elapsed_ms={elapsed.TotalMilliseconds:0}; " +
                            $"nominal_ms={request.ParkingExitDistanceMeters / request.ParkingExitSpeed * 1000:0}; " +
                            $"wheel_rx={_lastWheelSampleAt:O}; WLine={_lastWheelLinearSpeedAbs:0.000}; " +
                            $"samples={exitMotion.Samples}; total_m={exitMotion.EstimatedMeters:0.0000}");
                        _nodesWindow.UpdateComplexScenarioStep(index, "ВЫПОЛНЯЕТСЯ",
                            $"Цикл {cycle}: {exitMotion.EstimatedMeters:0.00}/{request.ParkingExitDistanceMeters:0.00} м · " +
                            $"{elapsed.TotalSeconds:0.0} с, WLine {_lastWheelLinearSpeedAbs:0.00} м/с",
                            index * 100d / count);
                        if (elapsed.TotalSeconds > 2.5 &&
                            (exitMotion.Samples < 2 || DateTimeOffset.UtcNow - lastProgressAt > TimeSpan.FromSeconds(2)))
                            throw new InvalidOperationException("Нет свежего подтверждения движения колёс; выезд остановлен.");
                        return exitMotion.EstimatedMeters >= request.ParkingExitDistanceMeters;
                    }, token);
                _wheelsStartedByApp = false;
                _nodesWindow.AddComplexScenarioEvent(
                    $"{DateTimeOffset.Now:HH:mm:ss.fff} · цикл {cycle} · колёса остановлены; " +
                    $"с начала выезда {exitPhaseClock.Elapsed.TotalSeconds:0.0} с; " +
                    $"движение {driveElapsed.TotalSeconds:0.0} с; WLine RX {exitMotion.Samples}");
                await _robot.ExitPdtAfterParkingExitAsync();
                _nodesWindow.AddComplexScenarioEvent(
                    $"{DateTimeOffset.Now:HH:mm:ss.fff} · цикл {cycle} · выход из PDT проверен; " +
                    $"с начала выезда {exitPhaseClock.Elapsed.TotalSeconds:0.0} с");
                if (exitMotion.EstimatedMeters < request.ParkingExitDistanceMeters)
                    throw new InvalidOperationException(
                        $"Измеренный путь {exitMotion.EstimatedMeters:0.00} м меньше цели {request.ParkingExitDistanceMeters:0.00} м. PARK НЕ ОТПРАВЛЯЛСЯ.");
                await _robot.RequestSystemSnapshotAsync();
                await _robot.RequestAutomaticBmsPollAsync(token);
                await Task.Delay(350, token);
                _nodesWindow.AddComplexScenarioEvent(
                    $"{DateTimeOffset.Now:HH:mm:ss.fff} · цикл {cycle} · проверка схода с контактов; " +
                    $"с начала выезда {exitPhaseClock.Elapsed.TotalSeconds:0.0} с; " +
                    $"BMS RX {_lastBmsSampleAt:HH:mm:ss.fff}");
                sawOffDock = exitMotion.EstimatedMeters >= request.ParkingExitDistanceMeters &&
                             _lastBmsSampleAt > undockRequestedAt &&
                             _lastBmsChargeState is <= 0 &&
                             _lastBmsCurrent is <= 0.10 &&
                             !HasDockEvidenceAfter(undockRequestedAt);
                if (!sawOffDock)
                    throw new InvalidOperationException("Пройденный путь есть, но сход с зарядных контактов не подтверждён. PARK НЕ ОТПРАВЛЯЛСЯ.");
                CaptureUiMarker("PARK · UNDOCK OBSERVED",
                    $"cycle={cycle}; state={_lastRobotSystemStatus}; drive_seconds={driveElapsed.TotalSeconds:0.0}; " +
                    $"stateRX={_lastSystemStatusAt:O}; bmsRX={_lastBmsSampleAt:O}");
                if (HasDockEvidenceAfter(undockRequestedAt))
                    throw new InvalidOperationException(
                        "После выезда получен новый признак зарядки/дока. PARK не отправлен.");
                var distanceMet = exitMotion.EstimatedMeters >= request.ParkingExitDistanceMeters;
                var speedMet = exitMotion.Samples > 0 &&
                               exitMotion.PeakMetersPerSecond <= request.ParkingExitSpeed * 1.2;
                allTargetsMet &= distanceMet && speedMet;
                var metrics = $"оценка пути {exitMotion.EstimatedMeters:0.00}/{request.ParkingExitDistanceMeters:0.00} м; " +
                              $"пик {exitMotion.PeakMetersPerSecond:0.00}/{request.ParkingExitSpeed:0.00} м/с; " +
                              $"RX {exitMotion.Samples}";
                _nodesWindow.UpdateComplexScenarioStep(index,
                    distanceMet && speedMet ? "PASS" : "ПРЕДУПРЕЖДЕНИЕ",
                    $"Цикл {cycle}: выезд подтверждён; {metrics}",
                    (index + 1d) * 100d / count);
                CaptureUiMarker("PARK · UNDOCK METRICS", $"cycle={cycle}; {metrics}");
            }
            catch
            {
                try { await _robot.StopWheelMotorsImmediatelyAsync(); }
                catch (Exception stopError) { CaptureUiMarker("PARK · WHEEL STOP ERROR", stopError.Message); }
                try { await _robot.ExitPdtAfterParkingExitAsync(); }
                catch (Exception exitError) { CaptureUiMarker("PARK · PDT EXIT ERROR", exitError.Message); }
                _nodesWindow.UpdateComplexScenarioStep(index,
                    token.IsCancellationRequested ? "ОТМЕНЁН" : "INCONCLUSIVE",
                    $"Цикл {cycle}: выезд не подтверждён; PARK НЕ ОТПРАВЛЯЛСЯ. Осмотрите робот.",
                    index * 100d / count);
                CaptureUiMarker("PARK · UNDOCK INCONCLUSIVE", $"cycle={cycle}; status={_lastRobotSystemStatus}");
                throw;
            }
            index++;

            // One-shot OEM recharge-test action=10 follows the supervised exit,
            // even if the robot's autonomous movement temporarily set READ ONLY.
            // Never disable the READ ONLY mode for motor test operations.
            var parkRequestedAt = DateTimeOffset.MinValue;
            Volatile.Write(ref _parkingReturnPending, 1);
            try
            {
                await RunComplexStageAsync(index++, count,
                    $"Цикл {cycle}: отправляю OEM recharge test NavTaskCtrl action=10", 1, token,
                    async () =>
                    {
                        token.ThrowIfCancellationRequested();
                        if (!_robot.IsConnected || HasDockEvidenceAfter(undockRequestedAt))
                            throw new InvalidOperationException(
                                "PARK не отправлен: BLE отсутствует или док всё ещё подтверждён.");
                        parkRequestedAt = DateTimeOffset.Now;
                        CaptureUiMarker("PARK · TX REQUEST",
                            $"cycle={cycle}; readOnly={_robot.ReadOnlyFieldMode}; " +
                            $"status={_lastRobotSystemStatus}; pdt={_robot.IsPdtModeActive}; " +
                            $"receiver={(_robot.Profile.IsLuba3 ? "NAV" : "MAIN")}; action=10");
                        await _robot.ReturnToDockAfterServiceUndockAsync();
                        _nodesWindow.AddComplexScenarioEvent(
                            $"{parkRequestedAt:HH:mm:ss.fff} · цикл {cycle} · PARK TX подтверждён BLE; " +
                            "BLE TX не является ACK; реальный возврат проверяется отдельно");
                    });

                var sawReturnWheelMotion = false;
                await WaitForParkingConditionAsync(index++, count,
                    $"Цикл {cycle}: ожидаю движение колёс при RETURNING (14) или док",
                    () =>
                    {
                        if (!_robot.IsConnected) return false;
                        var now = DateTimeOffset.Now;
                        var returning = ParkingDockEvidence.ObservedReturningAfter(
                            parkRequestedAt, now, _lastRobotSystemStatus, _lastSystemStatusAt);
                        var dockAfter = HasDockEvidenceAfter(parkRequestedAt);
                        sawReturnWheelMotion |= _lastWheelSampleAt > parkRequestedAt &&
                                                _lastWheelLinearSpeedAbs is > 0.03;
                        if (!dockAfter && !sawReturnWheelMotion &&
                            now - parkRequestedAt > TimeSpan.FromSeconds(20))
                            throw new InvalidOperationException(
                                $"После команды возврата колёса не начали поступательное движение за 20 с " +
                                $"(state={_lastRobotSystemStatus}, PDT={_robot.IsPdtModeActive}). " +
                                "Проверьте позиционирование и ИК станции; возврат не подтверждён.");
                        if ((returning && sawReturnWheelMotion) || dockAfter)
                            CaptureUiMarker("PARK · RETURN OBSERVED",
                                $"cycle={cycle}; status={_lastRobotSystemStatus}; mode14={returning}; " +
                                $"wheelMotion={sawReturnWheelMotion}; dock={dockAfter}");
                        return (returning && sawReturnWheelMotion) || dockAfter;
                    }, TimeSpan.FromMinutes(2), token);

                await WaitForParkingConditionAsync(index++, count,
                    $"Цикл {cycle}: ожидаю свежий док / зарядный контакт",
                    () => HasDockEvidenceAfter(parkRequestedAt), TimeSpan.FromMinutes(3), token);

                var stableSince = DateTimeOffset.MinValue;
                await WaitForParkingConditionAsync(index++, count,
                    $"Цикл {cycle}: стабильно подтверждённый док {request.ParkingChargeStabilitySeconds} с",
                    () =>
                    {
                        if (HasDockEvidenceAfter(parkRequestedAt))
                        {
                            if (stableSince == DateTimeOffset.MinValue) stableSince = DateTimeOffset.Now;
                            return DateTimeOffset.Now - stableSince >=
                                   TimeSpan.FromSeconds(request.ParkingChargeStabilitySeconds);
                        }
                        stableSince = DateTimeOffset.MinValue;
                        return false;
                    }, TimeSpan.FromSeconds(request.ParkingChargeStabilitySeconds + 120), token);
                CaptureUiMarker("PARK · DOCK VERIFIED",
                    $"cycle={cycle}; source={FreshDockEvidenceSource()}; chargeCurrent={_lastBmsCurrent}");
                _nodesWindow.AddComplexScenarioEvent(
                    $"{DateTimeOffset.Now:HH:mm:ss.fff} · цикл {cycle} · док стабилен · " +
                    $"источник {FreshDockEvidenceSource()}");
            }
            finally
            {
                Volatile.Write(ref _parkingReturnPending, 0);
                _robot.FinishParkingNavigation();
            }
        }
        return allTargetsMet;
    }

    private DateTimeOffset? _lastSystemStatusAt;

    private string? FreshDockEvidenceSource() =>
        !_robot.IsConnected ? null : ParkingDockEvidence.ConfirmedSource(
            DateTimeOffset.Now, _lastRobotSystemStatus, _lastSystemStatusAt,
            _lastBmsChargeState, _lastBmsCurrent, _lastBmsLevel, _lastBmsSampleAt);

    private bool HasFreshDockEvidence() => FreshDockEvidenceSource() is not null;

    private bool HasDockEvidenceAfter(DateTimeOffset since) =>
        _robot.IsConnected && ParkingDockEvidence.ConfirmedAfter(
            since, DateTimeOffset.Now, _lastRobotSystemStatus, _lastSystemStatusAt,
            _lastBmsChargeState, _lastBmsSampleAt);

    private bool IsChargingConfirmed() =>
        (_lastRobotSystemStatus == 15 && _lastSystemStatusAt is { } systemAt &&
         DateTimeOffset.Now - systemAt < TimeSpan.FromSeconds(12)) ||
        (_lastBmsCurrent is > 0.10 && _lastBmsSampleAt is { } bmsAt &&
         DateTimeOffset.Now - bmsAt < TimeSpan.FromSeconds(12));

    private async Task<string> RunPositionComplexScenarioAsync(ComplexScenarioRequest request, int count,
        CancellationToken token)
    {
        _positioningTestSamples = [];
        var started = DateTimeOffset.Now;
        await RunComplexStageAsync(0, count,
            $"RTK {DescribeRtkStatus(_lastRtkStatus)}; собираю спутники, VIO/INS и состояние LiDAR", 10, token,
            async () =>
            {
                await _robot.RequestSystemSnapshotAsync();
                if (_robot.Profile.Capabilities.Lidar) await _robot.RequestLidarHealthAsync();
            });

        if (request.TemporarilySwitchLora)
        {
            // The screenshots and Mammotion Kit binary confirm the workflow, but not a safe,
            // model-independent BLE write command. Never guess a persistent radio binding.
            _nodesWindow.UpdateComplexScenarioStep(1, "ПРЕДУПРЕЖДЕНИЕ",
                $"LoRa клиента {request.ClientLoraNumber} сохранён в протоколе. Автоматическая запись {request.TestLoraNumber} пропущена: прошивка не подтвердила безопасную команду записи.",
                2 * 100d / count);
        }
        else
        {
            _nodesWindow.UpdateComplexScenarioStep(1, "PASS", "Привязка LoRa не изменялась", 2 * 100d / count);
        }

        await WaitForComplexConditionAsync(2, count, "Ожидаю RTK FIX и записываю время первого решения",
            () => _lastRtkStatus == 4, TimeSpan.FromMinutes(3), token);
        await RunComplexStageAsync(3, count, "Контролирую стабильность FIX, VIO и спутников", 45, token);
        await RunComplexStageAsync(4, count,
            _robot.Profile.Capabilities.Lidar
                ? "Запрашиваю поток и состояние LiDAR; сопоставляю с RTK/VIO"
                : "LiDAR не поддерживается текущей моделью — это не является ошибкой", 8, token,
            _robot.Profile.Capabilities.Lidar ? _robot.RequestLidarHealthAsync : null);
        _nodesWindow.UpdateComplexScenarioStep(5, "PASS",
            request.TemporarilySwitchLora
                ? "LoRa робота не изменялся, возврат не требуется; исходное значение сохранено"
                : "LoRa не изменялся", 100);

        var samples = _positioningTestSamples.ToArray();
        _positioningTestSamples = null;
        var firstFix = samples.FirstOrDefault(sample => sample.Rtk == 4);
        var firstFixText = firstFix == default ? "не получен" : FormatClock(firstFix.Time - started);
        var fixPercent = TimeWeightedStatePercent(samples, status => status.Rtk == 4);
        var disconnects = samples.Zip(samples.Skip(1), (left, right) =>
            left.Rtk == 4 && right.Rtk != 4).Count(value => value);
        return $"RTK/VIO/LiDAR: первый FIX {firstFixText}; время FIX {fixPercent:0.0}%; " +
               $"потерь FIX {disconnects}; LiDAR {(_robot.Profile.Capabilities.Lidar ? "поддерживается" : "не поддерживается")}. " +
               (request.TemporarilySwitchLora
                   ? "Запись LoRa не выполнялась без подтверждённой команды прошивки; клиентская привязка не изменена."
                   : "Привязка LoRa не изменялась.");
    }

    private static string DescribeRtkStatus(int? status) => status switch
    {
        null => "нет данных",
        0 => "NONE",
        1 or 2 => "SINGLE",
        4 => "FIX",
        5 => "FLOAT",
        _ => "неизвестно"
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
        await RunComplexStageAsync(0, count, "Базовый интервал связи", 5, token);
        await RunComplexStageAsync(1, count, "Непрерывный опрос BMS, приводов и состояния", 20, token);
        var beforeGapCheck = _lastPacketReceivedAt;
        await RunComplexStageAsync(2, count, "Контроль задержек и пропусков телеметрии", 15, token);
        if (_lastPacketReceivedAt <= beforeGapCheck)
            throw new InvalidOperationException("За контрольный интервал не получено новых пакетов.");
        await RunComplexStageAsync(3, count, "Повторный высокочастотный опрос", 20, token);
        await RunComplexStageAsync(4, count, "Финальная стабилизация", 8, token);
    }

    private async Task RunComplexStageAsync(int index, int count, string details, int seconds,
        CancellationToken token, Func<Task>? action = null)
    {
        var startProgress = index * 100d / count;
        _nodesWindow.UpdateComplexScenarioStep(index, "ВЫПОЛНЯЕТСЯ", details, startProgress);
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
                _nodesWindow.UpdateComplexScenarioStep(index, "ВЫПОЛНЯЕТСЯ",
                    $"{details} · осталось {FormatClock(remaining)}",
                    (index + ratio) * 100d / count);
                await Task.Delay(500, token);
            }
            _nodesWindow.UpdateComplexScenarioStep(index, "PASS", details, (index + 1) * 100d / count);
        }
        catch
        {
            _nodesWindow.UpdateComplexScenarioStep(index, token.IsCancellationRequested ? "ОТМЕНЁН" : "FAIL",
                details, startProgress);
            throw;
        }
    }

    /// <summary>
    /// PARK must work with AutoPoll OFF as well as ON. A fresh work state and BMS
    /// sample are explicitly requested every three seconds; requests are serialized
    /// by BleRobotClient, never interpreted as physical motion just from BLE TX.
    /// </summary>
    private async Task WaitForParkingConditionAsync(int index, int count, string details,
        Func<bool> condition, TimeSpan timeout, CancellationToken token)
    {
        var started = DateTimeOffset.Now;
        var nextProbe = DateTimeOffset.MinValue;
        _nodesWindow.UpdateComplexScenarioStep(index, "ВЫПОЛНЯЕТСЯ", details, index * 100d / count);
        while (true)
        {
            token.ThrowIfCancellationRequested();
            if (!_robot.IsConnected)
                throw new InvalidOperationException("BLE отключён во время проверки парковки.");
            if (condition())
            {
                _nodesWindow.UpdateComplexScenarioStep(index, "PASS", details,
                    (index + 1d) * 100d / count);
                CaptureUiMarker("PARK · STAGE RX CONFIRMED",
                    $"details={details}; state={_lastRobotSystemStatus}; " +
                    $"systemRx={_lastSystemStatusAt:O}; bmsRx={_lastBmsSampleAt:O}");
                return;
            }
            var now = DateTimeOffset.Now;
            if (now - started >= timeout)
            {
                var evidence = $"state={_lastRobotSystemStatus}; stateRx={_lastSystemStatusAt:O}; " +
                               $"BMS_current={_lastBmsCurrent}; BMS_rx={_lastBmsSampleAt:O}";
                _nodesWindow.UpdateComplexScenarioStep(index, "INCONCLUSIVE",
                    $"{details}: нет подтверждённого RX за {FormatClock(timeout)} · {evidence}",
                    index * 100d / count);
                throw new TimeoutException($"{details}: RX не подтвердил этап за {FormatClock(timeout)}. {evidence}");
            }
            if (now >= nextProbe)
            {
                nextProbe = now.AddSeconds(3);
                try
                {
                    await _robot.RequestSystemSnapshotAsync();
                    await _robot.RequestAutomaticBmsPollAsync(token);
                    CaptureUiMarker("PARK · RX PROBE TX", $"step={index+1}; state={_lastRobotSystemStatus}");
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                catch (Exception error)
                {
                    CaptureUiMarker("PARK · RX PROBE ERROR", $"step={index+1}; {error.Message}");
                }
            }
            var elapsed = now - started;
            _nodesWindow.UpdateComplexScenarioStep(index, "ВЫПОЛНЯЕТСЯ",
                $"{details} · прошло {FormatClock(elapsed)} · state={_lastRobotSystemStatus?.ToString() ?? "—"}",
                (index + Math.Clamp(elapsed.TotalSeconds / timeout.TotalSeconds, 0, 1)) * 100d / count);
            await Task.Delay(350, token);
        }
    }

    private async Task WaitForComplexConditionAsync(int index, int count, string details, Func<bool> condition,
        TimeSpan timeout, CancellationToken token)
    {
        var started = DateTimeOffset.Now;
        _nodesWindow.UpdateComplexScenarioStep(index, "ВЫПОЛНЯЕТСЯ", details, index * 100d / count);
        while (!condition())
        {
            token.ThrowIfCancellationRequested();
            var elapsed = DateTimeOffset.Now - started;
            if (elapsed >= timeout)
            {
                _nodesWindow.UpdateComplexScenarioStep(index, "FAIL", $"Тайм-аут {FormatClock(timeout)}: {details}",
                    index * 100d / count);
                throw new TimeoutException($"{details}: условие не подтверждено за {FormatClock(timeout)}.");
            }
            _nodesWindow.UpdateComplexScenarioStep(index, "ВЫПОЛНЯЕТСЯ",
                $"{details} · прошло {FormatClock(elapsed)}",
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
        _nodesWindow.SetWheelRunState(false, "Колёсные моторы остановлены после комплексного сценария");
        _nodesWindow.SetCuttingRunState(false, "Режущие моторы остановлены после комплексного сценария");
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
            Description = "Куда сохранить архив LUBA",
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
            Description = title ?? "Выберите папку для выгрузки логов",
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
        var folder = PickArchiveDestination("Выберите папку для ПОЛНОГО исходного архива робота");
        if (folder is null) return null;
        progress.Report(new AiWorkflowProgress(1, "ПОЛНЫЕ ЛОГИ",
            "Сохраняю исходный архив без удаления MINI или sensorpub RAW"));
        return await DownloadLogsAsync(_nodesWindow.BindIp, folder, showCompletion: false, progress);
    }

    private Task<string?> DownloadRobotArchiveForAiAsync(IProgress<AiWorkflowProgress> progress)
    {
        // The destination is the final ZIP location; the original is downloaded to staging.
        var folder = PickArchiveDestination("Куда сохранить подготовленный ZIP-архив?");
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
            Description = "Куда сохранить полный сервисный архив LUBA",
            SelectedPath = Directory.Exists(_nodesWindow.LogFolder)
                ? _nodesWindow.LogFolder
                : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            UseDescriptionForTitle = true
        };
        if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK)
            return null;

        LogFolderBox.Text = dialog.SelectedPath;
        _nodesWindow.SetLogFolder(dialog.SelectedPath);
        progress.Report(new AiWorkflowProgress(3, "ВЫГРУЗКА АРХИВА",
            $"Папка назначения: {dialog.SelectedPath}"));
        return await DownloadLogsAsync(_nodesWindow.BindIp, dialog.SelectedPath, false, progress);
    }

    private async Task<string?> DownloadLogsAsync(string bindIp, string logFolder, bool showCompletion = true,
        IProgress<AiWorkflowProgress>? aiProgress = null)
    {
        if (!_robot.IsConnected)
        {
            MessageBox.Show(OwnerWindow, "Сначала подключитесь к роботу.", "LUBA Service Lab");
            return null;
        }

        // Resolve the receiver address before any network preflight or listener allocation.
        // A stale saved IP must never be passed to TcpListener: Windows rejects it with
        // "The requested address is not valid in its context".
        var resolvedBindIp = ResolveActiveBindIp(bindIp);
        if (resolvedBindIp is null)
        {
            var message = "Не найден активный IPv4-адрес компьютера для приёма архива.";
            _nodesWindow.SetLogDownloadState(false, message);
            MessageBox.Show(OwnerWindow, message, "Не удалось получить логи", MessageBoxButton.OK, MessageBoxImage.Error);
            return null;
        }
        if (!string.Equals(bindIp, resolvedBindIp, StringComparison.OrdinalIgnoreCase))
        {
            bindIp = resolvedBindIp;
            BindIpBox.Text = bindIp;
            _nodesWindow.SetBindIp(bindIp);
            _nodesWindow.SetLogDownloadState(false, $"Bind IP обновлён автоматически: {bindIp}");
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
                // A fresh associated SSID is positive evidence even when the
                // preceding system snapshot reported a stale/unsupported status
                // on LUBA 2X firmware.
                _lastRobotWifiSsid = associated.Ssid;
                _lastRobotWifiReportedAt = DateTimeOffset.UtcNow;
                _workspaceWifiConnected = true;
            }
        }
        catch (Exception) { /* Preflight visibly reports UNKNOWN rather than guessing. */ }
        var network = await LogDownloadNetworkPreflightService.CheckAsync(bindIp,
            _workspaceWifiConnected, _lastRobotWifiSsid, _lastRobotWifiReportedAt);
        if (network.NeedsConfirmation)
        {
            // LUBA 2/LUBA 2X can report Wi-Fi as OFFLINE/UNKNOWN while the
            // BLE-triggered archive route is still usable. The preflight is
            // diagnostic only; do not abort before the local receiver starts.
            _nodesWindow.SetLogDownloadState(false,
                "Сеть робота не подтверждена — продолжаю выгрузку и проверю фактический HTTP-трафик.");
        }

        using var archiveTraffic = _bleWorkload.Enter(BleWorkloadMode.Archive);
        CaptureUiMarker("BLE MODE · ARCHIVE",
            "Фоновые опросы разрежены; критическое управление и журналирование продолжаются");
        _logCancellation?.Cancel();
        _logCancellation?.Dispose();
        _logCancellation = new CancellationTokenSource(TimeSpan.FromMinutes(30));
        DownloadLogsButton.IsEnabled = false;
        CancelDownloadButton.IsEnabled = true;
        LogProgress.IsIndeterminate = true;
        LogProgressText.Text = "Запускаю локальный приёмник…";
        _nodesWindow.SetLogDownloadState(true, "Запускаю локальный приёмник…");
        _activeAiArchiveProgress = aiProgress;
        aiProgress?.Report(new AiWorkflowProgress(4, "ВЫГРУЗКА АРХИВА",
            "Запускаю локальный приёмник и подготавливаю URL для робота", true));

        string? receivedArchivePath = null;
        try
        {
            var ticket = _logReceiver.Start(bindIp, logFolder, _logCancellation.Token);
            LogProgressText.Text = $"Ожидаю архив от робота: {ticket.Url}";
            _nodesWindow.SetLogDownloadState(true, $"Ожидаю архив от робота: {ticket.Url}");
            aiProgress?.Report(new AiWorkflowProgress(6, "ВЫГРУЗКА АРХИВА",
                "Робот формирует и отправляет сервисный архив…", true));
            await _robot.RequestLogDownloadAsync(ticket.Url);
            receivedArchivePath = await ticket.Completion;
            if (!File.Exists(receivedArchivePath) || new FileInfo(receivedArchivePath).Length == 0)
                throw new InvalidDataException("HTTP передача закончилась, но итоговый файл пуст или отсутствует.");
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
                postProcessWarning = "Файл сохранён, но не удалось переименовать: " + renameError.Message;
            }
            LogProgress.IsIndeterminate = false;
            LogProgress.Value = 100;
            LogProgressText.Text = $"Архив получен: {Path.GetFileName(savedPath)}";
            try
            {
                _nodesWindow.SetAnalysisSource(savedPath);
                _nodesWindow.SetLogDownloadState(false,
                    postProcessWarning ?? $"Архив получен: {Path.GetFileName(savedPath)}", 100);
                aiProgress?.Report(new AiWorkflowProgress(22, "АРХИВ ПОЛУЧЕН",
                    $"{Path.GetFileName(savedPath)} · {FormatBytes(new FileInfo(savedPath).Length)}"));
            }
            catch (Exception localError)
            {
                postProcessWarning = "Файл получен и сохранён, но интерфейс не обновился: " + localError.Message;
                LogProgressText.Text = postProcessWarning;
            }
            if (postProcessWarning is not null)
                LogProgressText.Text = postProcessWarning;
            if (showCompletion)
                MessageBox.Show(OwnerWindow, $"Логи сохранены:\n{savedPath}", "Готово", MessageBoxButton.OK,
                    MessageBoxImage.Information);
            return savedPath;
        }
        catch (OperationCanceledException)
        {
            LogProgressText.Text = "Получение архива отменено.";
            _nodesWindow.SetLogDownloadState(false, "Получение архива отменено.", 0);
            return null;
        }
        catch (Exception exception)
        {
            if (receivedArchivePath is { } path && File.Exists(path) &&
                new FileInfo(path).Length > 0)
            {
                var status = $"Файл сохранён: {path}. Ошибка последующей обработки: {exception.Message}";
                LogProgressText.Text = status;
                _nodesWindow.SetLogDownloadState(false, status, 100);
                MessageBox.Show(OwnerWindow, status, "Архив сохранён · ошибка обработки",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return path;
            }
            LogProgressText.Text = "Ошибка получения архива.";
            _nodesWindow.SetLogDownloadState(false, $"Ошибка: {exception.Message}", 0);
            MessageBox.Show(OwnerWindow, exception.Message, "Не удалось получить логи", MessageBoxButton.OK,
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
            CaptureUiMarker("BLE MODE · ARCHIVE END",
                "Адаптивный опрос вернётся к предыдущему режиму после выхода из операции");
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
            throw new InvalidOperationException("Файл выбранного сеанса не найден.");
        if (_connectedIdentity is not null)
            _nodesWindow.SetChargingSessions(_chargingSessions.LoadSessions(
                _connectedIdentity.StableKey, _connectedIdentity.RobotName));
    }

    private async Task CompleteChargingSessionAsync()
    {
        await _chargingSessions.CompleteActiveAsync("Диагностический сеанс завершён оператором");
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
        if (state == "Соединение потеряно" && _cuttersStartedByApp)
        {
            CutterTestStatusText.Text = "СВЯЗЬ ПОТЕРЯНА — остановка ножей не подтверждена";
            CutterTestStatusText.Foreground = (System.Windows.Media.Brush)FindResource("ErrorBrush");
            _nodesWindow.SetCuttingRunState(true,
                "СВЯЗЬ ПОТЕРЯНА — остановка ножей не подтверждена", true);
        }
        if (state == "Соединение потеряно" && _wheelsStartedByApp)
        {
            _nodesWindow.SetWheelRunState(true,
                "СВЯЗЬ ПОТЕРЯНА — остановка колёс не подтверждена", true);
        }
    }));

    private void RobotOnConnectionChanged(bool connected, string message)
    {
        _ = Dispatcher.BeginInvoke(new Action(() =>
        {
            // A delayed Windows notification must not tear down a link which is
            // already restored. Real actuator communication loss retains the old path.
            if (connected && _robot.IsConnected)
            {
                _bleWasEstablished = true;
                if (_bleLossSince is not null)
                    CaptureUiMarker("BLE LINK RECOVERED", "Windows restored existing link; no GATT reset");
                _bleLossSince = null;
            }
            else if (!connected && !_robot.IsConnected)
            {
                if (_stressTestCancellation is not null)
                {
                    _nodesWindow.RecordStressCommunicationLoss(
                        "BLE connection lost during Stress Test; active commands are being aborted.");
                    _stressTestCancellation.Cancel();
                }
                if (BleSafetyCritical)
                {
                    ClearDisconnectedTelemetryUi();
                    BeginAutomaticReconnect(false, "Windows сообщил об обрыве BLE во время активного режима");
                }
                else if (_bleWasEstablished && _connectedDevice is not null && !_reconnectInProgress &&
                         !_manualDisconnectInProgress && !_isShuttingDown)
                {
                    _bleLossSince ??= DateTimeOffset.Now;
                    CaptureUiMarker("BLE LINK LOSS · GRACE", message);
                }
            }
            UpdateConnectionHealth();
        }));
    }

    private void BeginAutomaticReconnect(bool forceTransportReset, string reason)
    {
        if (_connectedDevice is null || _reconnectInProgress || _manualDisconnectInProgress || _isShuttingDown)
            return;
        if (_stressTestCancellation is not null && !(_stressStopUnconfirmed && _stressStopTask is not null && !_robot.IsConnected))
        {
            CaptureUiMarker("STRESS RECONNECT DEFERRED", reason);
            _nodesWindow.RecordStressCommunicationLoss(
                "BLE reconnect deferred until stress actuator shutdown; operator must verify stop.");
            _stressTestCancellation.Cancel();
            return;
        }
        _bleLossSince = null;
        _idleMaintenanceCancellation?.Cancel();
        CaptureUiMarker("BLE RECONNECT", $"force={forceTransportReset}; reason={reason}");
        _reconnectInProgress = true;
        _reconnectCancellation?.Cancel();
        _reconnectCancellation?.Dispose();
        _reconnectCancellation = new CancellationTokenSource();
        _reconnectTask = AttemptAutomaticReconnectAsync(_reconnectCancellation.Token, forceTransportReset, reason);
        UpdateConnectionHealth();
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
                    StatusText.Text = $"{reason} · ожидание освобождения BLE, попытка {attempt}…";
                    ServiceModeHeaderText.Text = "BLE ЗАНЯТ · RECONNECT";
                });
                try
                {
                    var packetBeforeReconnect = _lastPacketReceivedAt;
                    if (forceTransportReset || attempt > 1)
                        await _robot.ForceReconnectAsync(cancellationToken);
                    else
                        await _robot.ReconnectAsync();
                    cancellationToken.ThrowIfCancellationRequested();
                    if (_stressStopUnconfirmed)
                    {
                        try { await _robot.StopWheelMotorsImmediatelyAsync(); } catch { }
                        try { await _robot.StopCuttingMotorsImmediatelyAsync(); } catch { }
                    }
                    await _robot.SendSyncAsync();
                    await Task.Delay(180, cancellationToken);
                    if (_bmsDiscoveryActive)
                        await _robot.RequestTaskStateOnlyAsync(cancellationToken);
                    else
                        await _robot.RequestSystemSnapshotAsync();
                    await Task.Delay(1200, cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (_lastPacketReceivedAt <= packetBeforeReconnect)
                        throw new InvalidOperationException(
                            "Windows открыл GATT, но робот не вернул ни одного пакета телеметрии");
                    // A reconnect creates a new BLE generation. The original connection-module
                    // timer may already have stopped after its previous successful snapshot, so
                    // explicitly arm the same guarded refresh used after a fresh connection.
                    _nodesWindow.StartConnectionModulesAutoRefresh();
                    StartAutomaticPolling();
                    StartSystemMonitoring();
                    BeginPreferredRobotWifiCheck(Interlocked.Read(ref _connectedRobotGeneration));
                    CaptureUiMarker("BLE RECONNECT SUCCESS", $"attempt={attempt}; discovery={_bmsDiscoveryActive}");
                    _ = RefreshErrorHistoryAfterConnectAsync(Interlocked.Read(ref _connectedRobotGeneration));
                    if (_connectedDevice is not null)
                    {
                        _ = RefreshConnectedRobotMetadataAsync(_connectedDevice,
                            Interlocked.Read(ref _connectedRobotGeneration));
                    }
                    _ = RefreshMatchingServerRobotAsync();
                    await Dispatcher.InvokeAsync(() =>
                    {
                        StatusText.Text = "BLE восстановлен · запись продолжена на прежней временной шкале";
                        ServiceModeHeaderText.Text = _robot.ReadOnlyFieldMode ? "READ ONLY · LIVE ON" : "LIVE ON";
                    });
                    return;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception error)
                {
                    CaptureUiMarker("BLE RECONNECT FAILED", $"attempt={attempt}; {error.GetType().Name}: {error.Message}");
                    await Dispatcher.InvokeAsync(() => StatusText.Text =
                        $"Переподключение {attempt} не выполнено: {error.Message}. " +
                        "Повтор выполнится автоматически.");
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
        if (item.Kind.StartsWith("RX", StringComparison.OrdinalIgnoreCase) &&
            item.PayloadText?.Contains("bumper_", StringComparison.OrdinalIgnoreCase) == true)
            _ = Dispatcher.BeginInvoke(new Action(() => _nodesWindow.ObserveBumperMessageBus(item)));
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
            CaptureUiMarker($"TELEMETRY APPLY ERROR · {stream}", error.ToString());
        }
        StatusText.Text = $"Ошибка UI телеметрии {stream}: {error.Message}";
        _nodesWindow.SetAutoPollStatus($"Телеметрия {stream}: ошибка UI · остальные потоки продолжают обновляться");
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
                CaptureUiMarker("UI PERFORMANCE · slow telemetry flush",
                    $"WPF telemetry flush {elapsed.TotalMilliseconds:0} ms; " +
                    $"node count {_telemetryUiConfirmedNodes.Count}; " +
                    $"slow segments: {_lastTelemetryFlushSlowSegments}");
            }
        }
        catch (Exception error)
        {
            // Live packets may introduce fields that this build does not understand yet.
            // Never let one malformed telemetry/UI update terminate the WPF dispatcher.
            StatusText.Text = $"Пакет телеметрии пропущен: {error.Message}";
            _nodesWindow.SetAutoPollStatus(
                $"Защита интерфейса: пропущено некорректное обновление · {error.Message}");
        }
    }

    // Called from the existing 1 Hz workspace health tick. The same policy is
    // enabled by default in every idle workspace, even when Auto Poll is off.
    // Never inject repair/heartbeat traffic into motor, field, archive or history operations.
    private void TickIdleBleSupervisor(DateTimeOffset now)
    {
        if (!CanMaintainIdleBle())
        {
            _idleMaintenanceCancellation?.Cancel();
            return;
        }
        var generation = _robot.ConnectionGeneration;
        var rawAt = _robot.LastRawFrameAt;
        if (generation != _idleBleGeneration)
        {
            _idleBleGeneration = generation;
            _idleBleSince = now;
            _idleObservedRaw = rawAt;
            _idleProbesWithoutRx = 0;
            _idleFf02AttemptAt = null;
            _nextIdleHeartbeatAt = now;
        }
        if (rawAt is { } received && (_idleObservedRaw is null || received > _idleObservedRaw.Value))
        {
            if (_idleFf02AttemptAt is not null || _idleProbesWithoutRx >= 2)
                CaptureUiMarker("BLE FF02 RECOVERED", $"generation={generation}; actual RAW RX resumed");
            _idleObservedRaw = received;
            _idleProbesWithoutRx = 0;
            _idleFf02AttemptAt = null;
        }
        if (_idleMaintenanceInProgress) return;

        var silent = now - (rawAt ?? _idleBleSince);
        var txAge = now - (_robot.LastSuccessfulWriteAt ?? _idleBleSince);
        // A successful write alone proves nothing about the notification path.
        if (_idleFf02AttemptAt is { } rearmAt &&
            now - rearmAt >= TimeSpan.FromSeconds(IdleFf02VerifySeconds) &&
            silent.TotalSeconds >= IdleTransportStaleReconnectSeconds &&
            now - _lastWatchdogReconnectAt > TimeSpan.FromSeconds(60))
        {
            _lastWatchdogReconnectAt = now;
            CaptureUiMarker("BLE FF02 RECOVERY FAILED", $"generation={generation}; raw silence={silent.TotalSeconds:0}s");
            BeginAutomaticReconnect(true, $"Watchdog: transport silent {silent.TotalSeconds:0}s after FF02 re-arm");
            return;
        }
        if (_idleFf02AttemptAt is null && _idleProbesWithoutRx >= 2 &&
            silent.TotalSeconds >= 2 * IdleHeartbeatSeconds)
        {
            if (now >= _nextIdleHeartbeatAt)
                _ = RunIdleBleMaintenanceAsync(true, generation, rawAt);
            return;
        }
        // Normal polling already serves as keep-alive when traffic is healthy.
        // If RX is silent, send an explicit read-only probe even when TX is frequent.
        if (now >= _nextIdleHeartbeatAt &&
            (txAge.TotalSeconds >= IdleHeartbeatSeconds || silent.TotalSeconds >= IdleHeartbeatSeconds))
            _ = RunIdleBleMaintenanceAsync(false, generation, rawAt);
    }

    private async Task RunIdleBleMaintenanceAsync(bool rearm, long generation, DateTimeOffset? beforeRaw)
    {
        if (_idleMaintenanceInProgress || !CanMaintainIdleBle()) return;
        _idleMaintenanceInProgress = true;
        var cancellation = new CancellationTokenSource();
        _idleMaintenanceCancellation = cancellation;
        // A busy operation gate is not a failed probe; retry admission later.
        _nextIdleHeartbeatAt = DateTimeOffset.UtcNow.AddSeconds(1);
        try
        {
            var result = await _robot.TryIdleLinkMaintenanceAsync(rearm,
                () => generation == _robot.ConnectionGeneration && CanMaintainIdleBle(), cancellation.Token);
            if (generation != _robot.ConnectionGeneration || cancellation.IsCancellationRequested ||
                _manualDisconnectInProgress || _isShuttingDown || result is null) return;
            if (result.Outcome is BleTxOutcome.DroppedDuplicate or BleTxOutcome.DroppedQueueLimit or
                BleTxOutcome.DroppedStale or BleTxOutcome.Cancelled) return;
            RegisterIdleMaintenanceResult(rearm, generation, beforeRaw, result.Outcome.ToString());
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception error)
        {
            if (generation == _robot.ConnectionGeneration && !cancellation.IsCancellationRequested &&
                !_manualDisconnectInProgress && !_isShuttingDown)
                RegisterIdleMaintenanceResult(rearm, generation, beforeRaw,
                    $"{error.GetType().Name}: {error.Message}");
        }
        finally
        {
            if (ReferenceEquals(_idleMaintenanceCancellation, cancellation))
                _idleMaintenanceCancellation = null;
            cancellation.Dispose();
            _idleMaintenanceInProgress = false;
        }
    }

    private void RegisterIdleMaintenanceResult(bool rearm, long generation,
        DateTimeOffset? beforeRaw, string outcome)
    {
        var now = DateTimeOffset.UtcNow;
        var currentRaw = _robot.LastRawFrameAt;
        var rxArrived = currentRaw is { } current && (beforeRaw is null || current > beforeRaw.Value);
        if (rearm)
        {
            _idleFf02AttemptAt = now;
            _nextIdleHeartbeatAt = now; // verify with a fresh read-only query
            CaptureUiMarker("BLE FF02 RE-ARM", $"generation={generation}; outcome={outcome}; verify actual RAW RX");
        }
        else
        {
            _nextIdleHeartbeatAt = now.AddSeconds(IdleHeartbeatSeconds);
            if (rxArrived) _idleProbesWithoutRx = 0;
            else _idleProbesWithoutRx++;
            CaptureUiMarker("BLE IDLE KEEP-ALIVE", $"generation={generation}; outcome={outcome}; RX during TX={rxArrived}; pending no-RX probes={_idleProbesWithoutRx}");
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
        var now = DateTimeOffset.Now;
        if (connected)
        {
            _bleWasEstablished = true;
            _bleLossSince = null;
        }
        else if (_bleWasEstablished && _connectedDevice is not null && !_reconnectInProgress &&
                 !_manualDisconnectInProgress && !_isShuttingDown)
        {
            _bleLossSince ??= now;
            if (BleSafetyCritical || now - _bleLossSince.Value >= TimeSpan.FromSeconds(IdleBleLossGraceSeconds))
            {
                ClearDisconnectedTelemetryUi();
                BeginAutomaticReconnect(false, "BLE link remains disconnected after grace period");
            }
        }
        var rawAge = _robot.LastRawFrameAt is { } rawAt ? now - rawAt : (TimeSpan?)null;
        var critical = BleSafetyCritical;
        // Preserve the original active-mode safety watchdog; idle uses the independent
        // raw notification supervisor and staged recovery, never a decoded-RX-only reset.
        if (connected && critical && age is { } stale && stale.TotalSeconds > TelemetryStaleReconnectSeconds &&
            !_reconnectInProgress && !_manualDisconnectInProgress && !_isShuttingDown &&
            now - _lastWatchdogReconnectAt > TimeSpan.FromSeconds(10))
        {
            _lastWatchdogReconnectAt = now;
            BeginAutomaticReconnect(true,
                $"Watchdog: active telemetry silent {Math.Max(1, (int)stale.TotalSeconds)} s");
        }
        TickIdleBleSupervisor(now);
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
        BleHeaderIcon.ToolTip = !connected ? "Bluetooth: не подключён" :
            $"Bluetooth: подключён{(bleRssi is null ? string.Empty : $"\nRSSI {bleRssi} dBm")}";
        SetHeaderSignalDots(bleRssi, connected, BleHeaderIcon.Foreground,
            BleSignalDot1, BleSignalDot2, BleSignalDot3);
        BleHeaderStatusText.Text = connected ? "ON" : "OFF";
        BleHeaderStatusText.Foreground = BleHeaderIcon.Foreground;
        ConnectionHealthDot.Fill = brush;
        ConnectionHealthBorder.BorderBrush = brush;
        ConnectionHealthText.Text = !connected
            ? (_reconnectInProgress ? "Подключение" : "Отключён")
            : !critical && rawAge is { TotalSeconds: > IdleHeartbeatSeconds } ?
                (_idleFf02AttemptAt is null ? "BLE ON · RX нет" : "FF02 · восстановление RX") :
              _bmsDiscoveryActive && !critical ? "Discovery · RX" :
              fresh || delayed ? "Подключён" : "Телеметрия задержана";
        LastPacketHeaderText.Text = age is null ? "Телеметрия: —" :
            age.Value.TotalSeconds < 1 ? "Телеметрия: сейчас" :
            $"Последний пакет: {Math.Max(1, (int)age.Value.TotalSeconds)} с назад";
        ConnectButton.Content = workspaceHasAssignedRobot ? "Отключить" : "Подключить";
        ConnectButton.Background = workspaceHasAssignedRobot
            ? (System.Windows.Media.Brush)FindResource("ErrorBrush")
            : (System.Windows.Media.Brush)FindResource("AccentBrush");
        ConnectButton.ToolTip = workspaceHasAssignedRobot
            ? connected ? "Отключить текущего робота" : "Прекратить ожидание прежнего робота и выбрать другого"
            : "Подключить выбранного робота";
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
            status.Text = "—";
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
            await MergeErrorHistoryAsync(history);
            _latestRobotErrorHistory = history;
            var cloud = _latestCloudErrorHistory;
            var displaySnapshot = cloud is null
                ? history
                : MergeErrorHistorySources(history, cloud);
            await Dispatcher.InvokeAsync(() =>
            {
                _hasErrorHistory = true;
                _nodesWindow.ApplyErrorHistory(displaySnapshot);
                // Persistent history can arrive in multiple pages. Mirror every exact
                // code+timestamp occurrence into Notifications.  Do not toast old events;
                // live SYS_TOAPP_ERR_CODE packets still produce immediate popups.
                foreach (var entry in history.Entries
                             .Where(item => item.Code != 0)
                             .OrderBy(item => item.Time ?? DateTimeOffset.MinValue))
                    AddRobotNotification(entry with { Source = "ROBOT_ERROR_HISTORY" },
                        showToast: false, markUnread: false);

                // The visible history is always the merged result. Robot memory
                // must remain visible even when the cloud response arrived first.
            }, System.Windows.Threading.DispatcherPriority.Background);
        }
        catch (Exception error)
        {
            await Dispatcher.InvokeAsync(() =>
                StatusText.Text = $"Локальный BLE-архив: {error.Message}");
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
        return text.Contains("отклонение снято") || text.Contains("ошибка устранена") ||
               text.Contains("состояние нормализ") || text.Contains("нормализовано") ||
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
        // in the user notification list and do not create "отклонение снято" toast messages.
        if (IsResolvedNotification(notification))
        {
            _currentRobotNotificationAlerts.Remove(notification.Kind);
            RefreshCurrentRobotAlerts();
            return;
        }

        var code = notification.Code ?? notification.State ?? 0;
        var node = notification.Kind == "SYS_TOAPP_ERR_CODE" && code != 0
            ? ErrorCatalog.Lookup(Math.Abs(code)).Node
            : "Робот";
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
                       combined.Contains("авар", StringComparison.OrdinalIgnoreCase) ||
                       combined.Contains("ошиб", StringComparison.OrdinalIgnoreCase) ||
                       combined.Contains("motor", StringComparison.OrdinalIgnoreCase) ||
                       combined.Contains("мотор", StringComparison.OrdinalIgnoreCase) ||
                       activeEntry.Source.Contains("ERR", StringComparison.OrdinalIgnoreCase);
        var warning = !critical && (combined.Contains("пауз", StringComparison.OrdinalIgnoreCase) ||
                                    combined.Contains("сигнал", StringComparison.OrdinalIgnoreCase) ||
                                    combined.Contains("позицион", StringComparison.OrdinalIgnoreCase) ||
                                    combined.Contains("заряд", StringComparison.OrdinalIgnoreCase));
        var brush = (System.Windows.Media.Brush)FindResource(critical ? "ErrorBrush" : warning ? "WarnBrush" : "AccentBrush");
        RobotNotificationToastBorder.BorderBrush = brush;
        RobotNotificationToastAccent.Background = brush;
        RobotNotificationToastIcon.Foreground = brush;
        RobotNotificationToastIcon.Text = critical ? "!" : warning ? "▲" : "i";
        RobotNotificationToastTitle.Text = activeEntry.Name;
        RobotNotificationToastMessage.Text = string.IsNullOrWhiteSpace(activeEntry.Recommendation)
            ? "Робот передал новое состояние."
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
        ActiveErrorsButtonText.Text = "Уведомления";
        ActiveErrorsButton.ToolTip = BuildRobotNotificationToolTip(hasUnread);
        ActiveErrorsStatusText.Text = journalCount == 0
            ? "УВЕДОМЛЕНИЙ ОТ РОБОТА ПОКА НЕТ"
            : $"Событий в журнале: {journalCount} · активных сейчас: {activeCount}. Новые события сверху.";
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
            return "Уведомлений и ошибок от робота пока нет";
        var entry = _currentRobotAlerts.FirstOrDefault() ?? _robotNotifications.First();
        var panel = new StackPanel { MaxWidth = 440 };
        var unreadText = hasUnread ? $" · новых: {_unreadRobotNotifications}" : string.Empty;
        panel.Children.Add(new TextBlock
        {
            Text = $"Событий: {_robotNotifications.Count} · активных проблем: {_currentRobotAlerts.Count}{unreadText}",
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
            Text = entry.Time?.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss") ?? "Время не указано",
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
            _remoteRobotWindow.RefreshConnectedRobotHint();
            _remoteRobotWindow.Activate();
            return;
        }
        _remoteRobotWindow = new RemoteRobotWindow(
            _mammotionService,
            _robot.IsConnected ? _connectedDevice?.Name : null,
            () => _robot.IsConnected ? _connectedDevice?.Name : null)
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
        SetServerButtonState("…", "WarnBrush", "Mammotion Service: подключение…");
        ServerStatusText.Foreground = (System.Windows.Media.Brush)FindResource("WarnBrush");
        ServerStatusText.Text = automatic
            ? "Автоматический вход в Mammotion Service…"
            : "Вход через сервисную учётную запись Mammotion…";
        try
        {
            await _mammotionService.AuthenticateAsync(username, password);
            if (saveCredentials) _serviceCredentials.Save(username, password);
            ServerClientIdBox.Text = username.Trim();
            ServerStatusText.Foreground = (System.Windows.Media.Brush)FindResource("AccentBrush");
            ServerStatusText.Text = "Сервис Mammotion подключён. Данные входа защищены учётной записью Windows.";
            SetServerButtonState("✓", "AccentBrush", $"Mammotion Service подключён · {DateTime.Now:HH:mm:ss}");
            _serverModelLookupRequested.Clear();
            foreach (var found in _visibleDevices.ToArray()) TryQueueScannedModelLookup(found);
            if (_connectedDevice is not null) await RefreshMatchingServerRobotAsync();
            else ServerRobotDetailsText.Text = "Подключите робота по BLE — карточка будет запрошена по его точному имени.";
            if (!automatic)
            {
                ServerAccountPopup.IsOpen = false;
                OpenRemoteRobotWindow();
            }
        }
        catch (Exception error)
        {
            ServerStatusText.Foreground = (System.Windows.Media.Brush)FindResource("ErrorBrush");
            ServerStatusText.Text = $"Сервер не подключён: {error.Message}";
            SetServerButtonState("✕", "ErrorBrush", $"Mammotion Service не подключён · {error.Message}");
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
        ServerStatusText.Text = "Сохранённые данные удалены. Автоматическое подключение отключено.";
        SetServerButtonState("✕", "ErrorBrush", "Mammotion Service: сохранённые данные удалены");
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
                ServerStatusText.Text = $"Сервис подключён · карточка {expectedBleName} обновлена {DateTime.Now:HH:mm:ss}.";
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
                            : " Последняя ранее полученная карточка сохранена; данные могут быть устаревшими.");
                }
                else
                {
                    ServerStatusText.Foreground = (System.Windows.Media.Brush)FindResource("WarnBrush");
                    ServerStatusText.Text = $"Карточка робота не обновлена: {error.Message}";
                }
            });
        }
    }

    private void ApplyServerRobotDetails(MammotionMowerDetails details, bool configureProductProfile = true)
    {
        var serverModel = RobotProfileCatalog.NormalizeProductName(details.Model);
        var normalizedModel = ResolveBestDisplayProductName(
            ProductNameHeaderText.Text,
            serverModel,
            _serviceMetadata?.ProductModelName,
            _connectedDevice?.ProductModelName,
            _robot.Profile.ProductName);
        if (!string.IsNullOrWhiteSpace(normalizedModel) &&
            !normalizedModel.Equals("Модель не подтверждена", StringComparison.OrdinalIgnoreCase) &&
            !normalizedModel.Equals("Модель не найдена", StringComparison.OrdinalIgnoreCase))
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
        WarrantyToastEndText.Text = $"Действует до: {localEnd:dd.MM.yyyy}";
        WarrantyToastRemainingText.Text = days >= 0 ? $"Осталось: {days} дней" : $"Гарантия закончилась {Math.Abs(days)} дней назад";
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
            Text = _robot.IsConnected ? WorkspaceRobotName : "Вкладка робота не подключена",
            FontSize = 15, FontWeight = FontWeights.Bold
        });
        panel.Children.Add(new TextBlock
        {
            Text = $"Модель: {(string.IsNullOrWhiteSpace(model) ? "Нет данных" : model)}",
            Margin = new Thickness(0, 5, 0, 0), FontWeight = FontWeights.SemiBold
        });
        panel.Children.Add(new TextBlock
        {
            Text = $"FW: {(string.IsNullOrWhiteSpace(FirmwareHeaderText.Text) ? "—" : FirmwareHeaderText.Text)}",
            Margin = new Thickness(0, 3, 0, 0)
        });
        var warrantyValid = warrantyEnd is not null && warrantyEnd.Value.Date >= DateTimeOffset.Now.Date;
        panel.Children.Add(new TextBlock
        {
            Text = warrantyEnd is null ? "Гарантия: нет данных" : $"Гарантия до: {warrantyEnd.Value.ToLocalTime():dd.MM.yyyy}",
            Margin = new Thickness(0, 5, 0, 0),
            Foreground = warrantyEnd is null
                ? (System.Windows.Media.Brush)FindResource("MutedBrush")
                : (System.Windows.Media.Brush)FindResource(warrantyValid ? "AccentBrush" : "ErrorBrush")
        });
        panel.Children.Add(new TextBlock
        {
            Text = $"Пробег: {FormatMileage(mileage, unit)}",
            Margin = new Thickness(0, 3, 0, 0)
        });
        panel.Children.Add(new TextBlock
        {
            Text = $"Наработка: {(_lastTotalWorkSeconds is null ? "—" : TimeSpan.FromSeconds(_lastTotalWorkSeconds.Value).TotalHours.ToString("0.0") + " ч")} · циклы АКБ: {(_lastBatteryCycles?.ToString() ?? "—")}",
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
            Text = $"Модель: {(string.IsNullOrWhiteSpace(model) ? "Нет данных" : model)}",
            FontWeight = FontWeights.SemiBold
        });
        var warrantyValid = warrantyEnd is not null && warrantyEnd.Value.Date >= DateTimeOffset.Now.Date;
        tooltip.Children.Add(new TextBlock
        {
            Text = warrantyEnd is null ? "Гарантия: нет данных" : $"Гарантия до: {warrantyEnd.Value:dd.MM.yyyy}",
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
                Text = $"Наработка: {(_lastTotalWorkSeconds is null ? "—" : TimeSpan.FromSeconds(_lastTotalWorkSeconds.Value).TotalHours.ToString("0.0") + " ч")} · " +
                       $"циклы АКБ: {(_lastBatteryCycles?.ToString() ?? "—")}",
                Margin = new Thickness(0, 3, 0, 0),
                Foreground = (System.Windows.Media.Brush)FindResource("MutedBrush")
            });
        ProductNameHeaderText.ToolTip = new System.Windows.Controls.ToolTip { Content = tooltip };
    }

    private static string FormatMileage(double? mileage, string unit)
    {
        if (mileage is null) return "Нет данных";
        if (unit.Contains("km", StringComparison.OrdinalIgnoreCase)) return $"{mileage:0.0} км";
        return mileage >= 1000 ? $"{mileage / 1000d:0.0} км" : $"{mileage:0.0} м";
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
                if (string.IsNullOrWhiteSpace(product) || product is "Unknown product" or "Модель не найдена")
                    product = ProductNameHeaderText.Text;
                if (product == "Модель не найдена") product = null;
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
        SocText.Text = snapshot.BatteryPercent is null ? "— %" : $"{snapshot.BatteryPercent}%";
        var headerSatellites = snapshot.GnssR ?? snapshot.GpsStars;
        RtkText.Text = snapshot.RtkText + (headerSatellites is null ? string.Empty : $" · R {headerSatellites} sat");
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
            true => $"Wi‑Fi: подключён{(string.IsNullOrWhiteSpace(snapshot.WifiSsid) ? string.Empty : $"\n{snapshot.WifiSsid}")}" +
                    (snapshot.WifiRssi is null ? string.Empty : $"\nRSSI {snapshot.WifiRssi} dBm"),
            false => "Wi‑Fi: не подключён",
            _ => "Wi‑Fi: нет данных"
        };
        WifiHeaderStatusText.Text = snapshot.WifiConnected switch { true => "ON", false => "OFF", _ => "—" };
        WifiHeaderStatusText.Foreground = WifiHeaderIcon.Foreground;
        SetHeaderSignalDots(snapshot.WifiRssi, snapshot.WifiConnected == true, WifiHeaderIcon.Foreground,
            WifiSignalDot1, WifiSignalDot2, WifiSignalDot3);
        CellularHeaderIcon.Foreground = (System.Windows.Media.Brush)FindResource(snapshot.CellularConnected switch
        {
            true => "AccentBrush", false => "ErrorBrush", null => "MutedBrush"
        });
        CellularHeaderIcon.ToolTip = snapshot.CellularConnected switch
        {
            true => $"4G: подключён{(string.IsNullOrWhiteSpace(snapshot.CellularOperator) ? string.Empty : $"\n{snapshot.CellularOperator}")}" +
                    (snapshot.CellularRssi is null ? string.Empty : $"\nRSSI {snapshot.CellularRssi} dBm"),
            false => "4G: не подключён",
            _ => "4G: нет данных"
        };
        CellularHeaderStatusText.Text = snapshot.CellularConnected switch { true => "ON", false => "OFF", _ => "—" };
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
            2 => "OK", 1 => "INIT", 0 or 3 => "FAIL", _ => "—"
        };
        VioHeaderStatusText.Foreground = VioHeaderIcon.Foreground;
        LidarHeaderIcon.Foreground = (System.Windows.Media.Brush)FindResource(!string.IsNullOrWhiteSpace(snapshot.LidarFirmware)
            ? "AccentBrush" : "MutedBrush");
        LidarHeaderIcon.ToolTip = string.IsNullOrWhiteSpace(snapshot.LidarFirmware)
            ? "LiDAR: нет данных" : $"LiDAR: подключён\nFW {snapshot.LidarFirmware}";
        LidarHeaderStatusText.Text = string.IsNullOrWhiteSpace(snapshot.LidarFirmware) ? "—" : "OK";
        LidarHeaderStatusText.Foreground = LidarHeaderIcon.Foreground;
        CutterText.Text = _lastCutterRpm is null ? "— rpm" : $"{_lastCutterRpm:0.0} rpm";
        CutterText.ToolTip = _robot.Profile.IsLuba3 && snapshot.CutterRpm is { } rawCutterRpm
            ? $"LUBA 3: raw {rawCutterRpm:0.0} eRPM → {_lastCutterRpm:0.0} rpm" : null;
        FirmwareText.Text = snapshot.Firmware ?? "—";
        FirmwareHeaderText.Text = snapshot.Firmware ?? "—";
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
                ServiceModeHeaderText.Text = "READ ONLY · LIVE ON";
            }
        }
        else if (movingNow && !_robot.ReadOnlyFieldMode && !_robot.IsPdtModeActive)
        {
            _robot.SetReadOnlyFieldMode(true);
            ServiceModeHeaderText.Text = "READ ONLY · LIVE ON";
        }
        RefreshRobotWifiConnectAvailability();
        ResumeDeferredRobotWifiCheck();
    }

    private void UpdateCurrentStateHeader(string reportedState)
    {
        // The raw firmware status remains available in telemetry/logs. The live UI always shows
        // a decoded operating state and never exposes an unexplained numeric "КОД xx".
        var state = GetFriendlyRobotState();
        CurrentStateHeaderText.Text = state;
        CurrentStateHeaderText.ToolTip = _lastRobotSystemStatus is null
            ? "Системный статус ещё не получен."
            : "Состояние определено по системному статусу, BMS, оборотам ножей и движению колёс.";
        CurrentStateHeaderText.Foreground = (System.Windows.Media.Brush)FindResource(
            state.Contains("НЕИЗВЕСТ", StringComparison.OrdinalIgnoreCase) ? "WarnBrush" : "AccentBrush");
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
        BmsCyclesText.Text = snapshot.Value("cycle_times", " циклов");
        BmsCellsText.Text = snapshot.CellsText;
        BmsProtectionText.Text = "Защита: " + snapshot.ProtectionText;

        if (double.TryParse(snapshot.Value("current"), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var current) &&
            double.TryParse(snapshot.Value("voltage"), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var voltage))
        {
            var hasBatteryChargeState = double.TryParse(snapshot.Value("bat_charge_state"),
                System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture,
                out var batteryChargeState) && batteryChargeState is 0 or 1 or 2;
            var hasSimpleChargeState = double.TryParse(snapshot.Value("charge_state"),
                System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture,
                out var simpleChargeState) && simpleChargeState is 0 or 1;
            _lastSimpleChargeState = hasSimpleChargeState ? simpleChargeState : null;
            var hasChargeState = hasBatteryChargeState || hasSimpleChargeState;
            var chargeState = hasBatteryChargeState ? batteryChargeState : simpleChargeState;
            var chargeStateConfirmed = hasBatteryChargeState && batteryChargeState >= 2;
            // Parking position is based only on the two explicit charge-state fields.
            _lastBmsChargeState = hasBatteryChargeState ? batteryChargeState :
                (hasSimpleChargeState ? simpleChargeState : null);
            var mode = chargeStateConfirmed || current > 0.1 ? "Заряжается" :
                current < -0.1 ? "Разряжается" : "Покой";
            var power = current * voltage;
            BmsModeText.Inlines.Clear();
            BmsModeText.Inlines.Add(new System.Windows.Documents.Run(mode));
            BmsModeText.Inlines.Add(new System.Windows.Documents.Run($" · {current:+0.0;-0.0;0.0} A")
                { Foreground = SignedGradientBrush(current, 5) });
            BmsModeText.Inlines.Add(new System.Windows.Documents.Run($" · {power:+0.0;-0.0;0.0} Вт")
                { Foreground = SignedGradientBrush(power, 120) });
            BmsCurrentText.Foreground = SignedGradientBrush(current, 5);
            BmsVoltageText.Foreground = VoltageBrush(voltage);
            if ((chargeStateConfirmed || current > 0.1) &&
                RobotStateText.Text.StartsWith("Код ", StringComparison.Ordinal))
                RobotStateText.Text = "Зарядка (по BMS)";
            _lastBmsCurrent = current;
            _lastBmsCurrentSampleAt = time;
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
        RefreshRobotWifiConnectAvailability();
        ResumeDeferredRobotWifiCheck();
        _ = ObserveChargingAsync(snapshot, time);
    }

    private static string FormatBmsNumber(BmsSnapshot snapshot, string key, string unit) =>
        snapshot.Values.TryGetValue(key, out var raw) &&
        double.TryParse(raw, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var value)
            ? $"{value:0.0} {unit}"
            : "—";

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
        HeaderVoltageText.Text = voltage is { } v && double.IsFinite(v) ? $"{v:0.0} V" : "— V";
        HeaderBatteryBorder.ToolTip = $"Напряжение {(voltage is null ? "—" : $"{voltage:0.0}")} V\n" +
                                      $"Ток {(current is null ? "—" : $"{current:0.0}")} A";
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
                _nodesWindow.SetChargingRecorderStatus($"Ошибка записи сеанса: {error.Message}"));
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
                var wheelSpeeds = new[] { "lfWMSpe", "rfWMSpe", "lbWMSpe", "rbWMSpe" }.Select(snapshot.Value).ToArray();
                _completeWheelStopEvidenceAt = wheelSpeeds.All(v => v is { } n && double.IsFinite(n) && Math.Abs(n) <= 0.02)
                    ? time : null;
                _lastWheelSampleAt = time;
                _lastWheelSpeedAbs = new[] { "lfWMSpe", "rfWMSpe", "lbWMSpe", "rbWMSpe" }
                    .Select(key => Math.Abs(snapshot.Value(key) ?? 0))
                    .Max();
                // WLine is the reported linear speed. Wheel RPM alone can be
                // nonzero while the robot slips or turns in place.
                _lastWheelLinearSpeedAbs = snapshot.Value("WLine") is { } linear &&
                                           double.IsFinite(linear) ? Math.Abs(linear) : null;
                UpdateCurrentStateHeader(RobotStateText.Text);
                break;
            case "cutting":
                var knifeSpeeds = new[] { snapshot.Value("lKMSpe"), snapshot.Value("rKMSpe") };
                _completeCutterStopEvidenceAt = knifeSpeeds.All(v => v is { } n && double.IsFinite(n) && Math.Abs(n) <= 100)
                    ? time : null;
                _lastCutterSampleAt = time;
                var leftRpm = snapshot.Value("lKMSpe") ?? 0;
                var rightRpm = snapshot.Value("rKMSpe") ?? 0;
                _lastCutterRpm = Math.Max(Math.Abs(leftRpm), Math.Abs(rightRpm));
                CutterTestLiveText.Text = $"Левый: {leftRpm:0.0} rpm · Правый: {rightRpm:0.0} rpm";
                UpdateCurrentStateHeader(RobotStateText.Text);
                break;
            case "lift":
            case "lift_extended":
                if (snapshot.Value("extendedCurrent") is { } liftAmps && double.IsFinite(liftAmps))
                    _stressLiftDirect = (time, liftAmps);
                if (snapshot.Node == "lift" && snapshot.Value("current") is { } liftRaw && double.IsFinite(liftRaw))
                    _stressLiftRaw = (time, liftRaw);
                if (snapshot.Value("height") is { } height)
                    UpdateObservedLiftHeight(height, time);
                break;
            case "pdt_info_4":
                if (snapshot.Value("lift_motor_height_mm") is { } driverHeight)
                    UpdateObservedLiftHeight(driverHeight, time);
                break;
        }

        _nodesWindow.ApplyTelemetry(snapshot, time);
        if (_telemetryUiConfirmedNodes.Add(snapshot.Node) && !IsAckOnlyTelemetry(snapshot))
        {
            var sample = string.Join("; ", snapshot.Values
                .Where(pair => !pair.Key.Equals("reply_received", StringComparison.OrdinalIgnoreCase))
                .Take(12)
                .Select(pair => $"{pair.Key}={pair.Value:0.###}"));
            CaptureUiMarker($"TELEMETRY UI LIVE · {snapshot.Node}", sample);
        }
    }

    private void UpdateObservedLiftHeight(double height, DateTimeOffset time)
    {
        if (!double.IsFinite(height) || height is < 0 or > 150 ||
            _lastLiftHeightAt is { } previousAt && time < previousAt) return;
        if (_lastLiftHeightMm is { } previousHeight && _lastLiftHeightAt is { } at)
        {
            var seconds = Math.Max(0.001, (time - at).TotalSeconds);
            _lastLiftSpeedMmPerSecond = (height - previousHeight) / seconds;
        }
        _lastLiftHeightMm = height;
        _lastLiftHeightAt = time;
        LiftActualHeightText.Text = $"Фактически: {height:0.0} мм";
    }

    private void ApplyStationTemperature(StationTemperatureSnapshot snapshot)
    {
        StationTemperatureText.Text = snapshot.DisplayText;
        StationTemperatureStatusText.Text = snapshot.Result is null
            ? "QC-ответ получен"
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
            LiftActualHeightText.Text = $"Фактически: {height} мм";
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
                       result.Values.Values.Any(value => value != "—");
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
        while (_bmsDiscoveryActive && !cancellationToken.IsCancellationRequested)
            await Task.Delay(250, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var initialAgcOk = await Run(GuidedDiagnosticKind.GnssAgc);

        var now = DateTimeOffset.Now;
        var nextCommunication = now.AddSeconds(2);
        var nextImu = now.AddSeconds(3);
        var nextAgc = now.AddSeconds(5);
        if (initialAgcOk) nextAgc = now.AddSeconds(20);
        while (!cancellationToken.IsCancellationRequested)
        {
            if (!_robot.IsConnected) { await Task.Delay(250, cancellationToken); continue; }
            now = DateTimeOffset.Now;
            if (_bmsDiscoveryActive) { await Task.Delay(250, cancellationToken); continue; }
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
                await Task.Delay(500, cancellationToken);
                continue;
            }
            GuidedDiagnosticKind? due = now >= nextCommunication ? GuidedDiagnosticKind.Communication
                : now >= nextImu ? GuidedDiagnosticKind.Imu
                : now >= nextAgc ? GuidedDiagnosticKind.GnssAgc : null;
            if (due is null)
            {
                await Task.Delay(150, cancellationToken);
                continue;
            }
            var succeeded = await Run(due.Value);
            now = DateTimeOffset.Now;
            switch (due.Value)
            {
                case GuidedDiagnosticKind.Communication:
                    nextCommunication = now.AddSeconds(_robot.Profile.IsMini ? 45 : 25); break;
                case GuidedDiagnosticKind.Imu:
                    nextImu = now.AddSeconds(_robot.Profile.IsMini ? 15 : 8); break;
                case GuidedDiagnosticKind.GnssAgc:
                    // Successful samples are refreshed every minute. If the short service
                    // window was missed, retry quickly until a complete L1/L2/L5 arrives.
                    nextAgc = succeeded ? now.AddSeconds(20) : now.AddSeconds(5); break;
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
            while (!cancellationToken.IsCancellationRequested)
            {
                if (!_robot.IsConnected) { await Task.Delay(250, cancellationToken); continue; }
                if (_bmsDiscoveryActive)
                {
                    AutoPollStatusText.Text = "BMS DISCOVERY · фоновый опрос приостановлен";
                    await Task.Delay(250, cancellationToken);
                    continue;
                }
                var mode = _bleWorkload.CurrentMode;
                if (mode == BleWorkloadMode.Live &&
                    (WorkspaceBusy || _prioritySystemDiagnosticPending || _highSpeedTelemetry))
                    mode = BleWorkloadMode.Service;
                var nowCharging = DateTimeOffset.Now;
                var chargingSessionLive = _chargingSessions.HasActiveSession ||
                    (_lastBmsSampleAt is { } bmsAt &&
                     nowCharging - bmsAt < TimeSpan.FromSeconds(5) &&
                     _lastBmsCurrent is > 0.06) ||
                    (_lastSystemStatusAt is { } stateAt &&
                     nowCharging - stateAt < TimeSpan.FromSeconds(8) &&
                     _lastRobotSystemStatus == 15);
                // Active actuator tests retain motor priority. OEM parking gets fresh state/BMS.
                var chargePriority = mode != BleWorkloadMode.Archive &&
                    (_parkingScenarioPolling ||
                     (!_highSpeedTelemetry && !WorkspaceBusy && chargingSessionLive));
                var profile = chargePriority
                    ? BlePollingProfile.CreateCharging(mini)
                    : BlePollingProfile.Create(mode, mini, _highSpeedTelemetry);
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
                    CaptureUiMarker($"BLE MODE · {profile.Mode.ToString().ToUpperInvariant()}",
                        $"loop={profile.LoopDelay.TotalMilliseconds:0}ms; BMS={profile.BmsInterval.TotalSeconds:0}s; " +
                        $"detailed={profile.DetailedBmsInterval.TotalSeconds:0}s; slowPdt={!profile.SuppressSlowPdt}");
                }

                if (!_nodesWindow.AutoPollEnabled)
                {
                    AutoPollStatusText.Text = "Автоопрос приостановлен";
                    _nodesWindow.SetAutoPollStatus("Автоопрос приостановлен");
                    await Task.Delay(1000, cancellationToken);
                    continue;
                }

                // Persistent error memory is a slow transaction. Do not interleave motor,
                // state or BMS writes until its delayed systemUpdateBuf response arrives.
                if (_robot.IsErrorHistoryReadActive)
                {
                    AutoPollStatusText.Text = "Автоопрос приостановлен: читаю историю ошибок…";
                    _nodesWindow.SetAutoPollStatus("Фоновая телеметрия временно приостановлена для истории ошибок");
                    await Task.Delay(250, cancellationToken);
                    continue;
                }

                if (_prioritySystemDiagnosticPending)
                {
                    AutoPollStatusText.Text = "Приоритетный опрос GNSS / электроники…";
                    _nodesWindow.SetAutoPollStatus("Ожидаю приоритетный диагностический ответ робота");
                    await Task.Delay(180, cancellationToken);
                    continue;
                }

                AutoPollStatusText.Text = "Живая телеметрия выполняется…";
                _nodesWindow.SetAutoPollStatus("Живая телеметрия выполняется…");
                var stressBmsPriority = _stressTestCancellation is not null && mode != BleWorkloadMode.Archive;
                try
                {
                    if (chargePriority || stressBmsPriority)
                    {
                        // BMS first during charging. One serialized loop prevents
                        // overlapping TX; TX does not imply a real RX telemetry sample.
                        if (DateTimeOffset.Now >= nextBmsPoll)
                        {
                            var bmsAge = DateTimeOffset.Now - (_lastBmsSampleAt ?? DateTimeOffset.MinValue);
                            if (stressBmsPriority && bmsAge >= TimeSpan.FromSeconds(3))
                                CaptureUiMarker("STRESS BMS RETRY", $"last valid RX age={bmsAge.TotalSeconds:0.0}s");
                            await _robot.RequestAutomaticBmsPollAsync(cancellationToken, stressBmsPriority);
                            nextBmsPoll = DateTimeOffset.Now + (stressBmsPriority && bmsAge >= TimeSpan.FromSeconds(3)
                                ? TimeSpan.FromMilliseconds(750) : profile.BmsInterval);
                        }
                        await _robot.RequestFastTelemetryPollAsync(cancellationToken, true);
                    }
                    else
                    {
                        await _robot.RequestFastTelemetryPollAsync(cancellationToken, profile.LightweightMotorCycle);
                        if (DateTimeOffset.Now >= nextBmsPoll)
                        {
                            await _robot.RequestAutomaticBmsPollAsync(cancellationToken);
                            nextBmsPoll = DateTimeOffset.Now + profile.BmsInterval;
                        }
                    }
                    if (DateTimeOffset.Now >= nextDetailedBmsPoll)
                    {
                        await _robot.RequestAutomaticDetailedBmsPollAsync(cancellationToken,
                            allowIdleRetry: !WorkspaceBusy && !_highSpeedTelemetry);
                        nextDetailedBmsPoll = DateTimeOffset.Now + profile.DetailedBmsInterval;
                    }
                    if (DateTimeOffset.Now >= nextSnapshotPoll)
                    {
                        await _robot.RequestSystemSnapshotAsync();
                        nextSnapshotPoll = DateTimeOffset.Now + profile.SnapshotInterval;
                    }
                    if (!stressBmsPriority && DateTimeOffset.Now >= nextStationTemperaturePoll)
                    {
                        // 130/9 returns only ACK on the tested H723. Do not repeat it as if
                        // independent charger V/I were available; retain manual probe.
                        await _robot.RequestStationTemperatureAsync(cancellationToken);
                        nextStationTemperaturePoll = DateTimeOffset.Now + profile.StationTemperatureInterval;
                    }
                    // Prioritise wheel/cutter measurements BEFORE potentially slow BMS,
                    // system and station reads, so graphs do not wait for a PDT timeout.

                    AutoPollStatusText.Text = _highSpeedTelemetry
                        ? $"SERVICE: {DateTime.Now:HH:mm:ss} · моторы ускоренно · BMS {profile.BmsInterval.TotalSeconds:0} с"
                        : $"{profile.Mode.ToString().ToUpperInvariant()}: {DateTime.Now:HH:mm:ss} · моторы {(profile.LightweightMotorCycle ? "по очереди" : "пакетом")} · BMS {profile.BmsInterval.TotalSeconds:0} с · полный BMS {profile.DetailedBmsInterval.TotalSeconds:0} с";
                    _nodesWindow.SetAutoPollStatus(
                        _highSpeedTelemetry
                            ? $"SERVICE · {DateTime.Now:HH:mm:ss} · моторы ускоренно, STOP остаётся критическим"
                            : $"{profile.Mode.ToString().ToUpperInvariant()} · {DateTime.Now:HH:mm:ss} · " +
                              $"BMS {profile.BmsInterval.TotalSeconds:0} с · температуры {profile.DetailedBmsInterval.TotalSeconds:0} с");
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception error)
                {
                    AutoPollStatusText.Text = $"Ошибка автоопроса: {error.Message}";
                    _nodesWindow.SetAutoPollStatus($"Ошибка автоопроса: {error.Message}");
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
        AutoPollStatusText.Text = "Автоопрос остановлен";
        _nodesWindow.SetAutoPollStatus("Автоопрос остановлен");
    }

    private void LogReceiverOnProgressChanged(long received, long? total) => Dispatcher.Invoke(() =>
    {
        LogProgress.IsIndeterminate = total is null or <= 0;
        if (total is > 0)
        {
            LogProgress.Value = received * 100d / total.Value;
            LogProgressText.Text = $"Получено {FormatBytes(received)} из {FormatBytes(total.Value)}";
            _nodesWindow.SetLogDownloadState(true, LogProgressText.Text, LogProgress.Value);
            _activeAiArchiveProgress?.Report(new AiWorkflowProgress(
                7 + LogProgress.Value * 0.14,
                "ВЫГРУЗКА АРХИВА",
                $"{FormatBytes(received)} / {FormatBytes(total.Value)} · {LogProgress.Value:0}%"));
        }
        else
        {
            LogProgressText.Text = $"Получено {FormatBytes(received)}";
            _nodesWindow.SetLogDownloadState(true, LogProgressText.Text);
            _activeAiArchiveProgress?.Report(new AiWorkflowProgress(
                12, "ВЫГРУЗКА АРХИВА", $"Получено {FormatBytes(received)}", true));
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

    private static string? ResolveActiveBindIp(string requested)
    {
        if (IPAddress.TryParse(requested, out var requestedIp) && IsActiveLocalIpv4(requestedIp))
            return requestedIp.ToString();

        var candidates = NetworkInterface.GetAllNetworkInterfaces()
            .Where(adapter => adapter.OperationalStatus == OperationalStatus.Up &&
                              adapter.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(adapter => adapter.GetIPProperties().UnicastAddresses
                .Select(address => (adapter, address: address.Address)))
            .Where(item => item.address.AddressFamily == AddressFamily.InterNetwork &&
                           !IPAddress.IsLoopback(item.address) &&
                           !item.address.ToString().StartsWith("169.254."))
            .OrderByDescending(item => item.adapter.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
            .ThenByDescending(item => IsPrivateIpv4(item.address))
            .Select(item => item.address.ToString())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        return candidates.FirstOrDefault();
    }

    private static bool IsActiveLocalIpv4(IPAddress address) =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(adapter => adapter.OperationalStatus == OperationalStatus.Up &&
                              adapter.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(adapter => adapter.GetIPProperties().UnicastAddresses)
            .Any(item => item.Address.AddressFamily == AddressFamily.InterNetwork && item.Address.Equals(address));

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
        _idleMaintenanceCancellation?.Cancel();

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
