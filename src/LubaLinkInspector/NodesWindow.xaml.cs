using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using LubaLinkInspector.Controls;
using LubaLinkInspector.Models;
using LubaLinkInspector.Services;
using Microsoft.Win32;
using MediaBrush = System.Windows.Media.Brush;
using MediaColor = System.Windows.Media.Color;
using MediaColorConverter = System.Windows.Media.ColorConverter;
using MessageBox = System.Windows.MessageBox;
using WpfApplication = System.Windows.Application;
using WpfButton = System.Windows.Controls.Button;

namespace LubaLinkInspector;

public partial class NodesWindow : Window
{
    private readonly LogAnalysisService _logAnalysis = new();
    private readonly ChatGptMainLogsPackagingService _chatGptLogsPackaging = new();
    private readonly HashSet<System.Windows.Controls.GroupBox> _autoCollapsedChartCards = [];
    private System.Windows.Data.ListCollectionView? _parkingStageView;
    private CancellationTokenSource? _aiCancellation;
    private bool _aiBusy;
    private string? _capturePath;
    private readonly System.Windows.Threading.DispatcherTimer _electronicsFastProbeTimer = new()
    {
        Interval = TimeSpan.FromMilliseconds(350)
    };
    private readonly System.Windows.Threading.DispatcherTimer _liftFastRefreshTimer = new()
    {
        Interval = TimeSpan.FromMilliseconds(250)
    };
    private bool _liftFastRefreshBusy;
    private CancellationTokenSource? _electronicsFastProbeCancellation;
    private readonly System.Windows.Threading.DispatcherTimer _rainAutoPollTimer = new()
    {
        Interval = TimeSpan.FromSeconds(1)
    };
    private readonly System.Windows.Threading.DispatcherTimer _buttonsAutoPollTimer = new()
    {
        Interval = TimeSpan.FromSeconds(2)
    };
    private CancellationTokenSource? _buttonsAutoPollCancellation;
    private bool _buttonsAutoPollBusy;
    private bool _buttonsPollSafetyTurn;
    private CancellationTokenSource? _rainAutoPollCancellation;
    private bool _rainAutoPollBusy;
    private int _vaUltrasonicProbeIndex;
    private double? _rainPreviousValue;
    // Module cards are an operator-requested snapshot, never a live mirror.
    private readonly System.Windows.Threading.DispatcherTimer _electronicsLiveMirrorTimer = new()
    {
        Interval = TimeSpan.FromMilliseconds(250)
    };
    private bool _connectCheckingBusy;
    private readonly System.Windows.Threading.DispatcherTimer _connectionModulesAutoRefreshTimer = new()
    {
        Interval = TimeSpan.FromSeconds(15)
    };
    private bool _connectionModulesAutoRefreshBusy;
    private bool _connectionModulesAutoRefreshArmed;
    private DateTimeOffset _connectionModulesAutoRefreshStartedAt = DateTimeOffset.MinValue;
    private DateTimeOffset _connectCheckingCaptureStartedAt = DateTimeOffset.MinValue;
    private bool _electronicsFastProbeBusy;
    private bool _electronicsFastProbeBumperTurn;
    private DateTimeOffset? _lastBumperProbeAt;
    private bool _mamoSuiteBusy;
    private CancellationTokenSource? _mamoSuiteCancellation;
    private readonly DiagnosticRunStore _diagnosticRuns = new();
    private readonly WarrantyStore _warrantyStore = new();
    private readonly PositioningTestSettingsStore _positioningSettingsStore = new();
    private PositioningTestSettings _positioningSettings = new();
    private bool _allowClose;
    private bool _cuttersRunning;
    private int _cutterStarts;
    private DateTimeOffset? _cutterStartedAt;
    private DateTimeOffset? _lastCutterSampleAt;
    private DateTimeOffset? _lastWheelTelemetryAt;
    private DateTimeOffset? _lastWheelExtendedTelemetryAt;
    private DateTimeOffset? _lastCutterExtendedTelemetryAt;
    private bool _nativeWheelSelfCheckFault;
    private bool _nativeCutterSelfCheckFault;
    private DateTimeOffset? _lastNativeMotorSelfCheckAt;
    private DateTimeOffset? _lastStationIrProbeAt;
    private readonly Dictionary<string, DateTimeOffset> _lastWheelNodeSamples = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTimeOffset> _lastCutterNodeSamples = new(StringComparer.OrdinalIgnoreCase);
    private WheelMotorValidationSnapshot? _lastWheelActiveValidation;
    private DateTimeOffset? _lastBmsTelemetryAt;
    private (double Voltage, double Current, DateTimeOffset At)? _stressPowerPair;
    private double _cutterRunSeconds;
    private double _leftStartPeak;
    private double _rightStartPeak;
    private double? _lastSpinUpSeconds;
    private double? _lastLiftHeight;
    private DateTimeOffset? _lastLiftAt;
    private DateTimeOffset? _lastStressLiftCurrentAt;
    private DateTimeOffset? _liftMovementStartedAt;
    private string _liftDirection = "Остановлен";
    private double? _lastLiftTravelSeconds;
    private double _displayedLiftSpeedMmPerSecond;
    private DateTimeOffset? _lastLiftMotionAt;
    private bool _directLiftCurrentAlwaysZero = true;
    private bool _cuttingControlRunning;
    private bool _wheelControlRunning;
    private bool _wheelStartPending;
    private bool _wheelPersistent;
    private int _wheelHeldDirection;
    private bool _wheelPressActive;
    private CancellationTokenSource? _wheelSpeedChangeCancellation;
    private readonly Dictionary<string, double> _wheelSpeeds = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, double> _latestWheelRawValues = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, double> _latestWheelValues = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, double> _estimatedWheelCurrents = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, double> _latestBmsValues = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _latestBmsRawValues = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _detailedBmsFieldKeys = new(StringComparer.OrdinalIgnoreCase);
    private DateTimeOffset? _lastPdt53ReceivedAt;
    private DateTimeOffset? _lastPdt4At;
    private DateTimeOffset? _lastPdt7At;
    private DateTimeOffset? _lastPdt60At;
    private readonly Dictionary<string, string> _pdtDriverFields = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _pdtRtkFields = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _pdtNetworkFields = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<MamoSuiteConnectivityRow> _mamoSuiteConnectivityRows = CreateMamoSuiteConnectivityRows();
    private readonly Dictionary<string, MamoSuiteConnectivityRow> _mamoSuiteConnectivityByKey;
    private bool _hideUnconfirmedModules = true;
    private DateTimeOffset? _lastMamoSuiteConnectivityAt;
    private int? _lastMamoSuiteConnectivityType;
    private readonly AglxArchiveSeriesReader _aglxArchiveReader = new();
    private IReadOnlyList<AglxArchiveSegment> _aglxArchiveSegments = [];
    private CancellationTokenSource? _aglxArchiveCancellation;
    private readonly string _aglxArchiveCursorGroup = "archive-" + Guid.NewGuid().ToString("N");
    private BmsCapabilityProfile _latestBmsProfile = BmsFirmwareProfileCatalog.Unknown;
    private readonly Dictionary<string, double> _latestCuttingValues = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, double> _latestLiftValues = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, double> _latestFirmwareChargerValues = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, double> _latestFirmwareStationValues = new(StringComparer.OrdinalIgnoreCase);
    private string _wheelCommandDirection = "Остановлены";
    private double _leftCutterRpm;
    private double _rightCutterRpm;
    private double _leftCutterSignedRpm;
    private double _rightCutterSignedRpm;
    private double _lastRawLeftCutterRpm;
    private double _lastRawRightCutterRpm;
    private double _leftCutterDirectCurrent;
    private double _rightCutterDirectCurrent;
    private double? _calculatedLeftCutterCurrent;
    private double? _calculatedRightCutterCurrent;
    private DateTimeOffset? _liftEstimateActiveUntil;
    private double _electronicsBaselineCurrent = 0.35;
    private double _estimatedWheelCurrent;
    private double _estimatedLeftCutterCurrent;
    private double _estimatedRightCutterCurrent;
    private double _estimatedLiftCurrent;
    private readonly List<ChargingSample> _liveChargingSamples = [];
    private readonly List<ChargingSessionRecord> _chargingSessions = [];
    private bool _showingChargingHistory;
    private bool _chargingWasActive;
    private bool _chargingHasStarted;
    private bool _chargingSuppressedByDischarge;
    private DateTimeOffset? _chargingCandidateStartedAt;
    private int _chargingCandidateSamples;
    private string? _activeChargingOperationKey;
    private DateTimeOffset? _activeChargingOperationStartedAt;
    private int _chargingOperationSequence;
    private string? _displayedActiveChargingSessionId;
    private readonly List<DiagnosticPowerSample> _dischargeSamples = [];
    private BatteryReferenceCurve? _liveDischargeReferenceCurve;
    private double? _liveDischargeReferenceCapacity;
    private readonly List<DiagnosticRunRecord> _dischargeSessions = [];
    private bool _showingDischargeHistory;
    private readonly HashSet<string> _monitorAlertKeys = new(StringComparer.OrdinalIgnoreCase);
    private bool _monitorRecording;
    private DateTimeOffset? _monitorStartedAt;
    private bool _dischargeRecording;
    private DateTimeOffset _lastDischargeVisualUpdate = DateTimeOffset.MinValue;
    private DateTimeOffset? _dischargeStartedAt;
    private readonly List<string> _dischargeEvents = [];
    private DischargeLoadOptions? _activeDischargeOptions;
    private readonly System.Windows.Threading.DispatcherTimer _dischargeLimitTimer = new()
    {
        Interval = TimeSpan.FromMilliseconds(250)
    };
    private readonly Stopwatch _dischargeLimitClock = new();
    private string? _dischargeTimeLimitInputMinutes;
    private bool _dischargeStopInProgress;
    private double? _lastStationTemperature;
    private double? _lastBatteryTemperature;
    private DateTimeOffset? _lastBatteryTemperatureAt;
    private double? _lastLidarTemperature;
    private double? _lastCpuTemperature;
    private double? _stressEmmcTemperature;
    private double? _lastImuTemperature;
    private string[]? _lastUltrasonicIllustrationRaw;
    private string? _lastBumperLeftRaw, _lastBumperRightRaw;
    private bool? _lidarFactoryPpsPassed, _lidarFactorySleepPassed;
    private string? _lastRainIllustrationRaw;
    private DateTimeOffset? _lastImuTelemetryAt;
    private string _robotName = "LUBA";
    private RobotIdentity _robotIdentity = RobotIdentity.Create("LUBA", null, null, 0);
    private RobotProfile _robotProfile = RobotProfileCatalog.Resolve(null, null);
    private string? _lastFirmwareModuleFingerprint;
    private string? _selectedAnalysisPath;
    private bool _liftCycleRunning;
    private CancellationTokenSource? _analysisCancellation;
    private DateTimeOffset? _analysisStartedAt;
    private int _liftMinimum = 25;
    private int _liftMaximum = 70;
    private bool _liftRangeInitialized;
    private bool _suppressLiftSliderCommand;
    private bool _liftRulerDragging;
    private int? _lastLiftCommandTarget;
    private DateTimeOffset? _lastLiftCommandAt;
    private CancellationTokenSource? _liftCommandDebounce;
    private CancellationTokenSource? _dischargeSpeedDebounce;
    private readonly SemaphoreSlim _liftCommandGate = new(1, 1);
    private DiagnosticRunRecord? _activeComplexRun;
    private ComplexScenarioKind? _activeComplexKind;
    private bool _complexRecording;
    private DateTimeOffset _lastComplexVisualUpdate = DateTimeOffset.MinValue;
    private ComplexTestWindow? _complexTestWindow;
    private int? _lastRobotSystemStatus;
    private int _activeErrorCount;
    private double? _lastSignedBmsCurrent;
    private int? _lastChargeState;
    private string? _activeRobotStateKey;
    private string? _activeRobotStateLabel;
    private DateTimeOffset? _activeRobotStateStartedAt;
    private int _robotStateSequence;
    private DateTimeOffset? _workingStateStartedAt;
    private DateTimeOffset? _unexpectedStopCandidateAt;
    private bool _unexpectedStopNotified;
    private readonly HashSet<DependencyObject> _activeVisualAnimations = [];
    private double? _lastAgcL1;
    private double? _lastAgcL2;
    private double? _lastAgcL5;
    private DateTimeOffset? _lastAgcUpdatedAt;
    // AGCL is sampled through the dedicated PDT diagnostic channel, not streamed continuously.
    // A successful sample is normally refreshed about once per minute, so the generic 3-second
    // live-telemetry watchdog must never clear it between polls. 90 seconds covers the normal
    // 60-second cadence plus one short retry window while still expiring genuinely stale data.
    private static readonly TimeSpan AgcSampleStaleAfter = TimeSpan.FromSeconds(90);
    private string? _liveLoraClientNumber;
    private string? _liveLoraSource;
    private double? _lastMonitorBluetoothRssi;
    private double? _lastMonitorWifiRssi;
    private double? _lastMonitorCellularRssi;
    private RobotSnapshot? _lastPositioningSnapshot;
    private DateTimeOffset _lastPositioningUpdatedAt = DateTimeOffset.MinValue;
    private bool _powerReadoutStaleApplied;
    private int _lastTimedMotorFreshnessMask = -1;
    private IReadOnlyList<RobotErrorOccurrence> _errorHistoryEntries = Array.Empty<RobotErrorOccurrence>();
    private IReadOnlyList<RobotErrorOccurrence> _filteredErrorHistoryEntries = Array.Empty<RobotErrorOccurrence>();
    private IReadOnlySet<RobotErrorOccurrence>? _timelineSelectedOccurrences;
    private int _errorHistoryVersion;
    private int _visibleErrorCount;
    private bool _suppressErrorFilterEvents;
    private CancellationTokenSource? _errorHistoryPreparationCancellation;
    private CancellationTokenSource? _errorFilterCancellation;
    private const int ErrorPageSize = 500;
    private readonly List<(double X, double Y, int? Rtk, DateTimeOffset Time)> _autoMapPoints = [];
    private readonly System.Windows.Threading.DispatcherTimer _autoMapTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private bool _autoMapRecording;
    private DateTimeOffset? _autoMapStartedAt;
    private TimeSpan _autoMapDuration;
    private double _autoMapDistance;
    private bool _stressRecording;
    private DateTimeOffset _lastStressUiRefreshAt = DateTimeOffset.MinValue;
    private StressTestRequest? _activeStressRequest;
    private DiagnosticRunRecord? _activeStressRun;
    private DateTimeOffset? _stressStartedAt;
    private DateTimeOffset _lastStressVisualUpdate = DateTimeOffset.MinValue;
    private double? _stressVoltageBeforePeak;
    private DateTimeOffset? _stressPeakStartedAt;
    private readonly HashSet<string> _stressAnomalyKeys = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _stressSuppressedGroups = new(StringComparer.OrdinalIgnoreCase);
    private int _stressPeakCount;
    private int _stressResetCount;
    private readonly object _stressDataGate = new();
    private DateTimeOffset? _lastStressLoadEventAt;
    private string? _lastStressLoadEventName;
    private bool? _stressLastConfirmedRtk;
    private int? _stressLastVioStatus;
    private int? _stressLastInsStatus;
    private double _stressWheelCommandPercent;
    private double _stressCutterCommandPercent;
    private int _stressLoadSequence;
    private readonly Dictionary<string, DateTimeOffset> _stressMotorMismatchSince = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _stressMotorMismatchSamples = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, double> _stressPreviousMotorSpeed = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTimeOffset> _stressCommandChangedAt = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTimeOffset> _stressResponseRecordedForCommand = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, double> _stressSessionMinimums = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, double> _stressSessionMaximums = new(StringComparer.OrdinalIgnoreCase);
    private string _stressStage = "PREPARE";
    private int _stressStageIndex = 1;
    private int _stressVoltageSagCount;
    private int _stressRpmDropCount;
    private readonly Dictionary<string, (DateTimeOffset Time, double Value)> _stressTemperatureBaselines = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTimeOffset> _stressImbalanceSince = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTimeOffset> _freshnessPulseTimes = new(StringComparer.OrdinalIgnoreCase);
    private string? _stressCriticalFault;
    private int _stressCombinedPeakCount;
    private int _stressCommunicationLossCount;
    private int _stressRtkLossCount;
    private int _stressVioLossCount;
    private int _stressInsLossCount;
    private int _stressErrorEventCount;
    private int _stressRawEventsDroppedFromMemory;
    private int _stressTelemetryFramesDroppedFromMemory;
    private const int StressRawEventMemoryLimit = 25_000;
    private const int StressTelemetryFrameMemoryLimit = 50_000;
    private const int StressBufferTrimBatch = 2_000;
    private DateTimeOffset? _lastLidarTelemetryAt;
    private DateTimeOffset? _lastOrientationTelemetryAt;

    private static List<MamoSuiteConnectivityRow> CreateMamoSuiteConnectivityRows() =>
    [
        new("Связь", "PDT_4G", "4G Module"),
        new("Связь", "PDT_4G_HUB", "4G Hub"),
        new("Связь", "PDT_WIFI", "Wi-Fi"),
        new("Связь", "PDT_LORA", "LoRa"),
        new("Позиционирование", "PDT_DEVICE_RTK", "RTK"),
        new("Зрение", "PDT_CAMERA", "Camera"),
        new("Зрение", "PDT_IR", "IR Sensor"),
        new("Зрение", "PDT_LIDAR", "LiDAR"),
        new("Зрение", "PDT_LIDAR_FUNC", "LiDAR Function"),
        new("Контроллеры", "PDT_MCU", "MCU"),
        new("Контроллеры", "PDT_IMU", "IMU"),
        new("Контроллеры", "PDT_BMS", "Battery"),
        new("Контроллеры", "PDT_CHARGE_IC", "Charger IC"),
        // Factory READ-ONLY Kit 4.12 checks moved from the removed panel.
        // They need a validated OEM verdict; a temperature value alone is NOT PASS.
        new("Колёса", "PDT_WHEEL_MOTOR_TEMP", "Wheel motor temperature"),
        new("Колёса", "PDT_WHEEL_MOS_TEMP", "Wheel MOS temperature"),
        new("Ножи", "PDT_CUTTER_MOTOR_TEMP", "Cutter motor temperature"),
        new("Ножи", "PDT_CUTTER_MOS_TEMP", "Cutter MOS temperature"),
        new("Ножи", "PDT_SUBCUTTER_MOTOR_TEMP", "Subcutter motor temperature"),
        new("Ножи", "PDT_SUBCUTTER_MOS_TEMP", "Subcutter MOS temperature"),
        new("Зарядка", "PDT_CHARGE_STATION_TEMP", "Charge station temperature"),
        new("Приводы", "PDT_LEFT_MOTOR", "Left Motor"),
        new("Приводы", "PDT_RIGHT_MOTOR", "Right Motor"),
        new("Приводы", "PDT_CUTTER_MOTOR", "Cutter Motor"),
        new("Приводы", "PDT_LIFT_MOTOR", "Lift Motor"),
        new("Датчики", "PDT_FRONT_BUMPER", "Front Bumper"),
        new("Датчики", "PDT_LEFT_PROTECT_KEY", "Left Side Bumper"),
        new("Датчики", "PDT_RIGHT_PROTECT_KEY", "Right Side Bumper"),
        // Older generations returned PDT_ENCODER while VA32XZEJ's 2026-10-08
        // extended type-54 set did not. Keep both so rows remain generation-safe.
        new("Датчики", "PDT_ENCODER", "Encoder")
    ];

    private static readonly HashSet<string> ElectronicsModuleKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "PDT_4G", "PDT_WIFI", "PDT_LORA", "PDT_DEVICE_RTK", "PDT_CAMERA", "PDT_IR",
        "PDT_LIDAR", "PDT_LIDAR_FUNC", "PDT_MCU", "PDT_IMU", "PDT_BMS",
        "PDT_LEFT_MOTOR", "PDT_RIGHT_MOTOR", "PDT_CUTTER_MOTOR", "PDT_LIFT_MOTOR",
        "PDT_FRONT_BUMPER"
    };

    public event Func<Task>? SyncRequested;
    public event Func<Task>? SnapshotRequested;
    public event Func<Task>? BatteryRequested;
    public event Func<Task>? WheelsRequested;
    public event Func<Task>? CuttersRequested;
    public event Func<Task>? LiftRequested;
    public event Func<int, Task>? LiftHeightRequested;
    public event Func<int, int, int, Task>? LiftCycleRequested;
    public event Func<Task>? StopLiftCycleRequested;
    public event Func<Task>? StartCuttersRequested;
    public event Func<Task>? StopCuttersRequested;
    public event Func<double, Task>? WheelForwardRequested;
    public event Func<double, Task>? WheelBackwardRequested;
    public event Func<double, Task>? WheelCommandChanged;
    public event Func<Task>? StopWheelsRequested;
    public event Func<Task>? ErrorHistoryRequested;
    public event Func<Task>? LidarModelRequested;
    public event Func<Task>? LidarHealthRequested;
    public event Func<Task>? LidarUartRequested;
    public event Action<bool>? AutoPollingChanged;
    public event Action? ChooseLogFolderRequested;
    public event Func<Task>? DownloadLogsRequested;
    public event Func<Task>? DownloadAndAnalyzeLogsRequested;
    public event Func<IProgress<AiWorkflowProgress>, Task<string?>>? DownloadRobotArchiveForAiRequested;
    public event Func<IProgress<AiWorkflowProgress>, Task<string?>>? ExportRobotArchiveRequested;
    public event Func<DischargeLoadOptions, Task>? StartDischargeLoadRequested;
    public event Func<double, Task>? DischargeWheelSpeedChanged;
    public event Func<Task>? StopDischargeLoadRequested;
    public event Action? CancelDownloadRequested;
    public event Action? OpenCaptureFolderRequested;
    public event Action? OpenChargingFolderRequested;
    public event Func<string, Task>? DeleteChargingSessionRequested;
    public event Func<Task>? CompleteChargingSessionRequested;
    public event Action<string>? NavigationChanged;
    public event Func<ComplexScenarioRequest, Task>? StartComplexScenarioRequested;
    public event Func<Task>? StopComplexScenarioRequested;
    public event Func<GuidedDiagnosticKind, Task>? GuidedDiagnosticRequested;
    public event Func<string, Task>? FirmwarePdtProbeRequested;
    public event Func<string, CancellationToken, Task<MamoSuiteServiceTestResult>>? MamoSuiteTestRequested;
    public event Func<string, CancellationToken, Task<MamoSuiteEndpointProbeResult>>? MamoSuiteEndpointProbeRequested;
    public event Func<Task>? ConnectCheckingRequested;
    public event Func<Task>? QuickMotorLinksRequested;
    public event Func<int, int, BmsDiscoveryCapture, IProgress<string>, CancellationToken, Task>? BmsDiscoveryRequested;
    private CancellationTokenSource? _bmsDiscoveryCancellation;
    private BmsDiscoveryCapture? _bmsDiscoveryCapture;

    private async void BmsDiscoveryStart_Click(object sender, RoutedEventArgs e)
    {
        if (_bmsDiscoveryCancellation is not null || BmsDiscoveryRequested is null) return;
        if (!int.TryParse(BmsDiscoverySeconds.Text, out var seconds) || seconds is < 15 or > 900)
        {
            BmsDiscoveryStatus.Text = "Введите окно RX от 15 до 900 секунд.";
            return;
        }
        var channel = BmsDiscoveryChannel.SelectedIndex;
        if (channel is < 0 or > 6) return;
        var capture = new BmsDiscoveryCapture();
        _bmsDiscoveryCapture = capture;
        using var cancellation = new CancellationTokenSource();
        _bmsDiscoveryCancellation = cancellation;
        BmsDiscoveryStart.IsEnabled = false;
        BmsDiscoveryStop.IsEnabled = true;
        BmsDiscoveryTrace.Clear();
        var progress = new Progress<string>(line =>
        {
            if (!ReferenceEquals(_bmsDiscoveryCapture, capture)) return;
            BmsDiscoveryStatus.Text = line;
            if (BmsDiscoveryTrace.Text.Length > 60000) BmsDiscoveryTrace.Clear();
            BmsDiscoveryTrace.AppendText(line + Environment.NewLine);
            BmsDiscoveryTrace.ScrollToEnd();
        });
        try
        {
            await BmsDiscoveryRequested(channel, seconds, capture, progress, cancellation.Token);
            BmsDiscoveryStatus.Text = "FINISHED · export ZIP; отсутствие ответа не означает неисправность BMS.";
        }
        catch (OperationCanceledException) { BmsDiscoveryStatus.Text = "STOPPED · partial capture available."; }
        catch (Exception error)
        {
            capture.Note("ERROR " + error.Message);
            BmsDiscoveryTrace.AppendText("BLOCKED / ERROR · " + error.Message + Environment.NewLine);
            BmsDiscoveryStatus.Text = error.Message;
        }
        finally
        {
            _bmsDiscoveryCancellation = null;
            BmsDiscoveryStart.IsEnabled = true;
            BmsDiscoveryStop.IsEnabled = false;
        }
    }

    private void BmsDiscoveryStop_Click(object sender, RoutedEventArgs e) =>
        _bmsDiscoveryCancellation?.Cancel();

    private static string BmsDiscoveryExportDirectory => AppPaths.In("Research", "BmsDiscovery");
    private bool _bmsDiscoveryExportBusy;

    private async void BmsDiscoveryExport_Click(object sender, RoutedEventArgs e)
    {
        if (_bmsDiscoveryExportBusy) return;
        if (_bmsDiscoveryCapture is not { } capture)
        {
            BmsDiscoveryExportStatus.Text = "Нет данных: сначала запустите Discovery.";
            return;
        }
        _bmsDiscoveryExportBusy = true;
        BmsDiscoveryExportButton.IsEnabled = false;
        string? staging = null;
        try
        {
            var directory = BmsDiscoveryExportDirectory;
            System.IO.Directory.CreateDirectory(directory);
            var path = System.IO.Path.Combine(directory,
                "LUBA3_BMS_Discovery_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") +
                "_" + Guid.NewGuid().ToString("N")[..8] + ".zip");
            staging = path + ".tmp";
            var temporaryPath = staging;
            BmsDiscoveryExportStatus.Text = "Сохраняю снимок захвата…";
            await Task.Run(() =>
            {
                capture.Export(temporaryPath);
                System.IO.File.Move(temporaryPath, path);
            });
            BmsDiscoveryExportStatus.Text = "ZIP сохранён: " + path;
        }
        catch (Exception error)
        {
            BmsDiscoveryExportStatus.Text = "Ошибка экспорта: " + error.Message;
        }
        finally
        {
            try { if (staging is not null && System.IO.File.Exists(staging)) System.IO.File.Delete(staging); }
            catch (Exception) { /* Do not let cleanup errors terminate the UI. */ }
            _bmsDiscoveryExportBusy = false;
            BmsDiscoveryExportButton.IsEnabled = true;
        }
    }

    private void BmsDiscoveryOpenFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var directory = BmsDiscoveryExportDirectory;
            System.IO.Directory.CreateDirectory(directory);
            Process.Start(new ProcessStartInfo(directory) { UseShellExecute = true });
        }
        catch (Exception error)
        {
            BmsDiscoveryExportStatus.Text = "Не удалось открыть папку: " + error.Message;
        }
    }

    public event Func<TaskEndTestingOptions, IProgress<string>, CancellationToken, Task<string>>? TestingEndTaskRequested;
    public event Func<string, CancellationToken, Task<MammotionCloudErrorHistory>>? TestingCloudErrorHistoryRequested;
    public event Func<AutoMapRunRequest, Task>? StartAutoMapRunRequested;
    public event Func<Task>? StopAutoMapRunRequested;
    public event Func<AutoMapRunVariant, Task>? ResetAutoMapRunRequested;
    public event Func<StressTestRequest, Task>? StartStressTestRequested;
    public event Func<Task>? StopStressTestRequested;
    public event Action<string, bool>? RuntimeNotificationRaised;

    public bool CutterSafetyConfirmed => true;
    public bool WheelSafetyConfirmed => true;
    public bool DischargeSafetyConfirmed => true;
    public bool AutoPollEnabled => true;
    public string BindIp => BindIpBox.Text.Trim();
    public string LogFolder => LogFolderBox.Text.Trim();

    public NodesWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => Dispatcher.BeginInvoke(new Action(AutoCollapseChartCards),
            System.Windows.Threading.DispatcherPriority.Loaded);
        _mamoSuiteConnectivityByKey = _mamoSuiteConnectivityRows.ToDictionary(
            row => row.Key, StringComparer.OrdinalIgnoreCase);
        RefreshElectronicsModuleCards();
        // Dashboard mirrors the SAME retained, explicitly requested Connect
        // Checking rows. Never spawn an extra BLE poll for the home screen.
        var homeSystemKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "PDT_MCU", "PDT_BMS", "PDT_CHARGE_IC",
            "PDT_4G", "PDT_4G_HUB", "PDT_WIFI", "PDT_LORA",
            "PDT_DEVICE_RTK", "PDT_CAMERA", "PDT_IR", "PDT_IMU",
            "PDT_LIDAR", "PDT_FRONT_BUMPER", "PDT_LIFT_MOTOR",
            "PDT_LEFT_MOTOR", "PDT_RIGHT_MOTOR"
        };
        DashboardConnectRows.ItemsSource =
            _mamoSuiteConnectivityRows.Where(row => homeSystemKeys.Contains(row.Key)).ToArray();
        RefreshAvailableConnectivityRows();
        UpdateConnectionChecksSummary(force: true);
        _autoMapTimer.Tick += (_, _) => UpdateAutoMapTimer();
        _electronicsFastProbeTimer.Tick += async (_, _) => await RunElectronicsFastProbeTickAsync();
        _liftFastRefreshTimer.Tick += async (_, _) => await RunLiftFastRefreshTickAsync();
        _liftFastRefreshTimer.Start();
        _rainAutoPollTimer.Tick += async (_, _) => await RunRainAutoPollAsync();
        _buttonsAutoPollTimer.Tick += async (_, _) => await RunButtonsAutoPollAsync();
        _electronicsLiveMirrorTimer.Tick += (_, _) => RefreshElectronicsLiveSummary();
        _electronicsLiveMirrorTimer.Start();
        _connectionModulesAutoRefreshTimer.Tick += async (_, _) => await RunConnectionModulesAutoRefreshAsync();
        _dischargeLimitTimer.Tick += (_, _) => CheckDischargeLimits();
        Closed += (_, _) =>
        {
            _bmsDiscoveryCancellation?.Cancel();
            _dischargeLimitTimer.Stop();
            _electronicsFastProbeCancellation?.Cancel();
            _electronicsLiveMirrorTimer.Stop();
            _connectionModulesAutoRefreshTimer.Stop();
            _electronicsFastProbeTimer.Stop();
            _liftFastRefreshTimer.Stop();
            _rainAutoPollTimer.Stop();
            _rainAutoPollCancellation?.Cancel();
            _buttonsAutoPollTimer.Stop();
            _buttonsAutoPollCancellation?.Cancel();
        };
        BuildLiftRuler();
        UpdateLiftRulerVisual(LiftHeightSlider.Value, null);
        // The old overview remains only as a compatibility container for bound fields;
        // the visible workspace starts directly with the field monitor.
        NodeTabs.SelectedIndex = 1;
        ConfigureRealtimeCharts();
        // This mini chart is intentionally isolated from the full-resolution service charts.
        DashboardPowerChart.ShowStatistics = false;
        DashboardPowerChart.ShowHiddenSeriesInLegend = false;
        DashboardPowerChart.ShowLatestValueLabels = false;
        DashboardPowerChart.ShowPeakValueLabels = false;
        DashboardPowerChart.CursorGroup = "dashboard-mini-power";
        DashboardPowerChart.Configure(new RealtimeSeriesDefinition(
            "dashboard_bms_voltage", "BMS V", MediaColor.FromRgb(69, 212, 157), "V"));
        DashboardPowerChart.MinHeight = 0;
        DashboardPowerChart.CompactMode = true; // mini chart: no full-size axes in 120 px card
        DashboardPowerChart.MinimumSpan = 1;
        DashboardRecentEventsList.Items.Add("Ожидание подтверждённых событий");
        RobotErrorTimeline.OccurrenceSelected += SelectErrorOccurrenceFromTimeline;
        RobotErrorTimeline.ClusterSelected += SelectErrorClusterFromTimeline;
        _positioningSettings = _positioningSettingsStore.Load();
        TestLoraNumberBox.Text = _positioningSettings.TestLoraNumber;
        SetDischargeSessions([]);
        RefreshAnalysisHistory();
        AiApiConfigurationText.Text = "ЛОКАЛЬНАЯ ПОДГОТОВКА · API НЕ ИСПОЛЬЗУЕТСЯ";
        AiApiConfigurationText.Foreground = (MediaBrush)FindResource("AccentBrush");
        AiUsageText.Text = "Готовый ZIP —";
        InitializeMamoSuiteLab();
    }

    private void InitializeMamoSuiteLab()
    {
        MamoSuiteFunctionConfigGrid.ItemsSource = MamoSuite210Catalog.FunctionConfigReferences;
        MamoSuiteFactoryPoolGrid.ItemsSource = MamoSuite210Catalog.FactoryPoolReferences;
        MamoSuiteModulesGrid.ItemsSource = MamoSuite210Catalog.ReferenceModules;
        MamoSuiteScpGrid.ItemsSource = MamoSuite210Catalog.ServiceCheckPoints;
        MamoSuiteQcGrid.ItemsSource = MamoSuite210Catalog.QcTests;
        MamoSuiteEndpointsGrid.ItemsSource = MamoSuite210Catalog.AfterSaleEndpoints;
        MamoSuiteEndpointBox.ItemsSource = MamoSuite210Catalog.AfterSaleEndpoints;
        MamoSuiteCatalogSummaryText.Text = MamoSuite210Catalog.BuildReferenceSummary();
        MamoSuiteLuba4ProfilesText.Text = string.Join(Environment.NewLine,
            MamoSuite210Catalog.Luba4Profiles.Select(profile =>
                $"{profile.InternalModel} · {profile.Product} · lift {profile.LiftMinMm}–{profile.LiftMaxMm} mm · " +
                $"work/cut max {profile.WorkSpeedMax:0.0}/{profile.CuttingSpeedMax:0.0} m/s · path {profile.PathSpaceMin}–{profile.PathSpaceMax}"));
        MamoSuiteBatteryCurvesText.Text = string.Join(Environment.NewLine,
            BatteryReferenceCurveCatalog.Curves.Select(curve =>
                $"{curve.Name} · {curve.Points.Count} точек · X {curve.Points[0].RawX}…{curve.Points[^1].RawX} " +
                $"(вероятно секунды) · SOC {curve.Points[^1].SocPercent}…{curve.Points[0].SocPercent}%"));
        RefreshMamoSuiteCatalog();
    }

    private void RefreshMamoSuiteCatalog()
    {
        if (!IsInitialized || MamoSuiteTestsGrid is null) return;
        var compatibleOnly = MamoSuiteCompatibleOnlyCheckBox.IsChecked == true;
        var tests = MamoSuite210Catalog.Tests
            .Where(test => !compatibleOnly || test.AppliesTo(_robotProfile))
            .OrderBy(test => test.Group, StringComparer.OrdinalIgnoreCase)
            .ThenBy(test => test.Label, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        MamoSuiteTestsGrid.ItemsSource = tests;
        MamoSuiteProfileText.Text =
            $"Профиль: {_robotProfile.DisplayName} · generation {_robotProfile.Generation} · " +
            $"совместимых тестов {MamoSuite210Catalog.Tests.Count(test => test.AppliesTo(_robotProfile))}/{MamoSuite210Catalog.Tests.Count}";
        if (MamoSuiteTestsGrid.SelectedItem is null && tests.Length > 0)
            MamoSuiteTestsGrid.SelectedIndex = 0;
    }

    private void MamoSuiteFilterChanged(object sender, RoutedEventArgs e) => RefreshMamoSuiteCatalog();

    private void MamoSuiteRefreshCatalogButton_Click(object sender, RoutedEventArgs e) =>
        RefreshMamoSuiteCatalog();

    private void MamoSuiteEndpointBox_SelectionChanged(object sender,
        System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (MamoSuiteProbeEndpointButton is null) return;
        MamoSuiteProbeEndpointButton.IsEnabled =
            MamoSuiteEndpointBox.SelectedItem is MamoSuiteReferenceItem item &&
            item.Status.Equals("READ PROBE", StringComparison.OrdinalIgnoreCase);
    }

    private async void MamoSuiteProbeEndpointButton_Click(object sender, RoutedEventArgs e)
    {
        if (_mamoSuiteBusy || MamoSuiteEndpointProbeRequested is null ||
            MamoSuiteEndpointBox.SelectedItem is not MamoSuiteReferenceItem item) return;
        if (!item.Status.Equals("READ PROBE", StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show(WpfApplication.Current.MainWindow ?? this,
                "Этот endpoint оставлен CATALOG ONLY: приложение не будет вызывать потенциально изменяющую серверную операцию.",
                "MamoSuite 2.10", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        SetMamoSuiteBusy(true, $"AFTER-SALE · {item.Name}…");
        _mamoSuiteCancellation?.Cancel();
        _mamoSuiteCancellation?.Dispose();
        _mamoSuiteCancellation = new CancellationTokenSource();
        try
        {
            var result = await MamoSuiteEndpointProbeRequested.Invoke(item.Name, _mamoSuiteCancellation.Token);
            MamoSuiteEndpointResultText.Text = PrettyJson(result.RawJson);
            MamoSuiteRunStatusText.Text = $"AFTER-SALE RX · {item.Name} · {result.Time:HH:mm:ss}";
            MamoSuiteRunStatusText.Foreground = (MediaBrush)FindResource("AccentBrush");
        }
        catch (Exception error)
        {
            MamoSuiteEndpointResultText.Text = error.Message;
            MamoSuiteRunStatusText.Text = $"AFTER-SALE ERROR · {error.Message}";
            MamoSuiteRunStatusText.Foreground = (MediaBrush)FindResource("ErrorBrush");
        }
        finally
        {
            SetMamoSuiteBusy(false, MamoSuiteRunStatusText.Text);
        }
    }

    // Mammotion Kit 4.12.6.0 embedded model self_check: explicitly initiated
    // observation only. Includes verified LiDAR read-only entries from the older catalog.
    // Never include sleep/wake, IMU stall/start, PPS SET,
    // wheel/cutter drive, lift, or battery heating in this action.
    // The PDT_INFO 54 Connect Checking transport may remain silent on LUBA 3
    // even if independent OEM GETs respond. This is evidence-only fallback,
    // NOT a replacement for hardware connectivity self-check.
    // Factory test RX and native PDT_INFO54 hardware connectivity are separate.
    // A bare "0" is a real transport reply but NOT proof of LiDAR status.
    private void ApplyOemReadOnlyEvidence(MamoSuiteServiceTestResult result)
    {
        var lidar = result.Key.StartsWith("lidar", StringComparison.OrdinalIgnoreCase);
        var imu = result.Key == "kit4126_imu_status";
        if (!lidar && !imu) return;

        var payload = result.Raw.Trim();
        var namedLidarField = lidar &&
            (payload.Contains("gap_angle:", StringComparison.OrdinalIgnoreCase) ||
             payload.Contains("sync_status:", StringComparison.OrdinalIgnoreCase) ||
             payload.Contains("temp:", StringComparison.OrdinalIgnoreCase) ||
             payload.Contains("ttyS", StringComparison.OrdinalIgnoreCase));
        var meaningfulImu = imu && payload.Contains("status:OK", StringComparison.OrdinalIgnoreCase);
        // OEM gap/temperature describe the LiDAR sensor; PPS/UART/eeprom
        // describe its functional path. Preserve independent RX and timestamps:
        // do not overwrite the LiDAR gap-angle row with the subsequent PPS test.
        var lidarFunction = lidar &&
            (result.Key.Contains("pps", StringComparison.OrdinalIgnoreCase) ||
             result.Key.Contains("uart", StringComparison.OrdinalIgnoreCase) ||
             result.Key.Contains("eeprom", StringComparison.OrdinalIgnoreCase));
        var keys = lidar
            ? lidarFunction ? new[] { "PDT_LIDAR_FUNC" } : new[] { "PDT_LIDAR" }
            : new[] { "PDT_IMU" };

        // Keep this observation outside the Connect Checking result table.
        // Only the explicit per-device test verdicts can affect its PASS/FAIL.

        if (lidar)
        {
            if (payload.Contains("sync_status:", StringComparison.OrdinalIgnoreCase))
                MarkElectronicsModuleLive("PDT_LIDAR_FUNC", "130/110 · sync_status RAW RX", result.Time);
            else if (payload.Contains("gap_angle:", StringComparison.OrdinalIgnoreCase) ||
                     payload.Contains("temp:", StringComparison.OrdinalIgnoreCase))
                MarkElectronicsModuleLive("PDT_LIDAR", "130/110 · LiDAR named RAW RX", result.Time);
            LidarStatusText.Text = namedLidarField
                ? "OEM LiDAR: именованные данные RX · заводской критерий и реальная работа проверяются отдельно"
                : payload.Length > 0
                    ? "OEM LiDAR: ответ получен, но значение/маршрут НЕ ПОДТВЕРЖДЕНЫ"
                    : "OEM LiDAR: NO DATA · датчик не подтверждён";
        }
        if (imu && meaningfulImu)
        {
            ImuDiagnosticStatusText.Text = "LIVE · IMU status:OK · измерения получены";
            ImuDiagnosticText.Text = payload;
        }
        UpdateConnectionChecksSummary();
    }

    public void ShowLuba3OemConnectivityFallback(
        IReadOnlyList<MamoSuiteServiceTestResult> results, IReadOnlyList<string> errors)
    {
        if (!Dispatcher.CheckAccess())
        {
            _ = Dispatcher.BeginInvoke(new Action(() =>
                ShowLuba3OemConnectivityFallback(results, errors)));
            return;
        }

        var report = new List<string>
        {
            "PDT_INFO 54 NO RESPONSE · независимый OEM READ ONLY (НЕ Connect Checking PASS)"
        };
        foreach (var result in results)
        {
            ApplyOemReadOnlyEvidence(result);
            var hasPayload = result.Raw.Split(new[] { '\r', '\n' },
                    StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Any(part => part.Length > 0 &&
                    !part.Equals("ok", StringComparison.OrdinalIgnoreCase) &&
                    !part.Equals("ack", StringComparison.OrdinalIgnoreCase) &&
                    !part.Equals("success", StringComparison.OrdinalIgnoreCase));
            var state = hasPayload ? "RX · RAW / CHECK" : "NO DATA";
            report.Add($"{state} · {result.Label} · {result.Time:HH:mm:ss} · " +
                       $"{(hasPayload ? result.Raw : "Нет подтверждённых диагностических значений")}");

        }
        foreach (var error in errors) report.Add("NO DATA · " + error);
        if (results.Count == 0 && errors.Count == 0)
            report.Add("NO DATA · OEM-профиль для этой модели не определён; команды не отправлены");
        Kit4126ReadOnlyStatusText.Text = string.Join("\n\n", report);
    }

    private async void Kit4126ReadOnlyButton_Click(object sender, RoutedEventArgs e)
    {
        if (_mamoSuiteBusy) return;
        if (MamoSuiteTestRequested is null)
        {
            Kit4126ReadOnlyStatusText.Text = "NO BLE · нет доступного сервиса OEM-запросов.";
            return;
        }

        var tests = MamoSuite210Catalog.Tests
            .Where(test => (test.Key.StartsWith("kit4126_", StringComparison.Ordinal) ||
                            test.Key is "lidar232_temp" or "lidar232_eeprom" or
                                "lidar432_temp" or "lidar432_pps" or "lidar432_gap" or
                                "lidar432_uart1" or "lidar432_uart7" or "lidar432_uart4" or
                                "lidar442_gap" or "lidar442_pps") &&
                           test.Risk == MamoSuiteTestRisk.ReadOnly &&
                           test.Set is null && test.Done is null &&
                           test.AppliesTo(_robotProfile))
            .ToArray();
        if (tests.Length == 0)
        {
            Kit4126ReadOnlyStatusText.Text =
                $"UNSUPPORTED / UNKNOWN · нет подтверждённого OEM read-only профиля для {_robotProfile.DisplayName}.";
            return;
        }

        _mamoSuiteCancellation?.Cancel();
        _mamoSuiteCancellation?.Dispose();
        _mamoSuiteCancellation = new CancellationTokenSource();
        var token = _mamoSuiteCancellation.Token;
        var lines = new List<string>();
        SetMamoSuiteBusy(true, $"Kit 4.12 · ручной READ ONLY · {tests.Length}...");
        Kit4126ReadOnlyButton.IsEnabled = false;
        try
        {
            foreach (var test in tests)
            {
                token.ThrowIfCancellationRequested();
                Kit4126ReadOnlyStatusText.Text =
                    $"READ ONLY · {test.Label} ({lines.Count + 1}/{tests.Length})...";
                try
                {
                    var result = await MamoSuiteTestRequested.Invoke(test.Key, token);
                    ApplyOemReadOnlyEvidence(result);
                    // Factory JSON lists expected ranges, but a value outside its
                    // production test conditions is not proof of a failed motor.
                    // This first implementation shows RX / NO DATA, not PASS.
                    var snippet = result.Raw.Length <= 280 ? result.Raw : result.Raw[..280] + "…";
                    lines.Add($"{result.Label} · {result.Summary}" +
                              (string.IsNullOrWhiteSpace(snippet) ? "" : $"\n{snippet}"));
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception error)
                {
                    lines.Add($"{test.Label} · NO DATA / ERROR: {error.GetType().Name}: {error.Message}");
                }
            }
            Kit4126ReadOnlyStatusText.Text = string.Join("\n\n", lines);
        }
        catch (OperationCanceledException)
        {
            Kit4126ReadOnlyStatusText.Text = "CANCELLED · OEM-запросы остановлены.";
        }
        finally
        {
            Kit4126ReadOnlyButton.IsEnabled = true;
            SetMamoSuiteBusy(false, "Kit 4.12 · ручной READ ONLY завершён");
        }
    }

    private async void MamoSuiteRunSelectedButton_Click(object sender, RoutedEventArgs e)
    {
        if (MamoSuiteTestsGrid.SelectedItem is MamoSuiteServiceTestDescriptor test)
            await RunMamoSuiteUiTestAsync(test);
    }

    private async void MamoSuiteRunSafeButton_Click(object sender, RoutedEventArgs e)
    {
        if (_mamoSuiteBusy || MamoSuiteTestRequested is null) return;
        var tests = MamoSuite210Catalog.Tests
            .Where(test => test.AppliesTo(_robotProfile) && test.Risk == MamoSuiteTestRisk.ReadOnly)
            .ToArray();
        if (tests.Length == 0) return;

        _mamoSuiteCancellation?.Cancel();
        _mamoSuiteCancellation?.Dispose();
        _mamoSuiteCancellation = new CancellationTokenSource();
        SetMamoSuiteBusy(true, $"READ-ONLY пакет · {tests.Length} тестов…");
        var report = new List<string>();
        try
        {
            foreach (var test in tests)
            {
                MamoSuiteRunStatusText.Text = $"READ-ONLY · {test.Label}…";
                try
                {
                    var result = await MamoSuiteTestRequested.Invoke(test.Key, _mamoSuiteCancellation.Token);
                    report.Add($"{result.StatusText,-4} · {test.Label}\n{result.Summary}\n{result.Raw}");
                }
                catch (Exception error)
                {
                    report.Add($"ERROR · {test.Label}\n{error.Message}");
                }
            }
            MamoSuiteResultText.Text = string.Join("\n\n────────────────────────\n\n", report);
            MamoSuiteRunStatusText.Text = $"READ-ONLY пакет завершён · {tests.Length} тестов";
            MamoSuiteRunStatusText.Foreground = (MediaBrush)FindResource("AccentBrush");
        }
        finally
        {
            SetMamoSuiteBusy(false, MamoSuiteRunStatusText.Text);
        }
    }

    private async Task RunMamoSuiteUiTestAsync(MamoSuiteServiceTestDescriptor test)
    {
        if (_mamoSuiteBusy || MamoSuiteTestRequested is null) return;
        if (!test.AppliesTo(_robotProfile))
        {
            MessageBox.Show(WpfApplication.Current.MainWindow ?? this,
                $"Тест {test.Label} относится к scope {test.Scope}, текущий профиль: {_robotProfile.DisplayName}.",
                "MamoSuite 2.10", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (test.Risk == MamoSuiteTestRisk.ManualInteraction &&
                 !string.IsNullOrWhiteSpace(test.UserInstruction))
        {
            var proceed = MessageBox.Show(WpfApplication.Current.MainWindow ?? this,
                test.UserInstruction + "\n\nНажмите OK и выполните действие во время опроса.",
                test.Label, MessageBoxButton.OKCancel, MessageBoxImage.Information);
            if (proceed != MessageBoxResult.OK) return;
        }

        _mamoSuiteCancellation?.Cancel();
        _mamoSuiteCancellation?.Dispose();
        _mamoSuiteCancellation = new CancellationTokenSource();
        if (test.Key is "lidar442_pps" or "lidar442_sleep")
        {
            var target = test.Key == "lidar442_pps" ? LidarFactoryPpsResultText : LidarFactorySleepResultText;
            target.Text = "Опрос… · ожидается ответ робота";
            target.Foreground = (MediaBrush)FindResource("WarnBrush");
            if (test.Key == "lidar442_pps") _lidarFactoryPpsPassed = null;
            else _lidarFactorySleepPassed = null;
            RefreshLidarFactorySummary();
        }
        SetMamoSuiteBusy(true, $"MamoSuite · {test.Label}…");
        try
        {
            var result = await MamoSuiteTestRequested.Invoke(test.Key, _mamoSuiteCancellation.Token);
            ShowMamoSuiteResult(result);
        }
        catch (OperationCanceledException)
        {
            MamoSuiteRunStatusText.Text = "MamoSuite тест отменён.";
            MamoSuiteRunStatusText.Foreground = (MediaBrush)FindResource("WarnBrush");
            SetLidarFactoryNoData(test.Key, "ОТМЕНЕНО · нового результата нет");
        }
        catch (Exception error)
        {
            MamoSuiteRunStatusText.Text = $"MamoSuite ERROR · {error.Message}";
            MamoSuiteRunStatusText.Foreground = (MediaBrush)FindResource("ErrorBrush");
            MamoSuiteResultText.Text = error.ToString();
            SetLidarFactoryNoData(test.Key, $"NO DATA · {error.Message}");
        }
        finally
        {
            SetMamoSuiteBusy(false, MamoSuiteRunStatusText.Text);
        }
    }

    private void SetLidarFactoryNoData(string key, string message)
    {
        var target = key switch
        {
            "lidar442_pps" => LidarFactoryPpsResultText,
            "lidar442_sleep" => LidarFactorySleepResultText,
            _ => null
        };
        if (target is null) return;
        target.Text = message;
        target.Foreground = (MediaBrush)FindResource("WarnBrush");
        RefreshLidarFactorySummary();
    }

    private void RefreshLidarFactorySummary()
    {
        var completed = (_lidarFactoryPpsPassed.HasValue ? 1 : 0) +
                        (_lidarFactorySleepPassed.HasValue ? 1 : 0);
        var passed = (_lidarFactoryPpsPassed == true ? 1 : 0) +
                     (_lidarFactorySleepPassed == true ? 1 : 0);
        var failed = completed - passed;
        LidarFactorySummaryText.Text = $"{completed}/2 · PASS {passed} · FAIL {failed}";
        LidarFactorySummaryText.Foreground = (MediaBrush)FindResource(failed > 0 ? "ErrorBrush" :
            completed == 2 ? "AccentBrush" : "MutedBrush");
    }

    private async void LidarFactoryTestButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string key } ||
            key is not ("lidar442_pps" or "lidar442_sleep")) return;
        if (MamoSuite210Catalog.Find(key) is { } test)
            await RunMamoSuiteUiTestAsync(test);
    }

    private void ShowMamoSuiteResult(MamoSuiteServiceTestResult result)
    {
        if (result.Key is "lidar442_pps" or "lidar442_sleep")
        {
            if (result.Key == "lidar442_pps") _lidarFactoryPpsPassed = result.Passed;
            else _lidarFactorySleepPassed = result.Passed;
            RefreshLidarFactorySummary();
            var target = result.Key == "lidar442_pps"
                ? LidarFactoryPpsResultText : LidarFactorySleepResultText;
            var expected = result.Key == "lidar442_pps" ? "1" : "0";
            var measured = result.Key == "lidar442_pps"
                ? result.Values.TryGetValue("sync_status", out var value) ? value : "—"
                : result.Raw.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .FirstOrDefault(part => part is "0" or "1") ?? "—";
            target.Text = $"{result.StatusText} · ожидалось {expected} · RX {measured} · {result.Time:HH:mm:ss}";
            target.Foreground = (MediaBrush)FindResource(result.Passed switch
            {
                true => "AccentBrush",
                false => "ErrorBrush",
                null => "WarnBrush"
            });
        }
        MamoSuiteRunStatusText.Text =
            $"{result.StatusText} · {result.Label} · {result.Time:HH:mm:ss}";
        MamoSuiteRunStatusText.Foreground = (MediaBrush)FindResource(result.Passed switch
        {
            true => "AccentBrush",
            false => "ErrorBrush",
            null => "WarnBrush"
        });
        var values = result.Values.Count == 0 ? "Values: —" :
            "Values: " + string.Join(" · ", result.Values.Select(item => $"{item.Key}={item.Value}"));
        MamoSuiteResultText.Text = $"{result.Summary}\n{values}\n\nRAW:\n{result.Raw}";
        if (result.Label.Contains("STOP", StringComparison.OrdinalIgnoreCase) ||
            result.Label.Contains("HOME", StringComparison.OrdinalIgnoreCase) ||
            result.Label.Contains("UNLOCK", StringComparison.OrdinalIgnoreCase))
            UpdateButtonIllustrationsFromFactoryResult(result);
        else if (result.Label.Contains("Rain", StringComparison.OrdinalIgnoreCase) ||
                 result.Label.Contains("дожд", StringComparison.OrdinalIgnoreCase))
        {
            RainVisualStatusText.Text = $"{result.StatusText} · {result.Summary} · {result.Time:HH:mm:ss}";
            RainVisualStatusText.Foreground = MamoSuiteRunStatusText.Foreground;
            // A real PASS from the OEM rain factory test is the only
            // positive evidence that the complete wet-sensor criterion was met.
            if (result.Passed == true)
            {
                RainDropBodyVisual.BeginAnimation(System.Windows.UIElement.OpacityProperty, null);
                RainDropBodyVisual.Opacity = 1;
                RainSensorVisual.Opacity = 0.95;
                PulseSensorVisual(RainDropBodyVisual);
            }
            else if (result.Passed == false)
            {
                RainDropBodyVisual.Opacity = 0.25;
                RainSensorVisual.Opacity = 0.15;
            }
        }
    }

    private void SetMamoSuiteBusy(bool busy, string status)
    {
        _mamoSuiteBusy = busy;
        MamoSuiteRunSelectedButton.IsEnabled = !busy;
        MamoSuiteRunSafeButton.IsEnabled = !busy;
        MamoSuiteTestsGrid.IsEnabled = !busy;
        MamoSuiteEndpointBox.IsEnabled = !busy;
        MamoSuiteProbeEndpointButton.IsEnabled = !busy &&
            MamoSuiteEndpointBox.SelectedItem is MamoSuiteReferenceItem endpoint &&
            endpoint.Status.Equals("READ PROBE", StringComparison.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(status)) MamoSuiteRunStatusText.Text = status;
    }

    private static string PrettyJson(string raw)
    {
        try
        {
            using var document = JsonDocument.Parse(raw);
            return JsonSerializer.Serialize(document.RootElement, new JsonSerializerOptions { WriteIndented = true });
        }
        catch
        {
            return raw;
        }
    }


    private async void AnalyzeConnectedRobotWithAiButton_Click(object sender, RoutedEventArgs e)
    {
        if (DownloadRobotArchiveForAiRequested is null)
        {
            ShowAiError(new InvalidOperationException("Выгрузка сервисного архива подключённого робота недоступна."));
            return;
        }

        var progress = new Progress<AiWorkflowProgress>(ApplyAiWorkflowProgress);
        string? stagedSource = null;
        bool packageVerified = false;
        try
        {
            ResetAiWorkflowProgress();
            SetAiBusy(true, "Выгружаю архив из робота…");
            ApplyAiWorkflowProgress(new AiWorkflowProgress(2, "ВЫГРУЗКА ИЗ РОБОТА",
                "Выберите папку для ZIP; оригинал временно принимается во внутреннее хранилище Service Lab"));

            stagedSource = await DownloadRobotArchiveForAiRequested.Invoke(progress);
            if (string.IsNullOrWhiteSpace(stagedSource))
            {
                AiStatusText.Text = "Выгрузка отменена.";
                ApplyAiWorkflowProgress(new AiWorkflowProgress(0, "ОТМЕНЕНО",
                    "Архив из робота не получен"));
                return;
            }

            Directory.CreateDirectory(LogFolder);
            await PrepareUploadArchiveAsync(
                stagedSource,
                LogFolder,
                $"Подключённый робот · {_robotIdentity.RobotName} · {_robotIdentity.ProductName}",
                progress);

            // BuildAsync returns only after the produced ZIP(s) pass MINI/path/size checks.
            // A failed/cancelled run MUST retain its input for forensic recovery.
            packageVerified = true;
        }
        catch (OperationCanceledException)
        {
            AiStatusText.Text = "Подготовка архива отменена. Исходный TAR.ZST сохранён.";
            ApplyAiWorkflowProgress(new AiWorkflowProgress(AiProgressBar.Value, "ОТМЕНЕНО",
                "Операция остановлена"));
        }
        catch (Exception error)
        {
            ShowAiError(error);
        }
        finally
        {
            if (!string.IsNullOrWhiteSpace(stagedSource))
            {
                if (packageVerified)
                {
                    if (TryDeleteVerifiedStagingArchive(stagedSource))
                    {
                        AiTranscriptTextBox.Text +=
                            "\n\nБольшой временный исходный TAR.ZST удалён ПОСЛЕ проверки готового ZIP.";
                    }
                    else
                    {
                        AiTranscriptTextBox.Text +=
                            "\n\nВНИМАНИЕ: временный TAR.ZST не удалось удалить автоматически: " + stagedSource;
                    }
                }
                else
                {
                    AiTranscriptTextBox.Text +=
                        "\n\nИсходный TAR.ZST сохранён из-за ошибки/отмены: " + stagedSource;
                }
            }
            SetAiBusy(false, AiStatusText.Text);
        }
    }

    private async void ExportRobotArchiveButton_Click(object sender, RoutedEventArgs e)
    {
        if (ExportRobotArchiveRequested is null)
        {
            ShowAiError(new InvalidOperationException("Выгрузка архива из подключённого робота недоступна."));
            return;
        }

        var progress = new Progress<AiWorkflowProgress>(ApplyAiWorkflowProgress);
        try
        {
            ResetAiWorkflowProgress();
            SetAiBusy(true, "Выберите папку для полного архива…");
            ApplyAiWorkflowProgress(new AiWorkflowProgress(1, "ВЫБОР ПАПКИ",
                "Полный исходный архив будет сохранён без удаления MINI"));
            var path = await ExportRobotArchiveRequested.Invoke(progress);
            if (string.IsNullOrWhiteSpace(path))
            {
                ApplyAiWorkflowProgress(new AiWorkflowProgress(0, "ОТМЕНЕНО",
                    "Папка не выбрана или выгрузка отменена"));
                AiStatusText.Text = "Выгрузка архива отменена.";
                return;
            }

            ApplyAiWorkflowProgress(new AiWorkflowProgress(100, "ПОЛНЫЙ АРХИВ СОХРАНЁН", path));
            AiStatusText.Text = $"Полный архив сохранён: {Path.GetFileName(path)}";
            AiStatusText.Foreground = (MediaBrush)FindResource("AccentBrush");
            AiSourceText.Text = path;
            AiTranscriptTextBox.Text =
                $"ПОЛНЫЙ ИСХОДНЫЙ АРХИВ СОХРАНЁН\n\n{path}\n\n" +
                "Файл не открывался автоматически.";
        }
        catch (Exception error)
        {
            ShowAiError(error);
        }
        finally
        {
            SetAiBusy(false, AiStatusText.Text);
        }
    }

    private async Task PrepareUploadArchiveAsync(
        string sourcePath,
        string destinationFolder,
        string sourceLabel,
        IProgress<AiWorkflowProgress> progress)
    {
        var source = new FileInfo(sourcePath);
        if (!source.Exists || source.Length <= 0)
            throw new InvalidOperationException("Исходный сервисный архив отсутствует или пуст.");

        _aiCancellation?.Cancel();
        _aiCancellation?.Dispose();
        _aiCancellation = new CancellationTokenSource();

        AiSourceText.Text = $"{sourceLabel}\nИсходник: {source.Name} · {FormatAiBytes(source.Length)}";
        AiTranscriptTextBox.Text =
            "Сохраняю FULL + MINI вместе; исключаю только *.raw внутри MINI/sensorpub из GPT-копии.";

        // A complete archive that is already below the safe upload threshold is
        // already suitable for ChatGPT. Pass it through byte-for-byte: do not
        // extract, filter, inspect, recompress or otherwise alter its contents.
        if (source.Length < ChatGptMainLogsPackagingService.MaximumUploadBytes)
        {
            Directory.CreateDirectory(destinationFolder);
            var outputPath = Path.GetFullPath(source.FullName).Equals(
                Path.GetFullPath(Path.Combine(destinationFolder, source.Name)),
                StringComparison.OrdinalIgnoreCase)
                ? source.FullName
                : Path.Combine(destinationFolder, source.Name);
            if (!Path.GetFullPath(outputPath).Equals(Path.GetFullPath(source.FullName), StringComparison.OrdinalIgnoreCase))
            {
                if (File.Exists(outputPath))
                {
                    var stem = Path.GetFileNameWithoutExtension(source.Name);
                    var extension = Path.GetExtension(source.Name);
                    outputPath = Path.Combine(destinationFolder, $"{stem}_{DateTime.Now:yyyyMMdd_HHmmss}{extension}");
                }
                File.Copy(source.FullName, outputPath, overwrite: false);
            }

            var sizeText = FormatAiBytes(source.Length);
            AiUsageText.Text = $"Оригинальный ZIP · {sizeText} · перепаковка не выполнялась";
            AiSourceText.Text = $"{sourceLabel}\nГотовый оригинальный ZIP:\n{outputPath}\nРазмер: {sizeText}";
            AiTranscriptTextBox.Text =
                $"ОРИГИНАЛЬНЫЙ ZIP ГОТОВ\n\n" +
                $"Файл: {outputPath}\n" +
                $"Размер: {sizeText}\n\n" +
                "Архив уже меньше безопасного лимита загрузки. Содержимое передано без изменений: " +
                "без распаковки, удаления файлов, анализа и перепаковки.";
            ApplyAiWorkflowProgress(new AiWorkflowProgress(100, "ОРИГИНАЛЬНЫЙ ZIP ГОТОВ",
                $"{Path.GetFileName(outputPath)} · {sizeText}"));
            AiStatusText.Text = "Оригинальный архив готов к загрузке без изменений.";
            AiStatusText.Foreground = (MediaBrush)FindResource("AccentBrush");
            return;
        }

        var result = await _chatGptLogsPackaging.BuildAsync(
            sourcePath,
            _robotIdentity.RobotName,
            _robotIdentity.ProductName,
            destinationFolder,
            progress,
            _aiCancellation.Token);

        var parts = result.PartPaths ?? [result.OutputPath];
        var split = parts.Count > 1;
        var paths = string.Join("\n", parts.Select(p => $"  {p} · {FormatAiBytes(new FileInfo(p).Length)}"));
        AiUsageText.Text = $"GPT ZIP: {parts.Count} · каждый <500 MB · " +
                           $"сэкономлено RAW: {FormatAiBytes(result.MiniBytesRemoved)}";
        AiSourceText.Text =
            $"{sourceLabel}\n" +
            $"Готовых ZIP: {parts.Count}\n{paths}\n" +
            $"Исходник: {FormatAiBytes(result.SourceBytes)}";

        AiTranscriptTextBox.Text =
            $"GPT АРХИВ ГОТОВ\n\n" +
            $"Робот: {result.RobotName}\n" +
            $"Модель: {result.ProductName}\n" +
            $"Файлы ({parts.Count}):\n{paths}\n" +
            $"Исходный размер: {FormatAiBytes(result.SourceBytes)}\n" +
            $"Общий размер ZIP: {FormatAiBytes(result.PackageBytes)}\n" +
            $"Файлов исходника: {result.ExtractedFiles:N0}\n" +
            $"Файлов FULL + MINI сохранено: {result.IncludedFiles:N0}\n" +
            $"Из GPT-копии исключены MINI/sensorpub/*.raw: {result.MiniEntriesRemoved:N0} файлов / {FormatAiBytes(result.MiniBytesRemoved)}\n" +
            $"Ссылок TAR: {result.TarLinksTotal:N0} · без подтверждённой внутренней цели: {result.UnresolvedTarLinks:N0}\n" +
            (result.UnresolvedTarLinks > 0
                ? "ВНИМАНИЕ: неразрешённые ссылки сохранены ТОЛЬКО в PACKAGE_MANIFEST.json. Их цели не открывались; исходный TAR.ZST сохранён.\n"
                : "") +
            $"CHARGING_FORENSIC.json: {result.ChargingForensicVerdict ?? "NO DATA"}\n\n" +
            "Каждый ZIP проверен после закрытия: строго <500 MB. Полный оригинал не изменён.\n" +
            (split ? "Итоговый объём превысил лимит: загрузи ВСЕ ZIP-части в один чат. Сегменты описаны в PACKAGE_MANIFEST.json.\n" : "") +
            "Внутри ZIP есть исходные данные, CHARGING_FORENSIC.json, PACKAGE_MANIFEST.json и CHATGPT_STARTER.txt.\n" +
            "Внутренние логи взяты из архива, это НЕ поток в реальном времени. ChatGPT и Проводник не открывались." +
            (result.ChargingOriginalLines is { Count: > 0 }
                ? "\n\nОРИГИНАЛЬНЫЕ СТРОКИ РОБОТА · ARCHIVE SNAPSHOT · NOT LIVE:\n" +
                  string.Join("\n", result.ChargingOriginalLines)
                : "\n\nОригинальных событий charge state в доступных текстовых файлах архива не найдено.");

        ApplyAiWorkflowProgress(new AiWorkflowProgress(100, "GPT ZIP ГОТОВ",
            $"{parts.Count} ZIP · каждый <500 MB · {FormatAiBytes(result.PackageBytes)}"));
        AiStatusText.Text = result.UnresolvedTarLinks > 0
            ? $"GPT ZIP готов · {result.UnresolvedTarLinks} TAR-ссылок без безопасной цели (метаданные сохранены)."
            : split ? $"Подготовлено {parts.Count} частей для загрузки." : "Архив подготовлен и проверен по размеру.";
        AiStatusText.Foreground = (MediaBrush)FindResource(
            result.UnresolvedTarLinks > 0 ? "WarnBrush" : "AccentBrush");
    }

    private static bool TryDeleteVerifiedStagingArchive(string path)
    {
        try
        {
            var appRoot = Path.GetFullPath(Path.Combine(
                AppPaths.Root, "Upload Archive", "incoming")) + Path.DirectorySeparatorChar;
            var full = Path.GetFullPath(path);
            // Never delete desktop exports, user-selected files or other data.
            if (!full.StartsWith(appRoot, StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(full)) return false;
            if (!full.EndsWith(".tar.zst", StringComparison.OrdinalIgnoreCase) &&
                !full.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) &&
                !full.EndsWith(".tar", StringComparison.OrdinalIgnoreCase)) return false;
            File.Delete(full);
            return !File.Exists(full);
        }
        catch
        {
            return false;
        }
    }

    private void ResetAiWorkflowProgress()
    {
        AiProgressPanel.Visibility = Visibility.Visible;
        AiProgressBar.IsIndeterminate = false;
        AiProgressBar.Value = 0;
        AiProgressPercentText.Text = "0%";
        AiStageText.Text = "ПОДГОТОВКА";
        AiProgressDetailText.Text = "Запуск…";
    }

    private void ApplyAiWorkflowProgress(AiWorkflowProgress update)
    {
        AiProgressPanel.Visibility = Visibility.Visible;
        AiProgressBar.IsIndeterminate = update.IsIndeterminate;
        if (!update.IsIndeterminate || update.ClampedPercent > AiProgressBar.Value)
            AiProgressBar.Value = update.ClampedPercent;
        AiProgressPercentText.Text = $"{update.ClampedPercent:0}%";
        AiStageText.Text = update.Stage;
        AiProgressDetailText.Text = update.Detail;
        AiStatusText.Text = update.Stage;
        AiStatusText.Foreground = (MediaBrush)FindResource(
            update.Stage.Contains("ОШИБ", StringComparison.OrdinalIgnoreCase) ? "ErrorBrush" :
            update.Stage.Contains("ОТМЕН", StringComparison.OrdinalIgnoreCase) ? "WarnBrush" :
            update.ClampedPercent >= 100 ? "AccentBrush" : "WarnBrush");
    }

    private void SetAiBusy(bool busy, string status)
    {
        _aiBusy = busy;
        AnalyzeConnectedRobotWithAiButton.IsEnabled = !busy;
        ExportRobotArchiveButton.IsEnabled = !busy;
        if (busy)
            AiProgressPanel.Visibility = Visibility.Visible;

        if (!string.IsNullOrWhiteSpace(status)) AiStatusText.Text = status;
        AiStatusText.Foreground = (MediaBrush)FindResource(busy ? "WarnBrush" : "AccentBrush");
    }

    private void ShowAiError(Exception error)
    {
        AiStatusText.Text = $"ОШИБКА · {error.Message}";
        AiStatusText.Foreground = (MediaBrush)FindResource("ErrorBrush");
        AiProgressPanel.Visibility = Visibility.Visible;
        AiProgressBar.IsIndeterminate = false;
        AiStageText.Text = "ОШИБКА";
        AiProgressDetailText.Text = error.Message;
        AiProgressPercentText.Text = $"{AiProgressBar.Value:0}%";
        AiTranscriptTextBox.Text += $"\n\nОШИБКА:\n{error.Message}";
    }

    private static string FormatAiBytes(long bytes) =>
        bytes >= 1024L * 1024 * 1024 ? $"{bytes / (1024d * 1024 * 1024):0.00} GiB" :
        bytes >= 1024L * 1024 ? $"{bytes / (1024d * 1024):0.0} MiB" :
        bytes >= 1024 ? $"{bytes / 1024d:0.0} KiB" : $"{bytes} B";

    private async void QuickMotorLinkCheckButton_Click(object sender, RoutedEventArgs e)
    {
        if (QuickMotorLinksRequested is null)
        {
            QuickMotorLinkStatusText.Text = "Нет BLE-обработчика проверки моторов.";
            return;
        }
        QuickMotorLinkCheckButton.IsEnabled = false;
        QuickMotorLinkStatusText.Text = "Запрашиваю состояние контроллеров колёс и режущих дисков…";
        var started = DateTimeOffset.Now;
        try
        {
            await QuickMotorLinksRequested();
            var wheelsFresh = _lastWheelTelemetryAt >= started;
            var cuttersFresh = _lastCutterSampleAt >= started;
            var hardwareFresh = _lastMamoSuiteConnectivityAt >= started;
            var rows = _mamoSuiteConnectivityRows
                .Where(row => !row.UnsupportedByModel &&
                              (row.Key.Contains("MOTOR", StringComparison.OrdinalIgnoreCase) ||
                               row.Key.Contains("ENCODER", StringComparison.OrdinalIgnoreCase)))
                .Select(row => $"{row.Name}: {row.HardwareStatus}").ToArray();
            QuickMotorLinkStatusText.Text = $"READ-ONLY COMPLETE · {DateTime.Now:HH:mm:ss} · " +
                $"Колёса {(wheelsFresh ? "RX" : "NO DATA")}, " +
                $"ножи {(cuttersFresh ? "RX" : "NO DATA")}, " +
                $"PDT54 {(hardwareFresh ? "RX" : "NO DATA")}.\n" +
                string.Join(" · ", rows) +
                "\nЭто проверка связи/состояния. Физический запуск моторов не выполнялся.";
        }
        catch (Exception error)
        {
            QuickMotorLinkStatusText.Text = "Quick Check INCONCLUSIVE: " + error.Message;
        }
        finally { QuickMotorLinkCheckButton.IsEnabled = true; }
    }

    private async void TestingCloudInquiryButton_Click(object sender, RoutedEventArgs e)
    {
        if (TestingCloudErrorHistoryRequested is null)
        {
            TestingCloudHistoryStatusText.Text = "NO HANDLER · серверный клиент не подключён.";
            return;
        }
        var name = TestingCloudDeviceNameBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            TestingCloudHistoryStatusText.Text = "Введите Device Name робота (например Luba-VSQ8RAPK).";
            return;
        }

        TestingCloudInquiryButton.IsEnabled = false;
        TestingCloudDeviceNameBox.IsEnabled = false;
        TestingCloudHistoryGrid.ItemsSource = null; // never mix rows from different robots
        TestingCloudHistoryStatusText.Foreground = (MediaBrush)FindResource("WarnBrush");
        TestingCloudHistoryStatusText.Text = $"INQUIRY · читаю историю ошибок {name} из Mammotion Service…";
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(32));
        try
        {
            var history = await TestingCloudErrorHistoryRequested(name, timeout.Token);
            if (!history.DeviceName.Equals(name, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Сервер вернул историю другого Device Name.");
            TestingCloudHistoryGrid.ItemsSource = history.Entries;
            TestingCloudHistoryStatusText.Foreground = (MediaBrush)FindResource("AccentBrush");
            TestingCloudHistoryStatusText.Text = $"COMPLETE · {history.DeviceName}: " +
                $"{history.Entries.Count} записей · сервер {history.RetrievedAt:yyyy-MM-dd HH:mm:ss} · source Mammotion Kit";
        }
        catch (OperationCanceledException)
        {
            TestingCloudHistoryStatusText.Foreground = (MediaBrush)FindResource("WarnBrush");
            TestingCloudHistoryStatusText.Text = "TIMEOUT · серверный запрос прерван, история не подтверждена.";
        }
        catch (Exception error)
        {
            TestingCloudHistoryStatusText.Foreground = (MediaBrush)FindResource("ErrorBrush");
            TestingCloudHistoryStatusText.Text = "INQUIRY FAILED · " + error.Message;
        }
        finally
        {
            TestingCloudInquiryButton.IsEnabled = true;
            TestingCloudDeviceNameBox.IsEnabled = true;
        }
    }

    private TaskEndTestingOptions SelectedTaskEndTestingOptions() =>
        new(
            TestingEndTaskModeComboBox.SelectedIndex switch
            {
                1 => TaskEndTestingMode.NavigationEnd,
                2 => TaskEndTestingMode.PausedAutoMapReset,
                _ => TaskEndTestingMode.Automatic
            },
            TestingEndTaskRouteComboBox.SelectedIndex == 1
                ? TaskEndTestingReceiver.LegacyMain1
                : TaskEndTestingReceiver.Navigation17,
            TestingAutoMapVariantComboBox.SelectedIndex == 1 ? 16 : 2);

    private async void TestingEndTaskButton_Click(object sender, RoutedEventArgs e)
    {
        if (TestingEndTaskRequested is null)
        {
            TestingEndTaskStatusText.Text = "Нет обработчика END TASK TESTING.";
            return;
        }
        var options = SelectedTaskEndTestingOptions();
        var confirmed = MessageBox.Show(WpfApplication.Current.MainWindow ?? this,
            "Отменить текущее задание на выбранном подключённом роботе?\n\n" +
            $"Режим: {options.Mode}; маршрут: {options.Receiver}; AutoMap: {options.ResetVariant}.\n" +
            "Задание и его прогресс могут быть потеряны. Команда не является аварийным STOP.\n" +
            "Выполнить ОДНУ команду и записать TX/RX?",
            "TESTING · END TASK", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (confirmed != MessageBoxResult.Yes) return;

        TestingEndTaskButton.IsEnabled = false;
        TestingEndTaskStatusText.Text = "RUNNING · PRE/TX/ACK/STATE";
        TestingEndTaskTraceText.Text = "";
        TestingEndTaskStatusText.Foreground = (MediaBrush)FindResource("WarnBrush");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(65));
        var trace = new Progress<string>(line =>
        {
            TestingEndTaskTraceText.AppendText(line + Environment.NewLine);
            TestingEndTaskTraceText.ScrollToEnd();
        });
        try
        {
            var result = await TestingEndTaskRequested(options, trace, timeout.Token);
            TestingEndTaskStatusText.Text = result;
            TestingEndTaskStatusText.Foreground = (MediaBrush)FindResource(
                result.StartsWith("TASK ENDED", StringComparison.Ordinal) ? "AccentBrush" : "WarnBrush");
            TestingEndTaskTraceText.AppendText("FINAL · " + result + Environment.NewLine);
        }
        catch (Exception exception)
        {
            TestingEndTaskStatusText.Text = "TEST ERROR · " + exception.Message;
            TestingEndTaskStatusText.Foreground = (MediaBrush)FindResource("ErrorBrush");
            TestingEndTaskTraceText.AppendText("ERROR · " + exception + Environment.NewLine);
        }
        finally { TestingEndTaskButton.IsEnabled = true; }
    }

    private void TestingCopyTraceButton_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(TestingEndTaskTraceText.Text))
            TestingTraceClipboard.Copy(TestingEndTaskTraceText.Text);
    }

    private void TestingCompareMamoSuiteButton_Click(object sender, RoutedEventArgs e)
    {
        var compared = TaskEndFrameInspector.Compare(TestingMamoSuiteTxBox.Text,
            SelectedTaskEndTestingOptions().Receiver);
        TestingMamoSuiteComparisonText.Text = compared;
        TestingMamoSuiteComparisonText.Foreground = (MediaBrush)FindResource(
            compared.StartsWith("MATCH", StringComparison.Ordinal) ? "AccentBrush" : "WarnBrush");
    }

    private async void RunConnectCheckingButton_Click(object sender, RoutedEventArgs e) =>
        await RunConnectCheckingAsync();

    private void ElectronicsAutoPollCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized) return;
        UltrasonicAutoPollCheckBox.IsChecked = ElectronicsUltrasonicAutoPollCheckBox.IsChecked;
        FrontBumperAutoPollCheckBox.IsChecked = ElectronicsBumperAutoPollCheckBox.IsChecked;
        RainAutoPollCheckBox.IsChecked = ElectronicsRainAutoPollCheckBox.IsChecked;
    }

    // The removed Kit 4.12 panel's READ-ONLY checks now live in Connect Checking.
    // Only a fresh, explicit factory-test verdict backed by a catalog rule may
    // affect a row. A generic ACK or unsolicited telemetry can NEVER become PASS.
    private static string? ConnectCheckingFactoryRowKey(string testKey) => testKey switch
    {
        "kit4126_imu_status" => "PDT_IMU",
        "lidar232_temp" or "lidar432_temp" or "lidar432_gap" or "lidar442_gap" => "PDT_LIDAR",
        "lidar232_eeprom" or "lidar432_pps" or "lidar442_pps" or
            "lidar432_uart1" or "lidar432_uart7" or "lidar432_uart4" => "PDT_LIDAR_FUNC",
        "kit4126_432_wheel_motor_temp" => "PDT_WHEEL_MOTOR_TEMP",
        "kit4126_432_wheel_mos_temp" => "PDT_WHEEL_MOS_TEMP",
        "kit4126_432_cutter_motor_temp" => "PDT_CUTTER_MOTOR_TEMP",
        "kit4126_432_cutter_mos_temp" => "PDT_CUTTER_MOS_TEMP",
        "kit4126_432_subcutter_motor_temp" => "PDT_SUBCUTTER_MOTOR_TEMP",
        "kit4126_432_subcutter_mos_temp" => "PDT_SUBCUTTER_MOS_TEMP",
        "kit4126_432_charge_station_temp" => "PDT_CHARGE_STATION_TEMP",
        _ => null
    };

    private async Task RunConnectCheckingFactoryChecksAsync()
    {
        if (MamoSuiteTestRequested is null || !_connectCheckingBusy) return;
        var candidates = MamoSuite210Catalog.Tests
            .Where(test => ConnectCheckingFactoryRowKey(test.Key) is not null &&
                           test.Risk == MamoSuiteTestRisk.ReadOnly &&
                           test.Set is null && test.Done is null &&
                           test.AppliesTo(_robotProfile))
            .ToArray();
        var verified = 0;
        var unverified = 0;
        var tested = 0;
        foreach (var test in candidates)
        {
            var rowKey = ConnectCheckingFactoryRowKey(test.Key);
            if (rowKey is null || !_mamoSuiteConnectivityByKey.TryGetValue(rowKey, out var row) ||
                row.UnsupportedByModel) continue;

            MamoSuiteConnectivityStatusText.Text =
                $"Заводской опрос {tested + 1}/{candidates.Length} · {test.Label}";
            try
            {
                // Do not send SET/DONE, motor commands or state-changing LiDAR tests.
                var result = await MamoSuiteTestRequested.Invoke(test.Key, CancellationToken.None);
                tested++;
                if (result.Time < _connectCheckingCaptureStartedAt) continue;

                // An actual PDT_INFO54 result is authoritative over an OEM readout.
                if (row.HardwareUpdatedAt is { } nativeAt &&
                    nativeAt >= _connectCheckingCaptureStartedAt &&
                    row.Source.StartsWith("PDT_INFO 54", StringComparison.OrdinalIgnoreCase))
                    continue;

                var qualified = test.Rules.Count > 0 &&
                                result.Passed is not null &&
                                !string.IsNullOrWhiteSpace(result.Raw) &&
                                !result.Summary.Contains("UNVERIFIED", StringComparison.OrdinalIgnoreCase);
                var verdict = qualified ? (result.Passed == true ? "PASS" : "FAIL") :
                    string.IsNullOrWhiteSpace(result.Raw) ? "NO DATA" : "UNVERIFIED";

                // Multiple validated checks may contribute to one grouped LiDAR
                // function row: a verified FAIL takes precedence over PASS.
                if (row.HardwareUpdatedAt >= _connectCheckingCaptureStartedAt &&
                    row.Source.StartsWith("OEM CHECK", StringComparison.OrdinalIgnoreCase))
                {
                    if (row.HardwareStatus == "FAIL" && verdict != "FAIL") continue;
                    if (row.HardwareStatus == "PASS" && (verdict is "NO DATA" or "UNVERIFIED")) continue;
                    if (row.HardwareStatus == "UNVERIFIED" && verdict == "NO DATA") continue;
                }

                row.HardwareStatus = verdict;
                row.HardwareRaw = $"{test.Label} · {result.Summary}";
                row.Source = $"OEM CHECK · {test.Get.DisplayText} · {test.Key}";
                row.HardwareUpdatedAt = result.Time;
                if (qualified) verified++;
                else unverified++;
            }
            catch (Exception error)
            {
                tested++;
                // A timeout or unsupported OEM route is not a sensor FAIL.
                if (row.HardwareStatus == "NO DATA")
                    row.HardwareRaw = $"{test.Label}: проверка не завершена ({error.GetType().Name})";
            }
        }

        var nativeReport = _lastMamoSuiteConnectivityAt is { } receivedAt &&
                           receivedAt >= _connectCheckingCaptureStartedAt;
        MamoSuiteConnectivityStatusText.Text =
            $"{(nativeReport ? "PDT 54 + OEM" : "PDT 54 NO RESPONSE · OEM")} · " +
            $"проверок {tested} · проверенных критериев {verified} · без критерия/ответа {unverified} · " +
            $"снимок {DateTime.Now:HH:mm:ss}";
        MamoSuiteConnectivityStatusText.Foreground = (MediaBrush)FindResource(
            nativeReport || verified > 0 ? "AccentBrush" : "WarnBrush");
    }

    public void StartConnectionModulesAutoRefresh()
    {
        // Connection & Modules is explicitly user-triggered. Do not start a
        // background timer when the robot connects; the manual button owns the
        // retry loop and keeps requesting until a fresh snapshot is received.
        _connectionModulesAutoRefreshArmed = false;
        _connectionModulesAutoRefreshStartedAt = DateTimeOffset.MinValue;
        _connectionModulesAutoRefreshTimer.Stop();
    }

    public void StopConnectionModulesAutoRefresh()
    {
        _connectionModulesAutoRefreshArmed = false;
        _connectionModulesAutoRefreshStartedAt = DateTimeOffset.MinValue;
        _connectionModulesAutoRefreshTimer.Stop();
    }

    private bool HasConnectionModuleData()
    {
        // Passive telemetry is not a completed Connection & Modules check.
        // Stop the automatic retry loop only after a fresh correlated PDT_INFO 54
        // snapshot has been received during this connection attempt.
        return _lastMamoSuiteConnectivityAt is { } receivedAt &&
               receivedAt >= _connectionModulesAutoRefreshStartedAt;
    }

    private async Task RunConnectionModulesAutoRefreshAsync()
    {
        // Keep the Connection & Modules panel live after a robot is connected.
        // The same guarded request as the manual button is used, so no overlapping
        // BLE requests or stale PASS/FAIL results can be created.
        if (!_connectionModulesAutoRefreshArmed) return;
        // Keep polling for the whole BLE session. A previous successful snapshot
        // proves only that one request worked; it must not disable later health checks.
        if (_connectionModulesAutoRefreshBusy || _connectCheckingBusy || ConnectCheckingRequested is null)
            return;

        _connectionModulesAutoRefreshBusy = true;
        try
        {
            await RunConnectCheckingAsync();
        }
        finally
        {
            _connectionModulesAutoRefreshBusy = false;
        }
    }

    private async Task RunConnectCheckingAsync()
    {
        // A second button press must never overlap the first or reset its evidence window.
        if (ConnectCheckingRequested is null || _connectCheckingBusy) return;
        _connectCheckingBusy = true;
        _connectCheckingCaptureStartedAt = DateTimeOffset.Now;
        const int maxAttempts = 3;
        var received = false;

        // A new button press starts a new snapshot. Previous PASS and passive RX
        // must not be presented as results of this request.
        foreach (var row in _mamoSuiteConnectivityRows)
        {
            row.HardwareStatus = "NO DATA";
            row.HardwareRaw = "—";
            row.HardwareUpdatedAt = null;
            row.LiveStatus = "NO DATA";
            row.LiveDetails = "—";
            row.LiveUpdatedAt = null;
        }
        RefreshElectronicsModuleCards();
        MamoSuiteConnectivityStatusText.Text =
            "MANUAL Connect Checking · read-only PDT_INFO 54 · запрос…";
        MamoSuiteConnectivityStatusText.Foreground = (MediaBrush)FindResource("WarnBrush");
        try
        {
            for (var attempt = 1; attempt <= maxAttempts &&
                 ConnectCheckingRequested is not null; attempt++)
            {
                _connectCheckingCaptureStartedAt = DateTimeOffset.Now;
                MamoSuiteConnectivityStatusText.Text =
                    $"MANUAL Connect Checking · read-only PDT_INFO 54 · запрос {attempt}/{maxAttempts}…";
                try
                {
                    // A stale BLE waiter must never hold _connectCheckingBusy forever.
                    await ConnectCheckingRequested.Invoke().WaitAsync(TimeSpan.FromSeconds(12));

                    // The BLE waiter may complete before the WPF snapshot callback reaches
                    // the dispatcher. Drain its queued application before checking evidence.
                    await Task.Delay(250);
                    await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Background);
                    if (_lastMamoSuiteConnectivityAt is { } receivedAt &&
                        receivedAt >= _connectCheckingCaptureStartedAt)
                    {
                        received = true;
                        break;
                    }
                    MamoSuiteConnectivityStatusText.Text =
                        $"PDT_INFO 54: нет новых данных, повторяем запрос ({attempt}/{maxAttempts})…";
                }
                catch (TimeoutException error)
                {
                    MamoSuiteConnectivityStatusText.Text =
                        $"PDT_INFO 54 NO RESPONSE · тайм-аут запроса {attempt}/{maxAttempts}: {error.Message}";
                }
                catch (Exception error)
                {
                    MamoSuiteConnectivityStatusText.Text =
                        $"Connect Checking не завершён, повторяем запрос ({attempt}/{maxAttempts})… {error.Message}";
                }

                MamoSuiteConnectivityStatusText.Foreground = (MediaBrush)FindResource("WarnBrush");
                if (attempt < maxAttempts)
                    await Task.Delay(750);
            }

            if (!received)
            {
                MamoSuiteConnectivityStatusText.Text =
                    $"PDT_INFO 54 NO RESPONSE · после {maxAttempts} попыток. Нажмите кнопку повторно или переподключите робота.";
                MamoSuiteConnectivityStatusText.Foreground = (MediaBrush)FindResource("ErrorBrush");
            }
        }
        finally
        {
            try
            {
                // Flush a correlated PDT54 callback before freezing the explicit check.
                await Task.Delay(200);
                await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Background);

                // The former Kit 4.12 panel is now part of the one-button check.
                // Only a checked, rule-backed OEM verdict may become PASS/FAIL.
                await RunConnectCheckingFactoryChecksAsync();
            }
            catch (Exception error)
            {
                MamoSuiteConnectivityStatusText.Text =
                    $"Connect Checking завершён с ошибкой: {error.Message}";
                MamoSuiteConnectivityStatusText.Foreground = (MediaBrush)FindResource("ErrorBrush");
            }
            finally
            {
                RefreshConnectCheckingDetails();
                UpdateConnectionChecksSummary(force: true);
                RefreshElectronicsModuleCards();
                _connectCheckingBusy = false;
            }
        }
    }

    private async void GuidedDiagnosticButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not WpfButton button || button.Tag is not string raw ||
            !Enum.TryParse<GuidedDiagnosticKind>(raw, true, out var kind)) return;
        if (GuidedDiagnosticRequested is null) return;
        button.IsEnabled = false;
        SetGuidedDiagnosticState(kind, "ВЫПОЛНЯЕТСЯ…", "Ожидание ответа робота", "WarnBrush");
        try
        {
            await GuidedDiagnosticRequested.Invoke(kind);
        }
        finally
        {
            button.IsEnabled = true;
        }
    }

    // WPF illustrations only respond to genuine received values or an actual
    // MamoSuite result. No decorative "working" animation in the absence of robot RX.
    private static void PulseSensorVisual(System.Windows.UIElement element)
    {
        var animation = new DoubleAnimation
        {
            From = 0.32, To = 0.95,
            Duration = TimeSpan.FromMilliseconds(210),
            AutoReverse = true, FillBehavior = FillBehavior.Stop
        };
        element.BeginAnimation(System.Windows.UIElement.OpacityProperty, animation);
    }

    private void UpdateUltrasonicIllustration(string[] current)
    {
        if (_lastUltrasonicIllustrationRaw is { } before)
        {
            if (current[2] != "—" && current[2] != before[2] && current[2] != "65535")
                PulseSensorVisual(UltrasonicBeamLeft);
            if ((current[0] != "—" && current[0] != before[0] && current[0] != "65535") ||
                (current[1] != "—" && current[1] != before[1] && current[1] != "65535"))
                PulseSensorVisual(UltrasonicBeamMiddle);
            if (current[1] != "—" && current[1] != before[1] && current[1] != "65535")
                PulseSensorVisual(UltrasonicBeamFrontRight);
            if (current[3] != "—" && current[3] != before[3] && current[3] != "65535")
                PulseSensorVisual(UltrasonicBeamRight);
        }
        _lastUltrasonicIllustrationRaw = current.ToArray();
    }

    private void UpdateBumperIllustration(IReadOnlyDictionary<string, string> raw)
    {
        static string? Find(IReadOnlyDictionary<string, string> fields, string key) =>
            fields.FirstOrDefault(v => v.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Value;
        var left = Find(raw, "bumper_FL") ?? Find(raw, "bumper_fl");
        var right = Find(raw, "bumper_FR") ?? Find(raw, "bumper_fr");
        left ??= BumperLeftValueText.Text == "—" ? null : BumperLeftValueText.Text;
        right ??= BumperRightValueText.Text == "—" ? null : BumperRightValueText.Text;
        BumperLeftValueText.Text = left ?? "—";
        BumperRightValueText.Text = right ?? "—";
        var center = Find(raw, "bumper_center");
        var centerReported = center is not null;
        center ??= BumperCenterValueText.Text == "—" ? null : BumperCenterValueText.Text;
        BumperCenterValueText.Text = center ?? "—";
        bool leftChanged = left is not null && _lastBumperLeftRaw is not null && left != _lastBumperLeftRaw;
        bool rightChanged = right is not null && _lastBumperRightRaw is not null && right != _lastBumperRightRaw;
        if (leftChanged) PulseSensorVisual(BumperLeftVisual);
        if (rightChanged) PulseSensorVisual(BumperRightVisual);
        if (centerReported) PulseSensorVisual(BumperCenterVisual);
        _lastBumperLeftRaw = left;
        _lastBumperRightRaw = right;
    }

    public void ObserveBumperMessageBus(DiagnosticEvent item)
    {
        if (!Dispatcher.CheckAccess())
        {
            _ = Dispatcher.BeginInvoke(new Action(() => ObserveBumperMessageBus(item)));
            return;
        }
        if (!item.Kind.StartsWith("RX", StringComparison.OrdinalIgnoreCase)) return;
        var raw = item.PayloadText ?? string.Empty;
        var matches = System.Text.RegularExpressions.Regex.Matches(raw,
            @"\b(bumper_(?:FL|FR|center))\s*:\s*([01])\b",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (matches.Count == 0) return;
        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (System.Text.RegularExpressions.Match match in matches)
            fields[match.Groups[1].Value] = match.Groups[2].Value;
        MarkElectronicsModuleLive("PDT_FRONT_BUMPER", "MessageBus · бампер RAW 0/1", item.Time);
        UpdateBumperIllustration(fields);
        FrontBumperRawText.Text = string.Join(" · ", fields.Select(field => $"{field.Key}:{field.Value}"));
        FrontBumperStatusText.Text = $"LIVE RX · {item.Time.ToLocalTime():HH:mm:ss} · " +
            (fields.ContainsKey("bumper_center") ? "3 канала RAW 0/1" : "FL/FR RAW 0/1 · центр без RX");
        FrontBumperStatusText.Foreground = (MediaBrush)FindResource("AccentBrush");
        RefreshElectronicsLiveSummary();
    }

    private void SetRainObservation(IReadOnlyDictionary<string, double> values, DateTimeOffset time)
    {
        var fields = string.Join(" · ", values.Select(x => $"{x.Key}={x.Value:0.###}"));
        if (string.IsNullOrWhiteSpace(fields))
        {
            RainVisualStatusText.Text = $"NO DATA · RX {time:HH:mm:ss} без распознанного поля";
            return;
        }
        RainVisualStatusText.Text = $"RAIN RX {time:HH:mm:ss} · RAW {fields}";
        var measured = values.FirstOrDefault(x => x.Key.Equals("rain", StringComparison.OrdinalIgnoreCase));
        if (measured.Key is not null)
        {
            RainSensorValueText.Text = $"{measured.Value:0.######} RAW";
            RainSensorChangeText.Text = _rainPreviousValue is { } prior
                ? $"Изменение: {measured.Value - prior:+0.######;-0.######;0}"
                : "Изменение: первый отсчёт";
            _rainPreviousValue = measured.Value;
        }
        var directTrigger = values.FirstOrDefault(x =>
            x.Key.Equals("rain", StringComparison.OrdinalIgnoreCase) ||
            x.Key.Equals("rain_trigger", StringComparison.OrdinalIgnoreCase));
        // Animate wet state only for an explicit Boolean 0/1 firmware flag.
        if (directTrigger.Key is not null && directTrigger.Value is 0d or 1d)
        {
            var triggered = directTrigger.Value == 1d;
            RainDropBodyVisual.BeginAnimation(System.Windows.UIElement.OpacityProperty, null);
            RainDropBodyVisual.Opacity = triggered ? 1 : 0.25;
            RainSensorVisual.Opacity = triggered ? 0.95 : 0.15;
            if (triggered) PulseSensorVisual(RainSensorVisual);
        }
        if (_lastRainIllustrationRaw is not null && _lastRainIllustrationRaw != fields)
            PulseSensorVisual(RainSensorVisual);
        _lastRainIllustrationRaw = fields;
    }

    public void ObserveFactoryKeyResponse(string raw)
    {
        var received = System.Text.RegularExpressions.Regex.Matches(raw,
            @"\b(stop|home|unlock|start|safe|safety_key)\s*:\s*([01])\b",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        foreach (System.Text.RegularExpressions.Match match in received)
        {
            var visual = match.Groups[1].Value.ToLowerInvariant() switch
            {
                "stop" => StopButtonVisual,
                "home" => HomeButtonVisual,
                "unlock" => UnlockButtonVisual,
                "start" => StartButtonVisual,
                _ => null
            };
            if (visual is not null)
            {
                visual.BeginAnimation(System.Windows.UIElement.OpacityProperty, null);
                visual.Opacity = match.Groups[2].Value == "1" ? 1 : 0.25;
            }
            var label = match.Groups[1].Value.ToLowerInvariant() switch
            {
                "stop" => ElectronicsStopKey,
                "home" => ElectronicsHomeKey,
                "unlock" => ElectronicsUnlockKey,
                "start" => ElectronicsStartKey,
                "safe" or "safety_key" => ElectronicsSafetyKey,
                _ => null
            };
            if (label is not null)
                label.Foreground = new SolidColorBrush(match.Groups[2].Value == "1"
                    ? System.Windows.Media.Color.FromRgb(61, 211, 161)
                    : System.Windows.Media.Color.FromRgb(157, 185, 207));
            ButtonsVisualStatusText.Text = $"FACTORY RX · {match.Groups[1].Value.ToUpperInvariant()} = {match.Groups[2].Value} · {DateTime.Now:HH:mm:ss.fff}";
        }
    }

    private void UpdateButtonIllustrationsFromFactoryResult(MamoSuiteServiceTestResult result)
    {
        // The MamoSuite result is produced from real firmware responses. This is
        // test-report feedback, not a claim of a continuously streaming key state.
        var raw = result.Raw ?? string.Empty;
        var zones = new[]
        {
            ("stop", StopButtonVisual), ("home", HomeButtonVisual),
            ("unlock", UnlockButtonVisual), ("start", StartButtonVisual)
        };
        var seen = new List<string>();
        foreach (var (name, shape) in zones)
        {
            if (!System.Text.RegularExpressions.Regex.IsMatch(raw,
                $@"\b{name}\s*:\s*[01]\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) continue;
            seen.Add(name.ToUpperInvariant());
            PulseSensorVisual(shape);
        }
        ButtonsVisualStatusText.Text = seen.Count == 0
            ? $"MamoSuite {result.StatusText} · подтверждённых событий кнопок нет"
            : $"MamoSuite {result.StatusText} · RX {result.Time:HH:mm:ss} · {string.Join(", ", seen)}";
        ButtonsVisualStatusText.Foreground = (MediaBrush)FindResource(
            result.Passed is true ? "AccentBrush" : result.Passed is false ? "ErrorBrush" : "WarnBrush");
    }

    private void RefreshAvailableConnectivityRows()
    {
        RefreshElectronicsModuleCards();
    }

    private void AutoCollapseChartCards()
    {
        foreach (var chart in FindVisualChildrenForCharts<RealtimeChart>(this).ToArray())
        {
            var card = FindVisualParent<System.Windows.Controls.GroupBox>(chart);
            if (card is null || _autoCollapsedChartCards.Contains(card)) continue;
            if (FindVisualParent<System.Windows.Controls.Expander>(card) is not null) continue;

            var content = card.Content;
            var header = card.Header;
            card.Header = null;
            card.Content = new System.Windows.Controls.Expander
            {
                Header = header,
                IsExpanded = false,
                Margin = new Thickness(-4, -2, -4, -2),
                Content = content
            };
            _autoCollapsedChartCards.Add(card);
        }

        foreach (var expander in FindVisualChildrenForCharts<System.Windows.Controls.Expander>(this))
        {
            if (FindVisualChildrenForCharts<RealtimeChart>(expander).Any())
                expander.IsExpanded = false;
        }
    }

    private static IEnumerable<T> FindVisualChildrenForCharts<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is null) yield break;
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var index = 0; index < count; index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is T match) yield return match;
            foreach (var nested in FindVisualChildrenForCharts<T>(child)) yield return nested;
        }
    }

    private static T? FindVisualParent<T>(DependencyObject child) where T : DependencyObject
    {
        var parent = VisualTreeHelper.GetParent(child);
        while (parent is not null)
        {
            if (parent is T match) return match;
            parent = VisualTreeHelper.GetParent(parent);
        }
        return null;
    }

    private void HideUnconfirmedModulesCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        _hideUnconfirmedModules = HideUnconfirmedModulesCheckBox.IsChecked == true;
        RefreshElectronicsModuleCards();
    }

    private static bool IsUnconfirmedConnectivityStatus(string status) =>
        status.Equals("NO DATA", StringComparison.OrdinalIgnoreCase) ||
        status.Equals("NONE", StringComparison.OrdinalIgnoreCase) ||
        status.Equals("UNVERIFIED", StringComparison.OrdinalIgnoreCase) ||
        status.Equals("N/A", StringComparison.OrdinalIgnoreCase);

    private void RefreshElectronicsModuleCards()
    {
        if (ElectronicsModuleCards is null) return;
        // The supported inventory stays visible even when the factory check has
        // not returned. Passive telemetry is evidence, never a hardware PASS.
        var rows = _mamoSuiteConnectivityRows
            .Where(row => !row.UnsupportedByModel && ElectronicsModuleKeys.Contains(row.Key))
            .Where(row => !_hideUnconfirmedModules || !IsUnconfirmedConnectivityStatus(row.HardwareStatus))
            .OrderBy(row => row.Group).ThenBy(row => row.Name).ToArray();
        if (ElectronicsModuleCards.ItemsSource is not MamoSuiteConnectivityRow[] shown ||
            !shown.SequenceEqual(rows))
            ElectronicsModuleCards.ItemsSource = rows;
        ElectronicsModuleEmptyText.Visibility = rows.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var passed = rows.Count(row => row.HardwareStatus.Equals("PASS", StringComparison.OrdinalIgnoreCase));
        var failed = rows.Count(row => row.IsFailure);
        var unknown = rows.Length - passed - failed;
        ElectronicsModuleSummaryText.Text =
            _connectCheckingCaptureStartedAt == DateTimeOffset.MinValue
                ? "Нажмите «Проверить модули» для разового снимка"
                : $"Снимок {_connectCheckingCaptureStartedAt:HH:mm:ss} · PASS {passed} · FAIL {failed} · NO DATA / OTHER {unknown}";
    }

    private void MarkElectronicsModuleLive(string key, string detail, DateTimeOffset time)
    {
        // Passive RX must update the module cards even outside the manual Connect Checking window.\n        // Hardware PASS/FAIL remains restricted to the explicit PDT_INFO 54 check.\n        if (time < _connectCheckingCaptureStartedAt) return;
        if (!_mamoSuiteConnectivityByKey.TryGetValue(key, out var row) || row.UnsupportedByModel) return;
        if (row.LiveStatus == "LIVE RX" && row.LiveUpdatedAt is { } last &&
            time - last < TimeSpan.FromSeconds(1)) return;
        var newlyVisible = row.LiveStatus != "LIVE RX";
        row.LiveDetails = detail;
        row.LiveStatus = "LIVE RX";
        row.LiveUpdatedAt = time;
        if (newlyVisible) RefreshElectronicsModuleCards();
    }

    private void RefreshElectronicsLiveSummary()
    {
        static void Copy(System.Windows.Controls.TextBlock source, System.Windows.Controls.TextBlock target)
        {
            if (target.Text != source.Text) target.Text = source.Text;
        }
        Copy(SystemBluetoothText, ElectronicsBluetoothValue);
        Copy(SystemWifiText, ElectronicsWifiValue);
        Copy(SystemCellularText, ElectronicsCellularValue);
        ElectronicsBluetoothCard.Visibility = SystemBluetoothText.Text is "RSSI —" or "" ? Visibility.Collapsed : Visibility.Visible;
        ElectronicsWifiCard.Visibility = SystemWifiText.Text is "RSSI —" or "" ? Visibility.Collapsed : Visibility.Visible;
        ElectronicsCellularCard.Visibility = SystemCellularText.Text is "RSSI —" or "" ? Visibility.Collapsed : Visibility.Visible;
        Copy(UltrasonicFrontLeftText, ElectronicsUltrasonicFrontLeft);
        Copy(UltrasonicFrontRightText, ElectronicsUltrasonicFrontRight);
        Copy(UltrasonicLeftText, ElectronicsUltrasonicLeft);
        Copy(UltrasonicRightText, ElectronicsUltrasonicRight);
        Copy(UltrasonicSensorsStatusText, ElectronicsUltrasonicStatus);
        if (_lastPdt4At is null && UltrasonicAutoPollCheckBox.IsChecked != true)
            ElectronicsUltrasonicStatus.Text = "Авто выключен · данных датчика пока нет";
        Copy(BumperLeftValueText, ElectronicsBumperLeft);
        Copy(BumperRightValueText, ElectronicsBumperRight);
        Copy(FrontBumperStatusText, ElectronicsBumperStatus);
        if (_lastBumperProbeAt is null && FrontBumperAutoPollCheckBox.IsChecked != true &&
            FrontBumperRawText.Text is "—" or "")
            ElectronicsBumperStatus.Text = "Авто выключен · данных датчика пока нет";
        Copy(RainSensorValueText, ElectronicsRainValue);
        Copy(RainSensorChangeText, ElectronicsRainChange);
        Copy(RainVisualStatusText, ElectronicsRainStatus);
        if (_rainPreviousValue is null && RainAutoPollCheckBox.IsChecked != true)
            ElectronicsRainStatus.Text = "Авто выключен · данных датчика пока нет";
        Copy(ButtonsVisualStatusText, ElectronicsButtonsStatus);
        if (ElectronicsButtonsStatus.Text.StartsWith("NO DATA", StringComparison.OrdinalIgnoreCase))
            ElectronicsButtonsStatus.Text = "Включите автоопрос для проверки кнопок";
    }

    private void ApplyElectronicsModelEligibility()
    {
        var knownFamily = _robotProfile.Generation > 0 &&
                          !_robotProfile.HardwareCode.Equals("UNKNOWN", StringComparison.OrdinalIgnoreCase);
        foreach (var row in _mamoSuiteConnectivityRows)
        {
            // Only deterministic hardware family capability mapping. Missing PDT_INFO
            // lines NEVER mean that a component is unsupported.
            row.UnsupportedByModel = knownFamily && (
                (!_robotProfile.Capabilities.Lidar && row.Key is "PDT_LIDAR" or "PDT_LIDAR_FUNC") ||
                (!_robotProfile.Capabilities.WheelMotors && row.Key is "PDT_LEFT_MOTOR" or "PDT_RIGHT_MOTOR") ||
                (!_robotProfile.Capabilities.CuttingMotors && row.Key == "PDT_CUTTER_MOTOR") ||
                (!_robotProfile.Capabilities.LiftMechanism && row.Key == "PDT_LIFT_MOTOR") ||
                ((row.Key is "PDT_WHEEL_MOTOR_TEMP" or "PDT_WHEEL_MOS_TEMP" or
                    "PDT_CUTTER_MOTOR_TEMP" or "PDT_CUTTER_MOS_TEMP" or
                    "PDT_SUBCUTTER_MOTOR_TEMP" or "PDT_SUBCUTTER_MOS_TEMP" or
                    "PDT_CHARGE_STATION_TEMP") &&
                 !_robotProfile.HardwareCode.Equals("HM432", StringComparison.OrdinalIgnoreCase)));
        }
        RefreshAvailableConnectivityRows();
    }

    private void RefreshConnectCheckingDetails()
    {
        if (!_connectCheckingBusy) return;
        if (_mamoSuiteConnectivityByKey.TryGetValue("PDT_MCU", out var mcu))
            mcu.ExtraDiagnostics = $"MCU / compute SoC · {CommunicationDiagnosticStatusText.Text} · " +
                                   CommunicationDiagnosticText.Text.Replace('\n', ' ');
        if (_mamoSuiteConnectivityByKey.TryGetValue("PDT_IMU", out var imu))
            imu.ExtraDiagnostics = _lastImuTemperature is { } t &&
                _lastImuTelemetryAt is { } stamp
                ? $"IMU {t:0.0} °C · {stamp:HH:mm:ss} · {ImuDiagnosticStatusText.Text}"
                : "Температура IMU · NO DATA";
    }

    private async void MamoSuiteQuickTestButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not WpfButton button || button.Tag is not string key) return;
        var test = MamoSuite210Catalog.Find(key);
        if (test is null) return;
        await RunMamoSuiteUiTestAsync(test);
        if (key == "rain")
        {
            RainVisualStatusText.Text = MamoSuiteRunStatusText.Text + " · " + MamoSuiteResultText.Text;
            RainVisualStatusText.Foreground = MamoSuiteRunStatusText.Foreground;
        }
        else if (key is "all_key" or "safe_key")
        {
            ButtonsVisualStatusText.Text = MamoSuiteRunStatusText.Text;
            ButtonsVisualStatusText.Foreground = MamoSuiteRunStatusText.Foreground;
        }
        if (key.StartsWith("ultra_", StringComparison.OrdinalIgnoreCase))
        {
            UltrasonicSensorsStatusText.Text = MamoSuiteRunStatusText.Text;
            UltrasonicSensorsStatusText.Foreground = MamoSuiteRunStatusText.Foreground;
        }
        else if (key.StartsWith("bumper_", StringComparison.OrdinalIgnoreCase))
        {
            FrontBumperStatusText.Text = MamoSuiteRunStatusText.Text;
            FrontBumperStatusText.Foreground = MamoSuiteRunStatusText.Foreground;
        }
    }

    private void ElectronicsFastPollCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized) return;
        ElectronicsUltrasonicAutoPollCheckBox.IsChecked = UltrasonicAutoPollCheckBox.IsChecked;
        ElectronicsBumperAutoPollCheckBox.IsChecked = FrontBumperAutoPollCheckBox.IsChecked;
        if (UltrasonicAutoPollCheckBox.IsChecked != true)
            ResetUltrasonicAutoReadout();
        var enabled = UltrasonicAutoPollCheckBox.IsChecked == true ||
                      FrontBumperAutoPollCheckBox.IsChecked == true;
        if (enabled)
        {
            if (!_electronicsFastProbeTimer.IsEnabled) _electronicsFastProbeTimer.Start();
            _ = RunElectronicsFastProbeTickAsync();
        }
        else
        {
            _electronicsFastProbeTimer.Stop();
            _electronicsFastProbeCancellation?.Cancel();
        }
    }

    private void ResetUltrasonicAutoReadout()
    {
        UltrasonicFrontLeftText.Text = UltrasonicFrontRightText.Text =
            UltrasonicLeftText.Text = UltrasonicRightText.Text = "—";
        UltrasonicSensorsStatusText.Text = "Авто выключен · показания сброшены";
        UltrasonicSensorsStatusText.Foreground = (MediaBrush)FindResource("MutedBrush");
        _lastUltrasonicIllustrationRaw = null;
        _lastPdt4At = null;
        RefreshElectronicsLiveSummary();
    }

    private bool _manualUltrasonicProbe;

    private async void FrontBumperRefreshButton_Click(object sender, RoutedEventArgs e)
        => await RunManualElectronicsProbeAsync(ultrasonic: false);

    private async void UltrasonicRefreshButton_Click(object sender, RoutedEventArgs e)
        => await RunManualElectronicsProbeAsync(ultrasonic: true);

    private async Task RunManualElectronicsProbeAsync(bool ultrasonic)
    {
        if (_bmsDiscoveryCancellation is not null || _electronicsFastProbeBusy) return;
        if (_robotProfile.IsLuba3)
        {
            if (MamoSuiteTestRequested is null) return;
            await RunVaElectronicsProbeAsync(ultrasonic, !ultrasonic);
            return;
        }
        _manualUltrasonicProbe = ultrasonic;
        try
        {
            await RunElectronicsProbeAsync(ultrasonic ? "pdtinfo:4" : "pdtinfo:5", automatic: false);
        }
        finally
        {
            _manualUltrasonicProbe = false;
        }
    }

    private async Task RunElectronicsFastProbeTickAsync()
    {
        if (_bmsDiscoveryCancellation is not null) return;
        if (_electronicsFastProbeBusy || FirmwarePdtProbeRequested is null) return;
        var ultrasonic = UltrasonicAutoPollCheckBox.IsChecked == true;
        var bumper = FrontBumperAutoPollCheckBox.IsChecked == true;
        if (!ultrasonic && !bumper)
        {
            _electronicsFastProbeTimer.Stop();
            return;
        }

        if (_robotProfile.IsLuba3 && MamoSuiteTestRequested is not null)
        {
            // PDT_INFO 4/5 is not confirmed on VA firmware. Use the non-motion
            // OEM MessageBus test routes; bumper state also arrives as live RX.
            await RunVaElectronicsProbeAsync(ultrasonic, bumper);
            return;
        }

        string key;
        if (ultrasonic && bumper)
        {
            _electronicsFastProbeBumperTurn = !_electronicsFastProbeBumperTurn;
            key = _electronicsFastProbeBumperTurn ? "pdtinfo:5" : "pdtinfo:4";
        }
        else
        {
            key = bumper ? "pdtinfo:5" : "pdtinfo:4";
        }
        await RunElectronicsProbeAsync(key, automatic: true);
    }

    private async Task RunVaElectronicsProbeAsync(bool ultrasonic, bool bumper)
    {
        if (_electronicsFastProbeBusy || MamoSuiteTestRequested is null) return;
        _electronicsFastProbeBusy = true;
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(7));
        _electronicsFastProbeCancellation = cancellation;
        var key = ultrasonic && (!bumper || !_electronicsFastProbeBumperTurn)
            ? new[] { "ultra_left", "ultra_mid", "ultra_right" }[_vaUltrasonicProbeIndex++ % 3]
            : "bumper_left";
        _electronicsFastProbeBumperTurn = !_electronicsFastProbeBumperTurn;
        var status = key.StartsWith("ultra_", StringComparison.OrdinalIgnoreCase)
            ? UltrasonicSensorsStatusText : FrontBumperStatusText;
        try
        {
            var result = await MamoSuiteTestRequested.Invoke(key, cancellation.Token);
            if (cancellation.IsCancellationRequested) return;
            status.Text = $"OEM {key} · {result.StatusText} · RX {result.Time:HH:mm:ss}";
            status.Foreground = (MediaBrush)FindResource(
                result.Passed is true ? "AccentBrush" : result.Passed is false ? "ErrorBrush" : "WarnBrush");
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            if (UltrasonicAutoPollCheckBox.IsChecked == true || FrontBumperAutoPollCheckBox.IsChecked == true)
                status.Text = $"{key}: ответ не получен за 7 с · следующий цикл продолжится";
        }
        catch (Exception error)
        {
            status.Text = $"NO DATA · OEM опрос: {error.Message}";
            status.Foreground = (MediaBrush)FindResource("MutedBrush");
        }
        finally
        {
            if (ReferenceEquals(_electronicsFastProbeCancellation, cancellation))
                _electronicsFastProbeCancellation = null;
            _electronicsFastProbeBusy = false;
        }
    }

    private async Task RunElectronicsProbeAsync(string key, bool automatic)
    {
        if (_electronicsFastProbeBusy || FirmwarePdtProbeRequested is null) return;
        _electronicsFastProbeBusy = true;
        var isBumper = key.Equals("pdtinfo:5", StringComparison.OrdinalIgnoreCase);
        var status = isBumper ? FrontBumperStatusText : UltrasonicSensorsStatusText;
        // Keep the last real sensor value on screen while the next request is in flight.
        // Replacing it on every timer tick made the cards appear to disconnect.
        if (isBumper ? _lastBumperProbeAt is null : _lastPdt4At is null)
        {
            status.Text = automatic ? "АВТООПРОС ВКЛ · ожидание первого ответа…" : "Ручной опрос · ожидание ответа…";
            status.Foreground = (MediaBrush)FindResource("WarnBrush");
        }
        try
        {
            await FirmwarePdtProbeRequested.Invoke(key);
            // ApplyPdtInfoSnapshot writes the authoritative RX timestamp and RAW data.
        }
        catch (Exception error)
        {
            status.Text = $"NO DATA · опрос не выполнен: {error.Message}";
            status.Foreground = (MediaBrush)FindResource("MutedBrush");
        }
        finally
        {
            _electronicsFastProbeBusy = false;
            if (automatic && !isBumper && UltrasonicAutoPollCheckBox.IsChecked != true)
                ResetUltrasonicAutoReadout();
        }
    }

    private void RainAutoPollCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized) return;
        ElectronicsRainAutoPollCheckBox.IsChecked = RainAutoPollCheckBox.IsChecked;
        if (RainAutoPollCheckBox.IsChecked == true)
        {
            _rainAutoPollTimer.Start();
            _ = RunRainAutoPollAsync();
        }
        else
        {
            _rainAutoPollTimer.Stop();
            _rainAutoPollCancellation?.Cancel();
            ResetRainAutoReadout();
        }
    }

    private void ResetRainAutoReadout()
    {
        RainSensorValueText.Text = "—";
        RainSensorChangeText.Text = "Изменение: —";
        RainVisualStatusText.Text = "Авто выключен · показания сброшены";
        RainVisualStatusText.Foreground = (MediaBrush)FindResource("MutedBrush");
        _rainPreviousValue = null;
        _lastRainIllustrationRaw = null;
        RainDropBodyVisual.BeginAnimation(System.Windows.UIElement.OpacityProperty, null);
        RainDropBodyVisual.Opacity = 0.25;
        RainSensorVisual.Opacity = 0.15;
        RefreshElectronicsLiveSummary();
    }

    private void ElectronicsButtonsAutoPollCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized) return;
        if (ElectronicsButtonsAutoPollCheckBox.IsChecked == true)
        {
            _buttonsAutoPollTimer.Start();
            _ = RunButtonsAutoPollAsync();
        }
        else
        {
            _buttonsAutoPollTimer.Stop();
            _buttonsAutoPollCancellation?.Cancel();
        }
    }

    private async Task RunButtonsAutoPollAsync()
    {
        if (_bmsDiscoveryCancellation is not null) return;
        if (_buttonsAutoPollBusy || ElectronicsButtonsAutoPollCheckBox.IsChecked != true ||
            MamoSuiteTestRequested is null) return;
        _buttonsAutoPollBusy = true;
        using var cancellation = new CancellationTokenSource();
        _buttonsAutoPollCancellation = cancellation;
        var key = _buttonsPollSafetyTurn ? "safe_key_auto" : "all_key_auto";
        _buttonsPollSafetyTurn = !_buttonsPollSafetyTurn;
        try
        {
            // Factory key tests require keySet/keyClr. The runner guarantees
            // keyClr in finally, including cancellation on checkbox disable.
            var result = await MamoSuiteTestRequested.Invoke(key, cancellation.Token);
            if (ElectronicsButtonsAutoPollCheckBox.IsChecked == true)
                ButtonsVisualStatusText.Text = $"{key} · {result.StatusText} · RX {result.Time:HH:mm:ss}";
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception error)
        {
            ButtonsVisualStatusText.Text = $"NO DATA · опрос кнопок: {error.Message}";
        }
        finally
        {
            if (ReferenceEquals(_buttonsAutoPollCancellation, cancellation))
                _buttonsAutoPollCancellation = null;
            _buttonsAutoPollBusy = false;
        }
    }

    private async Task RunRainAutoPollAsync()
    {
        if (_bmsDiscoveryCancellation is not null) return;
        if (_rainAutoPollBusy || RainAutoPollCheckBox.IsChecked != true || MamoSuiteTestRequested is null)
            return;
        _rainAutoPollBusy = true;
        _rainAutoPollCancellation?.Dispose();
        _rainAutoPollCancellation = new CancellationTokenSource();
        if (_rainPreviousValue is null)
            RainVisualStatusText.Text = "Опрос дождя · ожидается первое значение RX…";
        try
        {
            // The OEM rain test is stateful. Its runner always sends rainSet 0
            // in cleanup, including when the checkbox is switched off.
            var result = await MamoSuiteTestRequested.Invoke("rain_auto", _rainAutoPollCancellation.Token);
            if (RainAutoPollCheckBox.IsChecked != true) return;
            if (result.Values.TryGetValue("rain", out var raw) &&
                double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                SetRainObservation(new Dictionary<string, double> { ["rain"] = value }, result.Time);
            else
            {
                RainSensorValueText.Text = "—";
                RainSensorChangeText.Text = "Изменение: нет нового отсчёта";
                _rainPreviousValue = null;
                RainVisualStatusText.Text = $"NO DATA · {result.Time:HH:mm:ss} · числовой rain не получен";
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception error)
        {
            RainSensorValueText.Text = "—";
            RainSensorChangeText.Text = "Изменение: нет нового отсчёта";
            _rainPreviousValue = null;
            RainVisualStatusText.Text = $"NO DATA · опрос дождя: {error.Message}";
        }
        finally
        {
            _rainAutoPollBusy = false;
            if (RainAutoPollCheckBox.IsChecked != true)
                ResetRainAutoReadout();
        }
    }

    private async void FirmwarePdtProbeButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not WpfButton button || button.Tag is not string key || FirmwarePdtProbeRequested is null) return;
        var descriptor = PdtFirmwareRegistry.Find(key);
        var infoDescriptor = PdtInfoProbeCatalog.Find(key);
        var isDetailedBms = key.Equals("detailed_bms", StringComparison.OrdinalIgnoreCase);
        if (descriptor is null && infoDescriptor is null && !isDetailedBms) return;
        var id = descriptor?.TypeCommand?.ToString(CultureInfo.InvariantCulture) ??
                 infoDescriptor?.PdtType.ToString(CultureInfo.InvariantCulture) ?? (isDetailedBms ? "53" : "?");
        var name = descriptor?.DisplayName ?? infoDescriptor?.DisplayName ??
                   (isDetailedBms ? "Подробный BMS" : key);
        var family = infoDescriptor is not null || isDetailedBms ? "PDT_INFO 252" : "PDT 130";
        button.IsEnabled = false;
        FirmwareProbeStatusText.Text = $"{family} · {id} · {name} · ожидание ответа…";
        FirmwareProbeStatusText.Foreground = (MediaBrush)FindResource("WarnBrush");
        try
        {
            await FirmwarePdtProbeRequested.Invoke(key);
            FirmwareProbeStatusText.Text = isDetailedBms
                ? "Ручной BMS-запрос завершён. Проверьте источник и время подробного RX; NO DATA означает отсутствие ответа."
                : $"Запрос завершён: {family} · {id} · {name}. Проверьте live-поля и RAW-пакеты.";
            FirmwareProbeStatusText.Foreground = (MediaBrush)FindResource("WarnBrush");
        }
        catch (Exception error)
        {
            FirmwareProbeStatusText.Text = $"{family} · {id} не выполнен: {error.Message}";
            FirmwareProbeStatusText.Foreground = (MediaBrush)FindResource("ErrorBrush");
        }
        finally
        {
            button.IsEnabled = true;
        }
    }

    private async void RefreshLiftFirmwareButton_Click(object sender, RoutedEventArgs e)
    {
        if (LiftRequested is null) return;
        if (sender is WpfButton button) button.IsEnabled = false;
        try
        {
            await LiftRequested.Invoke();
        }
        finally
        {
            if (sender is WpfButton done) done.IsEnabled = true;
        }
    }

    public void ApplyGuidedDiagnosticResult(GuidedDiagnosticResult result)
    {
        var now = DateTimeOffset.Now;
        var agcReceived = false;
        if (result.Kind == GuidedDiagnosticKind.GnssAgc)
        {
            var l1 = ParseDiagnosticNumber(result.Values, "AGCL1");
            var l2 = ParseDiagnosticNumber(result.Values, "AGCL2");
            var l5 = ParseDiagnosticNumber(result.Values, "AGCL5");
            agcReceived = l1 is not null || l2 is not null || l5 is not null;
            if (l1 is not null) _lastAgcL1 = l1;
            if (l2 is not null) _lastAgcL2 = l2;
            if (l5 is not null) _lastAgcL5 = l5;
            if (agcReceived) _lastAgcUpdatedAt = now;
            SetAgcBar(AgcL1Bar, _lastAgcL1, 70);
            SetAgcBar(AgcL2Bar, _lastAgcL2, 80);
            SetAgcBar(AgcL5Bar, _lastAgcL5, 70);
            SetAgcBar(MonitorSchemeAgcL1Bar, _lastAgcL1, 70);
            SetAgcBar(MonitorSchemeAgcL2Bar, _lastAgcL2, 80);
            SetAgcBar(MonitorSchemeAgcL5Bar, _lastAgcL5, 70);
            SetAgcValueLabel(MonitorSchemeAgcL1Value, "L1", _lastAgcL1, 70);
            SetAgcValueLabel(MonitorSchemeAgcL2Value, "L2", _lastAgcL2, 80);
            SetAgcValueLabel(MonitorSchemeAgcL5Value, "L5", _lastAgcL5, 70);
            SetThresholdDot(AgcL1Dot, _lastAgcL1, 70);
            SetThresholdDot(AgcL2Dot, _lastAgcL2, 80);
            SetThresholdDot(AgcL5Dot, _lastAgcL5, 70);
            AgcL1ValueText.Text = _lastAgcL1 is null ? "—" : $"{_lastAgcL1:0.0}  / 70 / red >100";
            AgcL2ValueText.Text = _lastAgcL2 is null ? "—" : $"{_lastAgcL2:0.0}  / 80 / red >100";
            AgcL5ValueText.Text = _lastAgcL5 is null ? "—" : $"{_lastAgcL5:0.0}  / 70 / red >100";
            SetAgcMonitorIndicator(MonitorAgcL1Dot, MonitorAgcL1Text, _lastAgcL1, 70);
            SetAgcMonitorIndicator(MonitorAgcL2Dot, MonitorAgcL2Text, _lastAgcL2, 80);
            SetAgcMonitorIndicator(MonitorAgcL5Dot, MonitorAgcL5Text, _lastAgcL5, 70);
            AgcLastUpdateText.Text = _lastAgcUpdatedAt is null
                ? "Последнее успешное обновление: —"
                : $"Последнее успешное обновление: {_lastAgcUpdatedAt:HH:mm:ss}";
            SetAgcInlineReadout(MonitorPositionAgcText);
            SetAgcInlineReadout(MonitorSchemeAgcText, multiline: true);
        }
        var details = string.Join("\n", result.Values.Select(item => $"{item.Key}: {item.Value}"));
        var noAgcData = result.Kind == GuidedDiagnosticKind.GnssAgc && _lastAgcUpdatedAt is null;
        var staleAgc = result.Kind == GuidedDiagnosticKind.GnssAgc && !agcReceived && _lastAgcUpdatedAt is not null;
        SetGuidedDiagnosticState(result.Kind,
            noAgcData ? "НЕТ ДАННЫХ" : staleAgc ? "ПОВТОР ОПРОСА" : result.Passed ? "НОРМА" : "НЕ НОРМА",
            staleAgc
                ? $"Новый ответ не получен; сохранены значения от {_lastAgcUpdatedAt:HH:mm:ss}.\n{result.Summary}\n{details}"
                : $"{result.Summary}\n{details}",
            noAgcData || staleAgc ? "WarnBrush" : result.Passed ? "AccentBrush" : "ErrorBrush");
        var reportedDiagnosticTemperature = result.Values
            .Where(item => item.Key.Contains("temp", StringComparison.OrdinalIgnoreCase) ||
                           item.Key.Contains("Core", StringComparison.OrdinalIgnoreCase))
            .Select(item => ParseLooseDiagnosticNumber(item.Value))
            .FirstOrDefault(value => value is >= -40 and <= 150);
        if (reportedDiagnosticTemperature is not null)
        {
            if (result.Kind == GuidedDiagnosticKind.Communication)
                _lastCpuTemperature = reportedDiagnosticTemperature;
            else if (result.Kind == GuidedDiagnosticKind.Imu)
                _lastImuTemperature = reportedDiagnosticTemperature;
        }
        var target = result.Kind switch
        {
            GuidedDiagnosticKind.Communication => CommunicationDiagnosticText,
            GuidedDiagnosticKind.Imu => ImuDiagnosticText,
            GuidedDiagnosticKind.GnssAgc => GnssAgcDiagnosticText,
            _ => null
        };
        if (target is not null)
        {
            RenderGuidedDiagnosticValues(target, result);
            var preservedTemperature = result.Kind == GuidedDiagnosticKind.Communication
                ? _lastCpuTemperature : result.Kind == GuidedDiagnosticKind.Imu ? _lastImuTemperature : null;
            if (reportedDiagnosticTemperature is null && preservedTemperature is not null)
            {
                target.Inlines.Add(new System.Windows.Documents.LineBreak());
                target.Inlines.Add(new System.Windows.Documents.Run(
                    $"Температура: {preservedTemperature.Value:0.0} °C · последнее корректное значение")
                    { Foreground = TemperatureBrush(preservedTemperature) });
            }
        }
        if (result.Kind == GuidedDiagnosticKind.Communication)
        {
            var mcuValues = result.Values.Where(item =>
                item.Key.Equals("MCU Log", StringComparison.OrdinalIgnoreCase) ||
                item.Key.Equals("MCU Data", StringComparison.OrdinalIgnoreCase)).ToArray();
            SetConnectionCheck(CheckMcuDot, CheckMcuText, mcuValues.Length == 0 ? null :
                mcuValues.All(item => item.Value.Contains("PASS", StringComparison.OrdinalIgnoreCase)));
        }
        else if (result.Kind == GuidedDiagnosticKind.Imu)
            SetConnectionCheck(CheckImuDot, CheckImuText, result.Passed);

        var numericValues = result.Values
            .Select(item => (item.Key, Value: ParseLooseDiagnosticNumber(item.Value)))
            .Where(item => item.Value is not null)
            .ToDictionary(item => item.Key, item => item.Value!.Value, StringComparer.OrdinalIgnoreCase);
        if (result.Kind == GuidedDiagnosticKind.Communication)
        {
            var temperatures = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            CopyFirst(numericValues, temperatures, "cpu_temperature", "X3 Core Temperature", "X3 Core", "cpuTemp");
            CopyFirst(numericValues, temperatures, "mcu_temperature", "MCU Temperature", "mcuTemp", "socTemperature");
            CopyFirst(numericValues, temperatures, "emmc_temperature", "eMMC Temperature", "emmcTemp", "storageTemp");
            if (temperatures.Count > 0) SystemTemperatureChart.AddSample(now, temperatures);

            var compute = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            CopyFirst(numericValues, compute, "cpu_load", "CPU Load", "cpuUsage", "cpu_load");
            CopyFirst(numericValues, compute, "memory", "Memory", "RAM", "memoryUsage");
            CopyFirst(numericValues, compute, "emmc", "eMMC", "Storage", "diskUsage");
            if (compute.Count > 0) SystemComputeChart.AddSample(now, compute);
            var stressElectronics = new Dictionary<string, double>(temperatures, StringComparer.OrdinalIgnoreCase);
            foreach (var item in compute) stressElectronics[item.Key] = item.Value;
            ObserveStressElectronicsSample(stressElectronics, now, "electronics");
        }
        else if (result.Kind == GuidedDiagnosticKind.Imu)
        {
            var temperatures = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            CopyFirst(numericValues, temperatures, "imu_temperature", "temperature", "temp", "IMU Temperature");
            if (temperatures.Count > 0) SystemTemperatureChart.AddSample(now, temperatures);

            var imu = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            CopyFirst(numericValues, imu, "accel_x", "accelX", "ax");
            CopyFirst(numericValues, imu, "accel_y", "accelY", "ay");
            CopyFirst(numericValues, imu, "accel_z", "accelZ", "az");
            CopyFirst(numericValues, imu, "gyro", "gyro", "gyroX", "gx");
            CopyFirst(numericValues, imu, "roll", "roll", "Roll");
            CopyFirst(numericValues, imu, "pitch", "pitch", "Pitch");
            CopyFirst(numericValues, imu, "yaw", "yaw", "Yaw", "heading", "Heading");
            if (imu.Count > 0) SystemImuChart.AddSample(now, imu);
            var orientation = new[] { "roll", "pitch", "yaw" }
                .Where(imu.ContainsKey).Select(key => $"{key} {imu[key]:0.0}°").ToArray();
            if (orientation.Length > 0)
            {
                _lastOrientationTelemetryAt = now;
                MonitorOrientationText.Text = string.Join(" · ", orientation);
                MonitorOrientationText.Foreground = (MediaBrush)FindResource("TextBrush");
                PulseFreshness(MonitorOrientationText, "orientation-fresh", now);
            }
            var stressImu = new Dictionary<string, double>(temperatures, StringComparer.OrdinalIgnoreCase);
            foreach (var item in imu) stressImu[item.Key] = item.Value;
            ObserveStressElectronicsSample(stressImu, now, "imu");
        }
    }

    private static double? ParseLooseDiagnosticNumber(string text) =>
        double.TryParse(FirstNumericText(text), NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? value : null;

    private static void CopyFirst(IReadOnlyDictionary<string, double> source, IDictionary<string, double> target,
        string targetKey, params string[] aliases)
    {
        foreach (var alias in aliases)
            if (source.TryGetValue(alias, out var value)) { target[targetKey] = value; return; }
    }

    public void ApplyConnectivitySignals(double? bluetoothRssi, double? wifiRssi = null, double? cellularRssi = null)
    {
        var values = new Dictionary<string, double>();
        if (bluetoothRssi is not null) { values["bluetooth"] = bluetoothRssi.Value; _lastMonitorBluetoothRssi = bluetoothRssi; SystemBluetoothText.Text = $"RSSI {bluetoothRssi:0.0} dBm"; }
        if (wifiRssi is not null) { values["wifi"] = wifiRssi.Value; _lastMonitorWifiRssi = wifiRssi; SystemWifiText.Text = $"RSSI {wifiRssi:0.0} dBm"; }
        if (cellularRssi is not null) { values["cellular"] = cellularRssi.Value; _lastMonitorCellularRssi = cellularRssi; SystemCellularText.Text = $"RSSI {cellularRssi:0.0} dBm"; }
        SetMonitorSchemeNetworkReadout();
        if (values.Count > 0)
        {
            var now = DateTimeOffset.Now;
            SystemNetworkChart.AddSample(now, values);
            var stressNetwork = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            if (wifiRssi is not null) stressNetwork["wifi_rssi"] = wifiRssi.Value;
            if (cellularRssi is not null) stressNetwork["cellular_rssi"] = cellularRssi.Value;
            ObserveStressElectronicsSample(stressNetwork, now, "network");
        }
    }

    // Connect Checking is a factory-result table. Passive telemetry must never
    // rewrite statuses, even while the button's diagnostic request is in flight.
    private void UpdateMamoSuiteLiveLayer(string legacyControlName, string status, string? evidence)
    {
    }

    private static string MamoSuiteHardwareStatus(string raw, bool measurementOnly)
    {
        if (measurementOnly) return "VALUE";
        var value = raw.Trim();
        if (value.Length == 0) return "RAW";
        if (value.Equals("NONE", StringComparison.OrdinalIgnoreCase)) return "NONE";

        var lower = value.ToLowerInvariant();
        foreach (var negative in new[]
                 {
                     "not detected", "not connected", "disconnected", "disconnect",
                     "offline", "missing", "abnormal", "failure", "failed", "fail",
                     "fault", "error", "false"
                 })
            if (lower.Contains(negative, StringComparison.Ordinal))
                return "FAIL";
        if (lower == "ng") return "FAIL";

        foreach (var positive in new[]
                 {
                     "connected", "detected", "online", "normal", "success",
                     "passed", "pass", "true", "ok"
                 })
            if (lower.Contains(positive, StringComparison.Ordinal))
                return "PASS";

        if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var numeric))
        {
            if (Math.Abs(numeric - 1d) < 0.000001) return "PASS";
            if (Math.Abs(numeric) < 0.000001) return "FAIL";
        }
        return "RAW";
    }

    private void ApplyMamoSuiteConnectivitySnapshot(PdtInfoSnapshot info, DateTimeOffset time)
    {
        if (info.PdtType != 54 || !_connectCheckingBusy ||
            time < _connectCheckingCaptureStartedAt) return;
        var reported = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var field in info.Values)
            if (field.Key.StartsWith("PDT_", StringComparison.OrdinalIgnoreCase))
                reported[field.Key.ToUpperInvariant()] = field.Value;

        foreach (var item in info.Items ?? [])
        {
            if (string.IsNullOrWhiteSpace(item.DataMessage)) continue;
            var separator = item.DataMessage.IndexOf(':');
            if (separator <= 0) continue;
            var key = item.DataMessage[..separator].Trim();
            if (!key.StartsWith("PDT_", StringComparison.OrdinalIgnoreCase)) continue;
            var value = item.DataMessage[(separator + 1)..].Trim();
            reported[key.ToUpperInvariant()] = value;
        }

        if (reported.Count == 0) return;

        _lastMamoSuiteConnectivityAt = time;
        _lastMamoSuiteConnectivityType = 54;

        foreach (var row in _mamoSuiteConnectivityRows)
        {
            row.HardwareStatus = "NO DATA";
            row.HardwareRaw = "not reported · capability unresolved";
            row.Source = "PDT_INFO 54 · MamoSuite Connect Checking · live-confirmed";
            row.HardwareUpdatedAt = null;
        }

        foreach (var (key, raw) in reported)
        {
            if (!_mamoSuiteConnectivityByKey.TryGetValue(key, out var row))
            {
                row = new MamoSuiteConnectivityRow("Прочее", key, key);
                _mamoSuiteConnectivityRows.Add(row);
                _mamoSuiteConnectivityByKey[key] = row;
            }
            row.HardwareRaw = raw;
            row.HardwareStatus = MamoSuiteHardwareStatus(raw, row.MeasurementOnly);
            row.Source = "PDT_INFO 54 · MamoSuite Connect Checking · live-confirmed";
            row.HardwareUpdatedAt = time;
        }

        ApplyElectronicsModelEligibility();
        RefreshConnectCheckingDetails();
        RefreshAvailableConnectivityRows();
        MamoSuiteConnectivityStatusText.Text =
            $"DIRECT CONNECT CHECK · PDT_INFO 54 · строк {reported.Count} · {time:HH:mm:ss}";
        MamoSuiteConnectivityStatusText.Foreground = (MediaBrush)FindResource("AccentBrush");
        UpdateConnectionChecksSummary();
    }

    private void ResetMamoSuiteConnectivityRows()
    {
        _lastMamoSuiteConnectivityAt = null;
        _lastMamoSuiteConnectivityType = null;
        foreach (var row in _mamoSuiteConnectivityRows)
        {
            row.HardwareStatus = "NO DATA";
            row.HardwareRaw = "—";
            row.LiveStatus = "NO DATA";
            row.LiveDetails = "—";
            row.Source = "MamoSuite PDT_MOD_CONNECTIVITY · PDT_INFO 54";
            row.HardwareUpdatedAt = null;
            row.LiveUpdatedAt = null;
        }
        ApplyElectronicsModelEligibility();
        RefreshConnectCheckingDetails();
        _connectCheckingBusy = false;
        _connectCheckingCaptureStartedAt = DateTimeOffset.MinValue;
        MamoSuiteConnectivityStatusText.Text = "Проверка модулей запускается кнопкой";
        MamoSuiteConnectivityStatusText.Foreground = (MediaBrush)FindResource("MutedBrush");
        UpdateConnectionChecksSummary(force: true);
    }

    private void SetConnectionCheck(System.Windows.Shapes.Ellipse dot,
        System.Windows.Controls.TextBlock text, bool? passed, string? evidence = null)
    {
        var key = passed switch { true => "AccentBrush", false => "ErrorBrush", _ => "MutedBrush" };
        var brush = (MediaBrush)FindResource(key);
        dot.Fill = brush;
        text.Foreground = brush;
        text.Text = passed switch { true => "PASS", false => "FAIL", _ => "НЕТ ДАННЫХ" };
        var description = evidence ?? (passed switch
        {
            true => "Есть ответ узла. PASS здесь подтверждает связь/телеметрию, а не проверку механической исправности под нагрузкой.",
            false => "Диагностическая проверка сообщила о неисправности. Смотрите исходные значения.",
            _ => "Отсутствуют актуальные подтверждённые данные узла."
        });
        text.ToolTip = dot.ToolTip = description;
        UpdateMamoSuiteLiveLayer(text.Name, text.Text, description);
        UpdateConnectionChecksSummary();
    }

    private void SetConnectionInfo(System.Windows.Shapes.Ellipse dot,
        System.Windows.Controls.TextBlock text, string label, string brushKey, string evidence)
    {
        var brush = (MediaBrush)FindResource(brushKey);
        dot.Fill = brush;
        text.Foreground = brush;
        text.Text = label;
        text.ToolTip = dot.ToolTip = evidence;
        UpdateMamoSuiteLiveLayer(text.Name, text.Text, evidence);
        UpdateConnectionChecksSummary();
    }

    private void UpdateConnectionChecksSummary(bool force = false)
    {
        if (!_connectCheckingBusy && !force) return;
        // A verdict-only summary; never mix passive telemetry/transport RX with PASS.
        var eligible = _mamoSuiteConnectivityRows.Where(row => !row.UnsupportedByModel &&
            (!_robotProfile.IsLuba3 || row.NodeNumber != "—" || row.HardwareUpdatedAt is not null)).ToArray();
        var pass = eligible.Count(row => row.HardwareStatus == "PASS");
        var fail = eligible.Count(row => row.HardwareStatus == "FAIL");
        var unverified = eligible.Count(row => row.HardwareStatus == "UNVERIFIED");
        var noData = eligible.Count(row => row.HardwareStatus == "NO DATA");
        ConnectionChecksSummaryText.Text =
            $"CONNECT CHECK · PASS {pass} · FAIL {fail} · НЕ ПОДТВЕРЖДЕНО {unverified} · NO DATA {noData}";
        RefreshElectronicsModuleCards();
    }

    /// <summary>
    /// Passive electronics view. A driver-board telemetry field is NOT proof that a
    /// physical motor is connected: a disconnected motor can still keep PDT_INFO 4
    /// state=1 and can still have a channel in wheelShow. Passive motor rows therefore
    /// show RX/RAW only. PASS/FAIL is reserved for an active wheelSet validation where
    /// measured motion feedback is checked independently for LF/RF/LB/RB.
    /// </summary>
    private void RefreshMotorSelfChecks(DateTimeOffset now)
    {
        static bool Fresh(DateTimeOffset? at, DateTimeOffset now) =>
            at is { } t && (now - t).TotalSeconds is >= -2 and <= 8;
        static bool HasAny(IReadOnlyDictionary<string, double> data, string prefix, params string[] suffixes) =>
            suffixes.Any(s => data.TryGetValue(prefix + s, out var v) && double.IsFinite(v));
        static bool ExtendedError(IReadOnlyDictionary<string, double> data, string prefix, string family) =>
            data.TryGetValue(prefix + family + "Err", out var lo) && lo != 0 ||
            data.TryGetValue(prefix + family + "ErrHigh", out var hi) && hi != 0;
        static string ExtendedFields(IReadOnlyDictionary<string, double> data, string prefix, string family)
        {
            var parts = new List<string>();
            foreach (var suffix in new[] { "Status", "Err", "ErrHigh" })
                if (data.TryGetValue(prefix + family + suffix, out var raw))
                    parts.Add($"{suffix}={raw:0}");
            return parts.Count == 0 ? "N/A" : string.Join("/", parts);
        }

        var wheelFresh = Fresh(_lastWheelTelemetryAt, now);
        var cuttingFresh = Fresh(_lastCutterSampleAt, now);
        var extendedWheelFresh = Fresh(_lastWheelExtendedTelemetryAt, now);
        var extendedCutterFresh = Fresh(_lastCutterExtendedTelemetryAt, now);
        var activeWheelValidation = _lastWheelActiveValidation is { } validation &&
            (now - validation.Time).TotalSeconds is >= -2 and <= 20 ? validation : null;

        void Drive(System.Windows.Shapes.Ellipse dot, System.Windows.Controls.TextBlock text,
            string side, string front, string rear, string prefix)
        {
            var frontSeen = HasAny(_latestWheelValues, front, "WMSpe", "WMCur", "WMTemp") &&
                Fresh(_lastWheelNodeSamples.TryGetValue(front, out var frontAt) ? frontAt : null, now);
            var rearSeen = HasAny(_latestWheelValues, rear, "WMSpe", "WMCur", "WMTemp") &&
                Fresh(_lastWheelNodeSamples.TryGetValue(rear, out var rearAt) ? rearAt : null, now);
            var evidence = $"LIVE 130/24 {side}: {front}={(frontSeen ? "RX" : "NO DATA")}, " +
                           $"{rear}={(rearSeen ? "RX" : "NO DATA")}; нулевые обороты без команды штатны.";
            if (_nativeWheelSelfCheckFault)
                SetConnectionInfo(dot, text, "ВНИМАНИЕ", "WarnBrush",
                    evidence + " Native selfCheckStatus=26: общая неисправность группы колёс; конкретная сторона не установлена.");
            else if (extendedWheelFresh && ExtendedError(_latestWheelValues, prefix, "WM"))
                SetConnectionInfo(dot, text, "ERR RAW", "WarnBrush",
                    evidence + " Реальный ответ 134/4: " + ExtendedFields(_latestWheelValues, prefix, "WM") +
                    "; семантика Status не подтверждена.");
            else if (activeWheelValidation is { } active)
            {
                var frontPass = active.Moving.TryGetValue(front, out var fp) && fp;
                var rearPass = active.Moving.TryGetValue(rear, out var rp) && rp;
                SetConnectionCheck(dot, text, frontPass && rearPass,
                    evidence + $" ACTIVE wheelSet: {front.ToUpperInvariant()}={(frontPass ? "MOVE" : "NO MOVE")}, " +
                    $"{rear.ToUpperInvariant()}={(rearPass ? "MOVE" : "NO MOVE")}. " +
                    "PASS здесь означает подтверждённый отклик обоих моторов этой стороны.");
            }
            else if (wheelFresh && frontSeen && rearSeen)
                SetConnectionInfo(dot, text, "RX", "MutedBrush",
                    evidence + " Плата драйвера передаёт оба канала. Это НЕ подтверждает физическое подключение моторов. " +
                    "PDT_INFO 4 и наличие wheelShow больше не дают PASS.");
            else
                SetConnectionCheck(dot, text, null, evidence + " Нет свежего подтверждённого ответа обоих каналов.");
        }
        Drive(CheckLeftMotorDot, CheckLeftMotorText, "LF/LB", "lf", "lb", "l");
        Drive(CheckRightMotorDot, CheckRightMotorText, "RF/RB", "rf", "rb", "r");

        string WheelDriverStateForDisplay(string wheel) => wheel.ToLowerInvariant() switch
        {
            "lf" => _pdtDriverFields.GetValueOrDefault("fl_wheel_motor_state") ?? "—",
            "rf" => _pdtDriverFields.GetValueOrDefault("fr_wheel_motor_state") ?? "—",
            "lb" => _pdtDriverFields.GetValueOrDefault("bl_wheel_motor_state") ?? "—",
            "rb" => _pdtDriverFields.GetValueOrDefault("br_wheel_motor_state") ?? "—",
            _ => "—"
        };

        void WheelNode(System.Windows.Shapes.Ellipse dot, System.Windows.Controls.TextBlock text,
            string wheel, string controller)
        {
            var valuesAvailable = HasAny(_latestWheelValues, wheel, "WMSpe", "WMCur", "WMTemp");
            var sampleAt = _lastWheelNodeSamples.TryGetValue(wheel, out var last) ? last : (DateTimeOffset?)null;
            var fresh = Fresh(sampleAt, now) && wheelFresh;
            var detail = $"LIVE 130/24: {wheel.ToUpperInvariant()} · " +
                (sampleAt is null ? "нет данных" : $"пакет {sampleAt:HH:mm:ss}, возраст {(now - sampleAt.Value).TotalSeconds:0} с") +
                ". Скорость 0 при отсутствии команды — нормальное состояние. ";
            if (_nativeWheelSelfCheckFault)
                SetConnectionInfo(dot, text, "ВНИМАНИЕ", "WarnBrush",
                    detail + "Native selfCheckStatus 26 относится ко ВСЕЙ группе колёс; данное колесо не идентифицировано как неисправное.");
            else if (extendedWheelFresh && ExtendedError(_latestWheelValues, controller, "WM"))
                SetConnectionInfo(dot, text, "ERR RAW", "WarnBrush",
                    detail + $"Контроллер стороны {controller}: " +
                    ExtendedFields(_latestWheelValues, controller, "WM") +
                    " (полученный 134/4, ошибка относится к стороне, не к конкретному колесу).");
            else if (activeWheelValidation is { } active &&
                     active.Moving.TryGetValue(wheel, out var moving))
            {
                active.Speeds.TryGetValue(wheel, out var speed);
                active.PhaseCurrents.TryGetValue(wheel, out var phase);
                SetConnectionCheck(dot, text, moving,
                    detail + $" ACTIVE wheelSet: speed={speed:0.000}, phase={phase:0.000} RAW. " +
                    (moving
                        ? "Получен измеренный отклик движения этого колеса."
                        : "Команда подана, но движение этого колеса не подтверждено."));
            }
            else if (fresh && valuesAvailable)
                SetConnectionInfo(dot, text, "RX", "MutedBrush",
                    detail + "Канал телеметрии отвечает, но мотор может быть физически отключён. " +
                    $"PDT_INFO 4 state={WheelDriverStateForDisplay(wheel)} RAW не используется как признак подключения.");
            else
                SetConnectionCheck(dot, text, null,
                    detail + $"PDT_INFO 4 state={WheelDriverStateForDisplay(wheel)} RAW. NO DATA/STALE.");
        }
        WheelNode(CheckLfWheelDot, CheckLfWheelText, "lf", "l");
        WheelNode(CheckLbWheelDot, CheckLbWheelText, "lb", "l");
        WheelNode(CheckRfWheelDot, CheckRfWheelText, "rf", "r");
        WheelNode(CheckRbWheelDot, CheckRbWheelText, "rb", "r");

        void Cutter(System.Windows.Shapes.Ellipse dot, System.Windows.Controls.TextBlock text, string prefix)
        {
            var seen = HasAny(_latestCuttingValues, prefix, "KMSpe", "KMCur", "KMPhaseCur") &&
                Fresh(_lastCutterNodeSamples.TryGetValue(prefix, out var cutterAt) ? cutterAt : null, now);
            var evidence = $"LIVE 130/25 {(prefix == "l" ? "левый" : "правый")} нож: " +
                           "RPM/PhaseCurrent подтверждают телеметрию, но не работоспособность под нагрузкой.";
            if (_nativeCutterSelfCheckFault)
                SetConnectionInfo(dot, text, "ВНИМАНИЕ", "WarnBrush",
                    evidence + " Native selfCheckStatus=27: общая ошибка режущих моторов; конкретный мотор не указан.");
            else if (extendedCutterFresh && ExtendedError(_latestCuttingValues, prefix, "KM"))
                SetConnectionInfo(dot, text, "ERR RAW", "WarnBrush",
                    evidence + " Реальный ответ 134/4: " + ExtendedFields(_latestCuttingValues, prefix, "KM") +
                    "; RAW, значение Status не интерпретировано.");
            else if (cuttingFresh && seen)
                SetConnectionInfo(dot, text, "RX", "MutedBrush",
                    evidence + " RX подтверждает телеметрию контроллера, но не физическое подключение/вращение ножа. " +
                    "Функциональный PASS возможен только во время активного knifeSet-теста.");
            else
                SetConnectionCheck(dot, text, null, evidence + " NO DATA/STALE.");
        }
        Cutter(CheckLeftCutterDot, CheckLeftCutterText, "l");
        Cutter(CheckRightCutterDot, CheckRightCutterText, "r");

        var native = _nativeWheelSelfCheckFault || _nativeCutterSelfCheckFault
            ? $"Native self-check: {(_nativeWheelSelfCheckFault ? "WHEEL 26 " : "")}{(_nativeCutterSelfCheckFault ? "CUTTER 27" : "")}; " +
              $"последний сигнал {_lastNativeMotorSelfCheckAt:HH:mm:ss}."
            : "Native self-check: активные моторные коды 26/27 не зарегистрированы.";
        var extended = extendedWheelFresh || extendedCutterFresh
            ? "134/4 actual RX, RAW: " +
              (extendedWheelFresh
                  ? $"drive L [{ExtendedFields(_latestWheelValues, "l", "WM")}] / R [{ExtendedFields(_latestWheelValues, "r", "WM")}]. "
                  : "") +
              (extendedCutterFresh
                  ? $"cutters L [{ExtendedFields(_latestCuttingValues, "l", "KM")}] / R [{ExtendedFields(_latestCuttingValues, "r", "KM")}]."
                  : "")
            : "134/4 extended motor status: NO DATA (BLE getter не подтверждён).";
        MotorSelfCheckSummaryText.Text =
            $"{native}\n{extended}\nПассивно: RX = отвечает контроллер. " +
            "PASS/FAIL для колёс выдаётся только после активного wheelSet с отдельной проверкой LF/RF/LB/RB. " +
            "PDT_INFO 4 state=1 НЕ означает, что мотор физически подключён.";
        MotorSelfCheckSummaryText.Foreground = (MediaBrush)FindResource(
            _nativeWheelSelfCheckFault || _nativeCutterSelfCheckFault ? "ErrorBrush" : "MutedBrush");
    }

    public void ApplyWheelMotorValidation(WheelMotorValidationSnapshot validation)
    {
        if (!Dispatcher.CheckAccess())
        {
            _ = Dispatcher.BeginInvoke(new Action(() => ApplyWheelMotorValidation(validation)));
            return;
        }
        _lastWheelActiveValidation = validation;
        RefreshMotorSelfChecks(validation.Time);
    }

    private void RenderGuidedDiagnosticValues(System.Windows.Controls.TextBlock target,
        GuidedDiagnosticResult result)
    {
        target.Inlines.Clear();
        target.Inlines.Add(new System.Windows.Documents.Run(result.Summary));
        foreach (var item in result.Values)
        {
            target.Inlines.Add(new System.Windows.Documents.LineBreak());
            var brush = (MediaBrush)FindResource("TextBrush");
            var numeric = double.TryParse(FirstNumericText(item.Value), NumberStyles.Float,
                CultureInfo.InvariantCulture, out var parsed) ? parsed : (double?)null;
            if (item.Key.Contains("temp", StringComparison.OrdinalIgnoreCase) ||
                item.Key.Contains("Core", StringComparison.OrdinalIgnoreCase))
                brush = TemperatureBrush(numeric);
            else if (result.Kind == GuidedDiagnosticKind.GnssAgc && numeric is not null)
            {
                const double limit = 70d;
                brush = (MediaBrush)FindResource(numeric <= limit ? "AccentBrush" : "ErrorBrush");
            }
            else if (item.Value.Contains("FAIL", StringComparison.OrdinalIgnoreCase) ||
                     item.Value.Contains("ERROR", StringComparison.OrdinalIgnoreCase))
                brush = (MediaBrush)FindResource("ErrorBrush");
            else if (item.Value.Contains("PASS", StringComparison.OrdinalIgnoreCase) ||
                     item.Value.Equals("OK", StringComparison.OrdinalIgnoreCase))
                brush = (MediaBrush)FindResource("AccentBrush");
            target.Inlines.Add(new System.Windows.Documents.Run($"{item.Key}: {item.Value}")
                { Foreground = brush });
        }
    }

    private static string FirstNumericText(string text) =>
        System.Text.RegularExpressions.Regex.Match(text, @"[-+]?\d+(?:\.\d+)?").Value;

    private static double? ParseDiagnosticNumber(IReadOnlyDictionary<string, string> values, string key) =>
        values.TryGetValue(key, out var text) && double.TryParse(text, NumberStyles.Float,
            CultureInfo.InvariantCulture, out var value) ? value : null;

    private static string AgcBrushKey(double? value, double greenLimit) =>
        value is null ? "MutedBrush" : value <= greenLimit ? "AccentBrush" : value <= 100 ? "WarnBrush" : "ErrorBrush";

    private void SetAgcBar(TelemetryProgressBar bar, double? value, double greenLimit)
    {
        // Service-app thresholds: L1 <=70 green, L2 <=80 green, L5 <=70 green; >100 always red.
        // Keep the bar scale visible beyond 100 instead of clipping at the green threshold.
        bar.Maximum = Math.Max(110, value ?? 0);
        bar.Value = Math.Clamp(value ?? 0, 0, bar.Maximum);
        bar.Fill = (MediaBrush)FindResource(AgcBrushKey(value, greenLimit));
        bar.ToolTip = value is null ? "Нет данных" : $"{value:0.0} · зелёный ≤ {greenLimit:0} · жёлтый {greenLimit + 1:0}–100 · красный >100";
    }

    private void SetThresholdDot(System.Windows.Shapes.Ellipse dot, double? value, double greenLimit)
    {
        dot.Fill = (MediaBrush)FindResource(AgcBrushKey(value, greenLimit));
    }

    private void SetAgcValueLabel(System.Windows.Controls.TextBlock target, string band,
        double? value, double greenLimit)
    {
        target.Text = $"{band} {FormatAgc(value)}";
        target.Foreground = (MediaBrush)FindResource(AgcBrushKey(value, greenLimit));
        target.ToolTip = $"Зелёный ≤ {greenLimit:0}; жёлтый {greenLimit + 1:0}–100; красный >100";
    }

    private void SetSignalDot(System.Windows.Shapes.Ellipse dot, string brushKey) =>
        dot.Fill = (MediaBrush)FindResource(brushKey);

    private void SetAgcMonitorIndicator(System.Windows.Shapes.Ellipse dot, System.Windows.Controls.TextBlock text,
        double? value, double normalLimit)
    {
        var key = AgcBrushKey(value, normalLimit);
        var brush = (MediaBrush)FindResource(key);
        dot.Fill = brush; text.Foreground = brush;
        text.Text = value is null ? "НЕТ ДАННЫХ" : value.Value.ToString("0", CultureInfo.InvariantCulture);
    }

    private void SetSatelliteIndicator(System.Windows.Shapes.Ellipse dot, System.Windows.Controls.TextBlock text, int? value)
    {
        var key = value is null ? "MutedBrush" : value < 10 ? "ErrorBrush" : value <= 20 ? "WarnBrush" : "AccentBrush";
        var brush = (MediaBrush)FindResource(key);
        dot.Fill = brush; text.Foreground = brush; text.Text = value?.ToString(CultureInfo.InvariantCulture) ?? "НЕТ ДАННЫХ";
    }

    public void ApplyLoraClientNumber(string? number, string source)
    {
        var normalized = string.IsNullOrWhiteSpace(number) ? null : number.Trim();
        if (normalized is null) return;
        _liveLoraClientNumber = normalized;
        _liveLoraSource = source;
        ClientLoraNumberBox.Text = normalized;
        _positioningSettings.LastClientLoraByRobot[_robotIdentity.StableKey] = normalized;
        _positioningSettingsStore.Save(_positioningSettings);
        PositioningLoraText.Text = normalized;
        PositioningLoraText.Foreground = (MediaBrush)FindResource("TextBrush");
        SetSignalDot(PositioningLoraDot, "MutedBrush");
        PositioningLoraText.ToolTip = "Конфигурационный номер LoRa. Сам по себе не подтверждает активную RTK-связь.";
        MonitorLoraText.Text = normalized;
        MonitorLoraText.Foreground = (MediaBrush)FindResource("TextBrush");
        SetStatusBadge(MonitorLoraText, "MutedBrush");
        SetSignalDot(MonitorLoraDot, "MutedBrush");
        MonitorLoraText.ToolTip = PositioningLoraText.ToolTip;
        SetConnectionCheck(CheckLoraDot, CheckLoraText, null);
    }

    public void ApplyGuidedDiagnosticFailure(GuidedDiagnosticKind kind, string message)
    {
        if (kind == GuidedDiagnosticKind.GnssAgc && _lastAgcUpdatedAt is not null)
        {
            SetGuidedDiagnosticState(kind, "ПОВТОР ОПРОСА",
                $"Новый ответ ещё не получен; последний успешный замер {_lastAgcUpdatedAt:HH:mm:ss}. {message}",
                "WarnBrush");
            return;
        }
        SetGuidedDiagnosticState(kind, "НЕТ ОТВЕТА", message, "ErrorBrush");
    }

    private void SetGuidedDiagnosticState(GuidedDiagnosticKind kind, string status, string details,
        string brushKey)
    {
        var (statusText, detailsText) = kind switch
        {
            GuidedDiagnosticKind.Communication => (CommunicationDiagnosticStatusText, CommunicationDiagnosticText),
            GuidedDiagnosticKind.Imu => (ImuDiagnosticStatusText, ImuDiagnosticText),
            GuidedDiagnosticKind.GnssAgc => (GnssAgcDiagnosticStatusText, GnssAgcDiagnosticText),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        statusText.Text = status;
        statusText.Foreground = (MediaBrush)FindResource(brushKey);
        detailsText.Text = details;
        detailsText.Foreground = (MediaBrush)FindResource("TextBrush");
    }

    private void ConfigureRealtimeCharts()
    {
        static RealtimeSeriesDefinition Series(string key, string label, string color,
            string? unit = null, bool rightAxis = false,
            ChartSeriesRenderMode renderMode = ChartSeriesRenderMode.Line, bool isState = false,
            string? scaleGroup = null, double? scaleMinimum = null, double? scaleMaximum = null,
            double? criticalBelow = null, double? criticalAbove = null,
            string? criticalSource = null, double? normalState = null,
            bool highlightUnexpectedZero = false, double? activeThreshold = null,
            double? zeroThreshold = null, bool plotAbsoluteValue = false,
            string? trackLabel = null, double? gapOverrideSeconds = null,
            bool excludeFromTimeRange = false) =>
            new(key, label, (MediaColor)MediaColorConverter.ConvertFromString(color), unit, rightAxis,
                renderMode, isState, scaleGroup, scaleMinimum, scaleMaximum, criticalBelow, criticalAbove,
                null, criticalSource, normalState, highlightUnexpectedZero, activeThreshold, zeroThreshold,
                plotAbsoluteValue, trackLabel, gapOverrideSeconds, excludeFromTimeRange);

        foreach (var chart in NamedControls<RealtimeChart>())
        {
            chart.WindowSeconds = 180;
            chart.TimeTickMinutes = 1;
            chart.TimeTickSeconds = 60;
            chart.PreferredTimeLabelMinutes = 5;
            chart.PreferredTimeLabelSeconds = 300;
            chart.AdaptiveTimeLabels = true;
            chart.ShowPointValueLabels = true;
            chart.ShowLatestValueLabels = true;
            chart.BreakLineAfterSeconds = 15;
            chart.PreferredStandardHeight = 410;
            chart.PreferredTrackHeight = 185;
        }

        ComplexPowerChart.MultiTrackMode = true;
        ComplexPowerChart.ShowStatistics = false;
        ComplexPowerChart.ShowHiddenSeriesInLegend = false;
        ComplexPowerChart.Configure(
            Series("voltage", "Напряжение батареи", "#45D49D", "V", scaleGroup: "battery-voltage", scaleMinimum: 18, scaleMaximum: 26),
            Series("current", "Ток BMS", "#5CA9FF", "A", scaleGroup: "battery-current"),
            Series("power", "Мощность со знаком", "#E879F9", "W", scaleGroup: "battery-power"),
            Series("soc", "SOC", "#FFB648", "%", scaleGroup: "battery-soc", scaleMinimum: 0, scaleMaximum: 100),
            Series("battery_temperature", "Температура батареи", "#B4F06A", "°C", scaleGroup: "temperature", scaleMinimum: 0, scaleMaximum: 50),
            Series("station_temperature", "Температура станции", "#FF6B77", "°C", scaleGroup: "temperature", scaleMinimum: 0, scaleMaximum: 50));
        ComplexMotorChart.MultiTrackMode = true;
        ComplexMotorChart.ShowStatistics = false;
        ComplexMotorChart.ShowHiddenSeriesInLegend = false;
        ComplexMotorChart.Configure(
            Series("wheel_lf", "Колесо LF · ток", "#45D49D", "A оценка", scaleGroup: "wheel-current"),
            Series("wheel_rf", "Колесо RF · ток", "#5CA9FF", "A оценка", scaleGroup: "wheel-current"),
            Series("wheel_lb", "Колесо LR · ток", "#FFB648", "A оценка", scaleGroup: "wheel-current"),
            Series("wheel_rb", "Колесо RR · ток", "#E879F9", "A оценка", scaleGroup: "wheel-current"),
            Series("cutter_left", "Нож L · ток", "#B4F06A", "A оценка", scaleGroup: "cutter-current"),
            Series("cutter_right", "Нож R · ток", "#FF6B77", "A оценка", scaleGroup: "cutter-current"),
            Series("lift", "Подъём · ток", "#7DD3FC", "A оценка", scaleGroup: "lift-current"),
            Series("wheel_lf_speed", "Колесо LF · скорость", "#8BE0BB", "м/с", scaleGroup: "wheel-speed"),
            Series("wheel_rf_speed", "Колесо RF · скорость", "#8DC8FF", "м/с", scaleGroup: "wheel-speed"),
            Series("wheel_lb_speed", "Колесо LR · скорость", "#FFD486", "м/с", scaleGroup: "wheel-speed"),
            Series("wheel_rb_speed", "Колесо RR · скорость", "#F1B0FF", "м/с", scaleGroup: "wheel-speed"),
            Series("cutter_left_rpm", "Нож L · обороты", "#B4F06A", "rpm", scaleGroup: "cutter-rpm", scaleMinimum: 0, scaleMaximum: 3000, plotAbsoluteValue: true),
            Series("cutter_right_rpm", "Нож R · обороты", "#FF6B77", "rpm", scaleGroup: "cutter-rpm", scaleMinimum: 0, scaleMaximum: 3000, plotAbsoluteValue: true),
            Series("lift_height", "Высота ножей", "#7DD3FC", "мм", scaleGroup: "lift-height", scaleMinimum: 25, scaleMaximum: 70),
            Series("rtk_status", "RTK", "#45D49D", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "position-state"),
            Series("vio_status", "VIO", "#E879F9", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "position-state"),
            Series("gnss_r", "R", "#5CA9FF", "sat", scaleGroup: "satellites", scaleMinimum: 0),
            Series("gnss_bl1", "BL1", "#45D49D", "sat", scaleGroup: "satellites", scaleMinimum: 0),
            Series("gnss_bl2", "BL2", "#FFB648", "sat", scaleGroup: "satellites", scaleMinimum: 0),
            Series("gnss_cl1", "CL1", "#E879F9", "sat", scaleGroup: "satellites", scaleMinimum: 0),
            Series("gnss_cl2", "CL2", "#7DD3FC", "sat", scaleGroup: "satellites", scaleMinimum: 0));

        StressPowerChart.CursorGroup = "stress-test";
        StressPowerChart.MultiTrackMode = true;
        StressPowerChart.ShowStatistics = false;
        StressPowerChart.ShowHiddenSeriesInLegend = false;
        StressPowerChart.LegendAtBottom = true;
        StressPowerChart.Configure(
            Series("voltage", "Battery Voltage", "#45D49D", "V", scaleGroup: "stress-voltage", scaleMinimum: 18, scaleMaximum: 26, trackLabel: "POWER"),
            Series("current", "Battery Current", "#5CA9FF", "A", scaleGroup: "stress-current", trackLabel: "POWER"),
            Series("power", "Power", "#E879F9", "W", scaleGroup: "stress-power", trackLabel: "POWER"),
            Series("soc", "SOC", "#FFB648", "%", scaleGroup: "stress-soc", scaleMinimum: 0, scaleMaximum: 100, trackLabel: "SOC"),
            Series("battery_temperature", "Battery temp", "#B4F06A", "°C", scaleGroup: "stress-battery-temp", scaleMinimum: 0, scaleMaximum: 70, trackLabel: "TEMPERATURE"),
            Series("bq_temperature", "BQ temp", "#7DD3FC", "°C", scaleGroup: "stress-battery-temp", scaleMinimum: 0, scaleMaximum: 90, trackLabel: "TEMPERATURE"),
            Series("mos_temperature", "MOS temp", "#FF6B77", "°C", scaleGroup: "stress-battery-temp", scaleMinimum: 0, scaleMaximum: 100, trackLabel: "TEMPERATURE"),
            Series("cellvoltage_0", "Cell 1", "#45D49D", "V", scaleGroup: "stress-cells", scaleMinimum: 2.5, scaleMaximum: 4.4, trackLabel: "CELLS"),
            Series("cellvoltage_1", "Cell 2", "#5CA9FF", "V", scaleGroup: "stress-cells", scaleMinimum: 2.5, scaleMaximum: 4.4, trackLabel: "CELLS"),
            Series("cellvoltage_2", "Cell 3", "#FFB648", "V", scaleGroup: "stress-cells", scaleMinimum: 2.5, scaleMaximum: 4.4, trackLabel: "CELLS"),
            Series("cellvoltage_3", "Cell 4", "#E879F9", "V", scaleGroup: "stress-cells", scaleMinimum: 2.5, scaleMaximum: 4.4, trackLabel: "CELLS"),
            Series("cellvoltage_4", "Cell 5", "#7DD3FC", "V", scaleGroup: "stress-cells", scaleMinimum: 2.5, scaleMaximum: 4.4, trackLabel: "CELLS"),
            Series("cellvoltage_5", "Cell 6", "#B4F06A", "V", scaleGroup: "stress-cells", scaleMinimum: 2.5, scaleMaximum: 4.4, trackLabel: "CELLS"),
            Series("charger_voltage", "Charger→IC V", "#7DD3FC", "V", scaleGroup: "stress-charger-voltage", trackLabel: "CHARGER"),
            Series("charger_current", "Charger→IC I", "#38BDF8", "A", scaleGroup: "stress-charger-current", trackLabel: "CHARGER"),
            Series("ic_battery_voltage", "IC→Battery V", "#B4F06A", "V", scaleGroup: "stress-charger-voltage", trackLabel: "CHARGER"),
            Series("ic_battery_current", "IC→Battery I", "#F59E0B", "A", scaleGroup: "stress-charger-current", trackLabel: "CHARGER"),
            Series("ic_temperature", "IC temperature", "#F472B6", "°C", scaleGroup: "stress-charger-temp", scaleMinimum: 0, scaleMaximum: 100, trackLabel: "CHARGER"),
            Series("station_temperature", "Station temperature", "#E879F9", "°C", scaleGroup: "stress-charger-temp", scaleMinimum: 0, scaleMaximum: 100, trackLabel: "CHARGER"));
        StressWheelChart.CursorGroup = "stress-test";
        StressWheelChart.MultiTrackMode = true;
        StressWheelChart.ShowStatistics = false;
        StressWheelChart.ShowHiddenSeriesInLegend = false;
        StressWheelChart.LegendAtBottom = true;
        StressWheelChart.Configure(
            Series("wheel_command", "Command", "#FFB648", "%", scaleGroup: "stress-wheel-command", scaleMinimum: -100, scaleMaximum: 100, trackLabel: "COMMAND"),
            Series("lfWMSpe", "LF speed", "#45D49D", "м/с", scaleGroup: "stress-wheel-speed", trackLabel: "SPEED"),
            Series("rfWMSpe", "RF speed", "#5CA9FF", "м/с", scaleGroup: "stress-wheel-speed", trackLabel: "SPEED"),
            Series("lbWMSpe", "LR speed", "#FFB648", "м/с", scaleGroup: "stress-wheel-speed", trackLabel: "SPEED"),
            Series("rbWMSpe", "RR speed", "#E879F9", "м/с", scaleGroup: "stress-wheel-speed", trackLabel: "SPEED"),
            Series("WAng", "Angular drift", "#7DD3FC", "rad/s", scaleGroup: "stress-wheel-angular", trackLabel: "DRIVE BALANCE"),
            Series("WAngDeg", "Angular drift", "#B4F06A", "°/s", scaleGroup: "stress-wheel-angular-deg", trackLabel: "DRIVE BALANCE"),
            Series("lfWMDir", "LF direction", "#45D49D", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "stress-wheel-direction", scaleMinimum: -1, scaleMaximum: 1, trackLabel: "DIRECTION"),
            Series("rfWMDir", "RF direction", "#5CA9FF", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "stress-wheel-direction", scaleMinimum: -1, scaleMaximum: 1, trackLabel: "DIRECTION"),
            Series("lbWMDir", "LR direction", "#FFB648", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "stress-wheel-direction", scaleMinimum: -1, scaleMaximum: 1, trackLabel: "DIRECTION"),
            Series("rbWMDir", "RR direction", "#E879F9", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "stress-wheel-direction", scaleMinimum: -1, scaleMaximum: 1, trackLabel: "DIRECTION"),
            Series("lfWMCur", "LF MotorPhaseCurrent", "#45D49D", "RAW", scaleGroup: "stress-wheel-current", trackLabel: "PHASE CURRENT"),
            Series("rfWMCur", "RF MotorPhaseCurrent", "#5CA9FF", "RAW", scaleGroup: "stress-wheel-current", trackLabel: "PHASE CURRENT"),
            Series("lbWMCur", "LR MotorPhaseCurrent", "#FFB648", "RAW", scaleGroup: "stress-wheel-current", trackLabel: "PHASE CURRENT"),
            Series("rbWMCur", "RR MotorPhaseCurrent", "#E879F9", "RAW", scaleGroup: "stress-wheel-current", trackLabel: "PHASE CURRENT"),
            Series("lfWMPhaseCur", "LF phase current", "#99F6E4", "RAW", scaleGroup: "stress-wheel-phase-current", trackLabel: "PHASE CURRENT"),
            Series("rfWMPhaseCur", "RF phase current", "#BAE6FD", "RAW", scaleGroup: "stress-wheel-phase-current", trackLabel: "PHASE CURRENT"),
            Series("lbWMPhaseCur", "LR phase current", "#FDE68A", "RAW", scaleGroup: "stress-wheel-phase-current", trackLabel: "PHASE CURRENT"),
            Series("rbWMPhaseCur", "RR phase current", "#F5D0FE", "RAW", scaleGroup: "stress-wheel-phase-current", trackLabel: "PHASE CURRENT"),
            Series("lWMExtCur", "Ток · левая сторона", "#14B8A6", "A", scaleGroup: "stress-drive-current", trackLabel: "ТОК"),
            Series("rWMExtCur", "Ток · правая сторона", "#0EA5E9", "A", scaleGroup: "stress-drive-current", trackLabel: "ТОК"),
            Series("lWMExtRpm", "Drive L RPM", "#8BE0BB", "rpm", scaleGroup: "stress-drive-rpm", trackLabel: "DRIVE RPM"),
            Series("rWMExtRpm", "Drive R RPM", "#8DC8FF", "rpm", scaleGroup: "stress-drive-rpm", trackLabel: "DRIVE RPM"),
            Series("lWMTargetRpm", "Drive L target", "#B4F06A", "rpm", scaleGroup: "stress-drive-rpm", trackLabel: "DRIVE RPM"),
            Series("rWMTargetRpm", "Drive R target", "#E879F9", "rpm", scaleGroup: "stress-drive-rpm", trackLabel: "DRIVE RPM"),
            Series("lWMVoltage", "Drive L voltage", "#7DD3FC", "V", scaleGroup: "stress-drive-voltage", trackLabel: "DRIVE ELECTRICAL"),
            Series("rWMVoltage", "Drive R voltage", "#FF6B77", "V", scaleGroup: "stress-drive-voltage", trackLabel: "DRIVE ELECTRICAL"),
            Series("lWMPower", "Drive L power", "#F472B6", "W", scaleGroup: "stress-drive-power", trackLabel: "DRIVE ELECTRICAL"),
            Series("rWMPower", "Drive R power", "#FB7185", "W", scaleGroup: "stress-drive-power", trackLabel: "DRIVE ELECTRICAL"),
            Series("lWMExtTemp", "Drive L motor T", "#39C6B3", "°C", scaleGroup: "stress-drive-temp", trackLabel: "DRIVE TEMPERATURE"),
            Series("rWMExtTemp", "Drive R motor T", "#378FE6", "°C", scaleGroup: "stress-drive-temp", trackLabel: "DRIVE TEMPERATURE"),
            Series("lWMMosTemp", "Drive L MOS T", "#D89528", "°C", scaleGroup: "stress-drive-temp", trackLabel: "DRIVE TEMPERATURE"),
            Series("rWMMosTemp", "Drive R MOS T", "#B462CA", "°C", scaleGroup: "stress-drive-temp", trackLabel: "DRIVE TEMPERATURE"),
            Series("lWMStatus", "Drive L status", "#8294AA", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "stress-drive-state", trackLabel: "DRIVE STATE"),
            Series("rWMStatus", "Drive R status", "#94A3B8", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "stress-drive-state", trackLabel: "DRIVE STATE"),
            Series("lWMErr", "Drive L error", "#FF6B77", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "stress-drive-error", trackLabel: "DRIVE ERROR"),
            Series("rWMErr", "Drive R error", "#FB7185", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "stress-drive-error", trackLabel: "DRIVE ERROR"),
            Series("lWMErrHigh", "Drive L error high", "#E879F9", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "stress-drive-error", trackLabel: "DRIVE ERROR"),
            Series("rWMErrHigh", "Drive R error high", "#D946EF", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "stress-drive-error", trackLabel: "DRIVE ERROR"),
            Series("lfWMEstCur", "LF current · estimate", "#8BE0BB", "A est.", scaleGroup: "stress-wheel-est-current", trackLabel: "CURRENT EST."),
            Series("rfWMEstCur", "RF current · estimate", "#8DC8FF", "A est.", scaleGroup: "stress-wheel-est-current", trackLabel: "CURRENT EST."),
            Series("lbWMEstCur", "LR current · estimate", "#FFD486", "A est.", scaleGroup: "stress-wheel-est-current", trackLabel: "CURRENT EST."),
            Series("rbWMEstCur", "RR current · estimate", "#F1B0FF", "A est.", scaleGroup: "stress-wheel-est-current", trackLabel: "CURRENT EST."),
            Series("lfWMTemp", "LF temp", "#39C6B3", "°C", scaleGroup: "stress-wheel-temp", scaleMinimum: 0, scaleMaximum: 70, trackLabel: "TEMPERATURE"),
            Series("rfWMTemp", "RF temp", "#378FE6", "°C", scaleGroup: "stress-wheel-temp", scaleMinimum: 0, scaleMaximum: 70, trackLabel: "TEMPERATURE"),
            Series("lbWMTemp", "LR temp", "#D89528", "°C", scaleGroup: "stress-wheel-temp", scaleMinimum: 0, scaleMaximum: 70, trackLabel: "TEMPERATURE"),
            Series("rbWMTemp", "RR temp", "#B462CA", "°C", scaleGroup: "stress-wheel-temp", scaleMinimum: 0, scaleMaximum: 70, trackLabel: "TEMPERATURE"));
        StressCuttingChart.CursorGroup = "stress-test";
        StressCuttingChart.MultiTrackMode = true;
        StressCuttingChart.ShowStatistics = false;
        StressCuttingChart.ShowHiddenSeriesInLegend = false;
        StressCuttingChart.LegendAtBottom = true;
        StressCuttingChart.Configure(
            Series("cutting_command", "Command", "#FFB648", "%", scaleGroup: "stress-cutter-command", scaleMinimum: 0, scaleMaximum: 100, trackLabel: "COMMAND"),
            Series("lKMSpe", "Left RPM", "#45D49D", "rpm", scaleGroup: "stress-cutter-rpm", scaleMinimum: 0, scaleMaximum: 3000, plotAbsoluteValue: true, trackLabel: "RPM"),
            Series("rKMSpe", "Right RPM", "#5CA9FF", "rpm", scaleGroup: "stress-cutter-rpm", scaleMinimum: 0, scaleMaximum: 3000, plotAbsoluteValue: true, trackLabel: "RPM"),
            Series("lKMCur", "Left MotorPhaseCurrent", "#45D49D", "RAW", scaleGroup: "stress-cutter-current", trackLabel: "PHASE CURRENT"),
            Series("rKMCur", "Right MotorPhaseCurrent", "#5CA9FF", "RAW", scaleGroup: "stress-cutter-current", trackLabel: "PHASE CURRENT"),
            Series("lKMExtCur", "Ток · левый нож", "#14B8A6", "A", scaleGroup: "stress-cutter-current", trackLabel: "ТОК"),
            Series("rKMExtCur", "Ток · правый нож", "#0EA5E9", "A", scaleGroup: "stress-cutter-current", trackLabel: "ТОК"),
            Series("lKMPhaseCur", "Left phase current", "#99F6E4", "RAW", scaleGroup: "stress-cutter-phase-current", trackLabel: "PHASE CURRENT"),
            Series("rKMPhaseCur", "Right phase current", "#BAE6FD", "RAW", scaleGroup: "stress-cutter-phase-current", trackLabel: "PHASE CURRENT"),
            Series("lKMTargetSpe", "Left target RPM", "#B4F06A", "rpm", scaleGroup: "stress-cutter-target-rpm", trackLabel: "TARGET RPM"),
            Series("rKMTargetSpe", "Right target RPM", "#E879F9", "rpm", scaleGroup: "stress-cutter-target-rpm", trackLabel: "TARGET RPM"),
            Series("lKMVoltage", "Left voltage", "#7DD3FC", "V", scaleGroup: "stress-cutter-voltage", trackLabel: "ELECTRICAL"),
            Series("rKMVoltage", "Right voltage", "#FF6B77", "V", scaleGroup: "stress-cutter-voltage", trackLabel: "ELECTRICAL"),
            Series("lKMPower", "Left power", "#F472B6", "W", scaleGroup: "stress-cutter-power", trackLabel: "ELECTRICAL"),
            Series("rKMPower", "Right power", "#FB7185", "W", scaleGroup: "stress-cutter-power", trackLabel: "ELECTRICAL"),
            Series("lKMMosTemp", "Left MOS temp", "#D89528", "°C", scaleGroup: "stress-cutter-temp", trackLabel: "TEMPERATURE"),
            Series("rKMMosTemp", "Right MOS temp", "#B462CA", "°C", scaleGroup: "stress-cutter-temp", trackLabel: "TEMPERATURE"),
            Series("lKMStatus", "Left status", "#8294AA", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "stress-cutter-state", trackLabel: "STATE"),
            Series("rKMStatus", "Right status", "#94A3B8", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "stress-cutter-state", trackLabel: "STATE"),
            Series("lKMErr", "Left error", "#FF6B77", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "stress-cutter-error", trackLabel: "ERROR"),
            Series("rKMErr", "Right error", "#FB7185", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "stress-cutter-error", trackLabel: "ERROR"),
            Series("lKMErrHigh", "Left error high", "#E879F9", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "stress-cutter-error", trackLabel: "ERROR"),
            Series("rKMErrHigh", "Right error high", "#D946EF", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "stress-cutter-error", trackLabel: "ERROR"),
            Series("lKMTemp", "Left temp", "#FFB648", "°C", scaleGroup: "stress-cutter-temp", scaleMinimum: 0, scaleMaximum: 70, trackLabel: "TEMPERATURE"),
            Series("rKMTemp", "Right temp", "#E879F9", "°C", scaleGroup: "stress-cutter-temp", scaleMinimum: 0, scaleMaximum: 70, trackLabel: "TEMPERATURE"));
        foreach (var key in new[] { "lfWMCur", "rfWMCur", "lbWMCur", "rbWMCur", "lfWMEstCur", "rfWMEstCur", "lbWMEstCur", "rbWMEstCur",
                     "lfWMPhaseCur", "rfWMPhaseCur", "lbWMPhaseCur", "rbWMPhaseCur" })
            StressWheelChart.SetSeriesVisible(key, false);
        foreach (var key in new[] { "lKMCur", "rKMCur", "lKMPhaseCur", "rKMPhaseCur" })
            StressCuttingChart.SetSeriesVisible(key, false);
        StressLiftChart.CursorGroup = "stress-test";
        StressLiftChart.MultiTrackMode = true;
        StressLiftChart.ShowStatistics = false;
        StressLiftChart.ShowHiddenSeriesInLegend = false;
        StressLiftChart.LegendAtBottom = true;
        StressLiftChart.Configure(
            Series("lift_target", "Target", "#FFB648", "мм", scaleGroup: "stress-lift-height", scaleMinimum: 25, scaleMaximum: 70, trackLabel: "HEIGHT"),
            Series("height", "Actual", "#45D49D", "мм", scaleGroup: "stress-lift-height", scaleMinimum: 25, scaleMaximum: 70, trackLabel: "HEIGHT"),
            Series("movement_state", "Movement", "#E879F9", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "stress-lift-state", scaleMinimum: -1, scaleMaximum: 1, trackLabel: "STATE"),
            Series("current", "130/43 phase current · RAW", "#5CA9FF", "RAW", scaleGroup: "stress-lift-current", trackLabel: "RAW"),
            Series("extendedCurrent", "Ток · прямой", "#7DD3FC", "A", scaleGroup: "stress-lift-current", trackLabel: "ТОК"),
            Series("liftEstimatedCurrent", "Ток · оценка", "#B4F06A", "A", scaleGroup: "stress-lift-current", trackLabel: "ТОК"),
            Series("liftTemperature", "Temperature", "#FFB648", "°C", scaleGroup: "stress-lift-temp", scaleMinimum: 0, scaleMaximum: 100, trackLabel: "TEMPERATURE"),
            Series("liftMosTemperature", "MOS temperature", "#E879F9", "°C", scaleGroup: "stress-lift-temp", scaleMinimum: 0, scaleMaximum: 100, trackLabel: "TEMPERATURE"),
            Series("liftVoltage", "Voltage", "#38BDF8", "V", scaleGroup: "stress-lift-voltage", trackLabel: "ELECTRICAL"),
            Series("liftRpm", "RPM", "#8BE0BB", "rpm", scaleGroup: "stress-lift-rpm", trackLabel: "RPM"),
            Series("liftTargetRpm", "Target RPM", "#B4F06A", "rpm", scaleGroup: "stress-lift-rpm", trackLabel: "RPM"),
            Series("liftPower", "Power", "#F472B6", "W", scaleGroup: "stress-lift-power", trackLabel: "ELECTRICAL"),
            Series("liftStatus", "Status", "#8294AA", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "stress-lift-state", trackLabel: "STATE"),
            Series("liftError", "Error", "#FF6B77", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "stress-lift-error", trackLabel: "ERROR"),
            Series("liftErrorHigh", "Error high", "#E879F9", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "stress-lift-error", trackLabel: "ERROR"));
        StressLiftChart.SetSeriesVisible("current", false);
        StressElectronicsChart.CursorGroup = "stress-test";
        StressElectronicsChart.MultiTrackMode = true;
        StressElectronicsChart.ShowStatistics = false;
        StressElectronicsChart.ShowHiddenSeriesInLegend = false;
        StressElectronicsChart.LegendAtBottom = true;
        StressElectronicsChart.Configure(
            Series("cpu_temperature", "CPU / X3", "#FFB648", "°C", scaleGroup: "stress-electronics-temp", scaleMinimum: 0, scaleMaximum: 100, trackLabel: "TEMPERATURE"),
            Series("mcu_temperature", "MCU / SoC", "#5CA9FF", "°C", scaleGroup: "stress-electronics-temp", scaleMinimum: 0, scaleMaximum: 100, trackLabel: "TEMPERATURE"),
            Series("imu_temperature", "IMU", "#45D49D", "°C", scaleGroup: "stress-electronics-temp", scaleMinimum: 0, scaleMaximum: 100, trackLabel: "TEMPERATURE"),
            Series("emmc_temperature", "eMMC", "#E879F9", "°C", scaleGroup: "stress-electronics-temp", scaleMinimum: 0, scaleMaximum: 100, trackLabel: "TEMPERATURE"),
            Series("roll", "Roll", "#7DD3FC", "°", scaleGroup: "stress-orientation", scaleMinimum: -180, scaleMaximum: 180, trackLabel: "ORIENTATION"),
            Series("pitch", "Pitch", "#FFB648", "°", scaleGroup: "stress-orientation", scaleMinimum: -180, scaleMaximum: 180, trackLabel: "ORIENTATION"),
            Series("yaw", "Yaw", "#E879F9", "°", scaleGroup: "stress-orientation", scaleMinimum: -180, scaleMaximum: 180, trackLabel: "ORIENTATION"),
            Series("cpu_load", "CPU load", "#FFB648", "%", scaleGroup: "stress-compute", scaleMinimum: 0, scaleMaximum: 100, trackLabel: "COMPUTE"),
            Series("memory", "RAM", "#5CA9FF", "%", scaleGroup: "stress-compute", scaleMinimum: 0, scaleMaximum: 100, trackLabel: "COMPUTE"),
            Series("emmc", "eMMC", "#E879F9", "%", scaleGroup: "stress-compute", scaleMinimum: 0, scaleMaximum: 100, trackLabel: "COMPUTE"),
            Series("wifi_rssi", "Wi-Fi RSSI", "#45D49D", "dBm", scaleGroup: "stress-network", scaleMinimum: -120, scaleMaximum: -20, trackLabel: "NETWORK"),
            Series("cellular_rssi", "4G RSSI", "#FFB648", "dBm", scaleGroup: "stress-network", scaleMinimum: -120, scaleMaximum: -20, trackLabel: "NETWORK"),
            Series("camera_active", "Camera", "#7DD3FC", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "stress-state", scaleMinimum: 0, scaleMaximum: 1, trackLabel: "STATES"),
            Series("sensor_status", "Sensors", "#B4F06A", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "stress-state", trackLabel: "STATES"),
            Series("reset_count", "Resets", "#FF4A5B", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "stress-fault-count", scaleMinimum: 0, trackLabel: "FAULTS"),
            Series("comm_loss_count", "Comm loss", "#FFB648", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "stress-fault-count", scaleMinimum: 0, trackLabel: "FAULTS"),
            Series("lidar_temperature", "LiDAR temp", "#7DD3FC", "°C", scaleGroup: "stress-lidar", scaleMinimum: 0, scaleMaximum: 100, trackLabel: "LiDAR"),
            Series("lidar_pps", "LiDAR PPS", "#B4F06A", null, scaleGroup: "stress-lidar-pps", scaleMinimum: 0, trackLabel: "LiDAR"),
            Series("lidar_state", "LiDAR state", "#45D49D", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "stress-lidar-state", scaleMinimum: -1, scaleMaximum: 1, trackLabel: "LiDAR"),
            Series("tilt", "Tilt", "#B4F06A", "°", scaleGroup: "stress-orientation", scaleMinimum: -180, scaleMaximum: 180, trackLabel: "ORIENTATION"),
            Series("rain_adc", "Rain ADC", "#7DD3FC", null, scaleGroup: "stress-rain", trackLabel: "RAIN SENSOR"),
            Series("rain_voltage", "Rain voltage", "#5CA9FF", "V", scaleGroup: "stress-rain-voltage", trackLabel: "RAIN SENSOR"),
            Series("ir_rssi", "Station IR RSSI", "#45D49D", null, scaleGroup: "stress-ir", trackLabel: "STATION IR"),
            Series("ir_valid", "IR valid", "#B4F06A", null, scaleGroup: "stress-ir-count", scaleMinimum: 0, trackLabel: "STATION IR"),
            Series("ir_invalid", "IR invalid", "#FF6B77", null, scaleGroup: "stress-ir-count", scaleMinimum: 0, trackLabel: "STATION IR"));

        StressPositioningChart.CursorGroup = "stress-test";
        StressPositioningChart.MultiTrackMode = true;
        StressPositioningChart.ShowStatistics = false;
        StressPositioningChart.ShowHiddenSeriesInLegend = false;
        StressPositioningChart.LegendAtBottom = true;
        StressPositioningChart.Configure(
            Series("rtk_status", "GNSS robot", "#45D49D", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "stress-position-state", trackLabel: "STATES"),
            Series("rtk_link", "RTK corrections", "#5CA9FF", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "stress-position-state", trackLabel: "STATES"),
            Series("vio_status", "VIO", "#E879F9", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "stress-position-state", trackLabel: "STATES"),
            Series("ins_status", "INS/Fusion", "#FFB648", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "stress-position-state", trackLabel: "STATES"),
            Series("gnss_r", "R", "#7DD3FC", "sat", scaleGroup: "stress-sat", scaleMinimum: 0, trackLabel: "SATELLITES"),
            Series("gnss_bl1", "BL1", "#45D49D", "sat", scaleGroup: "stress-sat", scaleMinimum: 0, trackLabel: "SATELLITES"),
            Series("gnss_bl2", "BL2", "#FFB648", "sat", scaleGroup: "stress-sat", scaleMinimum: 0, trackLabel: "SATELLITES"),
            Series("gnss_cl1", "CL1", "#E879F9", "sat", scaleGroup: "stress-sat", scaleMinimum: 0, trackLabel: "SATELLITES"),
            Series("gnss_cl2", "CL2", "#5CA9FF", "sat", scaleGroup: "stress-sat", scaleMinimum: 0, trackLabel: "SATELLITES"),
            Series("fw_l1", "FW L1", "#8BE0BB", "sat", scaleGroup: "stress-fw-sat", scaleMinimum: 0, trackLabel: "FW SATELLITES"),
            Series("fw_l2", "FW L2", "#8DC8FF", "sat", scaleGroup: "stress-fw-sat", scaleMinimum: 0, trackLabel: "FW SATELLITES"),
            Series("fw_l5", "FW L5", "#FFD486", "sat", scaleGroup: "stress-fw-sat", scaleMinimum: 0, trackLabel: "FW SATELLITES"),
            Series("fw_l6", "FW L6", "#F1B0FF", "sat", scaleGroup: "stress-fw-sat", scaleMinimum: 0, trackLabel: "FW SATELLITES"),
            Series("cn0", "C/N0", "#F472B6", "dB-Hz", scaleGroup: "stress-cn0", scaleMinimum: 0, trackLabel: "C/N0"),
            Series("agcl1", "AGCL1", "#45D49D", null, scaleGroup: "stress-agcl", trackLabel: "AGCL"),
            Series("agcl2", "AGCL2", "#5CA9FF", null, scaleGroup: "stress-agcl", trackLabel: "AGCL"),
            Series("agcl5", "AGCL5", "#FFB648", null, scaleGroup: "stress-agcl", trackLabel: "AGCL"),
            Series("raw_metric", "RTK PDT raw", "#F472B6", null, scaleGroup: "stress-rtk-raw", trackLabel: "RTK PDT RAW"),
            Series("rtk_age", "Correction age", "#FF6B77", "s", scaleGroup: "stress-age", scaleMinimum: 0, trackLabel: "CORRECTIONS"));

        BatteryVoltageChart.Unit = "V";
        BatteryVoltageChart.MinimumSpan = 0.2;
        BatteryVoltageChart.Configure(Series("voltage", "Пакет", "#45D49D"));
        BatteryVoltageChart.FixedMinimum = 18;
        BatteryVoltageChart.FixedMaximum = 26;
        BatteryVoltageChart.TickCount = 8;
        BatteryVoltageChart.MinorTickStep = 0.2;
        BatteryVoltageChart.WarningBelow = 19;
        BatteryCurrentChart.Unit = "A";
        BatteryCurrentChart.MinimumSpan = 0.2;
        BatteryCurrentChart.Configure(Series("current", "Ток BMS", "#5CA9FF"));
        BatterySocChart.Unit = "%";
        BatterySocChart.MinimumSpan = 2;
        BatterySocChart.Configure(Series("level", "SOC", "#FFB648"));
        BatterySocChart.FixedMinimum = 0;
        BatterySocChart.FixedMaximum = 100;
        BatterySocChart.TickCount = 10;
        BatterySocChart.MinorTickStep = 5;
        BatterySocChart.WarningBelow = 15;
        BatteryTemperatureChart.Unit = "°C";
        BatteryTemperatureChart.MinimumSpan = 2;
        BatteryTemperatureChart.Configure(
            Series("temperature", "BMS", "#45D49D"),
            Series("bq_temperature", "BQ", "#5CA9FF"),
            Series("mos_temperature", "MOS", "#FFB648"));
        SetTemperatureScale(BatteryTemperatureChart);
        BatteryCellsChart.Unit = "V";
        BatteryCellsChart.MinimumSpan = 0.05;
        BatteryCellsChart.Configure(Enumerable.Range(0, 6)
            .Select(index => Series($"cellvoltage_{index}", $"Ячейка {index + 1}",
                new[] { "#45D49D", "#5CA9FF", "#FFB648", "#E879F9", "#FF6B77", "#B4F06A" }[index]))
            .ToArray());
        BatteryCellsChart.FixedMinimum = 2.8;
        BatteryCellsChart.FixedMaximum = 4.2;
        BatteryCellsChart.TickCount = 7;
        BatteryCellsChart.MinorTickStep = 0.05;
        BatteryCellsChart.WarningBelow = 2.9;

        MonitorPowerChart.Unit = "A";
        MonitorPowerChart.RightUnit = "V / % / W";
        MonitorPowerChart.MinimumSpan = 0.2;
        MonitorPowerChart.ShowStatistics = false;
        MonitorPowerChart.ShowHiddenSeriesInLegend = false;
        MonitorPowerChart.MultiTrackMode = true;
        MonitorPowerChart.Configure(
            Series("monitor_current", "Ток BMS", "#5CA9FF", "A", false, ChartSeriesRenderMode.Line,
                scaleGroup: "current"),
            Series("monitor_voltage", "Напряжение", "#45D49D", "V", true, scaleGroup: "voltage", scaleMinimum: 18, scaleMaximum: 26),
            Series("monitor_power", "Мощность", "#E879F9", "W", true, scaleGroup: "power"),
            Series("monitor_soc", "SOC", "#FFB648", "%", true, ChartSeriesRenderMode.Line,
                scaleGroup: "soc", scaleMinimum: 0, scaleMaximum: 100));
        BatteryDiagnosticsChart.MultiTrackMode = true;
        BatteryDiagnosticsChart.ShowStatistics = false;
        BatteryDiagnosticsChart.Configure(
            Series("battery_diag_voltage", "Напряжение", "#45D49D", "V", scaleGroup: "voltage"),
            Series("battery_diag_current", "Ток BMS", "#5CA9FF", "A", scaleGroup: "current"),
            Series("battery_diag_power", "P = V × A", "#E879F9", "W", scaleGroup: "power"),
            Series("battery_diag_soc", "SOC", "#FFB648", "%", scaleGroup: "soc", scaleMinimum: 0, scaleMaximum: 100));
        MonitorActivityChart.Unit = "%";
        MonitorActivityChart.ShowStatistics = false;
        MonitorActivityChart.ShowHiddenSeriesInLegend = false;
        MonitorActivityChart.MultiTrackMode = true;
        MonitorActivityChart.Configure(
            Series("wheel_activity", "Колёса", "#5CA9FF", "%", scaleGroup: "wheel-activity", scaleMinimum: 0, scaleMaximum: 100),
            Series("cutter_activity", "Ножи", "#FFB648", "%", scaleGroup: "cutter-activity", scaleMinimum: 0, scaleMaximum: 100),
            Series("lift_activity", "Подъём", "#E879F9", "%", scaleGroup: "lift-activity", scaleMinimum: 0, scaleMaximum: 100));
        MonitorActivityChart.TickCount = 10;
        MonitorActivityChart.MinorTickStep = 5;
        MonitorTemperatureChart.Unit = "°C";
        MonitorTemperatureChart.ShowStatistics = false;
        MonitorTemperatureChart.ShowHiddenSeriesInLegend = false;
        MonitorTemperatureChart.MultiTrackMode = true;
        MonitorTemperatureChart.Configure(
            Series("battery_temperature", "Батарея", "#45D49D", "°C", scaleGroup: "battery-temperature", scaleMinimum: 0, scaleMaximum: 50),
            Series("bq_temperature", "BQ батареи", "#7DD3FC", "°C", scaleGroup: "bq-temperature", scaleMinimum: 0, scaleMaximum: 50),
            Series("mos_temperature", "MOS батареи", "#B4F06A", "°C", scaleGroup: "mos-temperature", scaleMinimum: 0, scaleMaximum: 50),
            Series("wheel_temperature", "Колёса max", "#5CA9FF", "°C", scaleGroup: "wheel-temperature", scaleMinimum: 0, scaleMaximum: 50),
            Series("cutter_temperature", "Ножи max", "#FFB648", "°C", scaleGroup: "cutter-temperature", scaleMinimum: 0, scaleMaximum: 50),
            Series("station_temperature", "Станция", "#E879F9", "°C", scaleGroup: "station-temperature", scaleMinimum: 0, scaleMaximum: 50));
        SetTemperatureScale(MonitorTemperatureChart);
        MonitorNavigationChart.Unit = "status";
        MonitorNavigationChart.RightUnit = "sat";
        MonitorNavigationChart.ShowStatistics = false;
        MonitorNavigationChart.MultiTrackMode = true;
        MonitorNavigationChart.Configure(
            Series("rtk_status", "RTK", "#45D49D", null, false, ChartSeriesRenderMode.Step, true,
                scaleGroup: "position-state"),
            Series("vio_status", "VIO", "#E879F9", null, false, ChartSeriesRenderMode.Step, true,
                scaleGroup: "position-state"),
            Series("gnss_r", "R", "#5CA9FF", "sat", true, scaleGroup: "satellites"),
            Series("gnss_bl1", "BL1", "#45D49D", "sat", true, scaleGroup: "satellites"),
            Series("gnss_bl2", "BL2", "#FFB648", "sat", true, scaleGroup: "satellites"),
            Series("gnss_cl1", "CL1", "#E879F9", "sat", true, scaleGroup: "satellites"),
            Series("gnss_cl2", "CL2", "#7DD3FC", "sat", true, scaleGroup: "satellites"));

        MonitorWheelDetailChart.Unit = "м/с";
        MonitorWheelDetailChart.ShowStatistics = false;
        MonitorWheelDetailChart.MultiTrackMode = true;
        MonitorWheelDetailChart.Configure(
            Series("monitor_wheel_lf", "LF скорость", "#45D49D", "м/с", scaleGroup: "wheel-speed"),
            Series("monitor_wheel_rf", "RF скорость", "#5CA9FF", "м/с", scaleGroup: "wheel-speed"),
            Series("monitor_wheel_lr", "LR скорость", "#FFB648", "м/с", scaleGroup: "wheel-speed"),
            Series("monitor_wheel_rr", "RR скорость", "#E879F9", "м/с", scaleGroup: "wheel-speed"),
            Series("monitor_wheel_lf_current", "LF ток · расчёт", "#8BE0BB", "A", scaleGroup: "wheel-current"),
            Series("monitor_wheel_rf_current", "RF ток · расчёт", "#8DC8FF", "A", scaleGroup: "wheel-current"),
            Series("monitor_wheel_lr_current", "LR ток · расчёт", "#FFD486", "A", scaleGroup: "wheel-current"),
            Series("monitor_wheel_rr_current", "RR ток · расчёт", "#F1B0FF", "A", scaleGroup: "wheel-current"),
            Series("monitor_wheel_lf_temp", "LF температура", "#45D49D", "°C", scaleGroup: "wheel-temperature", scaleMinimum: 0, scaleMaximum: 50),
            Series("monitor_wheel_rf_temp", "RF температура", "#5CA9FF", "°C", scaleGroup: "wheel-temperature", scaleMinimum: 0, scaleMaximum: 50),
            Series("monitor_wheel_lr_temp", "LR температура", "#FFB648", "°C", scaleGroup: "wheel-temperature", scaleMinimum: 0, scaleMaximum: 50),
            Series("monitor_wheel_rr_temp", "RR температура", "#E879F9", "°C", scaleGroup: "wheel-temperature", scaleMinimum: 0, scaleMaximum: 50));
        MonitorCuttingDetailChart.Unit = "rpm";
        MonitorCuttingDetailChart.ShowStatistics = false;
        MonitorCuttingDetailChart.MultiTrackMode = true;
        MonitorCuttingDetailChart.Configure(
            Series("monitor_cutter_left", "Левый нож", "#B4F06A", "rpm", scaleGroup: "cutter-rpm"),
            Series("monitor_cutter_right", "Правый нож", "#FF6B77", "rpm", scaleGroup: "cutter-rpm"),
            Series("monitor_cutter_left_current", "Левый ток · расчёт", "#8BE0BB", "A", scaleGroup: "cutter-current"),
            Series("monitor_cutter_right_current", "Правый ток · расчёт", "#8DC8FF", "A", scaleGroup: "cutter-current"),
            Series("monitor_cutter_left_temp", "Левый мотор", "#FFB648", "°C", scaleGroup: "cutter-temperature", scaleMinimum: 0, scaleMaximum: 50),
            Series("monitor_cutter_right_temp", "Правый мотор", "#E879F9", "°C", scaleGroup: "cutter-temperature", scaleMinimum: 0, scaleMaximum: 50));

        PositioningStateChart.Unit = "status";
        PositioningStateChart.MultiTrackMode = true;
        PositioningStateChart.ShowStatistics = false;
        PositioningStateChart.Configure(
            Series("rtk_status", "RTK", "#45D49D", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "rtk-state", scaleMinimum: 0, scaleMaximum: 5),
            Series("vio_status", "VIO", "#E879F9", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "vio-state", scaleMinimum: 0, scaleMaximum: 3),
            Series("ins_status", "Fusion / VSLAM", "#7DD3FC", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "ins-state", scaleMinimum: 0, scaleMaximum: 3),
            Series("rtk_age", "Correction age", "#B4F06A", "s", false, ChartSeriesRenderMode.Line, true, scaleGroup: "rtk-age", scaleMinimum: 0));
        PositioningSatelliteChart.Unit = "sat";
        PositioningSatelliteChart.ShowStatistics = false;
        PositioningSatelliteChart.ShowPointValueLabels = false;
        PositioningSatelliteChart.ShowPeakValueLabels = false;
        PositioningSatelliteChart.ShowLatestValueLabels = true;
        PositioningSatelliteChart.Configure(
            Series("gnss_r", "R", "#5CA9FF", "sat"),
            Series("gnss_bl1", "BL1", "#45D49D", "sat"),
            Series("gnss_bl2", "BL2", "#FFB648", "sat"),
            Series("gnss_cl1", "CL1", "#E879F9", "sat"),
            Series("gnss_cl2", "CL2", "#7DD3FC", "sat"),
            Series("fw_l1", "FW L1", "#8BE0BB", "sat"),
            Series("fw_l2", "FW L2", "#8DC8FF", "sat"),
            Series("fw_l5", "FW L5", "#FFD486", "sat"),
            Series("fw_l6", "FW L6", "#F1B0FF", "sat"));
        PositioningLidarChart.Unit = "status";
        PositioningLidarChart.RightUnit = "pps / °C";
        PositioningLidarChart.MultiTrackMode = true;
        PositioningLidarChart.ShowStatistics = false;
        PositioningLidarChart.Configure(
            Series("lidar_state", "Состояние", "#45D49D", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "lidar-state"),
            Series("lidar_pps", "PPS", "#5CA9FF", "pps", true, scaleGroup: "lidar-pps"),
            Series("lidar_temperature", "Температура", "#FFB648", "°C", true, scaleGroup: "lidar-temperature"),
            Series("lidar_blind", "Слепая зона", "#E879F9", null, true, scaleGroup: "lidar-blind"));

        WheelCurrentChart.Unit = "A";
        WheelCurrentChart.MinimumSpan = 0.2;
        WheelCurrentChart.Configure(
            Series("lfWMCur", "LF phase", "#2DD4BF"), Series("rfWMCur", "RF phase", "#38BDF8"),
            Series("lbWMCur", "LR phase", "#F59E0B"), Series("rbWMCur", "RR phase", "#D946EF"),
            Series("lfWMEstCur", "LF оценка", "#45D49D"), Series("rfWMEstCur", "RF оценка", "#5CA9FF"),
            Series("lbWMEstCur", "LR оценка", "#FFB648"), Series("rbWMEstCur", "RR оценка", "#E879F9"));
        WheelCurrentChart.FixedMinimum = 0;
        WheelTemperatureChart.Unit = "°C";
        WheelTemperatureChart.MinimumSpan = 2;
        WheelTemperatureChart.Configure(
            Series("lfWMTemp", "ЛП", "#45D49D"), Series("rfWMTemp", "ПП", "#5CA9FF"),
            Series("lbWMTemp", "ЛЗ", "#FFB648"), Series("rbWMTemp", "ПЗ", "#E879F9"));
        SetTemperatureScale(WheelTemperatureChart);
        WheelSpeedChart.Unit = "м/с";
        WheelSpeedChart.MinimumSpan = 0.2;
        WheelSpeedChart.Configure(
            Series("lfWMSpe", "ЛП", "#45D49D"), Series("rfWMSpe", "ПП", "#5CA9FF"),
            Series("lbWMSpe", "ЛЗ", "#FFB648"), Series("rbWMSpe", "ПЗ", "#E879F9"));
        WheelUnifiedChart.Unit = "м/с / rad/s";
        WheelUnifiedChart.RightUnit = "°/s / °C";
        WheelUnifiedChart.MinimumSpan = 0.2;
        WheelUnifiedChart.FixedMinimum = 0;
        WheelUnifiedChart.ShowStatistics = false;
        WheelUnifiedChart.ShowHiddenSeriesInLegend = false;
        WheelUnifiedChart.MultiTrackMode = true;
        WheelUnifiedChart.Configure(
            Series("WAng", "Angular drift", "#7DD3FC", "rad/s", scaleGroup: "wheel-angular", trackLabel: "Angular drift"),
            Series("WAngDeg", "Angular drift", "#B4F06A", "°/s", scaleGroup: "wheel-angular-deg", trackLabel: "Angular drift"),
            Series("lfWMCur", "LF phase current", "#2DD4BF", "RAW", scaleGroup: "wheel-direct-current", trackLabel: "Phase current"),
            Series("rfWMCur", "RF phase current", "#38BDF8", "RAW", scaleGroup: "wheel-direct-current", trackLabel: "Phase current"),
            Series("lbWMCur", "LR phase current", "#F59E0B", "RAW", scaleGroup: "wheel-direct-current", trackLabel: "Phase current"),
            Series("rbWMCur", "RR phase current", "#D946EF", "RAW", scaleGroup: "wheel-direct-current", trackLabel: "Phase current"),
            Series("lfWMPhaseCur", "LF phase", "#99F6E4", "RAW", scaleGroup: "wheel-phase-current", trackLabel: "Phase current"),
            Series("rfWMPhaseCur", "RF phase", "#BAE6FD", "RAW", scaleGroup: "wheel-phase-current", trackLabel: "Phase current"),
            Series("lbWMPhaseCur", "LR phase", "#FDE68A", "RAW", scaleGroup: "wheel-phase-current", trackLabel: "Phase current"),
            Series("rbWMPhaseCur", "RR phase", "#F5D0FE", "RAW", scaleGroup: "wheel-phase-current", trackLabel: "Phase current"),
            Series("lWMExtCur", "Drive L current", "#14B8A6", "A", scaleGroup: "wheel-controller-current", trackLabel: "Drive controllers"),
            Series("rWMExtCur", "Drive R current", "#0EA5E9", "A", scaleGroup: "wheel-controller-current", trackLabel: "Drive controllers"),
            Series("lWMExtRpm", "Drive L RPM", "#8BE0BB", "rpm", scaleGroup: "wheel-controller-rpm", trackLabel: "Drive controller RPM"),
            Series("rWMExtRpm", "Drive R RPM", "#8DC8FF", "rpm", scaleGroup: "wheel-controller-rpm", trackLabel: "Drive controller RPM"),
            Series("lWMTargetRpm", "Drive L target", "#B4F06A", "rpm", scaleGroup: "wheel-controller-rpm", trackLabel: "Drive controller RPM"),
            Series("rWMTargetRpm", "Drive R target", "#E879F9", "rpm", scaleGroup: "wheel-controller-rpm", trackLabel: "Drive controller RPM"),
            Series("lWMVoltage", "Drive L voltage", "#7DD3FC", "V", scaleGroup: "wheel-controller-voltage", trackLabel: "Drive electrical"),
            Series("rWMVoltage", "Drive R voltage", "#FF6B77", "V", scaleGroup: "wheel-controller-voltage", trackLabel: "Drive electrical"),
            Series("lWMPower", "Drive L power", "#F472B6", "W", scaleGroup: "wheel-controller-power", trackLabel: "Drive electrical"),
            Series("rWMPower", "Drive R power", "#FB7185", "W", scaleGroup: "wheel-controller-power", trackLabel: "Drive electrical"),
            Series("lWMExtTemp", "Drive L motor T", "#39C6B3", "°C", scaleGroup: "wheel-controller-temp", scaleMinimum: 0, scaleMaximum: 100, trackLabel: "Drive temperatures"),
            Series("rWMExtTemp", "Drive R motor T", "#378FE6", "°C", scaleGroup: "wheel-controller-temp", scaleMinimum: 0, scaleMaximum: 100, trackLabel: "Drive temperatures"),
            Series("lWMMosTemp", "Drive L MOS T", "#D89528", "°C", scaleGroup: "wheel-controller-temp", scaleMinimum: 0, scaleMaximum: 100, trackLabel: "Drive temperatures"),
            Series("rWMMosTemp", "Drive R MOS T", "#B462CA", "°C", scaleGroup: "wheel-controller-temp", scaleMinimum: 0, scaleMaximum: 100, trackLabel: "Drive temperatures"),
            Series("lWMStatus", "Drive L status", "#8294AA", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "wheel-controller-state", trackLabel: "Drive state/error"),
            Series("rWMStatus", "Drive R status", "#94A3B8", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "wheel-controller-state", trackLabel: "Drive state/error"),
            Series("lWMErr", "Drive L error", "#FF6B77", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "wheel-controller-error", trackLabel: "Drive state/error"),
            Series("rWMErr", "Drive R error", "#FB7185", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "wheel-controller-error", trackLabel: "Drive state/error"),
            Series("lWMErrHigh", "Drive L error high", "#E879F9", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "wheel-controller-error", trackLabel: "Drive state/error"),
            Series("rWMErrHigh", "Drive R error high", "#D946EF", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "wheel-controller-error", trackLabel: "Drive state/error"),
            Series("lfWMSpe", "LF скорость", "#8BE0BB", "м/с", true, scaleGroup: "wheel-speed", trackLabel: "Скорости колёс"),
            Series("rfWMSpe", "RF скорость", "#8DC8FF", "м/с", true, scaleGroup: "wheel-speed", trackLabel: "Скорости колёс"),
            Series("lbWMSpe", "LR скорость", "#FFD486", "м/с", true, scaleGroup: "wheel-speed", trackLabel: "Скорости колёс"),
            Series("rbWMSpe", "RR скорость", "#F1B0FF", "м/с", true, scaleGroup: "wheel-speed", trackLabel: "Скорости колёс"),
            Series("lfWMTemp", "LF температура", "#39C6B3", "°C", true, scaleGroup: "wheel-temperature", scaleMinimum: 0, scaleMaximum: 50, trackLabel: "Температуры колёс"),
            Series("rfWMTemp", "RF температура", "#378FE6", "°C", true, scaleGroup: "wheel-temperature", scaleMinimum: 0, scaleMaximum: 50, trackLabel: "Температуры колёс"),
            Series("lbWMTemp", "LR температура", "#D89528", "°C", true, scaleGroup: "wheel-temperature", scaleMinimum: 0, scaleMaximum: 50, trackLabel: "Температуры колёс"),
            Series("rbWMTemp", "RR температура", "#B462CA", "°C", true, scaleGroup: "wheel-temperature", scaleMinimum: 0, scaleMaximum: 50, trackLabel: "Температуры колёс"));
        foreach (var key in new[] { "lfWMTemp", "rfWMTemp", "lbWMTemp", "rbWMTemp",
                     "lfWMEstCur", "rfWMEstCur", "lbWMEstCur", "rbWMEstCur",
                     "lfWMPhaseCur", "rfWMPhaseCur", "lbWMPhaseCur", "rbWMPhaseCur",
                     "lWMExtCur", "rWMExtCur", "lWMExtRpm", "rWMExtRpm", "lWMTargetRpm", "rWMTargetRpm",
                     "lWMVoltage", "rWMVoltage", "lWMPower", "rWMPower", "lWMExtTemp", "rWMExtTemp",
                     "lWMMosTemp", "rWMMosTemp", "lWMStatus", "rWMStatus", "lWMErr", "rWMErr",
                     "lWMErrHigh", "rWMErrHigh" })
            WheelUnifiedChart.SetSeriesVisible(key, false);

        CuttingCurrentChart.Unit = "A";
        CuttingCurrentChart.MinimumSpan = 0.2;
        CuttingCurrentChart.Configure(
            Series("lKMCur", "Левый MotorPhaseCurrent", "#2DD4BF"),
            Series("rKMCur", "Правый MotorPhaseCurrent", "#38BDF8"));
        CuttingCurrentChart.FixedMinimum = 0;
        CuttingCurrentChart.WarningAbsoluteAbove = 1.2;
        CuttingSpeedChart.Unit = "rpm";
        CuttingSpeedChart.MinimumSpan = 200;
        CuttingSpeedChart.Configure(
            Series("lKMSpe", "Левый", "#45D49D", plotAbsoluteValue: true),
            Series("rKMSpe", "Правый", "#5CA9FF", plotAbsoluteValue: true));
        CuttingSpeedChart.FixedMinimum = 0;
        CuttingSpeedChart.FixedMaximum = 3000;
        CuttingSpeedChart.TickCount = 6;
        CuttingSpeedChart.MinorTickStep = 100;
        CuttingLoadChart.Unit = "%";
        CuttingLoadChart.MinimumSpan = 10;
        CuttingLoadChart.Configure(
            Series("leftLoad", "Левый", "#45D49D"), Series("rightLoad", "Правый", "#5CA9FF"));
        CuttingLoadChart.FixedMinimum = 0;
        CuttingLoadChart.FixedMaximum = 100;
        CuttingLoadChart.TickCount = 10;
        CuttingLoadChart.MinorTickStep = 5;
        CuttingLoadChart.WarningAbove = 75;
        CuttingTemperatureChart.Unit = "°C";
        CuttingTemperatureChart.MinimumSpan = 2;
        CuttingTemperatureChart.Configure(
            Series("lKMTemp", "Мотор L", "#45D49D"), Series("rKMTemp", "Мотор R", "#5CA9FF"),
            Series("lKMMosTemp", "MOS L", "#FFB648"), Series("rKMMosTemp", "MOS R", "#E879F9"));
        SetTemperatureScale(CuttingTemperatureChart);
        CuttingVoltageChart.Unit = "V";
        CuttingVoltageChart.MinimumSpan = 0.5;
        CuttingVoltageChart.Configure(
            Series("lKMVoltage", "Левый", "#45D49D"), Series("rKMVoltage", "Правый", "#5CA9FF"));
        CuttingUnifiedChart.Unit = "A";
        CuttingUnifiedChart.RightUnit = "rpm / °C / V";
        CuttingUnifiedChart.FixedMinimum = 0;
        CuttingUnifiedChart.MinimumSpan = 0.2;
        CuttingUnifiedChart.ShowStatistics = false;
        CuttingUnifiedChart.ShowHiddenSeriesInLegend = false;
        CuttingUnifiedChart.MultiTrackMode = true;
        CuttingUnifiedChart.Configure(
            Series("bmsTotalCurrent", "BMS total", "#FFB648", "A", scaleGroup: "cutter-current", trackLabel: "Phase current ножей / BMS"),
            Series("lKMCur", "Левый MotorPhaseCurrent", "#2DD4BF", "RAW", scaleGroup: "cutter-current", trackLabel: "Phase current ножей"),
            Series("rKMCur", "Правый MotorPhaseCurrent", "#38BDF8", "RAW", scaleGroup: "cutter-current", trackLabel: "Phase current ножей"),
            Series("lKMExtCur", "Левый extended ток", "#14B8A6", "A", scaleGroup: "cutter-direct-current", trackLabel: "Phase current ножей"),
            Series("rKMExtCur", "Правый extended ток", "#0EA5E9", "A", scaleGroup: "cutter-direct-current", trackLabel: "Phase current ножей"),
            Series("lKMPhaseCur", "Левый phase", "#99F6E4", "RAW", scaleGroup: "cutter-phase-current", trackLabel: "Phase current"),
            Series("rKMPhaseCur", "Правый phase", "#BAE6FD", "RAW", scaleGroup: "cutter-phase-current", trackLabel: "Phase current"),
            Series("lKMPower", "Left power", "#F472B6", "W", scaleGroup: "cutter-power", trackLabel: "Power / state"),
            Series("rKMPower", "Right power", "#FB7185", "W", scaleGroup: "cutter-power", trackLabel: "Power / state"),
            Series("lKMStatus", "Left status", "#8294AA", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "cutter-state", trackLabel: "Power / state"),
            Series("rKMStatus", "Right status", "#94A3B8", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "cutter-state", trackLabel: "Power / state"),
            Series("lKMErr", "Left error", "#FF6B77", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "cutter-error", trackLabel: "Errors"),
            Series("rKMErr", "Right error", "#FB7185", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "cutter-error", trackLabel: "Errors"),
            Series("lKMErrHigh", "Left error high", "#E879F9", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "cutter-error", trackLabel: "Errors"),
            Series("rKMErrHigh", "Right error high", "#D946EF", null, false, ChartSeriesRenderMode.Step, true, scaleGroup: "cutter-error", trackLabel: "Errors"),
            Series("lKMSpe", "Левый rpm", "#8BE0BB", "rpm", true, scaleGroup: "cutter-rpm", scaleMinimum: 0, scaleMaximum: 3000, plotAbsoluteValue: true, trackLabel: "Обороты ножей"),
            Series("rKMSpe", "Правый rpm", "#8DC8FF", "rpm", true, scaleGroup: "cutter-rpm", scaleMinimum: 0, scaleMaximum: 3000, plotAbsoluteValue: true, trackLabel: "Обороты ножей"),
            Series("lKMTargetSpe", "Цель L", "#B4F06A", "rpm", true, scaleGroup: "cutter-rpm", scaleMinimum: 0, scaleMaximum: 3000, trackLabel: "Обороты ножей"),
            Series("rKMTargetSpe", "Цель R", "#E879F9", "rpm", true, scaleGroup: "cutter-rpm", scaleMinimum: 0, scaleMaximum: 3000, trackLabel: "Обороты ножей"),
            Series("lKMTemp", "Мотор L", "#39C6B3", "°C", true, scaleGroup: "cutter-temperature", scaleMinimum: 0, scaleMaximum: 50, trackLabel: "Температуры ножей"),
            Series("rKMTemp", "Мотор R", "#378FE6", "°C", true, scaleGroup: "cutter-temperature", scaleMinimum: 0, scaleMaximum: 50, trackLabel: "Температуры ножей"),
            Series("lKMMosTemp", "MOS L", "#D89528", "°C", true, scaleGroup: "cutter-temperature", scaleMinimum: 0, scaleMaximum: 50, trackLabel: "Температуры ножей"),
            Series("rKMMosTemp", "MOS R", "#B462CA", "°C", true, scaleGroup: "cutter-temperature", scaleMinimum: 0, scaleMaximum: 50, trackLabel: "Температуры ножей"),
            Series("lKMVoltage", "U левый", "#7DD3FC", "V", true, scaleGroup: "cutter-voltage", trackLabel: "Напряжение ножей"),
            Series("rKMVoltage", "U правый", "#FF6B77", "V", true, scaleGroup: "cutter-voltage", trackLabel: "Напряжение ножей"));
        foreach (var key in new[] { "lKMTemp", "rKMTemp", "lKMMosTemp", "rKMMosTemp", "lKMVoltage", "rKMVoltage",
                     "lKMCur", "rKMCur", "lKMExtCur", "rKMExtCur",
                     "lKMPhaseCur", "rKMPhaseCur", "lKMPower", "rKMPower", "lKMStatus", "rKMStatus",
                     "lKMErr", "rKMErr", "lKMErrHigh", "rKMErrHigh" })
            CuttingUnifiedChart.SetSeriesVisible(key, false);

        LiftHeightChart.Unit = "мм";
        LiftHeightChart.MinimumSpan = 10;
        LiftHeightChart.MultiTrackMode = true;
        LiftHeightChart.ShowStatistics = false;
        LiftHeightChart.ShowHiddenSeriesInLegend = false;
        LiftHeightChart.Configure(
            Series("height", "Фактическая высота", "#45D49D", "мм", scaleGroup: "lift-position", scaleMinimum: 25, scaleMaximum: 70),
            Series("liftTarget", "Заданная высота", "#FFB648", "мм", scaleGroup: "lift-position", scaleMinimum: 25, scaleMaximum: 70),
            Series("liftSpeed", "Скорость", "#5CA9FF", "мм/с", scaleGroup: "lift-speed"),
            Series("current", "Штатный ток", "#8294AA", "A", scaleGroup: "lift-current"),
            Series("extendedCurrent", "Прямой ток", "#45D49D", "A", scaleGroup: "lift-current"),
            Series("liftEstimatedCurrent", "Оценка BMS", "#5CA9FF", "A", scaleGroup: "lift-current"),
            Series("liftEstimatedCurrent", "Оценка BMS", "#5CA9FF", "A", scaleGroup: "lift-current"));
        LiftHeightChart.FixedMinimum = null;
        LiftHeightChart.FixedMaximum = null;
        LiftHeightChart.TickCount = 9;
        LiftHeightChart.MinorTickStep = 1;
        LiftCurrentChart.Unit = "A";
        LiftCurrentChart.MinimumSpan = 0.2;
        LiftCurrentChart.Configure(
            Series("current", "Штатное поле", "#8294AA"),
            Series("liftEstimatedCurrent", "Расчётная оценка", "#5CA9FF"));
        LiftCurrentChart.FixedMinimum = 0;
        LiftCurrentChart.WarningAbsoluteAbove = 1.2;
        LiftSpeedChart.Unit = "мм/с";
        LiftSpeedChart.MinimumSpan = 1;
        LiftSpeedChart.Configure(Series("liftSpeed", "Скорость", "#5CA9FF"));
        ChargingCurrentHistoryChart.Unit = "A";
        ChargingCurrentHistoryChart.MinimumSpan = 0.2;
        ChargingCurrentHistoryChart.Configure(Series("current", "Ток BMS", "#5CA9FF"));
        ChargingVoltageHistoryChart.Unit = "V";
        ChargingVoltageHistoryChart.MinimumSpan = 0.2;
        ChargingVoltageHistoryChart.Configure(Series("voltage", "Напряжение", "#45D49D"));
        ChargingVoltageHistoryChart.FixedMinimum = 18;
        ChargingVoltageHistoryChart.FixedMaximum = 26;
        ChargingVoltageHistoryChart.TickCount = 8;
        ChargingElectricalHistoryChart.Unit = "A";
        ChargingElectricalHistoryChart.RightUnit = "V / % / W";
        ChargingElectricalHistoryChart.MinimumSpan = 0.2;
        ChargingElectricalHistoryChart.FixedMinimum = null;
        ChargingElectricalHistoryChart.TickCount = 8;
        ChargingElectricalHistoryChart.RightTickCount = 8;
        ChargingElectricalHistoryChart.ShowStatistics = false;
        ChargingElectricalHistoryChart.ShowHiddenSeriesInLegend = false;
        ChargingElectricalHistoryChart.MultiTrackMode = true;
        ChargingElectricalHistoryChart.Configure(
            Series("raw_current", "Ток BMS со знаком", "#5CA9FF", "A", false,
                ChartSeriesRenderMode.Line, scaleGroup: "charge-current", highlightUnexpectedZero: true,
                activeThreshold: 0.10, zeroThreshold: 0.05),
            Series("voltage", "Напряжение", "#45D49D", "V", true, scaleGroup: "charge-voltage", scaleMinimum: 18, scaleMaximum: 26),
            Series("soc", "SOC", "#FFB648", "%", true, ChartSeriesRenderMode.Line, scaleGroup: "charge-soc", scaleMinimum: 0, scaleMaximum: 100),
            Series("power", "Мощность со знаком", "#E879F9", "W", true, scaleGroup: "charge-power"));
        ChargingSocHistoryChart.Unit = "%";
        ChargingSocHistoryChart.Configure(Series("soc", "SOC", "#FFB648"));
        ChargingSocHistoryChart.FixedMinimum = 0;
        ChargingSocHistoryChart.FixedMaximum = 100;
        ChargingSocHistoryChart.TickCount = 10;
        ChargingPhaseHistoryChart.Unit = string.Empty;
        ChargingPhaseHistoryChart.ShowStatistics = false;
        ChargingPhaseHistoryChart.Configure(Series("charging", "Зарядка", "#45D49D", null, false,
            ChartSeriesRenderMode.Step, true));
        ChargingPhaseHistoryChart.FixedMinimum = 0;
        ChargingPhaseHistoryChart.FixedMaximum = 1;
        ChargingPhaseHistoryChart.TickCount = 2;
        ChargingTemperatureHistoryChart.Unit = "°C";
        ChargingTemperatureHistoryChart.ShowStatistics = false;
        ChargingTemperatureHistoryChart.ShowHiddenSeriesInLegend = false;
        ChargingTemperatureHistoryChart.MultiTrackMode = true;
        ChargingTemperatureHistoryChart.Configure(
            Series("battery_temperature", "Батарея", "#45D49D", "°C", scaleGroup: "battery-temperature", scaleMinimum: 0, scaleMaximum: 50),
            Series("bq_temperature", "BQ", "#7DD3FC", "°C", scaleGroup: "bq-temperature", scaleMinimum: 0, scaleMaximum: 50),
            Series("mos_temperature", "MOS", "#B4F06A", "°C", scaleGroup: "mos-temperature", scaleMinimum: 0, scaleMaximum: 50),
            Series("station_temperature", "Станция", "#E879F9", "°C", scaleGroup: "station-temperature", scaleMinimum: 0, scaleMaximum: 50));
        SetTemperatureScale(ChargingTemperatureHistoryChart);
        ChargingCapacityAhHistoryChart.Unit = "Ah";
        ChargingCapacityAhHistoryChart.ShowStatistics = false;
        ChargingCapacityAhHistoryChart.Configure(
            Series("estimated_ah", "Расчётная ёмкость", "#5CA9FF", "Ah", scaleGroup: "capacity-ah", scaleMinimum: 0),
            Series("nominal_ah", "Номинал", "#8294AA", "Ah", false, ChartSeriesRenderMode.Step, scaleGroup: "capacity-ah", scaleMinimum: 0));
        ChargingEnergyWhHistoryChart.Unit = "Wh";
        ChargingEnergyWhHistoryChart.ShowStatistics = false;
        ChargingEnergyWhHistoryChart.Configure(
            Series("estimated_wh", "Расчётная энергия", "#45D49D", "Wh", scaleGroup: "capacity-wh", scaleMinimum: 0),
            Series("nominal_wh", "Номинальная энергия", "#FFB648", "Wh", false, ChartSeriesRenderMode.Step, scaleGroup: "capacity-wh", scaleMinimum: 0));

        DischargePowerChart.Unit = "A";
        DischargePowerChart.RightUnit = "V / % / W";
        DischargePowerChart.ShowStatistics = false;
        DischargePowerChart.ShowHiddenSeriesInLegend = false;
        DischargePowerChart.MultiTrackMode = true;
        // The reference extends into the expected future discharge interval.
        // Other charts' live viewport must not zoom it back to the current minute.
        DischargePowerChart.CursorGroup = "discharge-template";
        DischargePowerChart.Configure(
            Series("discharge_current", "Ток BMS со знаком", "#5CA9FF", "A", false, ChartSeriesRenderMode.Line,
                scaleGroup: "discharge-current", highlightUnexpectedZero: true,
                activeThreshold: 0.10, zeroThreshold: 0.05, trackLabel: "Ток разряда"),
            Series("voltage", "Напряжение", "#45D49D", "V", true, scaleGroup: "discharge-voltage", scaleMinimum: 18, scaleMaximum: 26, trackLabel: "Напряжение"),
            Series("power", "Мощность со знаком", "#E879F9", "W", true, scaleGroup: "discharge-power", trackLabel: "Мощность"),
            Series("soc", "SOC · факт", "#FFB648", "%", true, ChartSeriesRenderMode.Line, scaleGroup: "discharge-soc", scaleMinimum: 0, scaleMaximum: 100, trackLabel: "SOC"),
            Series("reference_soc", "SOC · эталон", "#5CA9FF", "%", true, ChartSeriesRenderMode.Line,
                scaleGroup: "discharge-soc", scaleMinimum: 0, scaleMaximum: 100, trackLabel: "SOC",
                gapOverrideSeconds: 20_000, excludeFromTimeRange: true));
        DischargePowerChart.FixedMinimum = null;
        DischargePowerChart.TickCount = 8;
        DischargePowerChart.RightTickCount = 8;
        DischargeStateChart.Unit = string.Empty;
        DischargeStateChart.Configure(
            Series("soc", "SOC, %", "#FFB648"),
            Series("battery_temperature", "Батарея, °C", "#45D49D"));
        DischargeStateChart.FixedMinimum = 0;
        DischargeStateChart.FixedMaximum = 100;
        DischargeStateChart.TickCount = 10;
        DischargeMotorCurrentChart.Unit = "A / м/с";
        DischargeMotorCurrentChart.MinimumSpan = 0.2;
        DischargeMotorCurrentChart.ShowStatistics = false;
        DischargeMotorCurrentChart.ShowHiddenSeriesInLegend = false;
        DischargeMotorCurrentChart.MultiTrackMode = true;
        DischargeMotorCurrentChart.Configure(
            Series("wheel_lf", "LF расчётный ток", "#45D49D", "A", scaleGroup: "wheel-current", highlightUnexpectedZero: true, trackLabel: "Токи колёс"),
            Series("wheel_rf", "RF расчётный ток", "#5CA9FF", "A", scaleGroup: "wheel-current", highlightUnexpectedZero: true, trackLabel: "Токи колёс"),
            Series("wheel_lb", "LR расчётный ток", "#FFB648", "A", scaleGroup: "wheel-current", highlightUnexpectedZero: true, trackLabel: "Токи колёс"),
            Series("wheel_rb", "RR расчётный ток", "#E879F9", "A", scaleGroup: "wheel-current", highlightUnexpectedZero: true, trackLabel: "Токи колёс"),
            Series("wheel_lf_speed", "LF скорость", "#8BE0BB", "м/с", scaleGroup: "wheel-speed", trackLabel: "Скорости колёс"),
            Series("wheel_rf_speed", "RF скорость", "#8DC8FF", "м/с", scaleGroup: "wheel-speed", trackLabel: "Скорости колёс"),
            Series("wheel_lb_speed", "LR скорость", "#FFD486", "м/с", scaleGroup: "wheel-speed", trackLabel: "Скорости колёс"),
            Series("wheel_rb_speed", "RR скорость", "#F1B0FF", "м/с", scaleGroup: "wheel-speed", trackLabel: "Скорости колёс"));
        DischargeCuttingChart.Unit = "A / rpm";
        DischargeCuttingChart.MinimumSpan = 0.2;
        DischargeCuttingChart.ShowStatistics = false;
        DischargeCuttingChart.ShowHiddenSeriesInLegend = false;
        DischargeCuttingChart.MultiTrackMode = true;
        DischargeCuttingChart.Configure(
            Series("cutter_left", "Левый расчётный ток", "#B4F06A", "A", scaleGroup: "cutter-current", highlightUnexpectedZero: true, trackLabel: "Токи ножей"),
            Series("cutter_right", "Правый расчётный ток", "#FF6B77", "A", scaleGroup: "cutter-current", highlightUnexpectedZero: true, trackLabel: "Токи ножей"),
            Series("cutter_left_rpm", "Левый нож", "#8BE0BB", "rpm", scaleGroup: "cutter-rpm", scaleMinimum: 0, scaleMaximum: 3000, plotAbsoluteValue: true, trackLabel: "Обороты ножей"),
            Series("cutter_right_rpm", "Правый нож", "#8DC8FF", "rpm", scaleGroup: "cutter-rpm", scaleMinimum: 0, scaleMaximum: 3000, plotAbsoluteValue: true, trackLabel: "Обороты ножей"),
            Series("lift", "Подъём · расчётный ток", "#7DD3FC", "A", scaleGroup: "lift-current", trackLabel: "Подъёмный мотор"));
        DischargeTemperatureChart.Unit = "°C";
        DischargeTemperatureChart.ShowStatistics = false;
        DischargeTemperatureChart.ShowHiddenSeriesInLegend = false;
        DischargeTemperatureChart.MultiTrackMode = true;
        DischargeTemperatureChart.Configure(
            Series("battery_temperature", "Батарея", "#45D49D", "°C", scaleGroup: "battery-temperature", scaleMinimum: 0, scaleMaximum: 50),
            Series("bq_temperature", "BQ батареи", "#7DD3FC", "°C", scaleGroup: "bq-temperature", scaleMinimum: 0, scaleMaximum: 50),
            Series("mos_temperature", "MOS батареи", "#B4F06A", "°C", scaleGroup: "mos-temperature", scaleMinimum: 0, scaleMaximum: 50),
            Series("wheel_lf_temp", "Колесо LF", "#7DD3FC", "°C", scaleGroup: "wheel-temperature", scaleMinimum: 0, scaleMaximum: 50),
            Series("wheel_rf_temp", "Колесо RF", "#5CA9FF", "°C", scaleGroup: "wheel-temperature", scaleMinimum: 0, scaleMaximum: 50),
            Series("wheel_lb_temp", "Колесо LR", "#FFB648", "°C", scaleGroup: "wheel-temperature", scaleMinimum: 0, scaleMaximum: 50),
            Series("wheel_rb_temp", "Колесо RR", "#E879F9", "°C", scaleGroup: "wheel-temperature", scaleMinimum: 0, scaleMaximum: 50),
            Series("cutter_left_temp", "Нож L", "#B4F06A", "°C", scaleGroup: "cutter-temperature", scaleMinimum: 0, scaleMaximum: 50),
            Series("cutter_right_temp", "Нож R", "#FF6B77", "°C", scaleGroup: "cutter-temperature", scaleMinimum: 0, scaleMaximum: 50),
            Series("cutter_left_mos_temp", "MOS ножа L", "#D89528", "°C", scaleGroup: "cutter-mos-temperature", scaleMinimum: 0, scaleMaximum: 50),
            Series("cutter_right_mos_temp", "MOS ножа R", "#B462CA", "°C", scaleGroup: "cutter-mos-temperature", scaleMinimum: 0, scaleMaximum: 50),
            Series("lift_temperature", "Подъём", "#F1B0FF", "°C", scaleGroup: "lift-temperature", scaleMinimum: 0, scaleMaximum: 50),
            Series("lift_mos_temperature", "MOS подъёма", "#FF9B73", "°C", scaleGroup: "lift-temperature", scaleMinimum: 0, scaleMaximum: 50));
        SetTemperatureScale(DischargeTemperatureChart);
        DischargeUnifiedChart.Unit = "A";
        DischargeUnifiedChart.RightUnit = "V / % / °C / W";
        DischargeUnifiedChart.FixedMinimum = null;
        DischargeUnifiedChart.MinimumSpan = 0.2;
        DischargeUnifiedChart.ShowStatistics = false;
        DischargeUnifiedChart.ShowHiddenSeriesInLegend = false;
        DischargeUnifiedChart.MultiTrackMode = true;
        DischargeUnifiedChart.Configure(
            Series("discharge_current", "Ток батареи со знаком", "#5CA9FF", "A", false, ChartSeriesRenderMode.Line,
                scaleGroup: "total-current", highlightUnexpectedZero: true,
                activeThreshold: 0.10, zeroThreshold: 0.05),
            Series("wheel_lf", "Колесо LF", "#45D49D", "A оценка", scaleGroup: "motor-current"),
            Series("wheel_rf", "Колесо RF", "#8DC8FF", "A оценка", scaleGroup: "motor-current"),
            Series("wheel_lb", "Колесо LR", "#FFB648", "A оценка", scaleGroup: "motor-current"),
            Series("wheel_rb", "Колесо RR", "#E879F9", "A оценка", scaleGroup: "motor-current"),
            Series("cutter_left", "Нож L", "#B4F06A", "A оценка", scaleGroup: "motor-current"),
            Series("cutter_right", "Нож R", "#FF6B77", "A оценка", scaleGroup: "motor-current"),
            Series("lift", "Подъём", "#7DD3FC", "A оценка", scaleGroup: "motor-current"),
            Series("voltage", "Напряжение", "#45D49D", "V", true, scaleGroup: "battery-voltage", scaleMinimum: 18, scaleMaximum: 26),
            Series("soc", "SOC", "#FFB648", "%", true, ChartSeriesRenderMode.Line, scaleGroup: "battery-soc", scaleMinimum: 0, scaleMaximum: 100),
            Series("power", "Мощность со знаком", "#E879F9", "W", true, scaleGroup: "battery-power"),
            Series("battery_temperature", "T батареи", "#B4F06A", "°C", true, scaleGroup: "temperature", scaleMinimum: 0, scaleMaximum: 50));

        LidarHealthChart.Unit = "°C";
        LidarHealthChart.RightUnit = "value";
        LidarHealthChart.FixedMinimum = 0;
        SystemTemperatureChart.ShowStatistics = false;
        SystemTemperatureChart.FixedMinimum = 0;
        SystemTemperatureChart.FixedMaximum = 80;
        SystemTemperatureChart.Configure(
            Series("cpu_temperature", "CPU / X3", "#FFB648", "°C", scaleGroup: "temperature", scaleMinimum: 0, scaleMaximum: 80),
            Series("mcu_temperature", "MCU / SoC", "#5CA9FF", "°C", scaleGroup: "temperature", scaleMinimum: 0, scaleMaximum: 80),
            Series("imu_temperature", "IMU", "#45D49D", "°C", scaleGroup: "temperature", scaleMinimum: 0, scaleMaximum: 80),
            Series("emmc_temperature", "eMMC", "#E879F9", "°C", scaleGroup: "temperature", scaleMinimum: 0, scaleMaximum: 80));
        SystemComputeChart.ShowStatistics = false;
        SystemComputeChart.Configure(
            Series("cpu_load", "CPU", "#FFB648", "%", scaleGroup: "percent", scaleMinimum: 0, scaleMaximum: 100),
            Series("memory", "RAM", "#5CA9FF", "%", scaleGroup: "percent", scaleMinimum: 0, scaleMaximum: 100),
            Series("emmc", "eMMC", "#E879F9", "%", scaleGroup: "percent", scaleMinimum: 0, scaleMaximum: 100));
        SystemImuChart.MultiTrackMode = true;
        SystemImuChart.ShowStatistics = false;
        SystemImuChart.Configure(
            Series("accel_x", "Accel X", "#45D49D", scaleGroup: "acceleration"),
            Series("accel_y", "Accel Y", "#5CA9FF", scaleGroup: "acceleration"),
            Series("accel_z", "Accel Z", "#E879F9", scaleGroup: "acceleration"),
            Series("gyro", "Gyro", "#FF6B77", scaleGroup: "gyro"),
            Series("pitch", "Pitch", "#7DD3FC", "°", scaleGroup: "orientation"),
            Series("roll", "Roll", "#FFB648", "°", scaleGroup: "orientation"),
            Series("tilt", "Tilt", "#B4F06A", "°", scaleGroup: "orientation"));
        SystemNetworkChart.FixedMinimum = -120;
        SystemNetworkChart.FixedMaximum = -20;
        SystemNetworkChart.ShowStatistics = false;
        SystemNetworkChart.Configure(
            Series("bluetooth", "Bluetooth", "#5CA9FF", "dBm"),
            Series("wifi", "Wi‑Fi", "#45D49D", "dBm"),
            Series("cellular", "4G", "#FFB648", "dBm"));

        LidarHealthChart.FixedMaximum = 80;
        LidarHealthChart.WarningAbove = 65;
        LidarHealthChart.Configure(
            Series("lidar_temperature", "Температура", "#45D49D", "°C", false,
                ChartSeriesRenderMode.Line),
            Series("lidar_pps", "PPS", "#5CA9FF", null, true),
            Series("lidar_blind", "Слепая зона", "#FFB648", null, true));
        LidarStateChart.ShowStatistics = false;
        LidarStateChart.Configure(
            Series("lidar_uart", "UART", "#5CA9FF", null, false, ChartSeriesRenderMode.Column, true),
            Series("lidar_sleep", "Sleep", "#8294AA", null, false, ChartSeriesRenderMode.Column, true),
            Series("lidar_restart", "Restart", "#FFB648", null, false, ChartSeriesRenderMode.Column, true),
            Series("lidar_error", "Errors", "#FF6B77", null, false, ChartSeriesRenderMode.Column, true,
                normalState: 0));
    }

    private static void SetTemperatureScale(RealtimeChart chart)
    {
        chart.FixedMinimum = 0;
        chart.FixedMaximum = 50;
        chart.TickCount = 10;
        chart.WarningAbove = 45;
    }

    public void ConfigureTelemetryPerformance(bool mini)
    {
        var limit = mini ? 2500 : 6000;
        foreach (var chart in NamedControls<RealtimeChart>()) chart.MaximumStoredSamplesPerSeries = limit;
        SystemPerformanceText.Text = mini
            ? "LUBA Mini · UI телеметрии ограничен 5 Гц · графики до 2500 точек/серия"
            : "UI телеметрии ограничен 5 Гц · графики до 6000 точек/серия";
    }

    public void ApplyPerformanceStats(BlePerformanceSnapshot snapshot, double uiUpdatesPerSecond)
    {
        SystemPerformanceText.Text = $"Пакеты/с {snapshot.PacketsPerSecond:0.0} · UI/с {uiUpdatesPerSecond:0.0} · " +
                                     $"очередь {snapshot.DecodeQueueSize} · обработка {snapshot.AverageDecodeMilliseconds:0.00} мс";
        SystemPerformanceText.Foreground = snapshot.DecodeQueueSize > 100 || snapshot.AverageDecodeMilliseconds > 25
            ? (MediaBrush)FindResource("WarnBrush") : (MediaBrush)FindResource("MutedBrush");
    }

    public void ShowAndActivate(Window owner, string? node = null)
    {
        var mode = node?.ToLowerInvariant() ?? "monitor";
        NodeTabs.SelectedItem = mode switch
        {
            "tests" => NodeTabs.Items[1],
            "monitor" or "power" => NodeTabs.Items[1],
            "parking" => ParkingChargeTestTab,
            // The cycle-lift navigation must open the full lift workspace:
            // cycle count, pause, step, live cards and charts are hosted in LiftTestTab.
            "lift-cycle" => LiftTestTab,
            "testing" => TestingLabTab,
            "stress" => StressTestTab,
            "charging" => ChargingTestTab,
            "discharge" => DischargeTestTab,
            "wheel" => WheelTestTab,
            "cutting" => CuttingTab,
            "lift" => LiftTestTab,
            "positioning" or "rtk" => PositioningTestTab,
            "lidar" => PositioningTestTab,
            "systems" or "electronics" => SystemMonitorTab,
            "mamosuite" or "factory" => MamoSuiteLabTab,
            "battery" or "bms" => SystemMonitorTab,
            "ai" or "logs" => AiDiagnosticsTab,
            "forensic" => ForensicLabTab,
            "analyzer" => LogAnalysisTab,
            "history" => ErrorHistoryTab,
            _ => NodeTabs.SelectedItem
        };
        if (mode is "battery" or "bms")
            Dispatcher.InvokeAsync(() => ElectronicsBatteryCard.BringIntoView(),
                System.Windows.Threading.DispatcherPriority.Loaded);
        NavigationChanged?.Invoke(mode);
        owner.Activate();
    }

    private void ApplyFirmwareModuleSnapshot(RobotSnapshot snapshot)
    {
        if (snapshot.FirmwareModules is not { Count: > 0 } received) return;
        // Setting DataGrid.ItemsSource forces expensive WPF materialization even
        // while the separate NodesWindow is hidden. Wait until a visible
        // electronics session; the next routine snapshot will fill the grid.
        if (!IsVisible) return;
        var hm442 = _robotProfile.HardwareCode is "HM442" or "LB2PL" ||
                    Luba3FirmwareReferenceCatalog.HasLuba3FirmwareSignature(received.Select(x => x.Name));
        // A valid HM442 identity is decisive; the shared LB2PL prefix is NOT a LUBA 2 signal.
        var fingerprint = (hm442 ? "HM442:" : "OTHER:") +
            string.Join("|", received.Select(x => x.Name + "=" + x.Version));
        if (string.Equals(_lastFirmwareModuleFingerprint, fingerprint, StringComparison.Ordinal)) return;
        _lastFirmwareModuleFingerprint = fingerprint;
        var rows = Luba3FirmwareReferenceCatalog.DescribeReceivedModules(received, hm442);
        Luba3FirmwareModulesGrid.ItemsSource = rows;
        Luba3FirmwareInfoText.Text = hm442
            ? $"LUBA 3 / HM442 / LB2PL · {rows.Count} реально заявленных модулей · сравнение с архивом VA 2.3.31.69"
            : $"{rows.Count} модулей от робота · профиль HM442 не подтверждён; сравнение с пакетом LUBA 3 отключено";
    }

    public void ApplySnapshot(RobotSnapshot snapshot)
    {
        var now = DateTimeOffset.Now;
        if (snapshot.WifiRssi is not null)
            MarkElectronicsModuleLive("PDT_WIFI", $"Wi-Fi RSSI {snapshot.WifiRssi} dBm", now);
        if (snapshot.CellularRssi is not null)
            MarkElectronicsModuleLive("PDT_4G", $"4G RSSI {snapshot.CellularRssi} dBm", now);
        if (!string.IsNullOrWhiteSpace(snapshot.LoraNumber))
            MarkElectronicsModuleLive("PDT_LORA", "LoRa · номер получен", now);
        if (snapshot.GnssR is not null || snapshot.GpsStars is not null ||
            snapshot.RtkRobotSignal is not null)
            MarkElectronicsModuleLive("PDT_DEVICE_RTK", "GNSS / RTK · телеметрия RX", now);
        ApplyFirmwareModuleSnapshot(snapshot);
        snapshot = MergePositioningSnapshot(snapshot, now);
        // PDT_INFO 7 supplies verified rover, base and co-view satellite counts
        // independently of the incomplete legacy regular-state GNSS layout.
        // Never map its unknown RTK connection/status integers to FIX/FLOAT.
        if (_lastPdt7At is { } rtkModuleAt && (now - rtkModuleAt).TotalSeconds is >= 0 and <= 130)
        {
            int? Sat(string key)
            {
                if (!_pdtRtkFields.TryGetValue(key, out var raw) ||
                    !int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var count) ||
                    count is < 0 or > 120) return null;
                return count;
            }
            snapshot = snapshot with
            {
                GnssR = snapshot.GnssR ?? Sat("rtk_rover_stars"),
                GnssBl1 = snapshot.GnssBl1 ?? Sat("rtk_station_l1_stars"),
                GnssBl2 = snapshot.GnssBl2 ?? Sat("rtk_station_l2_stars"),
                GnssCl1 = snapshot.GnssCl1 ?? Sat("rtk_co_l1_stars"),
                GnssCl2 = snapshot.GnssCl2 ?? Sat("rtk_co_l2_stars")
            };
        }
        if (_stressRecording && _activeStressRun is not null && !string.IsNullOrWhiteSpace(snapshot.Firmware))
            _activeStressRun.Firmware ??= snapshot.Firmware;
        ObserveStressPositioning(snapshot, now);
        UpdateAutoMapPosition(snapshot, now);
        _lastRobotSystemStatus = snapshot.SystemStatus;
        _lastChargeState = snapshot.ChargeState;
        RobotStateNodeText.Text = snapshot.SystemText;
        SocNodeText.Text = snapshot.BatteryPercent is null ? "— %" : $"{snapshot.BatteryPercent}%";
        RtkNodeText.Text = snapshot.RtkText +
                           (snapshot.GpsStars is null ? string.Empty : $" · GPS {snapshot.GpsStars}") +
                           (snapshot.L2Stars is null ? string.Empty : $" · L2 {snapshot.L2Stars}");
        PositioningRtkText.Text = snapshot.RtkText;
        RtkExtendedInfoText.Text =
            $"pos_level {snapshot.PositionLevel?.ToString(CultureInfo.InvariantCulture) ?? "—"} · age {snapshot.RtkAge?.ToString(CultureInfo.InvariantCulture) ?? "—"} · std lat/lon {snapshot.RtkLatitudeStdRaw?.ToString(CultureInfo.InvariantCulture) ?? "—"}/{snapshot.RtkLongitudeStdRaw?.ToString(CultureInfo.InvariantCulture) ?? "—"}\n" +
            $"top4 mean {snapshot.RtkTop4TotalMean?.ToString(CultureInfo.InvariantCulture) ?? "—"} · co-view {snapshot.RtkCoViewStars?.ToString(CultureInfo.InvariantCulture) ?? "—"} · rtcm_ready {snapshot.RtkRtcmReady?.ToString(CultureInfo.InvariantCulture) ?? "—"} · reset {snapshot.RtkReset?.ToString(CultureInfo.InvariantCulture) ?? "—"}\n" +
            $"LoRa {snapshot.RtkLoraInfo ?? "—"}\nMQTT RTK {snapshot.RtkMqttInfo ?? "—"}\nScore {snapshot.RtkScoreInfo ?? "—"}";
        SetRtkSignalQuality(PositioningRtkQualityText, snapshot);
        SetGnssAntennaReadout(PositioningSatellitesText, snapshot);
        SetSatelliteIndicator(PositioningGnssRDot, PositioningGnssRText, snapshot.GnssR);
        SetSatelliteIndicator(PositioningGnssBl1Dot, PositioningGnssBl1Text, snapshot.GnssBl1);
        SetSatelliteIndicator(PositioningGnssBl2Dot, PositioningGnssBl2Text, snapshot.GnssBl2);
        SetSatelliteIndicator(PositioningGnssCl1Dot, PositioningGnssCl1Text, snapshot.GnssCl1);
        SetSatelliteIndicator(PositioningGnssCl2Dot, PositioningGnssCl2Text, snapshot.GnssCl2);
        SetSatelliteIndicator(MonitorGnssRDot, MonitorGnssRText, snapshot.GnssR);
        SetSatelliteIndicator(MonitorGnssBl1Dot, MonitorGnssBl1Text, snapshot.GnssBl1);
        SetSatelliteIndicator(MonitorGnssBl2Dot, MonitorGnssBl2Text, snapshot.GnssBl2);
        SetSatelliteIndicator(MonitorGnssCl1Dot, MonitorGnssCl1Text, snapshot.GnssCl1);
        SetSatelliteIndicator(MonitorGnssCl2Dot, MonitorGnssCl2Text, snapshot.GnssCl2);
        var linkState = RtkLinkState(snapshot);
        UpdatePositioningConnectChecking(snapshot, now);
        RobotGnssSignalText.Text = $"GNSS РОБОТА · {snapshot.RtkText}\nBL1 {snapshot.GnssBl1?.ToString(CultureInfo.InvariantCulture) ?? "—"} · BL2 {snapshot.GnssBl2?.ToString(CultureInfo.InvariantCulture) ?? "—"}";
        BaseGnssSignalText.Text = $"GNSS RTK · НЕТ ДАННЫХ\nCL1 {snapshot.GnssCl1?.ToString(CultureInfo.InvariantCulture) ?? "—"} · CL2 {snapshot.GnssCl2?.ToString(CultureInfo.InvariantCulture) ?? "—"}";
        RtkLinkSignalText.Text = $"РОБОТ ↔ RTK · {linkState.Label}\ncorrection age {snapshot.RtkAge?.ToString(CultureInfo.InvariantCulture) ?? "—"}";
        RobotGnssSignalText.Foreground = (MediaBrush)FindResource(RtkStateBrush(snapshot.RtkStatus));
        BaseGnssSignalText.Foreground = (MediaBrush)FindResource(snapshot.GnssCl1 is null && snapshot.GnssCl2 is null ? "MutedBrush" : "TextBrush");
        RtkLinkSignalText.Foreground = (MediaBrush)FindResource(linkState.Brush);
        RobotGnssSignalText.ToolTip = "Показывается только подтверждённое GNSS-состояние робота и реальные числовые параметры приёмника.";
        BaseGnssSignalText.ToolTip = "Отдельное состояние GNSS базовой станции в текущем протоколе не подтверждено. CL1/CL2 отображаются только как реальные числовые параметры, если они пришли.";
        RtkLinkSignalText.ToolTip = "Связь считается подтверждённой только по свежим RTK corrections/correction age вместе с FIX/FLOAT. Номер LoRa сам по себе не является признаком связи.";
        PositioningVioText.Text = DescribeVio(snapshot.VioQualityStatus) +
            (snapshot.VioX is null ? string.Empty : $"\nX {snapshot.VioX:0.0} · Y {snapshot.VioY:0.0} · курс {snapshot.VioHeading:0.0}°") +
            (snapshot.VioTrackedFeatures is null ? string.Empty : $"\nпризнаки {snapshot.VioTrackedFeatures}/{snapshot.VioDetectedFeatures}");
        PositioningInsText.Text = snapshot.InsStatus switch
        {
            null => "Нет подтверждённого состояния",
            0 => "Нет позиционирования",
            1 => "Инициализация",
            2 => "Слияние датчиков активно",
            3 => "Ошибка визуального сигнала",
            _ => "Неизвестно"
        };
        if (!string.IsNullOrWhiteSpace(_liveLoraClientNumber))
        {
            PositioningLoraText.Text = _liveLoraClientNumber;
            PositioningLoraText.Foreground = (MediaBrush)FindResource("AccentBrush");
            SetSignalDot(PositioningLoraDot, "AccentBrush");
            MonitorLoraText.Text = _liveLoraClientNumber;
            MonitorLoraText.Foreground = (MediaBrush)FindResource("AccentBrush");
            SetSignalDot(MonitorLoraDot, "AccentBrush");
        }
        else
        {
            // RTK FIX/FLOAT is not a confirmed LoRa connection state. Do not invent a client
            // number or reuse one from another robot: until a real source answers, keep this explicit.
            PositioningLoraText.Text = "НОМЕР НЕ ПОЛУЧЕН";
            PositioningLoraText.Foreground = (MediaBrush)FindResource("MutedBrush");
            SetSignalDot(PositioningLoraDot, "MutedBrush");
            MonitorLoraText.Text = "НОМЕР НЕ ПОЛУЧЕН";
            MonitorLoraText.Foreground = (MediaBrush)FindResource("MutedBrush");
            SetSignalDot(MonitorLoraDot, "MutedBrush");
        }
        PositioningLidarText.Text = string.IsNullOrWhiteSpace(snapshot.LidarFirmware)
            ? (_robotProfile.Capabilities.Lidar ? "Ожидание данных" : "Не поддерживается")
            : $"Подключён · {snapshot.LidarFirmware}";
        var monitorIns = snapshot.InsStatus switch
        {
            2 => "АКТИВНО",
            1 => "ИНИЦИАЛИЗАЦИЯ",
            0 => "НЕТ ПОЗИЦИИ",
            3 => "ОШИБКА",
            _ => "НЕИЗВЕСТНО"
        };
        MonitorPositionRtkText.Text = snapshot.RtkText;
        MonitorPositionVioText.Text = snapshot.VioText;
        MonitorPositionInsText.Text = monitorIns;
        SetGnssAntennaReadout(MonitorPositionSatellitesText, snapshot, inline: true);
        SetGnssAntennaReadout(MonitorSchemeSatellitesText, snapshot);
        SetAgcInlineReadout(MonitorPositionAgcText);
        SetAgcInlineReadout(MonitorSchemeAgcText, multiline: true);
        SetMonitorSchemePositionReadout(snapshot, monitorIns);
        SetRtkSignalQuality(MonitorSchemeRtkQualityText, snapshot);
        if (snapshot.WifiConnected is false)
            SetConnectionInfo(CheckWifiDot, CheckWifiText, "OFFLINE", "MutedBrush",
                "Не подключён к Wi-Fi: это состояние сети, а не доказательство отказа модуля.");
        else
            SetConnectionCheck(CheckWifiDot, CheckWifiText, snapshot.WifiConnected);
        if (snapshot.CellularConnected is false)
            SetConnectionInfo(Check4GModuleDot, Check4GModuleText, "OFFLINE", "MutedBrush",
                "Не подключён к 4G: это состояние сети, а не доказательство отказа модема.");
        else
            SetConnectionCheck(Check4GModuleDot, Check4GModuleText, snapshot.CellularConnected);
        SetConnectionCheck(CheckIrSensorDot, CheckIrSensorText,
            _lastStationIrProbeAt is { } irAt && (now - irAt).TotalSeconds is >= 0 and <= 8 ? true : null,
            snapshot.SensorStatus is { } sensorRaw
                ? $"Общий sensorStatus RAW={sensorRaw}; он не доказывает работоспособность IR. PASS — только при фактических числовых данных PDT 62."
                : "IR: ожидаются фактические числовые данные read-only PDT 62; ACK-only не доказывает исправность датчика.");
        if (snapshot.RtkStatus is null && snapshot.RtkAge is null)
            SetConnectionCheck(CheckRtkDot, CheckRtkText, null);
        else if (HasConfirmedRtkLink(snapshot))
            SetConnectionCheck(CheckRtkDot, CheckRtkText, true,
                "Подтверждены актуальные RTK-поправки: это проверка канала, а не аппаратный самотест GNSS.");
        else
            SetConnectionInfo(CheckRtkDot, CheckRtkText, "ВНИМАНИЕ", "WarnBrush",
                "Нет подтверждённых актуальных поправок RTK. FLOAT или отсутствие коррекций сами по себе не доказывают неисправность.");
        // LoRa number is configuration only; it must never be promoted to an active-link check.
        SetConnectionCheck(CheckLoraDot, CheckLoraText, null);
        // Camera is a communication check only.  Presence of VIO/VSLAM telemetry proves the
        // visual module is responding; no invented front/rear/stream states are shown.
        var cameraTelemetryPresent = snapshot.VioStatus is not null || snapshot.VslamStatus is not null || snapshot.VioTrackedFeatures is not null;
        SetConnectionCheck(CheckCameraDot, CheckCameraText, cameraTelemetryPresent ? true : null,
            "LIVE VIO/VSLAM: визуальный модуль передаёт телеметрию, но отдельные камеры этим не протестированы.");
        if (snapshot.SelfCheckStatus is { } nativeSelfCheck)
        {
            _lastNativeMotorSelfCheckAt = now;
            if (nativeSelfCheck == 10)
                _nativeWheelSelfCheckFault = _nativeCutterSelfCheckFault = false;
            else if (nativeSelfCheck == 26) _nativeWheelSelfCheckFault = true;
            else if (nativeSelfCheck == 27) _nativeCutterSelfCheckFault = true;
        }
        RefreshMotorSelfChecks(now);
        if (_stressRecording)
        {
            if (cameraTelemetryPresent)
                ObserveStressElectronicsSample(new Dictionary<string, double> { ["camera_active"] = 1 }, now, "camera");
            if (snapshot.SensorStatus is { } sensorStatus)
                ObserveStressElectronicsSample(new Dictionary<string, double> { ["sensor_status"] = sensorStatus }, now, "sensor");
        }
        ApplyPositioningStatusColors(snapshot);
        if (snapshot.RtkStatus is not null || snapshot.GnssR is not null || snapshot.GnssBl1 is not null || snapshot.GnssBl2 is not null)
        {
            PulseFreshness(PositioningRtkDot, "positioning-gnss", now);
            PulseFreshness(MonitorPositionRtkDot, "monitor-gnss", now);
        }
        var liveRtkLink = HasConfirmedRtkLink(snapshot);
        SetPulsing(RtkLinkSignalText, liveRtkLink, 0.95);
        SetPulsing(MonitorPositionRtkText, liveRtkLink, 0.95);
        SetPulsing(PositioningVioDot, snapshot.VioQualityStatus == 2, 1.20);
        SetPulsing(MonitorPositionVioDot, snapshot.VioQualityStatus == 2, 1.20);
        SetPulsing(PositioningInsDot, snapshot.InsStatus == 2, 1.35);
        SetPulsing(MonitorPositionInsDot, snapshot.InsStatus == 2, 1.35);
        MonitorSchemeLidarBorder.Visibility = _robotProfile.Capabilities.Lidar
            ? Visibility.Visible : Visibility.Collapsed;
        MonitorSchemeLidarText.Text = _robotProfile.Capabilities.Lidar
            ? $"◎ LiDAR\n{(string.IsNullOrWhiteSpace(snapshot.LidarFirmware) ? "ожидание" : snapshot.LidarFirmware)}"
            : "◎ LiDAR\nне поддерживается";
        double? measuredAverageRpm = _leftCutterRpm > 0 || _rightCutterRpm > 0
            ? (_leftCutterRpm + _rightCutterRpm) / 2d
            : snapshot.CutterRpm is { } snapshotRpm ? NormalizeCutterRpmValue(snapshotRpm) : null;
        CutterOverviewNodeText.Text = measuredAverageRpm is null ? "— rpm" : $"{measuredAverageRpm:0.0} rpm avg";
        LiftOverviewNodeText.Text = snapshot.KnifeHeight is null ? "— мм" : $"{snapshot.KnifeHeight:0.0} мм";
        FirmwareNodeText.Text = snapshot.Firmware ?? "—";
        if (!string.IsNullOrWhiteSpace(snapshot.LidarFirmware))
        {
            LidarStatusText.Text = $"Подключён · {snapshot.LidarFirmware}";
            LidarHealthBorder.BorderBrush = (MediaBrush)FindResource("AccentBrush");
        }
        var usage = snapshot.BladeUsedSeconds is null
            ? "наработка —"
            : $"наработка {FormatDuration(snapshot.BladeUsedSeconds.Value)}";
        var warning = snapshot.BladeWarnSeconds is null
            ? string.Empty
            : $" · интервал {FormatDuration(snapshot.BladeWarnSeconds.Value)}";
        CutterModeAndUsageText.Text = $"{usage}{warning}";
        MaintenanceUsageText.Text =
            $"Mileage {(snapshot.TotalMileageMeters is null ? "—" : FormatMileage(snapshot.TotalMileageMeters, "m"))} · Work time {(snapshot.TotalWorkSeconds is null ? "—" : FormatDuration(snapshot.TotalWorkSeconds.Value))} · Battery cycles {snapshot.BatteryCycles?.ToString(CultureInfo.InvariantCulture) ?? "—"}\n" +
            $"Blade used {(snapshot.BladeUsedSeconds is null ? "—" : FormatDuration(snapshot.BladeUsedSeconds.Value))} · Blade interval {(snapshot.BladeWarnSeconds is null ? "—" : FormatDuration(snapshot.BladeWarnSeconds.Value))}";
        var navigation = new Dictionary<string, double>();
        if (snapshot.RtkStatus is not null) navigation["rtk_status"] = snapshot.RtkStatus.Value;
        if (snapshot.VioQualityStatus is not null) navigation["vio_status"] = snapshot.VioQualityStatus.Value;
        AddGnssValues(navigation, snapshot);
        AddRtkSignalValues(navigation, snapshot);
        if (snapshot.SystemStatus is not null) navigation["system_status"] = snapshot.SystemStatus.Value;
        if (snapshot.ChargeState is not null) navigation["charge_state"] = snapshot.ChargeState.Value;
        if (snapshot.BatteryPercent is not null) navigation["battery_percent"] = snapshot.BatteryPercent.Value;
        if (_monitorRecording && navigation.Count > 0)
            MonitorNavigationChart.AddSample(now, navigation);
        if (navigation.Count > 0)
        {
            var positioningState = new Dictionary<string, double>();
            if (snapshot.RtkStatus is not null) positioningState["rtk_status"] = snapshot.RtkStatus.Value;
            if (snapshot.VioQualityStatus is not null)
                positioningState["vio_status"] = snapshot.VioQualityStatus.Value;
            if (snapshot.InsStatus is not null) positioningState["ins_status"] = snapshot.InsStatus.Value;
            AddRtkSignalValues(positioningState, snapshot);
            if (positioningState.Count > 0) PositioningStateChart.AddSample(now, positioningState);
            var satellites = new Dictionary<string, double>();
            AddGnssValues(satellites, snapshot);
            if (satellites.Count > 0) PositioningSatelliteChart.AddSample(now, satellites);
        }
        if (_complexRecording &&
            (_activeComplexKind is ComplexScenarioKind.PositionRecovery or ComplexScenarioKind.ParkingCharge) &&
            navigation.Count > 0)
        {
            ComplexMotorChart.AddSample(now, navigation);
            _complexTestWindow?.AddNavigationSample(now, navigation);
        }
        UpdateRobotOperatingState(now, snapshot.SystemText);
        Touch();
    }

    private static bool HasConfirmedRtkLink(RobotSnapshot snapshot) =>
        snapshot.RtkStatus is 4 or 5 && snapshot.RtkAge is >= 0 and <= 10;

    private static (string Label, string Brush) RtkLinkState(RobotSnapshot snapshot)
    {
        if (snapshot.RtkStatus is null && snapshot.RtkAge is null)
            return ("НЕТ ДАННЫХ", "MutedBrush");
        return HasConfirmedRtkLink(snapshot)
            ? ("СВЯЗЬ", "AccentBrush")
            : ("НЕТ СВЯЗИ", "ErrorBrush");
    }

    private static string RtkStateBrush(int? status) => status switch
    {
        null => "MutedBrush",
        4 => "AccentBrush",
        5 => "WarnBrush",
        1 or 2 => "WarnBrush",
        _ => "ErrorBrush"
    };

    private async void StartAutoMapButton_Click(object sender, RoutedEventArgs e)
    {
        if (!double.TryParse(AutoMapDurationBox.Text.Replace(',', '.'), NumberStyles.Float,
                CultureInfo.InvariantCulture, out var minutes) || minutes is < 1 or > 240)
        {
            MessageBox.Show(this, "Укажите продолжительность от 1 до 240 минут.", "Auto Map Run",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (StartAutoMapRunRequested is null) return;
        var variant = _robotProfile.Capabilities.Lidar
            ? AutoMapRunVariant.VisionNoStar
            : AutoMapRunVariant.OutdoorRtk;
        var confirmation = MessageBox.Show(this,
            $"Робот должен стоять на зарядной станции, иметь статус Ready и свободную зону минимум 2×2 м.\n\nБудет отправлена восстановленная из MamoSuite команда {variant}. Остановите тест, если робот ведёт себя неправильно. Продолжить?",
            "Auto Map Run · экспериментальный протокол", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (confirmation != MessageBoxResult.Yes) return;
        StartAutoMapButton.IsEnabled = false;
        AutoMapStatusText.Text = "Включаю PDT и отправляю штатную команду Auto Map Run…";
        try
        {
            var ownerLora = ClientLoraNumberBox.Text.Trim();
            var serviceLora = TestLoraNumberBox.Text.Trim();
            var switchLora = TemporaryLoraSwitchCheckBox.IsChecked == true;
            if (switchLora && ((!string.IsNullOrWhiteSpace(ownerLora) && !IsValidLoraNumber(ownerLora)) ||
                               !IsValidLoraNumber(serviceLora)))
                throw new InvalidOperationException("Укажите корректный LoRa сервисной RTK; номер владельца можно оставить пустым для автоматического чтения.");
            await StartAutoMapRunRequested.Invoke(new AutoMapRunRequest(TimeSpan.FromMinutes(minutes), variant,
                ownerLora, serviceLora, switchLora));
        }
        catch (Exception error)
        {
            StartAutoMapButton.IsEnabled = true;
            AutoMapStatusText.Text = $"Запуск не выполнен: {error.Message}";
            AutoMapStatusText.Foreground = (MediaBrush)FindResource("ErrorBrush");
            RuntimeNotificationRaised?.Invoke(AutoMapStatusText.Text, true);
            return;
        }
        _autoMapPoints.Clear();
        _autoMapDistance = 0;
        _autoMapStartedAt = DateTimeOffset.Now;
        _autoMapDuration = TimeSpan.FromMinutes(minutes);
        _autoMapRecording = true;
        AutoMapCanvas.Children.OfType<System.Windows.Shapes.Line>().ToList()
            .ForEach(line => AutoMapCanvas.Children.Remove(line));
        AutoMapRobotMarker.Visibility = Visibility.Collapsed;
        StopAutoMapButton.IsEnabled = true;
        AutoMapStatusText.Text = $"Команда {variant} отправлена · ожидаю штатный выезд; координаты и RTK наносятся на карту";
        AutoMapStatusText.Foreground = (MediaBrush)FindResource("AccentBrush");
        _autoMapTimer.Start();
        RuntimeNotificationRaised?.Invoke(TemporaryLoraSwitchCheckBox.IsChecked == true
            ? "Auto Map Run запущен с сервисной RTK; LoRa владельца будет восстановлен при любом завершении."
            : "Auto Map Run запущен без изменения LoRa.", false);
    }

    private async void StopAutoMapButton_Click(object sender, RoutedEventArgs e) =>
        await StopAutoMapRunAsync("Остановлено пользователем");

    private async void ResetAutoMapButton_Click(object sender, RoutedEventArgs e)
    {
        if (ResetAutoMapRunRequested is null) return;
        var variant = _robotProfile.Capabilities.Lidar
            ? AutoMapRunVariant.VisionNoStar : AutoMapRunVariant.OutdoorRtk;
        ResetAutoMapButton.IsEnabled = false;
        AutoMapStatusText.Text = "Сбрасываю остаточное состояние Auto Map Run…";
        try
        {
            await ResetAutoMapRunRequested.Invoke(variant);
            AutoMapStatusText.Text = "Сброс отправлен. Дождитесь состояния Ready и запускайте тест.";
            AutoMapStatusText.Foreground = (MediaBrush)FindResource("AccentBrush");
        }
        catch (Exception error)
        {
            AutoMapStatusText.Text = $"Сброс не выполнен: {error.Message}";
            AutoMapStatusText.Foreground = (MediaBrush)FindResource("ErrorBrush");
        }
        finally { ResetAutoMapButton.IsEnabled = true; }
    }

    private void UpdateAutoMapTimer()
    {
        if (!_autoMapRecording || _autoMapStartedAt is null) return;
        var elapsed = DateTimeOffset.Now - _autoMapStartedAt.Value;
        if (elapsed >= _autoMapDuration) _ = StopAutoMapRunAsync("Заданная продолжительность завершена");
        else AutoMapSummaryText.Text = $"Время {elapsed:hh\\:mm\\:ss} / {_autoMapDuration:hh\\:mm\\:ss} · точек {_autoMapPoints.Count} · расстояние {_autoMapDistance:0.0} м · RTK {_lastPositioningSnapshot?.RtkText ?? "—"}";
    }

    private async Task StopAutoMapRunAsync(string reason)
    {
        if (!_autoMapRecording) return;
        _autoMapRecording = false;
        _autoMapTimer.Stop();
        StopAutoMapButton.IsEnabled = false;
        AutoMapStatusText.Text = $"{reason}. Отправляю штатную команду завершения…";
        try
        {
            if (StopAutoMapRunRequested is not null) await StopAutoMapRunRequested.Invoke();
            AutoMapStatusText.Text = $"{reason}. Команда завершения отправлена; LoRa владельца восстановлен.";
        }
        catch (Exception error)
        {
            AutoMapStatusText.Text = $"{reason}. Ошибка завершения: {error.Message}. Отключение BLE повторит аварийную остановку.";
            RuntimeNotificationRaised?.Invoke(AutoMapStatusText.Text, true);
        }
        StartAutoMapButton.IsEnabled = true;
        AutoMapStatusText.Foreground = (MediaBrush)FindResource("MutedBrush");
    }

    private void UpdateAutoMapPosition(RobotSnapshot snapshot, DateTimeOffset time)
    {
        if (!_autoMapRecording || snapshot.VioX is null || snapshot.VioY is null) return;
        var point = (snapshot.VioX.Value, snapshot.VioY.Value, snapshot.RtkStatus, time);
        if (_autoMapPoints.Count > 0)
        {
            var previous = _autoMapPoints[^1];
            var segment = Math.Sqrt(Math.Pow(point.Item1 - previous.X, 2) + Math.Pow(point.Item2 - previous.Y, 2));
            if (segment < 50) _autoMapDistance += segment;
        }
        _autoMapPoints.Add(point);
        RenderAutoMap();
    }

    private void AutoMapCanvas_SizeChanged(object sender, SizeChangedEventArgs e) => RenderAutoMap();

    private void RenderAutoMap()
    {
        if (_autoMapPoints.Count == 0 || AutoMapCanvas.ActualWidth < 40 || AutoMapCanvas.ActualHeight < 40) return;
        AutoMapCanvas.Children.OfType<System.Windows.Shapes.Line>().ToList()
            .ForEach(line => AutoMapCanvas.Children.Remove(line));
        var origin = _autoMapPoints[0];
        var maxDelta = Math.Max(5, _autoMapPoints.Max(p => Math.Max(Math.Abs(p.X - origin.X), Math.Abs(p.Y - origin.Y))));
        var scale = Math.Min((AutoMapCanvas.ActualWidth - 60) / (maxDelta * 2), (AutoMapCanvas.ActualHeight - 60) / (maxDelta * 2));
        System.Windows.Point Map((double X, double Y, int? Rtk, DateTimeOffset Time) p) =>
            new(AutoMapCanvas.ActualWidth / 2 + (p.X - origin.X) * scale,
                AutoMapCanvas.ActualHeight / 2 - (p.Y - origin.Y) * scale);
        for (var index = 1; index < _autoMapPoints.Count; index++)
        {
            var a = Map(_autoMapPoints[index - 1]);
            var b = Map(_autoMapPoints[index]);
            AutoMapCanvas.Children.Insert(Math.Max(0, AutoMapCanvas.Children.Count - 1), new System.Windows.Shapes.Line
            {
                X1 = a.X, Y1 = a.Y, X2 = b.X, Y2 = b.Y, StrokeThickness = 3,
                Stroke = new SolidColorBrush(_autoMapPoints[index].Rtk switch
                {
                    4 => MediaColor.FromRgb(69, 212, 157),
                    5 => MediaColor.FromRgb(255, 182, 72),
                    _ => MediaColor.FromRgb(255, 74, 91)
                })
            });
        }
        var current = Map(_autoMapPoints[^1]);
        System.Windows.Controls.Canvas.SetLeft(AutoMapRobotMarker, current.X - AutoMapRobotMarker.Width / 2);
        System.Windows.Controls.Canvas.SetTop(AutoMapRobotMarker, current.Y - AutoMapRobotMarker.Height / 2);
        AutoMapRobotMarker.Visibility = Visibility.Visible;
    }

    private static string FirmwareValue(IReadOnlyDictionary<string, string> values, params string[] keys)
    {
        foreach (var key in keys)
            if (values.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value)) return value;
        return "—";
    }

    private static string NumericValue(IReadOnlyDictionary<string, double> values, string format, params string[] keys)
    {
        foreach (var key in keys)
            if (values.TryGetValue(key, out var value) && double.IsFinite(value))
                return value.ToString(format, CultureInfo.InvariantCulture);
        return "—";
    }

    private void RefreshFirmwareBmsDetails(BmsSnapshot snapshot)
    {
        var v = snapshot.Values;
        var cellValues = v.Where(item => item.Key.Contains("cell", StringComparison.OrdinalIgnoreCase) &&
                                          item.Key.Contains("vol", StringComparison.OrdinalIgnoreCase))
            .OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase)
            .Select(item => $"{item.Key}={item.Value}")
            .Take(12).ToArray();
        FirmwareBmsDetailsText.Text =
            $"Profile {snapshot.FirmwareProfile.DisplayName}\n" +
            $"SOC {FirmwareValue(v, "level", "soc")} · SOH {(snapshot.FirmwareProfile.NativeStateOfHealth ? FirmwareValue(v, "soh") : "N/A (not native-confirmed)")} · " +
            $"Cycles {(snapshot.FirmwareProfile.NativeCycleCount ? FirmwareValue(v, "cycle_times", "cycle_count") : "N/A (not native-confirmed)")}\n" +
            $"DesignCap {(snapshot.FirmwareProfile.NativeDesignCapacity ? FirmwareValue(v, "design_cap", "design_capacity") : "N/A")} · ChemID {FirmwareValue(v, "chem_id", "ChemID", "chemid")} · SocBQ {FirmwareValue(v, "soc_bq", "SocBQ", "socbq")}\n" +
            $"FW/HW {FirmwareValue(v, "softwareVer", "softwarever")}/{FirmwareValue(v, "hardwareVer", "hardwarever")} · Battery FW ID {FirmwareValue(v, "firmware_identify", "bat_fw_identfy", "bat_fw_identify")} · Charge state {FirmwareValue(v, "charge_state", "bat_charge_state")}\n" +
            $"Max charge/discharge {FirmwareValue(v, "maxChargeCurrent")}/{FirmwareValue(v, "maxDisChargeCurrent")} A\n" +
            $"Cells {(cellValues.Length == 0 ? "—" : string.Join(" · ", cellValues))}\n" +
            $"AFE V/I {FirmwareValue(v, "afe_voltage", "AFE_Volt", "afe_volt")}/{FirmwareValue(v, "afe_current", "AFE_Cur", "afe_cur")} · " +
            $"CFET/DFET {FirmwareValue(v, "CFET", "cfet")}/{FirmwareValue(v, "DFET", "dfet")}\n" +
            $"Temperatures {snapshot.TemperaturesText} · max BMS/MOS {FirmwareValue(v, "maxTemperature")}/{FirmwareValue(v, "maxChargeMosTemperature")} °C · Protection {snapshot.ProtectionText}";

        RefreshGroupedFirmwareBmsFields(v);
    }

    private void RefreshGroupedFirmwareBmsFields(IReadOnlyDictionary<string, string> values)
    {
        static string GroupFor(string key)
        {
            if (key.Contains("protect", StringComparison.OrdinalIgnoreCase) ||
                key.Contains("alarm", StringComparison.OrdinalIgnoreCase) ||
                key.Contains("error", StringComparison.OrdinalIgnoreCase) ||
                key.Contains("limit", StringComparison.OrdinalIgnoreCase) ||
                key.StartsWith("max", StringComparison.OrdinalIgnoreCase) ||
                key.StartsWith("min", StringComparison.OrdinalIgnoreCase))
                return "Protection/limits";
            if (key.Contains("temp", StringComparison.OrdinalIgnoreCase) ||
                key.Contains("mos", StringComparison.OrdinalIgnoreCase) ||
                key.Contains("bq", StringComparison.OrdinalIgnoreCase))
                return "Thermal/BQ";
            if (key.Contains("cell", StringComparison.OrdinalIgnoreCase) ||
                key.StartsWith("afe", StringComparison.OrdinalIgnoreCase))
                return "Cells/AFE";
            if (key.Contains("charg", StringComparison.OrdinalIgnoreCase) ||
                key.Contains("cfet", StringComparison.OrdinalIgnoreCase) ||
                key.Contains("dfet", StringComparison.OrdinalIgnoreCase))
                return "Charge/FET";
            if (key.Contains("version", StringComparison.OrdinalIgnoreCase) ||
                key.Contains("chem", StringComparison.OrdinalIgnoreCase) ||
                key.Contains("firmware", StringComparison.OrdinalIgnoreCase) ||
                key.Contains("hardware", StringComparison.OrdinalIgnoreCase))
                return "Identity";
            return "Pack/capacity";
        }

        var rows = values.OrderBy(item => GroupFor(item.Key), StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.Key, StringComparer.OrdinalIgnoreCase)
            .Select(item => new BmsRawFieldRow(GroupFor(item.Key), item.Key, item.Value,
                _detailedBmsFieldKeys.Contains(item.Key) ? "PDT53 LIVE*" : "PDT46/derived"))
            .ToArray();
        FirmwareBmsGroupedGrid.ItemsSource = rows;
        var age = _lastPdt53ReceivedAt is { } t
            ? (DateTimeOffset.Now - t).TotalSeconds : double.PositiveInfinity;
        FirmwareBmsSourceText.Text = double.IsPositiveInfinity(age)
            ? "PDT_INFO 53: NO DATA. Данные PDT 46 и вычисленные алиасы показаны отдельно; их нельзя выдавать за полный 46-field ответ."
            : age > 12
                ? $"PDT_INFO 53: STALE · последний реальный bat_req_ ответ {age:0} с назад · { _detailedBmsFieldKeys.Count } полей после нормализации. Остальные строки — PDT46/derived."
                : $"PDT_INFO 53: LIVE · реальный bat_req_ ответ {age:0} с назад · { _detailedBmsFieldKeys.Count } полей после нормализации. Все значения RAW до подтверждения масштаба.";
        FirmwareBmsSourceText.Foreground = (MediaBrush)FindResource(
            double.IsPositiveInfinity(age) || age > 12 ? "MutedBrush" : "AccentBrush");
        FirmwareBmsRawFieldsText.Text = rows.Length == 0
            ? "Нет данных батареи."
            : string.Join("\n", rows.Select(item =>
                $"{item.Name}: {item.RawValue} [{item.Source}]"));
    }

    private void RefreshFirmwareWheelDetails()
    {
        string Row(string prefix, string label) =>
            $"{label} speed {NumericValue(_latestWheelValues, "+0.000;-0.000;0.000", prefix + "WMSpe")} m/s · " +
            $"phase {NumericValue(_latestWheelValues, "+0.000;-0.000;0.000", prefix + "WMCur")} RAW · T {NumericValue(_latestWheelValues, "0.0", prefix + "WMTemp")} °C";
        var wAng = FiniteValue(_latestWheelValues, "WAng");
        FirmwareWheelDetailsText.Text = string.Join("\n", new[]
        {
            Row("lf", "LF"), Row("rf", "RF"), Row("lb", "LR"), Row("rb", "RR"),
            $"Angular drift {(wAng is null ? "—" : wAng.Value.ToString("+0.0000;-0.0000;0.0000", CultureInfo.InvariantCulture))} rad/s" +
            (wAng is null ? string.Empty : $" · {wAng.Value * 180d / Math.PI:+0.00;-0.00;0.00} °/s"),
            "LIVE CONFIRMED 130/24: WMCur = MotorPhaseCurrent; WMTemp = wheel-motor temperature.",
            "MOS1/MOS2/MOS3 / target / status / errors remain internal-record-only until their external transport is validated."
        });
    }

    private void RefreshFirmwareCuttingDetails()
    {
        string Row(string prefix, string label)
        {
            var speed = NumericValue(_latestCuttingValues, "+0;-0;0", prefix + "KMSpe");
            var phase = NumericValue(_latestCuttingValues, "0.000", prefix + "KMPhaseCur", prefix + "KMCur");
            var target = NumericValue(_latestCuttingValues, "0", prefix + "KMTargetSpe");
            var ext = NumericValue(_latestCuttingValues, "0", prefix + "KMStatus");
            return $"{label} · speed {speed} RPM · motor phase {phase} RAW" +
                   $" · target (если получен) {target} RPM · extended state {ext} RAW";
        }
        FirmwareCuttingDetailsText.Text =
            Row("l", "LEFT") + "\n" +
            Row("r", "RIGHT") + "\n" +
            "Стандартная live-команда 130/25: RPM и ток фазы. " +
            "Код PDT_INFO 4 cutter_motor_state показывает состояние всей режущей группы, " +
            "а не отдельные статусы ножей. Температуры не подставляются из ARCHIVE.";
    }

    private void RefreshFirmwareLiftDetails()
    {
        var current = FiniteValue(_latestLiftValues, "current");
        var moving = _liftDirection != "Остановлен";
        var currentText = current switch
        {
            null => "нет данных",
            0 when moving => "0 RAW (двигатель ДВИЖЕТСЯ: фактический ток не подтверждён)",
            _ => current.Value.ToString("0.000", CultureInfo.InvariantCulture) + " RAW"
        };
        FirmwareLiftDetailsText.Text =
            $"Height {NumericValue(_latestLiftValues, "0.0", "height")} мм · 130/43 current {currentText}\n" +
            $"Lift motor state (PDT_INFO 4) {(_pdtDriverFields.TryGetValue("lift_motor_state", out var raw) ? raw : "—")} RAW\n" +
            "При перемещении с нулевым ответом текущий канал 130/43 не является валидированным измерителем тока. " +
            "Отдельный ток мотора подъёма нельзя рассчитывать из суммарного тока BMS без остальных потребителей.\n" +
            "Limit / target / voltage / temperature / MOS: NO DATA, пока точный LIVE-транспорт не подтверждён.";
    }

    private void RefreshFirmwareChargingDetails()
    {
        // On the tested H723, 130/9, 130/62 and 130/67 may return ACK-only.
        // Do not keep empty Charger→IC and IC→Battery fields on the primary card.
        var station = _lastStationTemperature is { } actualStation
            ? actualStation.ToString("0.0", CultureInfo.InvariantCulture) + " °C · RX"
            : "NO DATA";
        var voltage = NumericValue(_latestBmsValues, "0.00", "voltage", "bat_voltage");
        var current = NumericValue(_latestBmsValues, "+0.00;-0.00;0.00", "current", "bat_current");
        var soc = NumericValue(_latestBmsValues, "0.0", "level", "bat_level");
        var measuredCircuit = _latestFirmwareChargerValues
            .Where(item => item.Key is "charger_voltage" or "charger_current" or "ic_battery_voltage"
                or "ic_battery_current" or "ic_temperature")
            .OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase)
            .Select(item => $"{item.Key}={item.Value:0.###} RAW").ToArray();
        FirmwareChargingDetailsText.Text =
            $"LIVE BMS: {voltage} V / {current} A · SOC {soc}%\n" +
            $"Температура станции {station}\n" +
            (measuredCircuit.Length > 0
                ? "Независимые поля контура (получен числовой RX):\n" +
                  string.Join(" · ", measuredCircuit) + "\n"
                : "Charger→IC / IC→Battery: NO DATA (130/9 и 130/67 вернули только ACK)\n") +
            "STATION IR 62: ACK не подтверждает фактическое измерение IR. " +
            "Ток аккумулятора нельзя выдавать за ток отдельной цепи зарядного устройства.";
    }

    private static string FirmwareNumericSummary(IReadOnlyDictionary<string, double> values)
    {
        var decoded = values.Where(item => !item.Key.Equals("reply_received", StringComparison.OrdinalIgnoreCase))
            .OrderBy(item => item.Key).Select(item => $"{item.Key}={item.Value:0.###}").Take(16).ToArray();
        return decoded.Length == 0 ? "reply received · numeric fields not decoded" : string.Join(" · ", decoded);
    }


    /// <summary>
    /// Real, lossless PDT_INFO module responses from the robot. Numeric telemetry
    /// still uses the existing typed flow. Raw states are NOT interpreted as faults,
    /// disconnections, FIX or healthy unless firmware semantics are established.
    /// </summary>
    public void ApplyPdtInfoObservation(PdtInfoObservation observation, DateTimeOffset time)
    {
        if (!Dispatcher.CheckAccess())
        {
            _ = Dispatcher.BeginInvoke(new Action(() => ApplyPdtInfoObservation(observation, time)));
            return;
        }
        if (observation.IsAuthoritative)
        {
            ApplyPdtInfoSnapshot(observation.Snapshot, time);
            return;
        }

        if (observation.Snapshot.PdtType == 54 && _connectCheckingBusy)
        {
            var delay = observation.Timing?.Total;
            MamoSuiteConnectivityStatusText.Text =
                $"{observation.Disposition.ToString().ToUpperInvariant()} RX" +
                (delay is null ? string.Empty : $" · {delay.Value:hh\\:mm\\:ss\\.fff}") +
                $" · sessionId={observation.Snapshot.SessionId} · ответ старой/неактуальной сессии; текущий PASS/FAIL не изменён";
            MamoSuiteConnectivityStatusText.Foreground = (MediaBrush)FindResource("WarnBrush");
        }
    }

    public void ApplyPdtInfoSnapshot(PdtInfoSnapshot info, DateTimeOffset time)
    {
        if (!Dispatcher.CheckAccess())
        {
            _ = Dispatcher.BeginInvoke(new Action(() => ApplyPdtInfoSnapshot(info, time)));
            return;
        }
        static string Value(IReadOnlyDictionary<string, string> values, string name) =>
            values.TryGetValue(name, out var raw) && !string.IsNullOrWhiteSpace(raw) ? raw : "—";
        static double? Numeric(IReadOnlyDictionary<string, string> values, string name) =>
            values.TryGetValue(name, out var raw) &&
            double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) &&
            double.IsFinite(n) ? n : null;

        var containsConnectRows = info.PdtType == 54 &&
            (info.Values.Keys.Any(key => key.StartsWith("PDT_", StringComparison.OrdinalIgnoreCase)) ||
             (info.Items?.Any(item =>
                 item.DataMessage.StartsWith("PDT_", StringComparison.OrdinalIgnoreCase)) ?? false));
        if (containsConnectRows) ApplyMamoSuiteConnectivitySnapshot(info, time);

        switch (info.PdtType)
        {
            case 4:
                _lastPdt4At = time;
                _pdtDriverFields.Clear();
                foreach (var field in info.Values) _pdtDriverFields[field.Key] = field.Value;
                WheelDriverStatusText.Text =
                    $"LIVE PDT_INFO 4 {time:HH:mm:ss} · моторные состояния RAW (код 1 ещё не означает PASS/FAIL)\n" +
                    $"LF={Value(info.Values, "fl_wheel_motor_state")}  RF={Value(info.Values, "fr_wheel_motor_state")}\n" +
                    $"LB={Value(info.Values, "bl_wheel_motor_state")}  RB={Value(info.Values, "br_wheel_motor_state")}\n" +
                    $"lift_state={Value(info.Values, "lift_motor_state")} · lift_height={Value(info.Values, "lift_motor_height_mm")} мм";
                CuttingDriverStatusText.Text =
                    $"LIVE PDT_INFO 4 · cutter_motor_state={Value(info.Values, "cutter_motor_state")} RAW (групповое состояние, не два индивидуальных статуса).";
                ElectronicsDriverBoardText.Text =
                    $"LIVE PDT_INFO 4 {time:HH:mm:ss} · DriverBoard RAW\n" +
                    $"SoC→MCU heartbeat {Value(info.Values, "soc2mcu_heart")} · collect installed {Value(info.Values, "collect_installed")} · collect motor state {Value(info.Values, "collect_motor_state")}\n" +
                    $"Ultrasonic sensors RAW: FL {Value(info.Values, "ultra_fl")} · FR {Value(info.Values, "ultra_fr")} · LEFT {Value(info.Values, "ultra_left")} · RIGHT {Value(info.Values, "ultra_right")}. " +
                    "Единицы и специальные значения дальности пока не подтверждены.";
                static string UltrasonicDisplay(string rawValue) =>
                    rawValue == "65535" ? "65535 RAW" : rawValue;
                var ultrasonicValues = new[]
                {
                    Value(info.Values, "ultra_fl"), Value(info.Values, "ultra_fr"),
                    Value(info.Values, "ultra_left"), Value(info.Values, "ultra_right")
                };
                if (UltrasonicAutoPollCheckBox.IsChecked == true || _manualUltrasonicProbe)
                {
                    UltrasonicFrontLeftText.Text = UltrasonicDisplay(ultrasonicValues[0]);
                    UltrasonicFrontRightText.Text = UltrasonicDisplay(ultrasonicValues[1]);
                    UltrasonicLeftText.Text = UltrasonicDisplay(ultrasonicValues[2]);
                    UpdateUltrasonicIllustration(ultrasonicValues);
                    UltrasonicRightText.Text = UltrasonicDisplay(ultrasonicValues[3]);
                    var ultrasonicReceived = ultrasonicValues.Count(value => value != "—");
                    var maxRaw = ultrasonicValues.Count(value => value == "65535");
                    UltrasonicSensorsStatusText.Text = ultrasonicReceived == 0
                        ? "NO DATA · PDT_INFO 4 получен без ultrasonic полей"
                        : maxRaw == ultrasonicReceived
                            ? $"RX {ultrasonicReceived}/4 · все каналы = 65535 RAW · это специальное/предельное значение, НЕ отображается как дистанция"
                            : $"TELEMETRY RX · {ultrasonicReceived}/4 каналов · {time:HH:mm:ss} · RAW" +
                              (maxRaw > 0 ? $" · 65535 RAW на {maxRaw} каналах" : string.Empty);
                    UltrasonicSensorsStatusText.Foreground =
                        (MediaBrush)FindResource(maxRaw > 0 ? "WarnBrush" :
                            ultrasonicReceived > 0 ? "AccentBrush" : "MutedBrush");
                }
                RefreshMotorSelfChecks(time);
                RefreshFirmwareWheelDetails();
                RefreshFirmwareCuttingDetails();
                RefreshFirmwareLiftDetails();
                break;
            case 5:
                _lastBumperProbeAt = time;
                var bumperFields = info.Values
                    .Where(item => !item.Key.Equals("reply_received", StringComparison.OrdinalIgnoreCase))
                    .Select(item => $"{item.Key}={item.Value}")
                    .ToArray();
                var bumperItems = info.Items?
                    .Where(item => !string.IsNullOrWhiteSpace(item.DataMessage))
                    .Select(item => item.DataMessage.Trim())
                    .ToArray() ?? [];
                var bumperRaw = bumperFields.Length > 0 ? string.Join(" · ", bumperFields) :
                    bumperItems.Length > 0 ? string.Join(" · ", bumperItems) :
                    string.IsNullOrWhiteSpace(info.RawText) ? "—" : info.RawText.Trim();
                FrontBumperRawText.Text = bumperRaw;
                UpdateBumperIllustration(info.Values);
                var bumperHasData = bumperRaw != "—";
                FrontBumperStatusText.Text = bumperHasData
                    ? $"TELEMETRY RX · {time:HH:mm:ss} · RAW · семантика состояния не додумывается"
                    : $"NO DATA · ответ получен {time:HH:mm:ss}, но полей состояния нет";
                FrontBumperStatusText.Foreground =
                    (MediaBrush)FindResource(bumperHasData ? "AccentBrush" : "MutedBrush");
                break;
            case 7:
                _lastPdt7At = time;
                _pdtRtkFields.Clear();
                foreach (var field in info.Values) _pdtRtkFields[field.Key] = field.Value;
                var header = $"PDT_INFO 7 · RX {time:HH:mm:ss} · LoRa ID {Value(info.Values, "lora_id")}\n" +
                    $"LoRa link={Value(info.Values, "lora_connection_status")} RAW · RTK link={Value(info.Values, "rtk_connect_state")} RAW\n" +
                    $"RTK status={Value(info.Values, "rtk_status")} RAW · rover quality={Value(info.Values, "rtk_rover_quality")} RAW · base quality={Value(info.Values, "rtk_station_quality")} RAW\n" +
                    $"Rover satellites {Value(info.Values, "rtk_rover_stars")} · Base L1/L2 {Value(info.Values, "rtk_station_l1_stars")}/{Value(info.Values, "rtk_station_l2_stars")} · Co-view L1/L2 {Value(info.Values, "rtk_co_l1_stars")}/{Value(info.Values, "rtk_co_l2_stars")}";
                RtkPdt7StatusText.Text = header;
                MonitorPdt7StatusText.Text = header;
                RtkPdt7StatusText.Foreground = (MediaBrush)FindResource("AccentBrush");
                MonitorPdt7StatusText.Foreground = (MediaBrush)FindResource("AccentBrush");
                // Update the visible positioning cards immediately; the same
                // validated values also merge into subsequent regular snapshots.
                void SetCount(string field, System.Windows.Shapes.Ellipse dot,
                    System.Windows.Controls.TextBlock label)
                {
                    if (Numeric(info.Values, field) is { } count && count is >= 0 and <= 120)
                        SetSatelliteIndicator(dot, label, (int)count);
                }
                SetCount("rtk_rover_stars", MonitorGnssRDot, MonitorGnssRText);
                SetCount("rtk_station_l1_stars", MonitorGnssBl1Dot, MonitorGnssBl1Text);
                SetCount("rtk_station_l2_stars", MonitorGnssBl2Dot, MonitorGnssBl2Text);
                SetCount("rtk_co_l1_stars", MonitorGnssCl1Dot, MonitorGnssCl1Text);
                SetCount("rtk_co_l2_stars", MonitorGnssCl2Dot, MonitorGnssCl2Text);
                SetCount("rtk_rover_stars", PositioningGnssRDot, PositioningGnssRText);
                SetCount("rtk_station_l1_stars", PositioningGnssBl1Dot, PositioningGnssBl1Text);
                SetCount("rtk_station_l2_stars", PositioningGnssBl2Dot, PositioningGnssBl2Text);
                SetCount("rtk_co_l1_stars", PositioningGnssCl1Dot, PositioningGnssCl1Text);
                SetCount("rtk_co_l2_stars", PositioningGnssCl2Dot, PositioningGnssCl2Text);
                UpdatePositioningConnectChecking(_lastPositioningSnapshot ?? new RobotSnapshot(), time);
                break;
            case 60:
                _lastPdt60At = time;
                var channels = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                foreach (var (field, key) in new[] {
                    ("MainL1", "agcl1"), ("MainL2", "agcl2"), ("MainL5", "agcl5") })
                    if (Numeric(info.Values, field) is { } value)
                        channels[key] = value;
                RtkPdt60StatusText.Text =
                    $"LIVE PDT_INFO 60 {time:HH:mm:ss} · MainL1={Value(info.Values, "MainL1")} · " +
                    $"MainL2={Value(info.Values, "MainL2")} · MainL5={Value(info.Values, "MainL5")} " +
                    (channels.Count > 0 ? "(поступили реальные значения)" : "(RAW без числового значения)");
                RtkPdt60StatusText.Foreground = (MediaBrush)FindResource(channels.Count > 0 ? "AccentBrush" : "WarnBrush");
                if (channels.Count > 0) ApplyAgcTelemetry(channels, time);
                break;
            case 8:
            case 9:
            case 11:
            case 12:
                foreach (var field in info.Values) _pdtNetworkFields[$"PDT {info.PdtType}/{field.Key}"] = field.Value;
                ElectronicsPdtInfoText.Text = string.Join("\n",
                    _pdtNetworkFields.OrderBy(entry => entry.Key, StringComparer.OrdinalIgnoreCase)
                        .Select(entry => $"{entry.Key}: {entry.Value} [RAW]"));
                break;
            case 50:
                ElectronicsMotorPdt50Text.Text =
                    $"PDT_INFO 50 · {time:HH:mm:ss}: ответ получен, но на проверенном роботе motor temp/current возвращались 0 во время измерений 130/24 с ненулевыми температурами. " +
                    "Нули PDT50 не заменяют подтверждённую LIVE телеметрию 130/24/25.";
                break;
        }
        Touch(time);
    }

    private void RefreshBatteryDiagnosticCards(BmsSnapshot incoming,
        IReadOnlyDictionary<string, double> merged, DateTimeOffset time)
    {
        var raw = _latestBmsRawValues;
        bool TryRaw(string name, out string value)
        {
            if (raw.TryGetValue(name, out value!) && !string.IsNullOrWhiteSpace(value))
                return true;

            // Some BMS firmware versions preserve a trailing separator/space in
            // the field name. The RAW grid can still show that key, while an
            // exact lookup would incorrectly render a dash in the summary card.
            foreach (var item in raw)
            {
                if (string.Equals(item.Key.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrWhiteSpace(item.Value))
                {
                    value = item.Value;
                    return true;
                }
            }

            value = string.Empty;
            return false;
        }

        string Raw(params string[] names)
        {
            foreach (var name in names)
                if (TryRaw(name, out var value))
                    return value;
            return "—";
        }
        string ChargerRaw(params string[] names)
        {
            foreach (var name in names)
                if (_latestFirmwareChargerValues.TryGetValue(name, out var value) && double.IsFinite(value))
                    return value.ToString("0.00", CultureInfo.InvariantCulture);
            return "—";
        }
        double? Num(params string[] names)
        {
            foreach (var name in names)
                if (merged.TryGetValue(name, out var number) && double.IsFinite(number)) return number;
            foreach (var name in names)
                if (TryRaw(name, out var value) &&
                    double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture,
                        out var number) && double.IsFinite(number))
                    return number;
            return null;
        }
        static string Format(double? value, string format) =>
            value is null ? "—" : value.Value.ToString(format, CultureInfo.InvariantCulture);
        string State(params string[] names)
        {
            var numeric = Num(names);
            return numeric is { } value
                ? value.ToString("0", CultureInfo.InvariantCulture)
                : Raw(names);
        }
        var v = Num("voltage", "bat_voltage");
        var a = Num("current", "bat_current");
        var soc = Num("level", "bat_level");
        var watts = v is { } volts && a is { } amps ? volts * amps : (double?)null;
        BatteryOverviewText.Text =
            $"SOC {Format(soc, "0.0")}% · {Format(v, "0.00")} V\n" +
            $"Ток {Format(a, "+0.00;-0.00;0.00")} A · P {Format(watts, "+0.0;-0.0;0.0")} W";
        BatteryStatusRawText.Text = $"Статус BMS RAW: {Raw("status_info", "bat_charge_state")}";
        var cellVals = new List<double>();
        var cellRows = new List<string>();
        for (var i = 0; i < 6; i++)
        {
            var cell = Num($"cellvoltage_{i}", $"CellVol{i}", $"cell_{i + 1}_voltage");
            cellRows.Add($"C{i + 1} {Format(cell, "0.000")} V");
            if (cell is > 1 and < 5) cellVals.Add(cell.Value);
        }
        var spread = cellVals.Count >= 2
            ? (cellVals.Max() - cellVals.Min()) * 1000 : (double?)null;
        BatteryCellsText.Text = string.Join("\n", Enumerable.Range(0, 3)
            .Select(index => $"{cellRows[index]} · {cellRows[index + 3]}")) +
            $"\nΔV {Format(spread, "0")} мВ · {cellVals.Count}/6 ячеек";
        BatteryProtectionText.Text =
            $"Пакет: {Raw("temperature")} °C · BQ: {Raw("bq_temperature")} °C\n" +
            $"MOS: {Raw("mos_temperature")} °C\n" +
            $"Cell T1/T2: {Raw("celltemperature_0")}/{Raw("celltemperature_1")} °C";
        BatteryProtectionRawText.Text =
            $"Protection RAW: {Raw("protect_info")}\n" +
            $"Self Check RAW: {Raw("self_check")}\n" +
            $"protectInfo[0..2]: {Raw("protectInfo_0")}/" +
            $"{Raw("protectInfo_1")}/{Raw("protectInfo_2")}";
        var cycles = ResolveCycleCount(merged);
        SetBatteryWearReadout(BatterySohText,
            ResolveStateOfHealth(merged), ResolveStateOfHealthSource(merged, cycles), cycles);
        BatteryCapacityText.Text =
            $"Расчётная ёмкость: {Raw("design_cap", "design_capacity")} RAW\n" +
            $"Измеренная / остаток: {Raw("capacity", "remain_cap")} RAW";

        BatteryIdentityText.Text =
            $"Profile: {_latestBmsProfile.DisplayName}\n" +
            $"FW/HW: {Raw("softwareVer", "softwarever")}/{Raw("hardwareVer", "hardwarever")}\n" +
            $"ChemID: {Raw("chem_id", "ChemID", "chemid")} · Battery FW ID: {Raw("firmware_identify", "bat_fw_identfy", "bat_fw_identify")}\n" +
            $"status_info: {Raw("status_info")} RAW\n" +
            $"bms_flags: {Raw("bms_flags")} RAW\n" +
            $"bms_bs_flags: {Raw("bms_bs_flags")} RAW\n" +
            $"bms_cntl: {Raw("bms_cntl")} RAW";

        // Keep the source values visible and additionally expose the requested
        // combined current: AFE module current plus the main BMS current.
        var afeCurrent = Num("afe_current", "AFE_Cur", "afe_cur");
        var mainCurrent = Num("current", "bat_current");
        var combinedCurrent = afeCurrent is { } afe && mainCurrent is { } main
            ? afe + main : (double?)null;
        string BatteryChargeStatus()
        {
            var value = Num("bat_charge_state", "battery_charge_state", "batChargeState", "batteryChargeState");
            return value switch
            {
                0 => "ВНЕ СТАНЦИИ",
                1 => "НА СТАНЦИИ",
                2 => "ЗАРЯЖАЕТСЯ",
                null => "НЕТ ДАННЫХ",
                _ => "НЕИЗВЕСТНЫЙ СТАТУС"
            };
        }

        string SimpleChargeStatus()
        {
            var value = Num("charge_state", "charging_state", "chargeState", "chargingState");
            return value switch
            {
                0 => "НЕ ЗАРЯЖАЕТСЯ",
                1 or 2 => "ЗАРЯЖАЕТСЯ",
                null => "НЕТ ДАННЫХ",
                _ => "НЕИЗВЕСТНЫЙ СТАТУС"
            };
        }

        BatteryChargeStateText.Text =
            $"Charge plug flag: {Raw("charge_plug_flag")} RAW\n" +
            $"Charge voltage: {Raw("charge_voltage")} RAW\n" +
            $"Battery charge state: {BatteryChargeStatus()}\n" +
            $"Charge state: {SimpleChargeStatus()}";
        BatteryRawInterpretationText.Text = BmsRawInterpretation.Describe(raw, merged, _latestBmsProfile.DisplayName) +
            $"\nCharge V: {Raw("charge_voltage")} RAW · flags {Raw("charge_plug_flag")}/{Raw("charge_int_flag")}\n" +
            $"130/9 charger→IC: {ChargerRaw("charger2ic_V", "charger_voltage")} V / " +
            $"{ChargerRaw("charger2ic_A", "charger_current")} A · IC→battery: " +
            $"{ChargerRaw("ic2battery_V", "ic_battery_voltage")} V / " +
            $"{ChargerRaw("ic2battery_A", "ic_battery_current")} A";
        var seconds = _lastPdt53ReceivedAt is { } detailed
            ? (time - detailed).TotalSeconds : double.PositiveInfinity;
        var detailedState = double.IsPositiveInfinity(seconds) ? "NO DATA" :
            seconds > 45 ? "STALE" : "LIVE";
        var luba3Fallback = _latestBmsProfile.Family == BmsFirmwareFamily.Bw6S5PLuba3 &&
                            double.IsPositiveInfinity(seconds);
        BatterySourceText.Text = luba3Fallback
            ? $"BMS RX {time:HH:mm:ss} · LUBA 3: подробный ответ пока не получен"
            : $"BMS RX {time:HH:mm:ss} · подробный ответ {detailedState}" +
              (_lastPdt53ReceivedAt is { } last ? $" · {last:HH:mm:ss}" : "");

        // Chart only the values in the current actual RX packet. Never append a cached
        // value as if it were freshly sampled.
        var current = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var (field, chartField) in new[] {
            ("voltage", "battery_diag_voltage"), ("current", "battery_diag_current"),
            ("level", "battery_diag_soc") })
            if (incoming.Values.TryGetValue(field, out var sample) &&
                double.TryParse(sample, NumberStyles.Float, CultureInfo.InvariantCulture,
                    out var numeric) && double.IsFinite(numeric))
                current[chartField] = numeric;
        if (current.TryGetValue("battery_diag_voltage", out var actualV) &&
            current.TryGetValue("battery_diag_current", out var actualA))
            current["battery_diag_power"] = actualV * actualA;
        if (current.Count > 0)
            BatteryDiagnosticsChart.AddSample(time, current);
    }

    public void ApplyBmsSnapshot(BmsSnapshot snapshot, DateTimeOffset time)
    {
        if (snapshot.Values.Keys.Any(key => key is "bat_level" or "bat_voltage" or "bat_current" or
            "level" or "voltage" or "current"))
            MarkElectronicsModuleLive("PDT_BMS", "BMS · напряжение / заряд / ток RX", time);
        _lastBmsTelemetryAt = time;
        var currentBmsFields = ToNumeric(snapshot.Values);
        if (FiniteValue(currentBmsFields, "voltage") is { } pairedVoltage &&
            pairedVoltage > 0 && FiniteValue(currentBmsFields, "current") is { } pairedCurrent)
            _stressPowerPair = (pairedVoltage, pairedCurrent, time);
        foreach (var field in new[] { "voltage", "current", "level", "bq_temperature", "mos_temperature" })
            if (currentBmsFields.TryGetValue(field, out var measurement) && double.IsFinite(measurement))
                _dashboardBmsFieldRx[field] = time;
        PulseFreshness(MonitorSocIcon, "bms-fresh", time);

        // Detailed type252 and lightweight PDT46 are complementary.  Never replace the
        // rich BMS state with a shorter fast packet: merge only fields that are present.
        if (snapshot.SessionId.StartsWith("bat_req_", StringComparison.OrdinalIgnoreCase) ||
            snapshot.SessionId.StartsWith("pdt_info_2_", StringComparison.OrdinalIgnoreCase))
        {
            _lastPdt53ReceivedAt = time;
            _detailedBmsFieldKeys.Clear();
            foreach (var name in snapshot.Values.Keys) _detailedBmsFieldKeys.Add(name);
        }
        foreach (var item in snapshot.Values) _latestBmsRawValues[item.Key] = item.Value;
        var mergedSnapshot = new BmsSnapshot(snapshot.SessionId,
            new Dictionary<string, string>(_latestBmsRawValues, StringComparer.OrdinalIgnoreCase));
        var numeric = ToNumeric(mergedSnapshot.Values);
        _latestBmsProfile = mergedSnapshot.FirmwareProfile;
        RefreshFirmwareBmsDetails(mergedSnapshot);
        RefreshBatteryDiagnosticCards(snapshot, numeric, time);
        RefreshFirmwareChargingDetails();
        SetConnectionCheck(CheckBmsDot, CheckBmsText, numeric.Count == 0 ? null : true);
        foreach (var item in numeric) _latestBmsValues[item.Key] = item.Value;
        if (numeric.TryGetValue("design_cap", out var designCapacity))
        {
            var capacityAh = designCapacity > 100 ? designCapacity / 1000d : designCapacity;
            if (capacityAh is > 1 and < 30)
                _robotProfile = _robotProfile with
                {
                    Battery = BatterySpecificationCatalog.Resolve(
                        _robotProfile.ProductName, _robotProfile.HardwareCode, capacityAh)
                };
        }
        _lastSignedBmsCurrent = numeric.TryGetValue("current", out var signedBmsCurrent) ? signedBmsCurrent : null;
        if (_lastSignedBmsCurrent is { } cutterBmsCurrent)
            CuttingUnifiedChart.AddSample(time, new Dictionary<string, double>
            {
                ["bmsTotalCurrent"] = Math.Abs(cutterBmsCurrent)
            });
        SetBatteryPowerReadout(BatterySummaryText,
            numeric.TryGetValue("voltage", out var summaryVoltage) ? summaryVoltage : null,
            numeric.TryGetValue("current", out var summaryCurrent) ? summaryCurrent : null,
            numeric.TryGetValue("level", out var summarySoc) ? summarySoc : null);
        if (numeric.TryGetValue("level", out var resolvedSoc)) SocNodeText.Text = $"{resolvedSoc:0.0}%";
        var newBatteryTemperature = ExtractBatteryTemperature(numeric);
        if (newBatteryTemperature is not null)
        {
            _lastBatteryTemperature = newBatteryTemperature;
            _lastBatteryTemperatureAt = time;
            BatteryTemperaturesText.Text = mergedSnapshot.TemperaturesText;
        }
        var monitorBatteryTemperature = newBatteryTemperature ?? _lastBatteryTemperature;
        SetTemperatureReadout(MonitorBatteryTemperatureText, "Батарея", monitorBatteryTemperature);
        SetTemperatureReadout(MonitorSchemeBatteryTemperatureText, "Батарея", monitorBatteryTemperature);
        var bqTemperature = ResolveStoredTemperature(numeric, "bq_temperature");
        var mosTemperature = ResolveStoredTemperature(numeric, "mos_temperature");
        SetTemperatureReadout(MonitorBqTemperatureText, "BQ", bqTemperature);
        SetTemperatureReadout(MonitorMosTemperatureText, "MOS", mosTemperature);
        SetTemperatureReadout(MonitorSchemeBqTemperatureText, "BQ", bqTemperature);
        SetTemperatureReadout(MonitorSchemeMosTemperatureText, "MOS", mosTemperature);
        var liveSchemeVoltage = numeric.TryGetValue("voltage", out var schemeVoltage) ? schemeVoltage : (double?)null;
        var liveSchemeCurrent = numeric.TryGetValue("current", out var schemeCurrent) ? schemeCurrent : (double?)null;
        var liveSchemeSoc = numeric.TryGetValue("level", out var schemeSoc) ? schemeSoc : (double?)null;
        SetBatteryPowerReadout(MonitorSchemeBatteryText, liveSchemeVoltage, liveSchemeCurrent, liveSchemeSoc);
        SetMonitorPowerReadout(liveSchemeVoltage, liveSchemeCurrent, liveSchemeSoc, true);
        // All samples come from the actual BMS message, never fabricated display values.
        if (DashboardPowerChart.IsVisible &&
            currentBmsFields.TryGetValue("voltage", out var measuredVoltage) &&
            double.IsFinite(measuredVoltage))
            DashboardPowerChart.AddSample(time, new Dictionary<string, double>
            {
                ["dashboard_bms_voltage"] = measuredVoltage
            });
        if (_monitorRecording)
        {
            var power = new Dictionary<string, double>();
            if (numeric.TryGetValue("voltage", out var monitorVoltage)) power["monitor_voltage"] = monitorVoltage;
            if (numeric.TryGetValue("current", out var monitorCurrent)) power["monitor_current"] = monitorCurrent;
            if (numeric.TryGetValue("level", out var monitorSoc)) power["monitor_soc"] = monitorSoc;
            if (numeric.TryGetValue("voltage", out monitorVoltage) && numeric.TryGetValue("current", out monitorCurrent))
                power["monitor_power"] = monitorVoltage * monitorCurrent;
            if (power.Count > 0) MonitorPowerChart.AddSample(time, power);
        }
        var resolvedBatteryTemperature = monitorBatteryTemperature;
        if (_monitorRecording)
        {
            var temperatures = new Dictionary<string, double>();
            if (resolvedBatteryTemperature is not null)
                temperatures["battery_temperature"] = resolvedBatteryTemperature.Value;
            if (TryTemperature(numeric, "bq_temperature") is { } bq)
                temperatures["bq_temperature"] = bq;
            if (TryTemperature(numeric, "mos_temperature") is { } mos)
                temperatures["mos_temperature"] = mos;
            if (temperatures.Count > 0) MonitorTemperatureChart.AddSample(time, temperatures);
        }
        EvaluateBmsHealth(numeric, time);
        ApplyEstimatedMotorCurrents(numeric, time);
        ObserveComplexSample(numeric, time);
        ApplyChargingLiveSample(numeric, time);
        ObserveDischargeSample(numeric, time);
        ObserveStressPowerSample(numeric, time);
        UpdateRobotOperatingState(time, null);
        Touch(time);
    }

    public void ApplyStationTemperature(StationTemperatureSnapshot snapshot)
    {
        var raw = snapshot.Details.Trim().TrimEnd('\0').Replace(',', '.');
        if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var temperature))
        {
            _lastStationTemperature = temperature;
            SetTemperatureReadout(StationTemperatureNodeText, "Станция", temperature);
            SetTemperatureReadout(MonitorSchemeStationTemperatureText, "Станция", temperature);
            var time = DateTimeOffset.Now;
            _serviceDashboardStationTemperatureAt = time;
            var values = new Dictionary<string, double> { ["station_temperature"] = temperature };
            if (_monitorRecording) MonitorTemperatureChart.AddSample(time, values);
            ChargingTemperatureHistoryChart.AddSample(time, values);
            if (temperature > 50)
                AddMonitorAlert("station_temperature",
                    $"Температура станции {temperature:0.0} °C выше сервисного диапазона MamoSuite 20–50 °C.", time);
            _latestFirmwareStationValues["station_temperature"] = temperature;
            RefreshFirmwareChargingDetails();
        }
        Touch();
    }

    private void ApplyAgcTelemetry(IReadOnlyDictionary<string, double> values, DateTimeOffset time)
    {
        double? Pick(params string[] keys)
        {
            foreach (var key in keys) if (values.TryGetValue(key, out var value)) return value;
            return null;
        }
        var l1 = Pick("agcl1", "l1", "agc_l1", "l1_agc");
        var l2 = Pick("agcl2", "l2", "agc_l2", "l2_agc");
        var l5 = Pick("agcl5", "l5", "agc_l5", "l5_agc");
        if (l1 is not null) _lastAgcL1 = l1;
        if (l2 is not null) _lastAgcL2 = l2;
        if (l5 is not null) _lastAgcL5 = l5;
        if (l1 is null && l2 is null && l5 is null) return;
        _lastAgcUpdatedAt = time;
        SetAgcBar(AgcL1Bar, _lastAgcL1, 70);
        SetAgcBar(AgcL2Bar, _lastAgcL2, 80);
        SetAgcBar(AgcL5Bar, _lastAgcL5, 70);
        SetAgcBar(MonitorSchemeAgcL1Bar, _lastAgcL1, 70);
        SetAgcBar(MonitorSchemeAgcL2Bar, _lastAgcL2, 80);
        SetAgcBar(MonitorSchemeAgcL5Bar, _lastAgcL5, 70);
        SetAgcValueLabel(MonitorSchemeAgcL1Value, "L1", _lastAgcL1, 70);
        SetAgcValueLabel(MonitorSchemeAgcL2Value, "L2", _lastAgcL2, 80);
        SetAgcValueLabel(MonitorSchemeAgcL5Value, "L5", _lastAgcL5, 70);
        SetThresholdDot(AgcL1Dot, _lastAgcL1, 70);
        SetThresholdDot(AgcL2Dot, _lastAgcL2, 80);
        SetThresholdDot(AgcL5Dot, _lastAgcL5, 70);
        AgcL1ValueText.Text = _lastAgcL1 is null ? "—" : $"{_lastAgcL1:0.0}  / 70 / red >100";
        AgcL2ValueText.Text = _lastAgcL2 is null ? "—" : $"{_lastAgcL2:0.0}  / 80 / red >100";
        AgcL5ValueText.Text = _lastAgcL5 is null ? "—" : $"{_lastAgcL5:0.0}  / 70 / red >100";
        SetAgcMonitorIndicator(MonitorAgcL1Dot, MonitorAgcL1Text, _lastAgcL1, 70);
        SetAgcMonitorIndicator(MonitorAgcL2Dot, MonitorAgcL2Text, _lastAgcL2, 80);
        SetAgcMonitorIndicator(MonitorAgcL5Dot, MonitorAgcL5Text, _lastAgcL5, 70);
        AgcLastUpdateText.Text = $"Последнее успешное обновление: {time:HH:mm:ss}";
        SetAgcInlineReadout(MonitorPositionAgcText);
        SetAgcInlineReadout(MonitorSchemeAgcText, multiline: true);
    }

    public void ApplyTelemetry(NodeTelemetrySnapshot snapshot, DateTimeOffset time)
    {
        // Defensive guard for the high-rate live streams.  A trailing MessageBus ACK must never
        // be interpreted as a zero/empty motor sample even if a future decoder accidentally
        // exposes it again.  The real wheel/knife/lift values arrive in the preceding response.
        if (snapshot.Node is "wheel" or "cutting" or "lift" &&
            snapshot.Values.Keys.All(key =>
                key.Equals("reply_received", StringComparison.OrdinalIgnoreCase) ||
                key.EndsWith("_reply", StringComparison.OrdinalIgnoreCase)))
            return;

        bool HasFiniteField(params string[] fields) => snapshot.Values.Any(pair =>
            double.IsFinite(pair.Value) && fields.Any(field =>
                pair.Key.Equals(field, StringComparison.OrdinalIgnoreCase)));
        switch (snapshot.Node)
        {
            case "wheel":
                if (HasFiniteField("lfWMSpe", "lbWMSpe", "lfWMTemp", "lbWMTemp"))
                    MarkElectronicsModuleLive("PDT_LEFT_MOTOR", "130/24 · колёса LF/LB · RAW RX", time);
                if (HasFiniteField("rfWMSpe", "rbWMSpe", "rfWMTemp", "rbWMTemp"))
                    MarkElectronicsModuleLive("PDT_RIGHT_MOTOR", "130/24 · колёса RF/RB · RAW RX", time);
                break;
            case "cutting" when HasFiniteField("lKMSpe", "rKMSpe", "lKMTemp", "rKMTemp"):
                MarkElectronicsModuleLive("PDT_CUTTER_MOTOR", "130/25 · ножевые моторы · RAW RX", time);
                break;
            case "lift" when HasFiniteField("height", "current"):
                MarkElectronicsModuleLive("PDT_LIFT_MOTOR", "130/43 · подъём · RAW RX", time);
                break;
            case "imu" when HasFiniteField("accel_x", "accel_y", "accel_z", "gyro_x", "gyro_y", "gyro_z"):
                MarkElectronicsModuleLive("PDT_IMU", "128/4 · IMU · RAW RX", time);
                break;
            case "rtk_pdt" or "rtk_agc" when snapshot.Values.Any(pair =>
                double.IsFinite(pair.Value) && pair.Key != "reply_received"):
                MarkElectronicsModuleLive("PDT_DEVICE_RTK", "RTK / GNSS · RAW RX", time);
                break;
            case "lidar" when HasFiniteField("pps", "sync_status", "temp", "gap_angle"):
                MarkElectronicsModuleLive("PDT_LIDAR", "LiDAR · именованная телеметрия RX", time);
                break;
        }

        RecordStressTelemetryFrame(time, snapshot.Node, snapshot.Values);
        // Clear only freshness markers for the stream actually refreshed.
        // Keep other streams' last values and timestamps untouched.
        switch (snapshot.Node)
        {
            case "wheel":
                foreach (var target in new[] { MonitorSchemeWheelLfText, MonitorSchemeWheelRfText,
                             MonitorSchemeWheelLrText, MonitorSchemeWheelRrText }) target.ToolTip = null;
                break;
            case "cutting":
                MonitorSchemeLeftBladeText.ToolTip = null;
                MonitorSchemeRightBladeText.ToolTip = null;
                break;
            case "lift": MonitorLiftCardText.ToolTip = null; break;
            case "imu": MonitorOrientationText.ToolTip = null; break;
            case "lidar": MonitorSchemeLidarText.ToolTip = null; break;
        }
        switch (snapshot.Node)
        {
            case "wheel":
                CaptureStressDirectMotorCurrentSample("wheel", snapshot.Values, time);
                _lastWheelTelemetryAt = time;
                PulseFreshness(MonitorSchemeWheelLfText, "wheel-lf-fresh", time);
                PulseFreshness(MonitorSchemeWheelRfText, "wheel-rf-fresh", time);
                PulseFreshness(MonitorSchemeWheelLrText, "wheel-lr-fresh", time);
                PulseFreshness(MonitorSchemeWheelRrText, "wheel-rr-fresh", time);
                var normalizedWheelValues = NormalizeWheelTelemetry(snapshot.Values);
                CaptureDashboardWheelFields(normalizedWheelValues, time);
                foreach (var item in snapshot.Values) _latestWheelRawValues[item.Key] = item.Value;
                foreach (var item in normalizedWheelValues) _latestWheelValues[item.Key] = item.Value;
                foreach (var prefix in new[] { "lf", "lb", "rf", "rb" })
                    if (snapshot.Values.Any(item =>
                            double.IsFinite(item.Value) && (item.Key.Equals(prefix + "WMSpe", StringComparison.OrdinalIgnoreCase) ||
                            item.Key.Equals(prefix + "WMCur", StringComparison.OrdinalIgnoreCase) ||
                            item.Key.Equals(prefix + "WMTemp", StringComparison.OrdinalIgnoreCase))))
                        _lastWheelNodeSamples[prefix] = time;
                foreach (var key in new[] { "lfWMSpe", "rfWMSpe", "lbWMSpe", "rbWMSpe" })
                    _wheelSpeeds[key] = Math.Abs(normalizedWheelValues.GetValueOrDefault(key));
                WheelCurrentChart.AddSample(time, PreserveSignedTelemetry(normalizedWheelValues));
                WheelTemperatureChart.AddSample(time, normalizedWheelValues);
                WheelSpeedChart.AddSample(time, normalizedWheelValues);
                var wheelUnifiedValues = normalizedWheelValues.ToDictionary(
                    item => item.Key, item => item.Value, StringComparer.OrdinalIgnoreCase);
                if (wheelUnifiedValues.TryGetValue("WAng", out var angularVelocity))
                    wheelUnifiedValues["WAngDeg"] = angularVelocity * 180d / Math.PI;
                WheelUnifiedChart.AddSample(time, wheelUnifiedValues);
                if (_stressRecording)
                {
                    foreach (var prefix in new[] { "lf", "rf", "lb", "rb" })
                        if (wheelUnifiedValues.TryGetValue(prefix + "WMSpe", out var signedSpeed))
                            wheelUnifiedValues[prefix + "WMDir"] = Math.Sign(signedSpeed);
                    StressWheelChart.AddSample(time, wheelUnifiedValues);
                    RecordStressTelemetryFrame(time, "wheel_stress", wheelUnifiedValues);
                    var wheelMotors = new[] { ("lf", "LF"), ("rf", "RF"), ("lb", "LR"), ("rb", "RR") };
                    ObserveStressMotorMismatch("WHEEL", wheelUnifiedValues, time, _stressWheelCommandPercent,
                        wheelMotors, "WMSpe", "__CurrentUnavailable", 0.02, 0.20);
                    // Wheel current is intentionally N/A on this live transport; do not infer current imbalance.
                    ObserveStressMotorTemperatures("WHEEL", wheelUnifiedValues, time, "WMTemp");
                }
                var monitorWheelSpeed = new[] { "lfWMSpe", "rfWMSpe", "lbWMSpe", "rbWMSpe" }
                    .Select(key => Math.Abs(normalizedWheelValues.GetValueOrDefault(key))).DefaultIfEmpty().Max();
                var monitorWheelTemperature = snapshot.Values.Where(item =>
                        item.Key.Contains("temp", StringComparison.OrdinalIgnoreCase))
                    .Select(item => item.Value).DefaultIfEmpty(double.NaN).Max();
                var monitorAngularDrift = normalizedWheelValues.GetValueOrDefault("WAng");
                var monitorWheelPhaseCurrent = new[] { "lfWMCur", "rfWMCur", "lbWMCur", "rbWMCur" }
                    .Where(normalizedWheelValues.ContainsKey).Select(key => Math.Abs(normalizedWheelValues[key]))
                    .DefaultIfEmpty(double.NaN).Max();
                MonitorWheelCardText.Text = $"скорость max {monitorWheelSpeed:0.0} м/с · phase {(double.IsNaN(monitorWheelPhaseCurrent) ? "N/A" : monitorWheelPhaseCurrent.ToString("0.00", CultureInfo.InvariantCulture) + " RAW")} · drift {monitorAngularDrift:0.0000} rad/s / {monitorAngularDrift * 180d / Math.PI:0.00} °/s" +
                    (double.IsNaN(monitorWheelTemperature) ? string.Empty : $" · {monitorWheelTemperature:0.0} °C");
                AddWheelMonitorSample(snapshot, time);
                RefreshWheelCards();
                RefreshFirmwareWheelDetails();
                RefreshMotorSelfChecks(time);
                UpdateMonitorWheelScheme(time);
                break;
            case "wheel_extended":
                _lastWheelExtendedTelemetryAt = time;
                CaptureStressDirectMotorCurrentSample("wheel_extended", snapshot.Values, time);
                CaptureDashboardWheelFields(snapshot.Values, time);
                foreach (var item in snapshot.Values) _latestWheelValues[item.Key] = item.Value;
                WheelUnifiedChart.AddSample(time, snapshot.Values);
                WheelCurrentChart.AddSample(time, PreserveSignedTelemetry(snapshot.Values));
                WheelTemperatureChart.AddSample(time, snapshot.Values);
                RefreshFirmwareWheelDetails();
                RefreshWheelCards();
                RefreshMotorSelfChecks(time);
                if (_stressRecording)
                {
                    var stressWheelExtendedValues = snapshot.Values.ToDictionary(
                        item => item.Key, item => item.Value, StringComparer.OrdinalIgnoreCase);
                    foreach (var key in new[] { "lWMExtCur", "rWMExtCur" })
                        if (stressWheelExtendedValues.TryGetValue(key, out var currentAmps))
                            stressWheelExtendedValues[key] = ToConsumptionCurrent(currentAmps);
                    StressWheelChart.AddSample(time, stressWheelExtendedValues);
                    RecordStressTelemetryFrame(time, "wheel_extended", snapshot.Values);
                }
                break;
            case "cutting":
                CaptureStressDirectMotorCurrentSample("cutting", snapshot.Values, time);
                CaptureDashboardCutterFields(snapshot.Values, time);
                PulseFreshness(MonitorSchemeLeftBladeText, "cutting-left-fresh", time);
                PulseFreshness(MonitorSchemeRightBladeText, "cutting-right-fresh", time);
                ApplyCuttingTelemetry(snapshot, time);
                foreach (var prefix in new[] { "l", "r" })
                    if (snapshot.Values.Any(item =>
                            double.IsFinite(item.Value) && (item.Key.Equals(prefix + "KMSpe", StringComparison.OrdinalIgnoreCase) ||
                            item.Key.Equals(prefix + "KMCur", StringComparison.OrdinalIgnoreCase) ||
                            item.Key.Equals(prefix + "KMPhaseCur", StringComparison.OrdinalIgnoreCase))))
                        _lastCutterNodeSamples[prefix] = time;
                if (_stressRecording)
                {
                    var stressCuttingValues = new Dictionary<string, double>(_latestCuttingValues, StringComparer.OrdinalIgnoreCase)
                    {
                        ["lKMSpe"] = _leftCutterSignedRpm,
                        ["rKMSpe"] = _rightCutterSignedRpm
                    };
                    // Extended amp channels are sampled only from their own fresh RX branch below.
                    stressCuttingValues.Remove("lKMExtCur");
                    stressCuttingValues.Remove("rKMExtCur");
                    StressCuttingChart.AddSample(time, stressCuttingValues);
                    RecordStressTelemetryFrame(time, "cutting_stress", stressCuttingValues);
                    var cutterMotors = new[] { ("l", "LEFT"), ("r", "RIGHT") };
                    ObserveStressMotorMismatch("CUTTING", stressCuttingValues, time, _stressCutterCommandPercent,
                        cutterMotors, "KMSpe", "KMCur", 100, 600);
                    ObserveStressInterMotorImbalance("CUTTING", stressCuttingValues, time, cutterMotors,
                        "KMSpe", "KMCur", "__NoFallbackCurrent", 600);
                    ObserveStressMotorTemperatures("CUTTING", stressCuttingValues, time, "KMTemp");
                }
                var monitorLeftCurrent = _calculatedLeftCutterCurrent;
                var monitorRightCurrent = _calculatedRightCutterCurrent;
                MonitorCuttingCardText.Text = $"L {_leftCutterSignedRpm:0.0} · R {_rightCutterSignedRpm:0.0} rpm · " +
                                                $"{(monitorLeftCurrent is null ? "N/A" : monitorLeftCurrent.Value.ToString("0.00", CultureInfo.InvariantCulture))}/" +
                                                $"{(monitorRightCurrent is null ? "N/A" : monitorRightCurrent.Value.ToString("0.000", CultureInfo.InvariantCulture))} A phase";
                AddCuttingMonitorSample(snapshot, time);
                RefreshFirmwareCuttingDetails();
                RefreshMotorSelfChecks(time);
                break;
            case "cutting_extended":
                _lastCutterExtendedTelemetryAt = time;
                CaptureStressDirectMotorCurrentSample("cutting_extended", snapshot.Values, time);
                CaptureDashboardCutterFields(snapshot.Values, time);
                var normalizedCuttingValues = NormalizeCuttingTelemetry(snapshot.Values);
                if (normalizedCuttingValues.TryGetValue("lKMExtSpe", out var leftExtendedRpm) && !normalizedCuttingValues.ContainsKey("lKMSpe"))
                    normalizedCuttingValues["lKMSpe"] = NormalizeCutterRpmValue(leftExtendedRpm);
                if (normalizedCuttingValues.TryGetValue("rKMExtSpe", out var rightExtendedRpm) && !normalizedCuttingValues.ContainsKey("rKMSpe"))
                    normalizedCuttingValues["rKMSpe"] = NormalizeCutterRpmValue(rightExtendedRpm);
                foreach (var item in normalizedCuttingValues) _latestCuttingValues[item.Key] = item.Value;
                if (_latestCuttingValues.TryGetValue("lKMExtCur", out var leftExtCurEarly)) _leftCutterDirectCurrent = Math.Abs(leftExtCurEarly);
                if (_latestCuttingValues.TryGetValue("rKMExtCur", out var rightExtCurEarly)) _rightCutterDirectCurrent = Math.Abs(rightExtCurEarly);
                if (normalizedCuttingValues.TryGetValue("lKMSpe", out var leftExtRpmCanonical))
                {
                    _leftCutterSignedRpm = leftExtRpmCanonical;
                    _leftCutterRpm = Math.Abs(leftExtRpmCanonical);
                }
                if (normalizedCuttingValues.TryGetValue("rKMSpe", out var rightExtRpmCanonical))
                {
                    _rightCutterSignedRpm = rightExtRpmCanonical;
                    _rightCutterRpm = Math.Abs(rightExtRpmCanonical);
                }
                CuttingCurrentChart.AddSample(time, PreserveSignedTelemetry(normalizedCuttingValues));
                CuttingSpeedChart.AddSample(time, normalizedCuttingValues);
                CuttingTemperatureChart.AddSample(time, normalizedCuttingValues);
                CuttingVoltageChart.AddSample(time, normalizedCuttingValues);
                var extendedCuttingValues = normalizedCuttingValues.ToDictionary(
                    item => item.Key, item => item.Value, StringComparer.OrdinalIgnoreCase);
                CuttingUnifiedChart.AddSample(time, extendedCuttingValues);
                if (_stressRecording)
                {
                    var stressCuttingChartValues = extendedCuttingValues.ToDictionary(
                        item => item.Key, item => item.Value, StringComparer.OrdinalIgnoreCase);
                    foreach (var key in new[] { "lKMExtCur", "rKMExtCur" })
                        if (stressCuttingChartValues.TryGetValue(key, out var currentAmps))
                            stressCuttingChartValues[key] = ToConsumptionCurrent(currentAmps);
                    StressCuttingChart.AddSample(time, stressCuttingChartValues);
                    RecordStressTelemetryFrame(time, "cutting_stress", extendedCuttingValues);
                    var cutterMotors = new[] { ("l", "LEFT"), ("r", "RIGHT") };
                    ObserveStressMotorMismatch("CUTTING", extendedCuttingValues, time, _stressCutterCommandPercent,
                        cutterMotors, "KMSpe", "KMCur", 100, 600);
                    ObserveStressInterMotorImbalance("CUTTING", extendedCuttingValues, time, cutterMotors,
                        "KMSpe", "KMCur", "__NoFallbackCurrent", 600);
                    ObserveStressMotorTemperatures("CUTTING", extendedCuttingValues, time, "KMTemp");
                }
                RefreshCutterCurrentCards();
                RefreshFirmwareCuttingDetails();
                RefreshMotorSelfChecks(time);
                break;
            case "imu":
                _lastImuTelemetryAt = time;
                var imuTemperature = snapshot.Value("imu_temperature") ?? snapshot.Value("temp");
                if (imuTemperature is >= -40 and <= 150) _lastImuTemperature = imuTemperature;
                var imuValues = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                foreach (var key in new[] { "accel_x", "accel_y", "accel_z", "gyro_x", "gyro_y", "gyro_z" })
                    if (snapshot.Values.TryGetValue(key, out var imuValue)) imuValues[key] = imuValue;
                if (imuValues.Count > 0)
                {
                    SystemImuChart.AddSample(time, imuValues);
                    if (_stressRecording) StressElectronicsChart.AddSample(time, imuValues);
                }
                var imuText = new List<string>();
                if (snapshot.Values.TryGetValue("accel_x", out var ax)) imuText.Add($"AX {ax:0.00}");
                if (snapshot.Values.TryGetValue("accel_y", out var ay)) imuText.Add($"AY {ay:0.00}");
                if (snapshot.Values.TryGetValue("accel_z", out var az)) imuText.Add($"AZ {az:0.00}");
                if (snapshot.Values.TryGetValue("gyro_x", out var gx)) imuText.Add($"GX {gx:0.00}");
                if (snapshot.Values.TryGetValue("gyro_y", out var gy)) imuText.Add($"GY {gy:0.00}");
                if (snapshot.Values.TryGetValue("gyro_z", out var gz)) imuText.Add($"GZ {gz:0.00}");
                if (imuTemperature is not null) imuText.Add($"TEMP {imuTemperature:0.0} °C");
                ImuDiagnosticStatusText.Text = "LIVE · PDT 128/4";
                ImuDiagnosticText.Text = imuText.Count == 0 ? "IMU ответил, но числовые поля не распознаны" : string.Join(" · ", imuText);
                RefreshConnectCheckingDetails();
                SetConnectionCheck(CheckImuDot, CheckImuText, true);
                if (_stressRecording) RecordStressTelemetryFrame(time, "imu", snapshot.Values);
                break;
            case "lift":
                if (snapshot.Value("extendedCurrent") is not null) _lastStressLiftCurrentAt = time;
                PulseFreshness(MonitorSchemeLiftText, "lift-fresh", time);
                SetConnectionCheck(CheckAs5600Dot, CheckAs5600Text,
                    snapshot.Value("height") is null ? null : true,
                    "LIVE 130/43: датчик положения передаёт высоту. Это не подтверждает исправность подъёмного мотора под нагрузкой.");
                ApplyLiftTelemetry(snapshot, time);
                foreach (var item in snapshot.Values) _latestLiftValues[item.Key] = item.Value;
                RefreshFirmwareLiftDetails();
                if (_stressRecording)
                {
                    var stressLiftValues = new Dictionary<string, double>(snapshot.Values, StringComparer.OrdinalIgnoreCase);
                    if (_lastLiftCommandTarget is { } target) stressLiftValues["lift_target"] = target;
                    stressLiftValues["movement_state"] = _liftDirection == "Поднимается" ? 1 : _liftDirection == "Опускается" ? -1 : 0;
                    if (stressLiftValues.TryGetValue("extendedCurrent", out var directLiftCurrent) &&
                        Math.Abs(directLiftCurrent) >= 0.05)
                    {
                        stressLiftValues["extendedCurrent"] = ToConsumptionCurrent(directLiftCurrent);
                        stressLiftValues.Remove("liftEstimatedCurrent");
                    }
                    else
                    {
                        stressLiftValues.Remove("extendedCurrent");
                        stressLiftValues["liftEstimatedCurrent"] = ToConsumptionCurrent(_estimatedLiftCurrent);
                    }
                    StressLiftChart.AddSample(time, stressLiftValues);
                    ObserveStressMotorTemperatures("LIFT", stressLiftValues, time, "Temperature");
                }
                AddLiftMonitorSample(snapshot, time);
                break;
            case "lift_extended":
                if (snapshot.Value("extendedCurrent") is not null) _lastStressLiftCurrentAt = time;
                ApplyExtendedLiftTelemetry(snapshot, time);
                RefreshFirmwareLiftDetails();
                if (_stressRecording)
                {
                    var stressLiftExtendedValues = snapshot.Values.ToDictionary(
                        item => item.Key, item => item.Value, StringComparer.OrdinalIgnoreCase);
                    if (stressLiftExtendedValues.TryGetValue("extendedCurrent", out var directCurrent) &&
                        Math.Abs(directCurrent) >= 0.05)
                        stressLiftExtendedValues["extendedCurrent"] = ToConsumptionCurrent(directCurrent);
                    else
                    {
                        stressLiftExtendedValues.Remove("extendedCurrent");
                        stressLiftExtendedValues["liftEstimatedCurrent"] = ToConsumptionCurrent(_estimatedLiftCurrent);
                    }
                    StressLiftChart.AddSample(time, stressLiftExtendedValues);
                    RecordStressTelemetryFrame(time, "lift_extended", snapshot.Values);
                }
                break;
            case "rtk_pdt":
            case "rtk_agc":
                if (snapshot.Node == "rtk_agc") ApplyAgcTelemetry(snapshot.Values, time);
                var firmwareSat = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                foreach (var pair in new[] { ("l1_satellites", "fw_l1"), ("l2_satellites", "fw_l2"), ("l5_satellites", "fw_l5"), ("l6_satellites", "fw_l6") })
                    if (snapshot.Values.TryGetValue(pair.Item1, out var sat)) firmwareSat[pair.Item2] = sat;
                if (firmwareSat.Count > 0)
                {
                    PositioningSatelliteChart.AddSample(time, firmwareSat);
                    if (_stressRecording) StressPositioningChart.AddSample(time, firmwareSat);
                }
                if (_stressRecording)
                {
                    StressPositioningChart.AddSample(time, snapshot.Values);
                    RecordStressTelemetryFrame(time, snapshot.Node, snapshot.Values);
                }
                break;
            case "rain":
                FirmwareRainText.Text = $"RAIN 47 · {FirmwareNumericSummary(snapshot.Values)}";
                if (RainAutoPollCheckBox.IsChecked == true || _mamoSuiteBusy)
                    SetRainObservation(snapshot.Values, time);
                StressFirmwareProbeText.Text = $"RAIN 47 · {FirmwareNumericSummary(snapshot.Values)}";
                if (_stressRecording)
                {
                    StressElectronicsChart.AddSample(time, snapshot.Values);
                    RecordStressTelemetryFrame(time, "rain", snapshot.Values);
                }
                break;
            case "tilt":
                FirmwareTiltText.Text = $"TILT 48 · {FirmwareNumericSummary(snapshot.Values)}";
                StressFirmwareProbeText.Text = $"TILT 48 · {FirmwareNumericSummary(snapshot.Values)}";
                var tiltValues = new Dictionary<string, double>();
                foreach (var key in new[] { "pitch", "roll", "tilt" }) if (snapshot.Values.TryGetValue(key, out var v)) tiltValues[key] = v;
                if (tiltValues.Count > 0)
                {
                    SystemImuChart.AddSample(time, tiltValues);
                    if (_stressRecording) StressElectronicsChart.AddSample(time, tiltValues);
                }
                if (_stressRecording) RecordStressTelemetryFrame(time, "tilt", snapshot.Values);
                break;
            case "station_ir":
                var isAlignmentTest = snapshot.Values.ContainsKey("ir0_pass") ||
                                      snapshot.Values.ContainsKey("ir1_pass");
                var irLabel = isAlignmentTest ? "IR ALIGN 6" : "STATION IR 62";
                FirmwareStationIrText.Text = $"{irLabel} · {FirmwareNumericSummary(snapshot.Values)}";
                StressFirmwareProbeText.Text = $"{irLabel} · {FirmwareNumericSummary(snapshot.Values)}";
                var actualIrValues = snapshot.Values.Keys.Any(key =>
                    !key.Equals("reply_received", StringComparison.OrdinalIgnoreCase) &&
                    !key.EndsWith("_reply", StringComparison.OrdinalIgnoreCase));
                if (actualIrValues) _lastStationIrProbeAt = time;
                var alignmentPassed = isAlignmentTest &&
                                      snapshot.Values.TryGetValue("ir0_pass", out var ir0) && ir0 > 0 &&
                                      snapshot.Values.TryGetValue("ir1_pass", out var ir1) && ir1 > 0;
                SetConnectionCheck(CheckIrSensorDot, CheckIrSensorText,
                    isAlignmentTest ? alignmentPassed : actualIrValues ? true : null,
                    isAlignmentTest
                        ? alignmentPassed
                            ? "MamoSuite 130/6: оба IR-канала станции подтвердили pass."
                            : "MamoSuite 130/6: получен тест IR, но оба канала pass не подтверждены."
                        : actualIrValues
                            ? "LIVE: фактические числовые данные station IR PDT 62. PASS означает ответ, не функциональный тест."
                            : "PDT 62 ответил только ACK: фактических данных IR нет.");
                RefreshFirmwareChargingDetails();
                if (_stressRecording)
                {
                    StressElectronicsChart.AddSample(time, snapshot.Values);
                    RecordStressTelemetryFrame(time, "station_ir", snapshot.Values);
                }
                break;
            case "charge_current_check":
                var chargeCheckSuccess = snapshot.Values.TryGetValue("success", out var success) && success > 0;
                FirmwareChargerCircuitText.Text =
                    $"CHARGE CHECK 40 · {(chargeCheckSuccess ? "PASS · success=1" : FirmwareNumericSummary(snapshot.Values))}";
                StressFirmwareProbeText.Text =
                    $"CHARGE CHECK 40 · {(chargeCheckSuccess ? "PASS · success=1" : FirmwareNumericSummary(snapshot.Values))}";
                if (_stressRecording)
                {
                    StressPowerChart.AddSample(time, snapshot.Values);
                    RecordStressTelemetryFrame(time, "charge_current_check", snapshot.Values);
                }
                break;
            case "charging_info":
                foreach (var item in snapshot.Values) _latestFirmwareChargerValues[item.Key] = item.Value;
                FirmwareChargerCircuitText.Text = $"CHARGING INFO 9 · {FirmwareNumericSummary(snapshot.Values)}";
                StressFirmwareProbeText.Text = $"CHARGING INFO 9 · {FirmwareNumericSummary(snapshot.Values)}";
                RefreshFirmwareChargingDetails();
                if (_stressRecording)
                {
                    StressPowerChart.AddSample(time, snapshot.Values);
                    RecordStressTelemetryFrame(time, "charging_info", snapshot.Values);
                }
                break;
            case "charger_circuit":
                foreach (var item in snapshot.Values) _latestFirmwareChargerValues[item.Key] = item.Value;
                FirmwareChargerCircuitText.Text = $"CHARGER 67 · {FirmwareNumericSummary(snapshot.Values)}";
                StressFirmwareProbeText.Text = $"CHARGER 67 · {FirmwareNumericSummary(snapshot.Values)}";
                RefreshFirmwareChargingDetails();
                if (_stressRecording)
                {
                    StressPowerChart.AddSample(time, snapshot.Values);
                    RecordStressTelemetryFrame(time, "charger_circuit", snapshot.Values);
                }
                break;
            case "station_temperature":
                foreach (var item in snapshot.Values) _latestFirmwareStationValues[item.Key] = item.Value;
                StressFirmwareProbeText.Text = $"STATION TEMP 68/69 · {FirmwareNumericSummary(snapshot.Values)}";
                RefreshFirmwareChargingDetails();
                if (_stressRecording)
                {
                    StressPowerChart.AddSample(time, snapshot.Values);
                    RecordStressTelemetryFrame(time, "station_temperature", snapshot.Values);
                }
                break;
            case "chassis_angle":
                FirmwareChassisAngleText.Text = $"CHASSIS 92 · {FirmwareNumericSummary(snapshot.Values)}";
                StressFirmwareProbeText.Text = $"CHASSIS 92 · {FirmwareNumericSummary(snapshot.Values)}";
                var chassisValues = new Dictionary<string, double>();
                foreach (var key in new[] { "pitch", "roll" }) if (snapshot.Values.TryGetValue(key, out var v)) chassisValues[key] = v;
                if (chassisValues.Count > 0)
                {
                    SystemImuChart.AddSample(time, chassisValues);
                    if (_stressRecording) StressElectronicsChart.AddSample(time, chassisValues);
                }
                if (_stressRecording) RecordStressTelemetryFrame(time, "chassis_angle", snapshot.Values);
                break;
            case "lidar":
                ApplyLidarTelemetry(snapshot, time);
                break;
            default:
                if (snapshot.Node.StartsWith("pdt_info_", StringComparison.OrdinalIgnoreCase))
                {
                    StressFirmwareProbeText.Text = $"{snapshot.Node.ToUpperInvariant()} · {FirmwareNumericSummary(snapshot.Values)}";
                    FirmwareProbeStatusText.Text = $"RX {snapshot.Node} · {FirmwareNumericSummary(snapshot.Values)}";
                    FirmwareProbeStatusText.Foreground = (MediaBrush)FindResource("AccentBrush");
                    if (_stressRecording) RecordStressTelemetryFrame(time, snapshot.Node, snapshot.Values);
                }
                break;
        }
        if (_stressRecording && StressTestTab.IsSelected &&
            (snapshot.Node is "wheel" or "wheel_extended" or "cutting" or "cutting_extended" or "lift" or "bms" or "imu" or "electronics") &&
            DateTimeOffset.Now - _lastStressUiRefreshAt >= TimeSpan.FromMilliseconds(100))
        {
            _lastStressUiRefreshAt = DateTimeOffset.Now;
            UpdateStressLiveDashboard();
        }
        Touch(time);
    }

    private void ApplyLidarTelemetry(NodeTelemetrySnapshot snapshot, DateTimeOffset time)
    {
        _lastLidarTelemetryAt = time;
        double? Pick(params string[] names)
        {
            foreach (var item in snapshot.Values)
                if (names.Any(name => item.Key.Contains(name, StringComparison.OrdinalIgnoreCase)))
                    return item.Value;
            return null;
        }

        var newTemperature = Pick("temp");
        if (newTemperature is >= -40 and <= 150) _lastLidarTemperature = newTemperature;
        var temperature = newTemperature ?? _lastLidarTemperature;
        var pps = Pick("pps", "sync_status");
        var uart = Pick("uart");
        var blind = Pick("blind", "zone", "gap_angle");
        var sleep = Pick("sleep");
        var restart = Pick("restart", "reboot");
        var error = Pick("error", "fault");
        var replyReceived = Pick("reply_received") is > 0;
        // A transport ACK (including scalar "0") must not mark the LiDAR as
        // operational. Even a temperature is only evidence of communication.
        var lidarOperationalEvidence = pps is > 0;
        var health = new Dictionary<string, double>();
        if (newTemperature is not null) health["lidar_temperature"] = newTemperature.Value;
        if (pps is not null) health["lidar_pps"] = pps.Value;
        if (blind is not null) health["lidar_blind"] = blind.Value;
        if (health.Count > 0) LidarHealthChart.AddSample(time, health);
        var states = new Dictionary<string, double>();
        if (uart is not null) states["lidar_uart"] = uart.Value;
        if (sleep is not null) states["lidar_sleep"] = sleep.Value;
        if (restart is not null) states["lidar_restart"] = restart.Value;
        if (error is not null) states["lidar_error"] = error.Value;
        if (states.Count > 0) LidarStateChart.AddSample(time, states);
        var positioningLidar = new Dictionary<string, double>
        {
            ["lidar_state"] = error is > 0 || uart is > 0 ? 0 :
                lidarOperationalEvidence ? 1 : -1
        };
        if (pps is not null) positioningLidar["lidar_pps"] = pps.Value;
        if (newTemperature is not null) positioningLidar["lidar_temperature"] = newTemperature.Value;
        if (blind is not null) positioningLidar["lidar_blind"] = blind.Value;
        PositioningLidarChart.AddSample(time, positioningLidar);
        if (_complexRecording && _activeComplexKind == ComplexScenarioKind.PositionRecovery)
        {
            var positioning = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
            {
                ["lidar_state"] = error is > 0 || uart is > 0 ? 0 : lidarOperationalEvidence ? 1 : -1
            };
            if (pps is not null) positioning["lidar_pps"] = pps.Value;
            if (blind is not null) positioning["lidar_blind"] = blind.Value;
            if (newTemperature is not null) positioning["lidar_temperature"] = newTemperature.Value;
            ComplexMotorChart.AddSample(time, positioning);
            _complexTestWindow?.AddNavigationSample(time, positioning);
        }
        LidarTemperatureText.Text = temperature is null ? "—" : $"{temperature:0.0} °C";
        LidarTemperatureText.Foreground = TemperatureBrush(temperature);
        LidarPpsText.Text = pps is null ? "—" : $"{pps:0.0}";
        LidarUartText.Text = uart is null ? "Нет данных" : uart == 0 ? "OK" : $"Код {uart:0}";
        LidarBlindZoneText.Text = blind is null ? "—" : $"{blind:0.0}";
        LidarRawText.Text = string.Join(" · ", snapshot.Values.Select(item => $"{item.Key}={item.Value:0.0}"));
        PositioningLidarText.Text = error is > 0 || uart is > 0
            ? $"ОШИБКА · UART {uart:0} · fault {error:0}"
            : health.Count > 0 || states.Count > 0
                ? $"OEM RX · синхр. {(pps is null ? "—" : $"{pps:0.0}")}\nтемп. {(temperature is null ? "—" : $"{temperature:0.0} °C")} · полный PASS не определён"
                : replyReceived ? "OEM ACK RX · измерения LiDAR не подтверждены"
                : "NO DATA · измерения LiDAR отсутствуют";
        MonitorSchemeLidarText.Text = "LiDAR: " + PositioningLidarText.Text.Replace('\n', ' ');
        MonitorSchemeLidarBorder.Visibility = _robotProfile.Capabilities.Lidar
            ? Visibility.Visible : Visibility.Collapsed;
        var lidarFault = error is > 0 || uart is > 0;
        var lidarActive = !lidarFault && lidarOperationalEvidence;
        MonitorSchemeLidarBorder.BorderBrush = (MediaBrush)FindResource(lidarFault ? "ErrorBrush" : lidarActive ? "AccentBrush" : "MutedBrush");
        MonitorSchemeLidarText.Foreground = (MediaBrush)FindResource(lidarFault ? "ErrorBrush" : lidarActive ? "AccentBrush" : "MutedBrush");
        SetPulsing(MonitorSchemeLidarBorder, lidarActive, 0.85);
        if (lidarActive) PulseFreshness(MonitorSchemeLidarText, "lidar-fresh", time);
        var stressLidar = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
        {
            ["lidar_state"] = lidarFault ? 0 : lidarActive ? 1 : -1
        };
        if (newTemperature is not null) stressLidar["lidar_temperature"] = newTemperature.Value;
        if (pps is not null) stressLidar["lidar_pps"] = pps.Value;
        ObserveStressElectronicsSample(stressLidar, time, "lidar");
        if (error is > 0 || uart is > 0)
        {
            LidarStatusText.Text = "Обнаружено отклонение LiDAR — откройте раздел RTK / VIO / LiDAR";
            LidarHealthBorder.BorderBrush = (MediaBrush)FindResource("ErrorBrush");
        }
        else if (health.Count > 0 || states.Count > 0)
        {
            LidarStatusText.Text = "LiDAR OEM RX · есть именованные показатели, полный аппаратный PASS не подтверждён";
            LidarHealthBorder.BorderBrush = (MediaBrush)FindResource("AccentBrush");
        }
        else if (replyReceived)
        {
            LidarStatusText.Text = "LiDAR LUBA 3 ответил, но прошивка не передала числовые поля состояния";
            LidarHealthBorder.BorderBrush = (MediaBrush)FindResource("WarnBrush");
        }
    }

    private void EvaluateBmsHealth(IReadOnlyDictionary<string, double> values, DateTimeOffset time)
    {
        if (values.TryGetValue("voltage", out var voltage) && voltage < 19.0)
            AddMonitorAlert("battery_voltage", $"Низкое напряжение батареи: {voltage:0.0} V.", time);
        if (values.TryGetValue("temperature", out var temperature) && temperature > 45)
            AddMonitorAlert("battery_temperature", $"Высокая температура батареи: {temperature:0.0} °C.", time);
        var cells = Enumerable.Range(0, 6)
            .Select(index => values.TryGetValue($"cellvoltage_{index}", out var cell) ? (double?)cell : null)
            .Where(cell => cell is not null).Select(cell => cell!.Value).ToArray();
        if (cells.Length > 1)
        {
            var spread = cells.Max() - cells.Min();
            if (spread > 0.12)
                AddMonitorAlert("cell_spread", $"Разброс ячеек {spread:0.0} V превышает 0.1 V.", time);
        }
    }

    private void AddWheelMonitorSample(NodeTelemetrySnapshot snapshot, DateTimeOffset time)
    {
        if (!_monitorRecording) return;
        var speeds = new[] { "lfWMSpe", "rfWMSpe", "lbWMSpe", "rbWMSpe" }
            .Select(key => Math.Abs(snapshot.Value(key) ?? 0)).ToArray();
        var maximumSpeed = speeds.Max();
        var activity = maximumSpeed <= 1.5 ? maximumSpeed / 1.2 * 100 : Math.Min(100, maximumSpeed);
        MonitorActivityChart.AddSample(time, new Dictionary<string, double>
        {
            ["wheel_activity"] = Math.Clamp(activity, 0, 100)
        });
        var temperatures = snapshot.Values.Where(item =>
                item.Key.Contains("temp", StringComparison.OrdinalIgnoreCase))
            .Select(item => item.Value).ToArray();
        if (temperatures.Length > 0)
        {
            var maximum = temperatures.Max();
            MonitorTemperatureChart.AddSample(time, new Dictionary<string, double>
            {
                ["wheel_temperature"] = maximum
            });
            if (maximum > 45)
                AddMonitorAlert("wheel_temperature", $"Температура колёсного мотора достигла {maximum:0.0} °C.", time);
        }
    }

    private void AddCuttingMonitorSample(NodeTelemetrySnapshot snapshot, DateTimeOffset time)
    {
        if (!_monitorRecording) return;
        var rpm = Math.Max(Math.Abs(snapshot.Value("lKMSpe") ?? 0), Math.Abs(snapshot.Value("rKMSpe") ?? 0));
        MonitorActivityChart.AddSample(time, new Dictionary<string, double>
        {
            ["cutter_activity"] = Math.Clamp(rpm / 3000d * 100, 0, 100)
        });
        var temperatures = snapshot.Values.Where(item =>
                item.Key.Contains("temp", StringComparison.OrdinalIgnoreCase))
            .Select(item => item.Value).ToArray();
        if (temperatures.Length > 0)
        {
            var maximum = temperatures.Max();
            MonitorTemperatureChart.AddSample(time, new Dictionary<string, double>
            {
                ["cutter_temperature"] = maximum
            });
            if (maximum > 45)
                AddMonitorAlert("cutter_temperature", $"Температура режущего мотора достигла {maximum:0.0} °C.", time);
        }
    }

    private void AddLiftMonitorSample(NodeTelemetrySnapshot snapshot, DateTimeOffset time)
    {
        if (!_monitorRecording) return;
        if (snapshot.Value("height") is not { } height) return;
        MonitorActivityChart.AddSample(time, new Dictionary<string, double>
        {
            ["lift_activity"] = Math.Clamp((height - _liftMinimum) /
                Math.Max(1d, _liftMaximum - _liftMinimum) * 100, 0, 100)
        });
    }

    private void AddMonitorAlert(string key, string text, DateTimeOffset time)
    {
        // Automatic deviation monitoring was deliberately removed from Field Monitor.
        // Keep the compatibility hook inert so telemetry rendering has no alert side effects.
        _ = key;
        _ = text;
        _ = time;
    }

    private void StartMonitorRecordingButton_Click(object sender, RoutedEventArgs e)
    {
        MonitorPowerChart.Clear();
        MonitorActivityChart.Clear();
        MonitorWheelDetailChart.Clear();
        MonitorCuttingDetailChart.Clear();
        MonitorTemperatureChart.Clear();
        MonitorNavigationChart.Clear();
        MonitorAlertList.Items.Clear();
        _monitorAlertKeys.Clear();
        _monitorStartedAt = DateTimeOffset.Now;
        _monitorRecording = true;
        _activeRobotStateKey = null;
        _activeRobotStateLabel = null;
        _activeRobotStateStartedAt = null;
        _workingStateStartedAt = null;
        _unexpectedStopCandidateAt = null;
        _unexpectedStopNotified = false;
        UpdateRobotOperatingState(_monitorStartedAt.Value, null);
        StartMonitorRecordingButton.IsEnabled = false;
        StopMonitorRecordingButton.IsEnabled = true;
        MonitorRecordingStatusText.Foreground = (MediaBrush)FindResource("AccentBrush");
        MonitorRecordingStatusText.Text = $"ЗАПИСЬ ИДЁТ · начало {_monitorStartedAt:HH:mm:ss} · все графики используют общую шкалу времени";
        MonitorHealthText.Text = "Запись начата. Критических отклонений пока не обнаружено.";
        MonitorHealthBorder.Background = new SolidColorBrush((MediaColor)MediaColorConverter.ConvertFromString("#122D27"));
        MonitorHealthBorder.BorderBrush = (MediaBrush)FindResource("AccentBrush");
    }

    private void StopMonitorRecordingButton_Click(object sender, RoutedEventArgs e)
    {
        _monitorRecording = false;
        StartMonitorRecordingButton.IsEnabled = true;
        StopMonitorRecordingButton.IsEnabled = false;
        var duration = _monitorStartedAt is null ? TimeSpan.Zero : DateTimeOffset.Now - _monitorStartedAt.Value;
        MonitorRecordingStatusText.Foreground = (MediaBrush)FindResource("MutedBrush");
        MonitorRecordingStatusText.Text = $"Запись остановлена · длительность {FormatDuration(duration.TotalSeconds)} · " +
                                          $"отклонений {MonitorAlertList.Items.Count}. Графики сохранены на экране до следующего запуска.";
    }

    private void MonitorSeriesCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized || sender is not System.Windows.Controls.CheckBox { Tag: string tag } checkBox) return;
        var split = tag.Split(':', 2);
        if (split.Length != 2) return;
        var chart = split[0] switch
        {
            "power" => MonitorPowerChart,
            "activity" => MonitorActivityChart,
            "wheel_detail" => MonitorWheelDetailChart,
            "cutting_detail" => MonitorCuttingDetailChart,
            "temperature" => MonitorTemperatureChart,
            "navigation" => MonitorNavigationChart,
            _ => null
        };
        if (chart is null) return;
        foreach (var key in split[1].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            chart.SetSeriesVisible(key, checkBox.IsChecked == true);
    }

    private void ResetMonitorZoomButton_Click(object sender, RoutedEventArgs e)
    {
        var chart = (sender as System.Windows.Controls.Button)?.Tag?.ToString() switch
        {
            "power" => MonitorPowerChart,
            "activity" => MonitorActivityChart,
            "wheel_detail" => MonitorWheelDetailChart,
            "cutting_detail" => MonitorCuttingDetailChart,
            "temperature" => MonitorTemperatureChart,
            "navigation" => MonitorNavigationChart,
            _ => null
        };
        chart?.ResetZoom();
    }

    private void ApplyCuttingTelemetry(NodeTelemetrySnapshot snapshot, DateTimeOffset time)
    {
        foreach (var item in snapshot.Values) _latestCuttingValues[item.Key] = item.Value;
        var normalizedValues = NormalizeCuttingTelemetry(snapshot.Values);
        foreach (var item in normalizedValues) _latestCuttingValues[item.Key] = item.Value;
        CuttingCurrentChart.AddSample(time, PreserveSignedTelemetry(normalizedValues));
        CuttingSpeedChart.AddSample(time, normalizedValues);
        _lastRawLeftCutterRpm = snapshot.Value("lKMSpe") ?? 0;
        _lastRawRightCutterRpm = snapshot.Value("rKMSpe") ?? 0;
        _leftCutterSignedRpm = normalizedValues.GetValueOrDefault("lKMSpe");
        _rightCutterSignedRpm = normalizedValues.GetValueOrDefault("rKMSpe");
        var leftRpm = Math.Abs(_leftCutterSignedRpm);
        var rightRpm = Math.Abs(_rightCutterSignedRpm);
        _leftCutterRpm = leftRpm;
        _rightCutterRpm = rightRpm;
        var hasLeftControllerCurrent = snapshot.Values.ContainsKey("lKMCur");
        var hasRightControllerCurrent = snapshot.Values.ContainsKey("rKMCur");
        var measuredLeftCurrent = Math.Abs(snapshot.Value("lKMCur") ?? 0);
        var measuredRightCurrent = Math.Abs(snapshot.Value("rKMCur") ?? 0);
        _leftCutterDirectCurrent = measuredLeftCurrent;
        _rightCutterDirectCurrent = measuredRightCurrent;
        // Firmware mapping confirmed against H723 record_motor_current_and_temperture_data:
        // lKMCur/rKMCur are already the real knife MotorPhaseCurrent values. No K-factor conversion.
        _calculatedLeftCutterCurrent = hasLeftControllerCurrent ? measuredLeftCurrent : null;
        _calculatedRightCutterCurrent = hasRightControllerCurrent ? measuredRightCurrent : null;
        var leftCurrent = _calculatedLeftCutterCurrent ?? 0;
        var rightCurrent = _calculatedRightCutterCurrent ?? 0;
        var running = Math.Max(leftRpm, rightRpm) >= 300 || Math.Max(leftCurrent, rightCurrent) >= 0.3;

        if (_lastCutterSampleAt is not null && _cuttersRunning)
            _cutterRunSeconds += Math.Clamp((time - _lastCutterSampleAt.Value).TotalSeconds, 0, 5);
        _lastCutterSampleAt = time;

        if (running && !_cuttersRunning)
        {
            _cutterStarts++;
            _cutterStartedAt = time;
            _leftStartPeak = 0;
            _rightStartPeak = 0;
            _lastSpinUpSeconds = null;
        }
        if (running)
        {
            _leftStartPeak = Math.Max(_leftStartPeak, leftCurrent);
            _rightStartPeak = Math.Max(_rightStartPeak, rightCurrent);
            if (_lastSpinUpSeconds is null && _cutterStartedAt is not null && leftRpm >= 2500 && rightRpm >= 2500)
                _lastSpinUpSeconds = (time - _cutterStartedAt.Value).TotalSeconds;
        }
        _cuttersRunning = running;

        var unifiedValues = normalizedValues.ToDictionary(
            item => item.Key, item => item.Value, StringComparer.OrdinalIgnoreCase);
        CuttingUnifiedChart.AddSample(time, unifiedValues);

        RefreshCutterCurrentCards();
        CutterRunLiveText.Text = $"Левый: {_leftCutterSignedRpm:0.0} rpm · phase {leftCurrent:0.000} RAW · " +
                                 $"Правый: {_rightCutterSignedRpm:0.0} rpm · phase {rightCurrent:0.000} RAW";
        CutterLoadText.Text = running
            ? $"Вращение подтверждено\nL {leftRpm:0.0} · R {rightRpm:0.0} rpm"
            : "Ножи остановлены";
        var rpmImbalance = Imbalance(leftRpm, rightRpm);
        var currentImbalance = Imbalance(leftCurrent, rightCurrent);
        CutterBalanceText.Text = running
            ? $"обороты {rpmImbalance:0.0}% · ток {currentImbalance:0.0}%"
            : "Оценка после запуска";
        CutterStartupText.Text = $"Запусков: {_cutterStarts} · работа {FormatDuration(_cutterRunSeconds)}\n" +
                                  $"max L {_leftStartPeak:0.0} A · R {_rightStartPeak:0.0} A" +
                                  (_lastSpinUpSeconds is null ? string.Empty : $" · разгон {FormatSeconds(_lastSpinUpSeconds.Value)}");
        LeftCutterGauge.Value = _leftCutterSignedRpm;
        LeftCutterGauge.Direction = Math.Sign(_leftCutterSignedRpm == 0 ? 1 : _leftCutterSignedRpm);
        LeftCutterGauge.SecondaryValue = Math.Clamp(leftRpm / 3000d * 100d, 0, 100);
        LeftCutterGauge.IsActive = leftRpm >= 100;
        RightCutterGauge.Value = _rightCutterSignedRpm;
        RightCutterGauge.Direction = Math.Sign(_rightCutterSignedRpm == 0 ? 1 : _rightCutterSignedRpm);
        RightCutterGauge.SecondaryValue = Math.Clamp(rightRpm / 3000d * 100d, 0, 100);
        RightCutterGauge.IsActive = rightRpm >= 100;
        LeftCutterText.ToolTip = LeftCutterGauge.ToolTip =
            _robotProfile.IsLuba3 ? $"LUBA 3: raw {_lastRawLeftCutterRpm:0.0} eRPM → {_leftCutterSignedRpm:0.0} rpm" : null;
        RightCutterText.ToolTip = RightCutterGauge.ToolTip =
            _robotProfile.IsLuba3 ? $"LUBA 3: raw {_lastRawRightCutterRpm:0.0} eRPM → {_rightCutterSignedRpm:0.0} rpm" : null;
        var leftTemperature = TryTemperature(_latestCuttingValues, "lKMTemp");
        var rightTemperature = TryTemperature(_latestCuttingValues, "rKMTemp");
        UpdateMonitorCutterVisual(true, _leftCutterSignedRpm, leftCurrent, leftTemperature);
        UpdateMonitorCutterVisual(false, _rightCutterSignedRpm, rightCurrent, rightTemperature);
        if (_monitorRecording)
        {
            var detail = new Dictionary<string, double>
            {
                ["monitor_cutter_left"] = _leftCutterSignedRpm,
                ["monitor_cutter_right"] = _rightCutterSignedRpm,
                ["monitor_cutter_left_current"] = _calculatedLeftCutterCurrent ?? 0,
                ["monitor_cutter_right_current"] = _calculatedRightCutterCurrent ?? 0
            };
            if (leftTemperature is { } leftTemperatureValue)
                detail["monitor_cutter_left_temp"] = leftTemperatureValue;
            if (rightTemperature is { } rightTemperatureValue)
                detail["monitor_cutter_right_temp"] = rightTemperatureValue;
            MonitorCuttingDetailChart.AddSample(time, detail);
        }
        UpdateRobotOperatingState(time, null);

        var jamLeft = leftCurrent >= 0.8 && leftRpm < 1200;
        var jamRight = rightCurrent >= 0.8 && rightRpm < 1200;
        var imbalanceBad = running && (rpmImbalance > 20 || currentImbalance > 35);
        if (jamLeft || jamRight)
            SetCutterHealth($"Высокий риск заклинивания: {(jamLeft ? "левый" : "")} {(jamRight ? "правый" : "")} нож. Ток высокий при низких оборотах.", true);
        else if (imbalanceBad)
            SetCutterHealth("Обнаружен заметный дисбаланс между ножами. Проверьте загрязнение, свободный ход, крепление и состояние дисков.", true);
        else if (running)
            SetCutterHealth("Оба ножа вращаются. Критических признаков заклинивания по текущему отсчёту нет.", false);
        else
            SetCutterHealth("Ножи остановлены. Диагностика нагрузки появится во время вращения.", false);
    }


    private async Task RunLiftFastRefreshTickAsync()
    {
        if (_liftFastRefreshBusy || NodeTabs.SelectedItem != LiftTestTab || LiftRequested is null)
            return;

        _liftFastRefreshBusy = true;
        try
        {
            // The lift screen needs a faster live stream than the general monitor.
            // Keep requests serialized so a slow BLE response cannot create a queue.
            await LiftRequested.Invoke();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Lift fast refresh failed: {ex.Message}");
        }
        finally
        {
            _liftFastRefreshBusy = false;
        }
    }

    private void ApplyLiftTelemetry(NodeTelemetrySnapshot snapshot, DateTimeOffset time)
    {
        var actualCurrent = snapshot.Value("current");
        var current = actualCurrent ?? 0;
        if (actualCurrent is { } measured && Math.Abs(measured) > 0.0001)
            _directLiftCurrentAlwaysZero = false;
        var height = snapshot.Value("height");
        if (height is null) return;

        var speed = 0d;
        if (_lastLiftHeight is not null && _lastLiftAt is not null)
        {
            var seconds = Math.Max((time - _lastLiftAt.Value).TotalSeconds, 0.001);
            var rawSpeed = (height.Value - _lastLiftHeight.Value) / seconds;
            if (Math.Abs(rawSpeed) >= 0.2)
            {
                speed = rawSpeed;
                _displayedLiftSpeedMmPerSecond = rawSpeed;
                _lastLiftMotionAt = time;
                _liftEstimateActiveUntil = time.AddSeconds(3);
                var direction = rawSpeed > 0 ? "Поднимается" : "Опускается";
                if (_liftDirection == "Остановлен") _liftMovementStartedAt = time;
                _liftDirection = direction;
            }
            else if (_liftDirection != "Остановлен" && _lastLiftMotionAt is { } motionAt &&
                     time - motionAt <= TimeSpan.FromMilliseconds(550))
            {
                // Hold the last valid non-zero speed through duplicate/stale height
                // packets. A brief telemetry plateau is not a physical stop.
                speed = _displayedLiftSpeedMmPerSecond;
            }
            else if (_liftDirection != "Остановлен")
            {
                if (_liftMovementStartedAt is not null)
                    _lastLiftTravelSeconds = (time - _liftMovementStartedAt.Value).TotalSeconds;
                _liftDirection = "Остановлен";
                _liftMovementStartedAt = null;
                _displayedLiftSpeedMmPerSecond = 0;
                _lastLiftMotionAt = null;
            }
        }

        // Keep the lift charts limited to channels that are actually defined and
        // populated by the lift telemetry. Do not pass auxiliary placeholder
        // fields (power/state/error/RPM/voltage/temperature) into the chart.
        var currentSamples = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        if (actualCurrent is { } measuredCurrent &&
            !(Math.Abs(speed) >= 0.2 && Math.Abs(measuredCurrent) < 0.0001))
        {
            currentSamples["current"] = measuredCurrent;
        }
        // Once the lift has stopped, the previous telemetry sample must not remain
        // displayed as if the motor were still consuming current.
        if (currentSamples.Count == 0 && Math.Abs(speed) < 0.2)
            currentSamples["current"] = 0;
        if (currentSamples.Count > 0) LiftCurrentChart.AddSample(time, currentSamples);
        var target = LiftHeightSlider.Value;
        var combined = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
        {
            ["height"] = height.Value,
            ["liftTarget"] = target,
            ["liftDelta"] = Math.Abs(target - height.Value),
            ["liftSpeed"] = speed,
            ["liftEstimatedCurrent"] = _estimatedLiftCurrent
        };
        LiftHeightChart.AddSample(time, combined);
        LiftSpeedChart.AddSample(time, new Dictionary<string, double> { ["liftSpeed"] = speed });
        LiftLiveSpeedText.Text = Math.Abs(speed) >= 0.2 ? $"{speed:+0.0;-0.0;0.0} мм/с" : "0.0 мм/с";
        LiftLiveCurrentText.Text = Math.Abs(speed) >= 0.2 && actualCurrent is { } liveCurrent
            ? $"{liveCurrent:+0.00;-0.00;0.00} A"
            : "0.00 A";
        _lastLiftHeight = height;
        _lastLiftAt = time;
        LiftPositionNodeText.Text = $"Факт {height:0.0} мм · цель {target:0.0} мм · Δ {Math.Abs(target - height.Value):0.0} мм\n{_liftDirection}" +
                                    (_lastLiftTravelSeconds is null ? string.Empty : $"\nпоследний ход {FormatSeconds(_lastLiftTravelSeconds.Value)}");
        LiftPositionGauge.Minimum = _liftMinimum;
        LiftPositionGauge.Maximum = _liftMaximum;
        LiftPositionGauge.Value = height.Value;
        LiftPositionGauge.Direction = Math.Sign(speed == 0 ? 1 : speed);
        LiftPositionGauge.IsActive = Math.Abs(speed) >= 0.2;
        UpdateLiftRulerVisual(target, height.Value);
        UpdateLiftDirectionAnimation(speed, height.Value);
        var delta = Math.Abs(target - height.Value);
        if (_lastLiftCommandTarget is not null)
        {
            if (delta <= 1.0)
            {
                LiftCommandStatusText.Foreground = (MediaBrush)FindResource("AccentBrush");
                LiftCommandStatusText.Text = $"Подтверждено: задано {_lastLiftCommandTarget} мм · факт {height.Value:0.0} мм.";
            }
            else if (Math.Abs(speed) >= 0.2)
            {
                LiftCommandStatusText.Foreground = (MediaBrush)FindResource("WarnBrush");
                LiftCommandStatusText.Text = $"Движение: задано {_lastLiftCommandTarget} мм · факт {height.Value:0.0} мм.";
            }
            else if (_lastLiftCommandAt is not null && time - _lastLiftCommandAt.Value > TimeSpan.FromSeconds(5))
            {
                SetPulsing(LiftMovementRangeFill, false, 0.55);
                LiftCommandStatusText.Foreground = (MediaBrush)FindResource("ErrorBrush");
                LiftCommandStatusText.Text = $"Положение не достигнуто: задано {_lastLiftCommandTarget} мм · факт {height.Value:0.0} мм · Δ {delta:0.0} мм.";
            }
        }
        LiftOverviewNodeText.Text = $"{height:0.0} мм";
        MonitorLiftCardText.Text = $"↕ {height:0.0} мм";
        MonitorSchemeLiftText.Text = $"{height:0.0} мм";
        MonitorSchemeLiftText.Foreground = (MediaBrush)FindResource("AccentBrush");
        MonitorSchemeLiftGauge.Minimum = _liftMinimum;
        MonitorSchemeLiftGauge.Maximum = _liftMaximum;
        MonitorSchemeLiftGauge.Value = height.Value;
        MonitorSchemeLiftGauge.Direction = Math.Sign(speed == 0 ? 1 : speed);
        MonitorSchemeLiftGauge.IsActive = Math.Abs(speed) >= 0.2;
        LiftCurrentNodeText.Text = actualCurrent is null
            ? "Ток подъёма: NO DATA"
            : _directLiftCurrentAlwaysZero && Math.Abs(speed) >= 0.2
                ? "130/43 = 0 RAW при движении · ток НЕ ВАЛИДИРОВАН"
                : _directLiftCurrentAlwaysZero
                    ? "130/43 = 0 RAW · нагрузочный ток не подтверждён"
                    : $"130/43 = {current:0.00} RAW";
    }

    private void ApplyExtendedLiftTelemetry(NodeTelemetrySnapshot snapshot, DateTimeOffset time)
    {
        foreach (var item in snapshot.Values) _latestLiftValues[item.Key] = item.Value;
        var current = snapshot.Value("extendedCurrent");
        var extendedCurrentSamples = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        if (current is { } extendedMeasuredCurrent && Math.Abs(extendedMeasuredCurrent) > 0.01)
            extendedCurrentSamples["extendedCurrent"] = extendedMeasuredCurrent;
        if (extendedCurrentSamples.Count > 0)
            LiftCurrentChart.AddSample(time, extendedCurrentSamples);
        var extendedChartSamples = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        if (snapshot.Value("extendedHeight") is { } extendedHeight)
            extendedChartSamples["height"] = extendedHeight;
        if (current is { } extendedMeasuredCurrentForChart)
            extendedChartSamples["current"] = extendedMeasuredCurrentForChart;
        if (extendedChartSamples.Count > 0)
            LiftHeightChart.AddSample(time, extendedChartSamples);
        var voltage = snapshot.Value("liftVoltage");
        var temperature = snapshot.Value("liftTemperature") ?? TryTemperature(_latestLiftValues, "liftTemperature");
        var status = snapshot.Value("liftStatus");
        var error = snapshot.Value("liftError");
        var shownCurrent = current is not null && Math.Abs(current.Value) > 0.01
            ? $"{current.Value:+0.0;-0.0;0.0} A (прямой)"
            : $"{_estimatedLiftCurrent:0.0} A (оценка BMS)";
        LiftCurrentNodeText.Text =
            $"{shownCurrent} · " +
            $"{(voltage is null ? "—" : voltage.Value.ToString("0.0", CultureInfo.CurrentCulture))} V\n" +
            $"T {(temperature is null ? "—" : temperature.Value.ToString("0.0", CultureInfo.CurrentCulture))} °C · " +
            $"статус {status?.ToString("0") ?? "—"} · ошибка {error?.ToString("0") ?? "—"}";
        if (_stressRecording && _activeStressRequest?.Lift == true)
        {
            var stressLiftValues = new Dictionary<string, double>(snapshot.Values, StringComparer.OrdinalIgnoreCase);
            if (_lastLiftCommandTarget is { } target) stressLiftValues["lift_target"] = target;
            if (temperature is { } liftTemp) stressLiftValues["liftTemperature"] = liftTemp;
            StressLiftChart.AddSample(time, stressLiftValues);
            RecordStressTelemetryFrame(time, "lift_extended", stressLiftValues);
            if (temperature is { } criticalTemp && criticalTemp >= _activeStressRequest.CriticalMotorTemperature)
                SetStressCriticalFault("critical-lift-temperature", "LIFT",
                    $"CRITICAL LIFT TEMPERATURE · {criticalTemp:0.0} °C >= {_activeStressRequest.CriticalMotorTemperature:0.0} °C");
            if (error is { } liftError && Math.Abs(liftError) > 0.001)
                SetStressCriticalFault($"lift-error-{liftError:0}", "LIFT", $"LIFT ERROR · code {liftError:0}");
        }
    }

    private void ApplyEstimatedMotorCurrents(IReadOnlyDictionary<string, double> bms, DateTimeOffset time)
    {
        if (!bms.TryGetValue("current", out var bmsCurrent)) return;
        var totalDischargeCurrent = Math.Max(0, -bmsCurrent);
        var wheelSignal = _wheelSpeeds.Values.Sum();
        var cutterSignal = (_leftCutterRpm + _rightCutterRpm) / 6000d;
        var liftActive = _liftEstimateActiveUntil is not null && time <= _liftEstimateActiveUntil.Value;

        var wheelWeight = wheelSignal > 0.01 ? Math.Clamp(wheelSignal / 4d, 0.15, 1.2) :
            _wheelControlRunning ? 0.6 : 0;
        var cutterWeight = cutterSignal > 0.01 ? Math.Clamp(cutterSignal, 0.2, 1.2) :
            _cuttingControlRunning ? 0.7 : 0;
        var liftWeight = liftActive ? 0.55 : 0;
        var totalWeight = wheelWeight + cutterWeight + liftWeight;

        // When all actuators are inactive, learn the real electronics/compute baseline of this robot.
        if (totalWeight < 0.001 && totalDischargeCurrent is > 0.02 and < 3.0)
            _electronicsBaselineCurrent = _electronicsBaselineCurrent * 0.88 + totalDischargeCurrent * 0.12;

        var residual = Math.Max(0, totalDischargeCurrent - _electronicsBaselineCurrent);
        _estimatedWheelCurrent = totalWeight > 0 ? residual * wheelWeight / totalWeight : 0;
        var estimatedCutterTotal = totalWeight > 0 ? residual * cutterWeight / totalWeight : 0;
        _estimatedLiftCurrent = totalWeight > 0 ? residual * liftWeight / totalWeight : 0;

        var wheelKeys = new[] { "lf", "rf", "lb", "rb" };
        var wheelParts = wheelKeys.Select(prefix =>
            _wheelSpeeds.TryGetValue(prefix + "WMSpe", out var value) ? Math.Abs(value) : 0).ToArray();
        var wheelPartTotal = wheelParts.Sum();
        if (wheelPartTotal < 0.001 && _wheelControlRunning)
        {
            for (var index = 0; index < wheelParts.Length; index++) wheelParts[index] = 1;
            wheelPartTotal = wheelParts.Sum();
        }

        var estimated = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < wheelKeys.Length; index++)
        {
            var value = wheelPartTotal > 0 ? _estimatedWheelCurrent * wheelParts[index] / wheelPartTotal : 0;
            _estimatedWheelCurrents[wheelKeys[index]] = value;
            estimated[wheelKeys[index] + "WMEstCur"] = ToConsumptionCurrent(value);
        }

        var cutterPartTotal = _leftCutterRpm + _rightCutterRpm;
        _estimatedLeftCutterCurrent = cutterPartTotal > 0
            ? estimatedCutterTotal * _leftCutterRpm / cutterPartTotal
            : _cuttingControlRunning ? estimatedCutterTotal / 2 : 0;
        _estimatedRightCutterCurrent = cutterPartTotal > 0
            ? estimatedCutterTotal * _rightCutterRpm / cutterPartTotal
            : _cuttingControlRunning ? estimatedCutterTotal / 2 : 0;
        LiftCurrentChart.AddSample(time, new Dictionary<string, double>
        {
            ["liftEstimatedCurrent"] = ToConsumptionCurrent(_estimatedLiftCurrent)
        });
        LiftHeightChart.AddSample(time, new Dictionary<string, double>
        {
            ["liftEstimatedCurrent"] = ToConsumptionCurrent(_estimatedLiftCurrent)
        });

        RefreshWheelCards();
        UpdateMonitorWheelScheme(time);
        RefreshCutterCurrentCards();
        if (_directLiftCurrentAlwaysZero)
            LiftCurrentNodeText.Text = $"Штатный отчёт: 0.0 A\nоценка BMS: {_estimatedLiftCurrent:0.0} A";
    }

    private void ApplyChargingLiveSample(IReadOnlyDictionary<string, double> values, DateTimeOffset time)
    {
        if (_chargingSuppressedByDischarge || _dischargeRecording) return;
        if (!values.TryGetValue("voltage", out var voltage) ||
            !values.TryGetValue("current", out var current) ||
            !values.TryGetValue("level", out var soc)) return;
        var rawCurrent = current;
        var bmsConfirmsCharge = values.TryGetValue("charge_state", out var chargeState) && chargeState >= 2;
        if (bmsConfirmsCharge && current < -0.10) current = Math.Abs(current);
        var phase = current > 0.10 ? "Зарядка" : current > 0.03 ? "Поддержание" :
            current < -0.10 ? "Разряд" : "Покой";
        var batteryTemperature = ResolveBatteryTemperature(values, time);
        var bqTemperature = ResolveStoredTemperature(values, "bq_temperature");
        var mosTemperature = ResolveStoredTemperature(values, "mos_temperature");
        var cycleCount = ResolveCycleCount(values);
        var stateOfHealth = ResolveStateOfHealth(values);
        UpdateChargingStage(time, current);
        if (!_chargingHasStarted) return;
        var sample = new ChargingSample(time, voltage, current, soc, phase,
            batteryTemperature, _lastStationTemperature, rawCurrent, bqTemperature, mosTemperature,
            stateOfHealth, cycleCount, ResolveStateOfHealthSource(values, cycleCount),
            ResolveBmsCapacityMah(values, "design_cap"), ResolveBmsCapacityMah(values, "capacity"));
        _liveChargingSamples.Add(sample);
        UpdateChargingCards(_liveChargingSamples, isActive: true);
        var stage = _chargingWasActive ? "ЗАРЯДКА" : _chargingHasStarted ? "ПРЕРЫВАНИЕ / ОЖИДАНИЕ" :
            current >= 0.15 ? "ПОДТВЕРЖДЕНИЕ ЗАРЯДНОГО ТОКА" : "ПОИСК ЗАРЯДА";
        var elapsed = _liveChargingSamples.Count < 2
            ? TimeSpan.Zero : time - _liveChargingSamples[0].Time;
        ChargingLiveStatusText.Text = $"ЭТАП: {stage}\nВремя цикла: {FormatElapsed(elapsed)}\n" +
                                      $"Ток {current:0.0} A\nНапряжение {voltage:0.0} V\nSOC {soc:0.0}%";
        if (_showingChargingHistory) return;
        ChargingDiagnosticsText.Text = BuildChargingDiagnostics(_liveChargingSamples);
        var chartValues = new Dictionary<string, double>
        {
            ["current"] = current,
            ["raw_current"] = rawCurrent,
            ["charge_current"] = Math.Max(0, current),
            ["voltage"] = voltage,
            ["soc"] = soc,
            ["power"] = rawCurrent * voltage,
            ["charging"] = current > 0.05 ? 1 : 0
        };
        if (batteryTemperature is not null) chartValues["battery_temperature"] = batteryTemperature.Value;
        if (bqTemperature is not null) chartValues["bq_temperature"] = bqTemperature.Value;
        if (mosTemperature is not null) chartValues["mos_temperature"] = mosTemperature.Value;
        if (_lastStationTemperature is not null) chartValues["station_temperature"] = _lastStationTemperature.Value;
        ChargingPhaseHistoryChart.AddSample(time, chartValues);
        ChargingElectricalHistoryChart.AddSample(time, chartValues);
        ChargingCurrentHistoryChart.AddSample(time, chartValues);
        ChargingVoltageHistoryChart.AddSample(time, chartValues);
        ChargingSocHistoryChart.AddSample(time, chartValues);
        var temperatureValues = new Dictionary<string, double>();
        if (batteryTemperature is not null) temperatureValues["battery_temperature"] = batteryTemperature.Value;
        if (bqTemperature is not null) temperatureValues["bq_temperature"] = bqTemperature.Value;
        if (mosTemperature is not null) temperatureValues["mos_temperature"] = mosTemperature.Value;
        if (_lastStationTemperature is not null) temperatureValues["station_temperature"] = _lastStationTemperature.Value;
        if (temperatureValues.Count > 0) ChargingTemperatureHistoryChart.AddSample(time, temperatureValues);
        AddChargingCapacityPoint(time, _liveChargingSamples);
    }

    public void SetChargingSuppressed(bool suppressed)
    {
        _chargingSuppressedByDischarge = suppressed;
        _chargingCandidateStartedAt = null;
        _chargingCandidateSamples = 0;
        if (!suppressed) return;
        _chargingWasActive = false;
        _chargingHasStarted = false;
        _chargingSuppressedByDischarge = false;
        _activeChargingOperationKey = null;
        _activeChargingOperationStartedAt = null;
        ChargingLiveStatusText.Text = "ЗАПИСЬ ЗАРЯДКИ ПРИОСТАНОВЛЕНА\nВыполняется тест разрядки";
        SetChargingActivity(false, 0);
    }

    private void UpdateChargingStage(DateTimeOffset time, double current)
    {
        var positiveCurrent = current >= 0.15;
        if (!_chargingHasStarted)
        {
            if (positiveCurrent)
            {
                _chargingCandidateStartedAt ??= time;
                _chargingCandidateSamples++;
            }
            else
            {
                _chargingCandidateStartedAt = null;
                _chargingCandidateSamples = 0;
            }
        }
        var initialCurrentConfirmed = _chargingCandidateSamples >= 3 &&
                                      _chargingCandidateStartedAt is not null &&
                                      time - _chargingCandidateStartedAt.Value >= TimeSpan.FromSeconds(1.5);
        var active = _chargingHasStarted ? current > 0.10 : initialCurrentConfirmed;
        if (!_chargingHasStarted && !active) return;
        if (active == _chargingWasActive && _activeChargingOperationKey is not null) return;

        if (_activeChargingOperationKey is not null && _activeChargingOperationStartedAt is not null)
        {
            var previousLabel = _chargingWasActive ? "Зарядка" : _chargingHasStarted ? "Прерывание" : "Ожидание";
            var previousColor = _chargingWasActive ? MediaColor.FromRgb(69, 212, 157) :
                _chargingHasStarted ? MediaColor.FromRgb(255, 107, 119) : MediaColor.FromRgb(130, 148, 170);
            var completed = new RealtimeChartOperation(_activeChargingOperationKey, previousLabel,
                _activeChargingOperationStartedAt.Value, time, previousColor, "DONE");
            ChargingElectricalHistoryChart.UpsertOperation(completed);
            ChargingTemperatureHistoryChart.UpsertOperation(completed);
        }

        var wasStartedBeforeTransition = _chargingHasStarted;
        if (active)
        {
            _chargingHasStarted = true;
            _chargingCandidateStartedAt = null;
            _chargingCandidateSamples = 0;
        }
        _chargingWasActive = active;
        _activeChargingOperationStartedAt = time;
        _activeChargingOperationKey = $"charge-stage-{++_chargingOperationSequence}";
        var label = active ? (wasStartedBeforeTransition ? "Возобновление зарядки" : "Старт зарядки") :
            _chargingHasStarted ? "Прерывание зарядки" : "Ожидание зарядного тока";
        var color = active ? MediaColor.FromRgb(69, 212, 157) :
            _chargingHasStarted ? MediaColor.FromRgb(255, 107, 119) : MediaColor.FromRgb(130, 148, 170);
        var operation = new RealtimeChartOperation(_activeChargingOperationKey, label, time, null, color);
        ChargingElectricalHistoryChart.UpsertOperation(operation);
        ChargingTemperatureHistoryChart.UpsertOperation(operation);
    }

    public void SetChargingSessions(IEnumerable<ChargingSessionRecord> sessions)
    {
        _chargingSessions.Clear();
        _chargingSessions.AddRange(sessions.OrderByDescending(session => session.StartedAt));
        RefreshChargingSessionList();
    }

    /// <summary>
    /// Pure UI stopwatch, driven by the workspace 200-ms dispatcher timer.
    /// Never adds chart samples or reuses old BMS data as if it were fresh RX.
    /// </summary>
    public void TickChargingUiClock(DateTimeOffset now)
    {
        if (_showingChargingHistory || string.IsNullOrEmpty(_displayedActiveChargingSessionId))
            return;
        var active = _chargingSessions.FirstOrDefault(item =>
            item.Id == _displayedActiveChargingSessionId && item.IsActive);
        if (active is null) return;
        var elapsed = now - active.StartedAt;
        if (elapsed < TimeSpan.Zero) elapsed = TimeSpan.Zero;
        ChargingDurationText.Text = elapsed.ToString(@"hh\:mm\:ss\.f", CultureInfo.InvariantCulture);
        // Read only the dispatcher-owned live snapshot, not a background-mutated session List.
        var lastRx = _liveChargingSamples.LastOrDefault()?.Time;
        var rxAge = lastRx is { } at ? Math.Max(0, (now - at).TotalSeconds) : double.NaN;
        var rxStatus = double.IsFinite(rxAge)
            ? rxAge <= 3 ? $"BMS RX {rxAge:0.0} с назад" : $"BMS RX устарел: {rxAge:0.0} с"
            : "BMS RX пока не получен";
        ChargingLiveStatusText.Text = (active.IsInterrupted ? "ПАУЗА ЗАРЯДКИ" : "ЗАРЯДКА") +
            $"\nВремя: {ChargingDurationText.Text}\n{rxStatus}\n" +
            "Карточки и графики обновляются только по новым пакетам RX";
    }

    public void ApplyChargingSession(ChargingSessionRecord session)
    {
        var existing = _chargingSessions.FindIndex(item => item.Id == session.Id);
        if (existing >= 0) _chargingSessions[existing] = session;
        else _chargingSessions.Add(session);
        _chargingSessions.Sort((left, right) => right.StartedAt.CompareTo(left.StartedAt));
        RefreshChargingSessionList();
        if (session.IsActive)
        {
            if (!string.Equals(_displayedActiveChargingSessionId, session.Id, StringComparison.Ordinal))
            {
                _displayedActiveChargingSessionId = session.Id;
                _showingChargingHistory = false;
                _liveChargingSamples.Clear();
                _liveChargingSamples.AddRange(session.Samples);
                RenderChargingSamples(_liveChargingSamples);
            }
            CompleteChargingSessionButton.IsEnabled = true;
            var elapsed = DurationTextFormatter.Format(DateTimeOffset.Now - session.StartedAt);
            ChargingLiveStatusText.Text = session.IsInterrupted
                ? $"ЗАРЯДКА ПРЕРВАНА\nЦикл {elapsed}\nНачало {session.StartedAt.ToLocalTime():HH:mm:ss}\n" +
                  "Ожидание возобновления или ручного завершения"
                : $"ЗАРЯДКА ИДЁТ\nЦикл {elapsed}\nНачало {session.StartedAt.ToLocalTime():HH:mm:ss}";
        }
        else
        {
            if (string.Equals(_displayedActiveChargingSessionId, session.Id, StringComparison.Ordinal))
                _displayedActiveChargingSessionId = null;
            CompleteChargingSessionButton.IsEnabled = false;
            ChargingLiveStatusText.Text = $"Сеанс завершён {session.EndedText} · {session.EndReason}";
        }
    }

    private void RefreshChargingSessionList()
    {
        var selectedId = (ChargingSessionsGrid.SelectedItem as ChargingSessionRecord)?.Id;
        ChargingSessionsGrid.ItemsSource = null;
        ChargingSessionsGrid.ItemsSource = _chargingSessions;
        if (selectedId is not null)
            ChargingSessionsGrid.SelectedItem = _chargingSessions.FirstOrDefault(session => session.Id == selectedId);
    }

    private void ShowChargingSession(ChargingSessionRecord session)
    {
        _showingChargingHistory = true;
        RenderChargingSamples(session.Samples);
    }

    private void RenderChargingSamples(IReadOnlyList<ChargingSample> samples)
    {
        ChargingCurrentHistoryChart.Clear();
        ChargingVoltageHistoryChart.Clear();
        ChargingElectricalHistoryChart.Clear();
        ChargingSocHistoryChart.Clear();
        ChargingPhaseHistoryChart.Clear();
        ChargingTemperatureHistoryChart.Clear();
        ChargingCapacityAhHistoryChart.Clear();
        ChargingEnergyWhHistoryChart.Clear();
        var seconds = samples.Count < 2 ? 180 :
            Math.Max(180, (int)Math.Ceiling((samples[^1].Time - samples[0].Time).TotalSeconds + 10));
        ChargingCurrentHistoryChart.WindowSeconds = seconds;
        ChargingVoltageHistoryChart.WindowSeconds = seconds;
        ChargingElectricalHistoryChart.WindowSeconds = seconds;
        ChargingSocHistoryChart.WindowSeconds = seconds;
        ChargingPhaseHistoryChart.WindowSeconds = seconds;
        ChargingTemperatureHistoryChart.WindowSeconds = seconds;
        ChargingCapacityAhHistoryChart.WindowSeconds = seconds;
        ChargingEnergyWhHistoryChart.WindowSeconds = seconds;
        var prefix = new List<ChargingSample>();
        foreach (var sample in samples)
        {
            prefix.Add(sample);
            var values = new Dictionary<string, double>
            {
                ["current"] = sample.Current,
                ["charge_current"] = Math.Max(0, sample.Current),
                ["voltage"] = sample.Voltage,
                ["soc"] = sample.StateOfCharge,
                ["power"] = Math.Max(0, sample.Current) * sample.Voltage,
                ["charging"] = sample.Current > 0.05 ? 1 : 0
            };
            values["raw_current"] = sample.RawCurrent ?? sample.Current;
            values["power"] = (sample.RawCurrent ?? sample.Current) * sample.Voltage;
            if (sample.BatteryTemperature is not null)
                values["battery_temperature"] = sample.BatteryTemperature.Value;
            if (sample.BqTemperature is not null)
                values["bq_temperature"] = sample.BqTemperature.Value;
            if (sample.MosTemperature is not null)
                values["mos_temperature"] = sample.MosTemperature.Value;
            if (sample.StationTemperature is not null)
                values["station_temperature"] = sample.StationTemperature.Value;
            ChargingPhaseHistoryChart.AddSample(sample.Time, values);
            ChargingElectricalHistoryChart.AddSample(sample.Time, values);
            ChargingCurrentHistoryChart.AddSample(sample.Time, values);
            ChargingVoltageHistoryChart.AddSample(sample.Time, values);
            ChargingSocHistoryChart.AddSample(sample.Time, values);
            var temperatures = new Dictionary<string, double>();
            if (sample.BatteryTemperature is not null)
                temperatures["battery_temperature"] = sample.BatteryTemperature.Value;
            if (sample.BqTemperature is not null)
                temperatures["bq_temperature"] = sample.BqTemperature.Value;
            if (sample.MosTemperature is not null)
                temperatures["mos_temperature"] = sample.MosTemperature.Value;
            if (sample.StationTemperature is not null)
                temperatures["station_temperature"] = sample.StationTemperature.Value;
            if (temperatures.Count > 0) ChargingTemperatureHistoryChart.AddSample(sample.Time, temperatures);
            AddChargingCapacityPoint(sample.Time, prefix);
        }
        ChargingDiagnosticsText.Text = BuildChargingDiagnostics(samples);
        UpdateChargingCards(samples, isActive: !_showingChargingHistory);
    }

    private void UpdateChargingCards(IReadOnlyList<ChargingSample> samples, bool isActive)
    {
        if (samples.Count == 0)
        {
            ChargingSocCardText.Text = ChargingCurrentCardText.Text = ChargingVoltageCardText.Text =
                ChargingTemperatureCardText.Text = ChargingEnergyCardText.Text = "—";
            ChargingDurationText.Text = "00:00:00";
            ChargingTimeDetailText.Text = "начало —\nконец —\nзаряд — %/ч";
            ChargingCurrentDetailText.Text = "сред. —\nмаксимум —";
            ChargingVoltageDetailText.Text = "сред. —\nминимум —";
            ChargingDesignCapacityText.Text = "Design capacity — mAh";
            ChargingMeasuredCapacityText.Text = "Measured / remaining — mAh";
            ChargingEnergyDetailText.Text = "расчёт — Wh\nполучено — Wh\nноминал —";
            ChargingNominalAhBarText.Text = "Номинал —";
            ChargingEstimatedAhBarText.Text = "Расчётный факт —";
            ChargingNominalWhBarText.Text = "Номинал —";
            ChargingEstimatedWhBarText.Text = "Расчётный факт —";
            ChargingAhConfidenceText.Text = ChargingWhConfidenceText.Text = "Достоверность 0%";
            ChargingEstimatedAhBarScale.ScaleY = ChargingEstimatedWhBarScale.ScaleY = 0;
            SetTemperatureReadout(ChargingBatteryTemperatureText, "Батарея", null);
            SetTemperatureReadout(ChargingBqTemperatureText, "BQ", null);
            SetTemperatureReadout(ChargingMosTemperatureText, "MOS", null);
            SetTemperatureReadout(ChargingStationTemperatureText, "Станция", null);
            ChargingSocProgress.Value = 0;
            ChargingSocGauge.Value = double.NaN;
            ChargingVoltageGauge.Value = double.NaN;
            ChargingTemperatureGauge.Value = double.NaN;
            ChargingVoltageFillTransform.ScaleX = 0;
            ChargingTemperatureFillTransform.ScaleY = 0;
            SetChargingActivity(false, 0);
            return;
        }

        var record = new ChargingSessionRecord
        {
            StartedAt = samples[0].Time,
            EndedAt = isActive ? null : samples[^1].Time,
            Samples = samples.ToList(),
            NominalCapacityAh = _robotProfile.Battery.CapacityAh,
            NominalEnergyWh = _robotProfile.Battery.EnergyWh
        };
        var last = samples[^1];
        ChargingDurationText.Text = record.DurationText;
        ChargingTimeDetailText.Text =
            $"начало {record.StartedAt.ToLocalTime():HH:mm:ss}\nконец {record.EstimatedEndTimeText}\n" +
            $"заряд {record.ChargeRateText}";
        ChargingSocCardText.Text = $"{last.StateOfCharge:0.0}%";
        ChargingSocProgress.Value = Math.Clamp(last.StateOfCharge, 0, 100);
        ChargingSocGauge.Value = last.StateOfCharge;
        ChargingSocGauge.DisplayText = $"{last.StateOfCharge:0.0}%";
        ChargingSocCardText.Foreground = new SolidColorBrush(ChargingSocGauge.DisplayColor);
        var chargingCapacity = samples.LastOrDefault(item =>
            item.DesignCapacityMah is not null || item.MeasuredRemainingCapacityMah is not null);
        ChargingDesignCapacityText.Text = chargingCapacity?.DesignCapacityMah is { } designCapacity
            ? $"Design capacity {designCapacity:0} mAh" : "Design capacity — mAh";
        ChargingMeasuredCapacityText.Text = chargingCapacity?.MeasuredRemainingCapacityMah is { } measuredCapacity
            ? $"Measured / remaining {measuredCapacity:0} mAh" : "Measured / remaining — mAh";
        ChargingMeasuredCapacityText.Foreground = new SolidColorBrush(ChargingSocGauge.DisplayColor);
        var signedChargingCurrent = Math.Max(0, last.Current);
        var signedChargingSamples = samples.Select(item => Math.Max(0, item.Current)).ToArray();
        var signedChargingPeak = signedChargingSamples.MaxBy(value => Math.Abs(value));
        ChargingCurrentCardText.Text = $"{signedChargingCurrent:+0.0;-0.0;0.0} A";
        ChargingCurrentCardText.Foreground = CurrentBrush(signedChargingCurrent);
        ChargingCurrentDetailText.Text = $"сред. {signedChargingSamples.Average():+0.0;-0.0;0.0} A\n" +
                                         $"пик {signedChargingPeak:+0.0;-0.0;0.0} A · зарядный {last.Current:0.0} A";
        ChargingCurrentDetailText.Foreground = CurrentBrush(signedChargingSamples.Average());
        ChargingVoltageCardText.Text = $"{last.Voltage:0.0} V";
        ChargingVoltageCardText.Foreground = VoltageBrush(last.Voltage);
        ChargingVoltageFillTransform.ScaleX = Math.Clamp((last.Voltage - 18d) / 8d, 0, 1);
        ChargingVoltageGauge.Value = last.Voltage;
        ChargingVoltageDetailText.Text = $"сред. {record.AverageVoltageText}\nмин. {record.MinimumVoltageText}";
        ChargingTemperatureCardText.Text =
            $"Батарея {TemperatureText(last.BatteryTemperature)}\n" +
            $"BQ {TemperatureText(last.BqTemperature)}\n" +
            $"MOS {TemperatureText(last.MosTemperature)}\n" +
            $"Станция {TemperatureText(last.StationTemperature)}";
        ChargingTemperatureCardText.Foreground = TemperatureBrush(new[]
            { last.BatteryTemperature, last.BqTemperature, last.MosTemperature, last.StationTemperature }
            .Where(value => value is not null).Select(value => value!.Value).DefaultIfEmpty().Max());
        SetTemperatureReadout(ChargingBatteryTemperatureText, "Батарея", last.BatteryTemperature);
        SetTemperatureReadout(ChargingBqTemperatureText, "BQ", last.BqTemperature);
        SetTemperatureReadout(ChargingMosTemperatureText, "MOS", last.MosTemperature);
        SetTemperatureReadout(ChargingStationTemperatureText, "Станция", last.StationTemperature);
        var visualTemperature = new[]
            { last.BatteryTemperature, last.BqTemperature, last.MosTemperature, last.StationTemperature }
            .Where(value => value is not null).Select(value => value!.Value).DefaultIfEmpty(0).Max();
        SetTemperatureVisual(ChargingTemperatureFill, ChargingTemperatureFillTransform, visualTemperature);
        ChargingTemperatureGauge.Value = visualTemperature;
        SetChargingActivity(isActive && last.Current > 0.10, Math.Max(0, last.Current));
        ChargingEnergyCardText.Text = $"{record.EstimatedFullCapacityText}\n{record.EstimatedEnergyText}";
        ChargingEnergyDetailText.Text =
            $"оценка {record.CapacityComparisonText} / {record.EnergyComparisonText}\n" +
            $"получено {record.CapacityText} / {record.EnergyText}\n" +
            $"номинал {_robotProfile.Battery.CapacityAh:0.0} Ah / {_robotProfile.Battery.EnergyWh:0.0} Wh";
        UpdateChargingEstimateBars(record);
    }

    private void UpdateChargingEstimateBars(ChargingSessionRecord record)
    {
        ChargingNominalAhBarText.Text = $"Номинал {record.NominalCapacityAh:0.0} Ah";
        ChargingNominalWhBarText.Text = $"Номинал {record.NominalEnergyWh:0.0} Wh";
        ChargingEstimatedAhBarText.Text = record.EstimatedCapacityAh is { } ah
            ? $"Расчётный факт {ah:0.0} Ah" : "Расчётный факт —";
        ChargingEstimatedWhBarText.Text = record.EstimatedEnergyWh is { } wh
            ? $"Расчётный факт {wh:0.0} Wh" : "Расчётный факт —";
        ChargingEstimatedAhBarScale.ScaleY = record.EstimatedCapacityAh is { } estimatedAh && record.NominalCapacityAh > 0
            ? Math.Clamp(estimatedAh / record.NominalCapacityAh, 0, 1.35) : 0;
        ChargingEstimatedWhBarScale.ScaleY = record.EstimatedEnergyWh is { } estimatedWh && record.NominalEnergyWh > 0
            ? Math.Clamp(estimatedWh / record.NominalEnergyWh, 0, 1.35) : 0;
        ChargingAhConfidenceText.Text = ChargingWhConfidenceText.Text = record.CapacityEstimateConfidenceText;
    }

    private void SetChargingActivity(bool active, double current)
    {
        ChargingActivityIndicator.Fill = new SolidColorBrush(active
            ? MediaColor.FromRgb(69, 212, 157) : MediaColor.FromRgb(83, 100, 122));
        ChargingCurrentBolt.Foreground = active ? CurrentBrush(current) : (MediaBrush)FindResource("MutedBrush");
        SetPulsing(ChargingActivityIndicator, active, 0.55);
        SetPulsing(ChargingCurrentBolt, active, Math.Clamp(0.85 - current * 0.08, 0.22, 0.75));
        SetPulsing(ChargingVoltageGauge, active && double.IsFinite(ChargingVoltageGauge.Value), 0.90);
    }

    private void AddChargingCapacityPoint(DateTimeOffset time, IReadOnlyList<ChargingSample> samples)
    {
        if (samples.Count < 2) return;
        var record = new ChargingSessionRecord
        {
            StartedAt = samples[0].Time,
            EndedAt = samples[^1].Time,
            Samples = samples.ToList(),
            NominalCapacityAh = _robotProfile.Battery.CapacityAh,
            NominalEnergyWh = _robotProfile.Battery.EnergyWh
        };
        var values = new Dictionary<string, double>
        {
            ["nominal_ah"] = record.NominalCapacityAh,
            ["nominal_wh"] = record.NominalEnergyWh
        };
        if (record.EstimatedCapacityAh is { } estimatedAh) values["estimated_ah"] = estimatedAh;
        if (record.EstimatedEnergyWh is { } estimatedWh) values["estimated_wh"] = estimatedWh;
        ChargingCapacityAhHistoryChart.AddSample(time, values);
        ChargingEnergyWhHistoryChart.AddSample(time, values);
    }

    private void ChargingSeriesCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized || ChargingElectricalHistoryChart is null ||
            sender is not System.Windows.Controls.CheckBox { Tag: string key } checkBox) return;
        ChargingElectricalHistoryChart.SetSeriesVisible(key, checkBox.IsChecked == true);
    }

    private void ChargingTemperatureSeriesCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized || ChargingTemperatureHistoryChart is null ||
            sender is not System.Windows.Controls.CheckBox { Tag: string key } checkBox) return;
        ChargingTemperatureHistoryChart.SetSeriesVisible(key, checkBox.IsChecked == true);
    }

    private void ResetChargingZoomButton_Click(object sender, RoutedEventArgs e) =>
        ChargingElectricalHistoryChart.ResetZoom();

    private void ResetChargingTemperatureZoomButton_Click(object sender, RoutedEventArgs e) =>
        ChargingTemperatureHistoryChart.ResetZoom();

    private void UnifiedSeriesCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized || sender is not System.Windows.Controls.CheckBox { Tag: string tag } checkBox)
            return;
        var split = tag.Split(':', 2);
        if (split.Length != 2) return;
        var chart = split[0] switch
        {
            "discharge" => DischargeUnifiedChart,
            "discharge-power" => DischargePowerChart,
            "discharge-current" => DischargeMotorCurrentChart,
            "discharge-cutting" => DischargeCuttingChart,
            "discharge-temperature" => DischargeTemperatureChart,
            "wheel" => WheelUnifiedChart,
            "cutting" => CuttingUnifiedChart,
            _ => null
        };
        if (chart is null) return;
        foreach (var key in split[1].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            chart.SetSeriesVisible(key, checkBox.IsChecked == true);
    }

    private void ResetUnifiedZoomButton_Click(object sender, RoutedEventArgs e)
    {
        var tag = (sender as System.Windows.Controls.Button)?.Tag?.ToString();
        var chart = tag switch
        {
            "discharge" => DischargeUnifiedChart,
            "discharge-power" => DischargePowerChart,
            "discharge-current" => DischargeMotorCurrentChart,
            "discharge-cutting" => DischargeCuttingChart,
            "discharge-temperature" => DischargeTemperatureChart,
            "wheel" => WheelUnifiedChart,
            "cutting" => CuttingUnifiedChart,
            _ => null
        };
        chart?.ResetZoom();
    }

    private static string BuildChargingDiagnostics(IReadOnlyList<ChargingSample> samples)
    {
        if (samples.Count < 2) return "Недостаточно точек для расчётного анализа зарядки.";
        var session = new ChargingSessionRecord { StartedAt = samples[0].Time, Samples = samples.ToList() };
        var peakCurrent = samples.Max(sample => Math.Max(0, sample.Current));
        var lastCurrent = Math.Max(0, samples[^1].Current);
        var taper = peakCurrent > 0.1 && lastCurrent < peakCurrent * 0.35
            ? "ток заметно снизился к концу (этап насыщения / taper)"
            : "выраженное снижение тока к концу пока не обнаружено";
        var interruptionDetails = session.Interruptions.Count == 0
            ? "Прерываний зарядного тока не обнаружено."
            : string.Join(" ", session.Interruptions.Select((item, index) =>
            {
                var station = item.StationTemperature is null ? "T станции нет данных" :
                    $"T станции max {item.StationTemperature:0.0} °C";
                var battery = item.BatteryTemperature is null ? "T батареи нет данных" :
                    $"T батареи max {item.BatteryTemperature:0.0} °C";
                var resumed = item.EndedAt is null ? "зарядка пока не восстановилась" :
                    $"восстановилась через {FormatElapsed(item.Duration)}";
                return $"Прерывание {index + 1}: {item.StartedAt.ToLocalTime():HH:mm:ss}, SOC {item.StateOfCharge:0.0}%, " +
                       $"{resumed}, {battery}, {station}.";
            }));
        var stationValues = samples.Where(sample => sample.StationTemperature is not null)
            .Select(sample => sample.StationTemperature!.Value).ToArray();
        var stationAssessment = stationValues.Length < 2
            ? "Температура станции: недостаточно данных для оценки."
            : $"Температура станции {stationValues[0]:0.0} → {stationValues[^1]:0.0} °C, " +
              $"max {stationValues.Max():0.0} °C; " +
              (stationValues.Max() - stationValues.Min() >= 12
                  ? "обнаружен заметный нагрев — сопоставьте его по времени с падениями тока."
                  : "выраженного роста относительно начала сеанса не обнаружено.");
        return $"Измерено: SOC {session.SocRangeText}; Iср {session.AverageCurrentText}; Uср {session.AverageVoltageText}; " +
               $"температуры {session.TemperatureRangeText}. Рассчитано: {session.CapacityText}; {session.EnergyText}; " +
               $"{session.ChargeRateText}; {session.ChargeRateAhText}; средняя мощность {session.AveragePowerText}. " +
               $"По форме тока: {taper}. {interruptionDetails} {stationAssessment} " +
               "При прерывании проверьте контактные площадки, питание станции, повторную парковку, ошибки и рост температуры. " +
               "Raw-ток BMS сохраняется отдельно, когда прошивка использует обратный знак.";
    }

    private void ShowLiveCharging()
    {
        _showingChargingHistory = false;
        RenderChargingSamples(_liveChargingSamples);
    }

    private void ObserveDischargeSample(IReadOnlyDictionary<string, double> values, DateTimeOffset time)
    {
        if (!values.TryGetValue("voltage", out var voltage) ||
            !values.TryGetValue("current", out var current) || !values.TryGetValue("level", out var soc)) return;
        var batteryTemperature = ResolveBatteryTemperature(values, time);
        var bqTemperature = ResolveStoredTemperature(values, "bq_temperature");
        var mosTemperature = ResolveStoredTemperature(values, "mos_temperature");
        var motorCurrents = BuildDischargeMotorCurrents();
        var motorSpeeds = BuildDischargeMotorSpeeds();
        var motorTemperatures = BuildDischargeMotorTemperatures();
        var sample = new DiagnosticPowerSample(time, voltage, current, soc,
            batteryTemperature, null, motorCurrents, motorTemperatures, motorSpeeds,
            bqTemperature, mosTemperature, ResolveStateOfHealth(values), ResolveCycleCount(values),
            ResolveBmsCapacityMah(values, "design_cap"), ResolveBmsCapacityMah(values, "capacity"));
        if (!_dischargeRecording)
        {
            // Cards are live telemetry, not merely a summary of an already-started test.
            // This also makes it obvious that BLE/BMS is healthy before a load is enabled.
            if (!_showingDischargeHistory && time - _lastDischargeVisualUpdate >= TimeSpan.FromSeconds(1))
            {
                _lastDischargeVisualUpdate = time;
                UpdateDischargeCards(new[] { sample });
            }
            return;
        }
        _dischargeSamples.Add(sample);
        if (_showingDischargeHistory) return;
        // Keep every diagnostic sample in the test record, but refresh the expensive WPF
        // charts/cards at most once per second. This prevents an O(n²) statistics/rendering
        // workload during long discharge runs without reducing saved diagnostic detail.
        if (time - _lastDischargeVisualUpdate < TimeSpan.FromSeconds(1)) return;
        _lastDischargeVisualUpdate = time;
        DischargePowerChart.AddSample(time, new Dictionary<string, double>
        {
            ["voltage"] = voltage,
            ["discharge_current"] = current,
            ["power"] = current * voltage,
            ["soc"] = soc
        });
        UpdateDischargeCards(_dischargeSamples);
        DischargeStatusText.Text = $"ТЕСТ ИДЁТ\nНапряжение {voltage:0.0} V\n" +
                                   $"Ток {current:+0.0;-0.0;0.0} A\nSOC {soc:0.0}%";
    }

    private Dictionary<string, double> BuildDischargeMotorCurrents()
    {
        var result = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
        {
            ["lift"] = ToConsumptionCurrent(_estimatedLiftCurrent)
        };
        if (_calculatedLeftCutterCurrent is { } left) result["cutter_left"] = left;
        if (_calculatedRightCutterCurrent is { } right) result["cutter_right"] = right;
        return result;
    }

    private Dictionary<string, double> BuildDischargeMotorSpeeds() => new(StringComparer.OrdinalIgnoreCase)
    {
        ["wheel_lf_speed"] = SignedWheelSpeed("lf"),
        ["wheel_rf_speed"] = SignedWheelSpeed("rf"),
        ["wheel_lb_speed"] = SignedWheelSpeed("lb"),
        ["wheel_rb_speed"] = SignedWheelSpeed("rb"),
        ["cutter_left_rpm"] = _leftCutterSignedRpm,
        ["cutter_right_rpm"] = _rightCutterSignedRpm
    };

    private double SignedWheelSpeed(string prefix) =>
        _latestWheelValues.TryGetValue(prefix + "WMSpe", out var value) && Math.Abs(value) >= 0.0005
            ? value
            : 0;

    private Dictionary<string, double> BuildDischargeMotorTemperatures()
    {
        var result = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        void Copy(IReadOnlyDictionary<string, double> source, string destination, params string[] aliases)
        {
            foreach (var alias in aliases)
            {
                if (!source.TryGetValue(alias, out var value) || !double.IsFinite(value)) continue;
                result[destination] = value;
                return;
            }
        }

        Copy(_latestWheelValues, "wheel_lf_temp", "lfWMTemp", "lfTemperature");
        Copy(_latestWheelValues, "wheel_rf_temp", "rfWMTemp", "rfTemperature");
        Copy(_latestWheelValues, "wheel_lb_temp", "lbWMTemp", "lbTemperature");
        Copy(_latestWheelValues, "wheel_rb_temp", "rbWMTemp", "rbTemperature");
        Copy(_latestCuttingValues, "cutter_left_temp", "lKMTemp");
        Copy(_latestCuttingValues, "cutter_right_temp", "rKMTemp");
        Copy(_latestCuttingValues, "cutter_left_mos_temp", "lKMMosTemp");
        Copy(_latestCuttingValues, "cutter_right_mos_temp", "rKMMosTemp");
        Copy(_latestLiftValues, "lift_temperature", "liftTemperature");
        Copy(_latestLiftValues, "lift_mos_temperature", "liftMosTemperature");
        return result;
    }

    private async void StartStressButton_Click(object sender, RoutedEventArgs e)
    {
        if (StartStressTestRequested is null) return;
        try
        {
            var minutes = 10d;
            if (StressDurationComboBox.SelectedItem is not System.Windows.Controls.ComboBoxItem selected ||
                selected.Tag is not string tag ||
                !double.TryParse(tag, NumberStyles.Float, CultureInfo.InvariantCulture, out minutes))
                throw new InvalidOperationException("Выберите длительность стресс-теста.");
            if (!new[] { 10d, 20d, 30d, 40d, 50d, 60d, 90d, 120d }.Contains(minutes))
                throw new InvalidOperationException("Допустимая длительность: 10–60 минут с шагом 10, затем 90 или 120 минут.");

            int ParseSeconds(System.Windows.Controls.TextBox box, string label, int minimum, int maximum)
            {
                if (!int.TryParse(box.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ||
                    value < minimum || value > maximum)
                    throw new InvalidOperationException($"{label}: допустимо {minimum}–{maximum} с.");
                return value;
            }

            double ParseDouble(System.Windows.Controls.TextBox box, string label, double minimum, double maximum)
            {
                var raw = box.Text.Trim().Replace(',', '.');
                if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ||
                    value < minimum || value > maximum)
                    throw new InvalidOperationException($"{label}: допустимо {minimum:0.#}–{maximum:0.#}.");
                return value;
            }

            var peakDuration = ParseSeconds(StressPeakDurationBox, "Длительность пика", 1, 30);
            var peakMin = ParseSeconds(StressPeakMinBox, "Минимальный интервал пиков", 5, 300);
            var peakMax = ParseSeconds(StressPeakMaxBox, "Максимальный интервал пиков", peakMin, 600);
            var sustainedSeconds = ParseSeconds(StressSustainedSecondsBox, "Sustained load", 10, 120);
            var batteryTempLimit = ParseDouble(StressCriticalBatteryTemperatureBox, "Battery temperature max", 35, 80);
            var motorTempLimit = ParseDouble(StressCriticalMotorTemperatureBox, "Motor temperature max", 40, 120);
            var electronicsTempLimit = ParseDouble(StressCriticalElectronicsTemperatureBox, "Electronics temperature max", 40, 120);
            var batteryCurrentLimit = ParseDouble(StressMaximumBatteryCurrentBox, "Battery current max", 0, 100);
            var request = new StressTestRequest(TimeSpan.FromMinutes(minutes),
                StressWheelsCheckBox.IsChecked == true,
                StressCuttingCheckBox.IsChecked == true,
                StressLiftCheckBox.IsChecked == true,
                StressWheelMaximumSlider.Value,
                StressPeakCheckBox.IsChecked == true,
                peakDuration, peakMin, peakMax, sustainedSeconds,
                StressMonitorBmsCheckBox.IsChecked == true,
                StressMonitorElectronicsCheckBox.IsChecked == true,
                StressMonitorPositioningCheckBox.IsChecked == true,
                StressMonitorLidarCheckBox.IsChecked == true,
                StressMonitorNetworksCheckBox.IsChecked == true,
                StressMonitorCameraCheckBox.IsChecked == true,
                StressMonitorSensorsCheckBox.IsChecked == true,
                batteryTempLimit, motorTempLimit, electronicsTempLimit, batteryCurrentLimit,
                StressAbortOnStallCheckBox.IsChecked == true);
            if (!request.Wheels && !request.CuttingMotors && !request.Lift)
                throw new InvalidOperationException("Выберите хотя бы одну систему активной нагрузки.");

            StartStressButton.IsEnabled = false;
            StopStressButton.IsEnabled = true;
            await StartStressTestRequested(request);
        }
        catch (Exception error)
        {
            StartStressButton.IsEnabled = true;
            StopStressButton.IsEnabled = false;
            StressStateText.Text = "ОШИБКА";
            StressStateText.Foreground = (MediaBrush)FindResource("ErrorBrush");
            StressStatusText.Text = error.Message;
        }
    }

    private async void StopStressButton_Click(object sender, RoutedEventArgs e)
    {
        StopStressButton.IsEnabled = false;
        StressStateText.Text = "ОСТАНОВКА…";
        StressStateText.Foreground = (MediaBrush)FindResource("WarnBrush");
        if (StopStressTestRequested is not null)
        {
            try { await StopStressTestRequested(); }
            catch (Exception error) { StressStatusText.Text = $"Ошибка аварийной остановки: {error.Message}"; }
        }
    }

    public string? GetStressSafetyFault() => _stressRecording ? _stressCriticalFault : null;

    /// <summary>Isolation follows confirmed command groups, never individual physical motors.</summary>
    public bool IsStressActuatorGroupSuppressed(string group) =>
        _stressRecording && _stressSuppressedGroups.Contains(group);

    public void SuppressStressActuatorGroup(string group, string reason)
    {
        if (!_stressRecording || !LubaLinkInspector.Services.BenchStressPlanner.IsRecoverableMotorGroup(group)) return;
        if (!_stressSuppressedGroups.Add(group)) return;
        RecordStressEvent("GROUP ISOLATED", $"{group} · {reason}");
        RecordStressAnomaly($"isolated-{group}", group, $"Нагрузка группы {group} отключена: {reason}", "DEGRADED");
    }

    /// <summary>Soft derating only. Hard safety interlocks remain authoritative.</summary>
    public double GetStressThermalLoadFactor()
    {
        if (!_stressRecording || _activeStressRequest is null) return 1;
        var limits = _activeStressRequest;
        var factor = 1.0;
        void Apply(double? observed, double critical)
        {
            if (observed is not { } value || !double.IsFinite(value)) return;
            factor = Math.Min(factor, Math.Clamp((critical - value) / 10.0, 0.0, 1.0));
        }
        Apply(_lastBatteryTemperature, limits.CriticalBatteryTemperature);
        Apply(_lastCpuTemperature, limits.CriticalElectronicsTemperature);
        foreach (var name in new[] { "lfWMTemp", "rfWMTemp", "lbWMTemp", "rbWMTemp" })
            Apply(TryTemperature(_latestWheelValues, name), limits.CriticalMotorTemperature);
        foreach (var name in new[] { "lKMTemp", "rKMTemp" })
            Apply(TryTemperature(_latestCuttingValues, name), limits.CriticalMotorTemperature);
        return factor;
    }


    private double ResolveStressBatteryCurrentLimit(StressTestRequest request)
    {
        if (request.MaximumBatteryCurrent > 0) return request.MaximumBatteryCurrent;
        // First-version service limit: use known pack capacity when available instead of
        // pretending that one hard current limit fits every LUBA generation. The value is
        // deliberately editable in the Stress Test UI and saved in the session profile.
        return Math.Clamp(_robotProfile.Battery.CapacityAh * 3.0, 15, 40);
    }

    private void SetStressCriticalFault(string key, string subsystem, string description)
    {
        if (!_stressRecording || _stressCriticalFault is not null) return;
        _stressCriticalFault = description;
        RecordStressEvent("SAFETY ABORT", $"{subsystem} · {description}");
        RecordStressAnomaly(key, subsystem, description, "CRITICAL");
    }

    private void ObserveStressInterMotorImbalance(string subsystem, IReadOnlyDictionary<string, double> values,
        DateTimeOffset time, IEnumerable<(string Prefix, string Label)> motors, string speedSuffix,
        string directCurrentSuffix, string estimateCurrentSuffix, double runningThreshold)
    {
        if (!_stressRecording) return;
        var rows = new List<(string Prefix, string Label, double Speed, double Current, string Source)>();
        foreach (var (prefix, label) in motors)
        {
            if (!values.TryGetValue(prefix + speedSuffix, out var rawSpeed)) continue;
            var speed = Math.Abs(rawSpeed);
            if (speed < runningThreshold) continue;
            double current;
            string source;
            if (values.TryGetValue(prefix + directCurrentSuffix, out var direct) && Math.Abs(direct) > 0.01)
            {
                current = Math.Abs(direct); source = "direct";
            }
            else if (values.TryGetValue(prefix + estimateCurrentSuffix, out var estimate) && Math.Abs(estimate) > 0.01)
            {
                current = Math.Abs(estimate); source = "estimate";
            }
            else continue;
            rows.Add((prefix, label, speed, current, source));
        }
        if (rows.Count < 2) return;

        foreach (var row in rows)
        {
            var peers = rows.Where(peer => !peer.Prefix.Equals(row.Prefix, StringComparison.OrdinalIgnoreCase) &&
                                           Math.Abs(peer.Speed - row.Speed) <= Math.Max(runningThreshold, row.Speed * 0.25))
                .ToArray();
            if (peers.Length == 0) continue;
            var peerCurrent = peers.Average(peer => peer.Current);
            var deviation = peerCurrent <= 0.05 ? 0 : (row.Current - peerCurrent) / peerCurrent * 100;
            var key = $"{subsystem}-{row.Prefix}";
            if (deviation < 70 || row.Current - peerCurrent < 0.25)
            {
                _stressImbalanceSince.Remove(key);
                continue;
            }
            if (!_stressImbalanceSince.TryGetValue(key, out var since))
            {
                _stressImbalanceSince[key] = time;
                continue;
            }
            if (time - since < TimeSpan.FromSeconds(3)) continue;
            var description = $"INTER-MOTOR IMBALANCE · {row.Label}: {row.Current:0.00} A vs peer avg {peerCurrent:0.00} A ({deviation:+0;-0;0}%) · {row.Source}";
            RecordStressEvent("CURRENT SPIKE", description);
            RecordStressAnomaly($"imbalance-{key}-{_stressLoadSequence}", subsystem, description, "WARN");
        }
    }

    private void ObserveStressTemperatureTrend(IReadOnlyDictionary<string, double> temperatures, DateTimeOffset time,
        string subsystem)
    {
        if (!_stressRecording || temperatures.Count == 0) return;
        var rates = new List<(string Key, double Current, double Rate)>();
        foreach (var item in temperatures.Where(item => double.IsFinite(item.Value) && item.Value is > -40 and < 150))
        {
            if (!_stressTemperatureBaselines.TryGetValue(item.Key, out var baseline))
            {
                _stressTemperatureBaselines[item.Key] = (time, item.Value);
                continue;
            }
            var minutes = (time - baseline.Time).TotalMinutes;
            if (minutes < 0.25) continue;
            var rate = (item.Value - baseline.Value) / Math.Max(minutes, 0.01);
            rates.Add((item.Key, item.Value, rate));
            if (minutes >= 0.75) _stressTemperatureBaselines[item.Key] = (time, item.Value);
        }
        if (rates.Count == 0) return;
        var averageRate = rates.Average(item => item.Rate);
        foreach (var item in rates)
        {
            if (item.Rate < 10 || item.Rate < averageRate + (rates.Count > 1 ? 4 : 0)) continue;
            var description = $"TEMPERATURE TREND · {item.Key}: {item.Current:0.0} °C · рост {item.Rate:0.0} °C/min";
            RecordStressAnomaly($"temp-trend-{item.Key}-{_stressLoadSequence}", subsystem, description, "WARN");
        }
    }

    private void ObserveStressMotorTemperatures(string subsystem, IReadOnlyDictionary<string, double> values,
        DateTimeOffset time, string temperatureSuffix)
    {
        if (!_stressRecording || _activeStressRequest is null) return;
        var temperatures = values.Where(item => item.Key.EndsWith(temperatureSuffix, StringComparison.OrdinalIgnoreCase))
            .Select(item => (item.Key, Value: TryTemperature(values, item.Key)))
            .Where(item => item.Value is not null)
            .ToDictionary(item => item.Key, item => item.Value!.Value, StringComparer.OrdinalIgnoreCase);
        if (temperatures.Count == 0) return;
        ObserveStressTemperatureTrend(temperatures, time, subsystem);
        var hottest = temperatures.MaxBy(item => item.Value);
        if (hottest.Value >= _activeStressRequest.CriticalMotorTemperature)
            SetStressCriticalFault($"critical-motor-temp-{hottest.Key}", subsystem,
                $"CRITICAL MOTOR TEMPERATURE · {hottest.Key} {hottest.Value:0.0} °C >= {_activeStressRequest.CriticalMotorTemperature:0.0} °C");
    }

    private void ObserveStressMotorMismatch(string subsystem, IReadOnlyDictionary<string, double> values, DateTimeOffset time,
        double commandPercent, IEnumerable<(string Prefix, string Label)> motors, string speedSuffix, string currentSuffix,
        double stoppedThreshold, double runningThreshold)
    {
        var motorList = motors.ToArray();
        if (!_stressRecording || Math.Abs(commandPercent) < 40)
        {
            foreach (var (prefix, _) in motorList)
            {
                var stateKey = $"{subsystem}-{prefix}";
                _stressMotorMismatchSince.Remove(stateKey);
                _stressMotorMismatchSamples.Remove(stateKey);
            }
            return;
        }

        var grace = subsystem.Equals("CUTTING", StringComparison.OrdinalIgnoreCase)
            ? TimeSpan.FromSeconds(2.5)
            : TimeSpan.FromSeconds(1.2);
        var commandChangedAt = _stressCommandChangedAt.TryGetValue(subsystem, out var changedAt)
            ? changedAt
            : _stressStartedAt ?? time;
        var commandAge = time - commandChangedAt;

        foreach (var (prefix, label) in motorList)
        {
            var speedKey = prefix + speedSuffix;
            if (!values.TryGetValue(speedKey, out var signedSpeed)) continue;
            var speed = Math.Abs(signedSpeed);
            var stateKey = $"{subsystem}-{prefix}";
            var previous = _stressPreviousMotorSpeed.GetValueOrDefault(stateKey);
            _stressPreviousMotorSpeed[stateKey] = speed;

            // Measure response time, but do not call the normal spin-up / delayed packet propagation an anomaly.
            if (speed >= runningThreshold &&
                (!_stressResponseRecordedForCommand.TryGetValue(stateKey, out var recordedFor) || recordedFor != commandChangedAt))
            {
                var responseMs = Math.Max(0, commandAge.TotalMilliseconds);
                var metricKey = $"{subsystem}_{prefix}_response_ms_max".ToLowerInvariant();
                if (_activeStressRun is not null)
                {
                    var previousMax = _activeStressRun.Metrics.GetValueOrDefault(metricKey);
                    _activeStressRun.Metrics[metricKey] = Math.Max(previousMax, responseMs);
                }
                _stressResponseRecordedForCommand[stateKey] = commandChangedAt;
            }

            // Telemetry for command and actual RPM/speed can arrive in different packets.  Ignore the
            // first samples after a command transition and only assess a stable command afterwards.
            if (commandAge < grace)
            {
                _stressMotorMismatchSince.Remove(stateKey);
                _stressMotorMismatchSamples.Remove(stateKey);
                continue;
            }

            if (previous >= runningThreshold && speed <= previous * 0.45 && speed <= runningThreshold * 0.75)
            {
                var currentText = values.TryGetValue(prefix + currentSuffix, out var dropCurrent)
                    ? $" · current {dropCurrent:+0.00;-0.00;0.00} A" : string.Empty;
                var description = $"RPM DROP · {label}: {previous:0.00} → {speed:0.00} при стабильной command {commandPercent:+0;-0;0}%{currentText}";
                _stressRpmDropCount++;
                RecordStressEvent("RPM DROP", description);
                RecordStressAnomaly($"rpm-drop-{stateKey}-{_stressLoadSequence}", subsystem, description, "WARN");
            }

            if (speed > stoppedThreshold)
            {
                _stressMotorMismatchSince.Remove(stateKey);
                _stressMotorMismatchSamples.Remove(stateKey);
                continue;
            }

            _stressMotorMismatchSamples[stateKey] = _stressMotorMismatchSamples.GetValueOrDefault(stateKey) + 1;
            if (!_stressMotorMismatchSince.TryGetValue(stateKey, out var since))
            {
                _stressMotorMismatchSince[stateKey] = time;
                continue;
            }

            // Persistent mismatch requires both elapsed persistence and several distinct telemetry samples.
            // A one-packet lag therefore remains transient and never appears in DETECTED ANOMALIES.
            if (_stressMotorMismatchSamples[stateKey] < 3 || time - since < TimeSpan.FromSeconds(1.5)) continue;
            var currentInfo = values.TryGetValue(prefix + currentSuffix, out var current)
                ? $" · current {current:+0.00;-0.00;0.00} A" : string.Empty;
            var mismatchDescription = $"PERSISTENT RPM MISMATCH · {label}: command {commandPercent:+0;-0;0}%, actual {signedSpeed:+0.00;-0.00;0.00}{currentInfo} · grace {grace.TotalSeconds:0.0}s · samples {_stressMotorMismatchSamples[stateKey]}";
            RecordStressAnomaly($"command-mismatch-{stateKey}-{_stressLoadSequence}", subsystem, mismatchDescription, "WARN");
            if (_activeStressRequest?.AbortOnMotorStall == true && time - since >= TimeSpan.FromSeconds(3))
                SuppressStressActuatorGroup(subsystem,
                    $"MOTOR STALL · {label}: команда {commandPercent:+0;-0;0}% без подтверждённого вращения после grace {grace.TotalSeconds:0.0}s и ещё >3 s");
        }
    }

    public void BeginStressTest(StressTestRequest request, string? rawCapturePath = null)
    {
        _stressRecording = true;
        _activeStressRequest = request;
        _stressStartedAt = DateTimeOffset.Now;
        _lastStressVisualUpdate = DateTimeOffset.MinValue;
        _stressVoltageBeforePeak = null;
        _stressPeakStartedAt = null;
        _stressPeakCount = 0;
        _stressResetCount = 0;
        _lastStressLoadEventAt = null;
        _lastStressLoadEventName = null;
        _stressLastConfirmedRtk = null;
        _stressLastVioStatus = null;
        _stressLastInsStatus = null;
        _stressWheelCommandPercent = 0;
        _stressCutterCommandPercent = 0;
        _stressLoadSequence = 0;
        _stressCriticalFault = null;
        _stressCombinedPeakCount = 0;
        _stressCommunicationLossCount = 0;
        _stressRtkLossCount = 0;
        _stressVioLossCount = 0;
        _stressInsLossCount = 0;
        _stressErrorEventCount = 0;
        _stressRawEventsDroppedFromMemory = 0;
        _stressTelemetryFramesDroppedFromMemory = 0;
        _stressMotorMismatchSince.Clear();
        _stressMotorMismatchSamples.Clear();
        _stressPreviousMotorSpeed.Clear();
        _stressCommandChangedAt.Clear();
        _stressResponseRecordedForCommand.Clear();
        _stressSessionMinimums.Clear();
        _stressSessionMaximums.Clear();
        _stressStage = "PREPARE";
        _stressStageIndex = 1;
        _stressVoltageSagCount = 0;
        _stressRpmDropCount = 0;
        _stressTemperatureBaselines.Clear();
        _stressImbalanceSince.Clear();
        _stressAnomalyKeys.Clear();
        _stressSuppressedGroups.Clear();
        _stressEmmcTemperature = null;
        StressLatestNoticeText.Text = "Замечаний пока нет · продолжение стендового теста контролируется защитами";
        StressPowerChart.Clear();
        StressWheelChart.Clear();
        StressCuttingChart.Clear();
        StressLiftChart.Clear();
        StressElectronicsChart.Clear();
        StressPositioningChart.Clear();
        StressPowerGroup.Visibility = request.MonitorBms ? Visibility.Visible : Visibility.Collapsed;
        StressWheelGroup.Visibility = request.Wheels ? Visibility.Visible : Visibility.Collapsed;
        StressCuttingGroup.Visibility = request.CuttingMotors ? Visibility.Visible : Visibility.Collapsed;
        StressLiftGroup.Visibility = request.Lift ? Visibility.Visible : Visibility.Collapsed;
        StressElectronicsGroup.Visibility = request.MonitorElectronics || request.MonitorLidar || request.MonitorNetworks || request.MonitorCamera || request.MonitorSensors
            ? Visibility.Visible : Visibility.Collapsed;
        StressPositioningGroup.Visibility = request.MonitorPositioning ? Visibility.Visible : Visibility.Collapsed;
        StressEventsList.Items.Clear();
        StressAnomaliesList.Items.Clear();
        StressSummaryText.Text = "Stress Session записывается…";
        StressTimerText.Text = $"00:00 / {DurationTextFormatter.Format(request.Duration)}";
        StressHeaderProgressText.Text = $"0% · 00:00 / {DurationTextFormatter.Format(request.Duration)}";
        StressHeaderProgressBar.Value = 0;
        StressLoadText.Text = "0%";
        StressPeakText.Text = "#0";
        StressErrorText.Text = "0";
        StressResetText.Text = "0";
        StressStateText.Text = "RUNNING";
        StressStateText.Foreground = (MediaBrush)FindResource("AccentBrush");
        StressStatusText.Text = "PREPARE · базовая телеметрия перед нагрузкой";
        StressStageNameText.Text = "PREPARE";
        StressStageCounterText.Text = "ЭТАП 1/5 · 0%";
        StressStageProgressBar.Value = 0;
        StressNextStepText.Text = "Далее: RAMP-UP";
        UpdateStressLiveDashboard();
        StressActiveSystemsText.Text = string.Join(" · ", new[]
        {
            request.Wheels ? "WHEELS" : null,
            request.CuttingMotors ? "CUTTING" : null,
            request.Lift ? "LIFT" : null,
            request.MonitorBms ? "BMS" : null,
            request.MonitorElectronics ? "ELECTRONICS" : null,
            request.MonitorPositioning ? "POSITIONING" : null,
            request.MonitorLidar ? "LiDAR" : null,
            request.MonitorNetworks ? "NETWORKS" : null,
            request.MonitorCamera ? "CAMERA" : null,
            request.MonitorSensors ? "SENSORS" : null,
            "ERRORS"
        }.Where(value => value is not null));
        StartStressButton.IsEnabled = false;
        StopStressButton.IsEnabled = true;

        _activeStressRun = new DiagnosticRunRecord
        {
            RobotName = _robotName,
            RobotKey = _robotIdentity.StableKey,
            ProductName = _robotIdentity.ProductName,
            HardwareProfile = _robotIdentity.HardwareProfile,
            TestType = "Stress",
            StartedAt = _stressStartedAt.Value,
            StressOptions = request,
            RawCapturePath = rawCapturePath,
            LoadOptions = new DischargeLoadOptions(request.Wheels, request.CuttingMotors, request.Lift,
                Math.Clamp(request.MaximumWheelPercent / 100.0 * 1.2, 0.2, 1.2))
        };
        RecordStressEvent("START", $"duration={request.Duration}; wheels={request.Wheels}; cutting={request.CuttingMotors}; lift={request.Lift}; wheelMax={request.MaximumWheelPercent:0}%");
        RecordStressEvent("PROFILE", $"peak={request.PeakLoadEnabled}; peakDuration={request.PeakDurationSeconds}s; sustained={request.SustainedLoadSeconds}s; interval={request.PeakIntervalMinSeconds}–{request.PeakIntervalMaxSeconds}s");
        RecordStressEvent("PASSIVE", $"bms={request.MonitorBms}; electronics={request.MonitorElectronics}; positioning={request.MonitorPositioning}; lidar={request.MonitorLidar}; networks={request.MonitorNetworks}; camera={request.MonitorCamera}; sensors={request.MonitorSensors}");
        RecordStressEvent("SAFETY LIMITS", $"batteryTemp={request.CriticalBatteryTemperature:0.#}C; motorTemp={request.CriticalMotorTemperature:0.#}C; electronicsTemp={request.CriticalElectronicsTemperature:0.#}C; batteryCurrent={ResolveStressBatteryCurrentLimit(request):0.#}A; stallAbort={request.AbortOnMotorStall}");
    }

    public void UpdateStressStageProgress(TimeSpan elapsed, TimeSpan total, string stage, int stageIndex, string nextStep)
    {
        if (!_stressRecording) return;
        stageIndex = Math.Clamp(stageIndex, 1, 6);
        var percent = total.TotalMilliseconds <= 0 ? 0 : Math.Clamp(elapsed.TotalMilliseconds / total.TotalMilliseconds * 100.0, 0, 100);
        var normalizedStage = string.IsNullOrWhiteSpace(stage) ? "ACCEL / BRAKE" : stage.Trim().ToUpperInvariant();
        if (!string.Equals(_stressStage, normalizedStage, StringComparison.OrdinalIgnoreCase))
        {
            _stressStage = normalizedStage;
            _stressStageIndex = stageIndex;
            RecordStressEvent("STAGE", $"{Math.Min(stageIndex, 5)}/5 · {normalizedStage}");
        }
        else _stressStageIndex = stageIndex;
        StressStageNameText.Text = _stressStage;
        StressStageCounterText.Text = $"ЭТАП {Math.Min(_stressStageIndex, 5)}/5 · {percent:0}%";
        StressStageProgressBar.Value = percent;
        StressNextStepText.Text = string.IsNullOrWhiteSpace(nextStep) ? "Далее: —" : $"Далее: {nextStep}";
    }

    public void UpdateStressProgress(TimeSpan elapsed, TimeSpan total, double loadPercent, int peakCount,
        string activePhase)
    {
        if (!_stressRecording) return;
        _stressPeakCount = Math.Max(_stressPeakCount, peakCount);
        StressTimerText.Text = $"{DurationTextFormatter.Format(elapsed)} / {DurationTextFormatter.Format(total)}";
        var completion = total.TotalSeconds <= 0 ? 0 : Math.Clamp(elapsed.TotalSeconds / total.TotalSeconds * 100, 0, 100);
        StressHeaderProgressText.Text = $"{completion:0}% · {DurationTextFormatter.Format(elapsed)} / {DurationTextFormatter.Format(total)}";
        StressHeaderProgressBar.Value = completion;
        StressLoadText.Text = $"{Math.Clamp(loadPercent, 0, 100):0}%";
        StressPeakText.Text = $"#{_stressPeakCount}";
        StressStatusText.Text = activePhase;
        UpdateStressLiveDashboard();
    }

    private static double? FiniteValue(IReadOnlyDictionary<string, double> values, string key) =>
        values.TryGetValue(key, out var value) && double.IsFinite(value) ? value : null;

    private void TrackStressRange(string key, double? value)
    {
        if (value is null || !double.IsFinite(value.Value)) return;
        if (!_stressSessionMinimums.TryGetValue(key, out var min) || value.Value < min) _stressSessionMinimums[key] = value.Value;
        if (!_stressSessionMaximums.TryGetValue(key, out var max) || value.Value > max) _stressSessionMaximums[key] = value.Value;
    }

    private string StressRange(string key, string format = "0.0", string unit = "")
    {
        var suffix = string.IsNullOrWhiteSpace(unit) ? string.Empty : $" {unit}";
        var min = _stressSessionMinimums.TryGetValue(key, out var minValue) ? minValue.ToString(format, CultureInfo.InvariantCulture) + suffix : "—";
        var max = _stressSessionMaximums.TryGetValue(key, out var maxValue) ? maxValue.ToString(format, CultureInfo.InvariantCulture) + suffix : "—";
        return $"MIN {min} · MAX {max}";
    }

    private string StressWheelCard(string prefix, string label)
    {
        var speed = SignedWheelSpeed(prefix);
        var temp = TryTemperature(_latestWheelValues, prefix + "WMTemp");
        var sideKey = prefix is "lf" or "lb" ? "lWMExtCur" : "rWMExtCur";
        var sideCurrent = FiniteValue(_latestWheelValues, sideKey);
        var current = sideCurrent is { } side && Math.Abs(side) >= 0.05 &&
                      _lastWheelExtendedTelemetryAt is { } rx &&
                      DateTimeOffset.Now - rx <= TimeSpan.FromSeconds(3)
            ? ToConsumptionCurrent(Math.Abs(side) / 2d) : (double?)null;
        TrackStressRange($"wheel_{prefix}_speed", Math.Abs(speed));
        TrackStressRange($"wheel_{prefix}_current", current is null ? null : Math.Abs(current.Value));
        TrackStressRange($"wheel_{prefix}_temp", temp);
        return $"{label} · CMD {_stressWheelCommandPercent:+0;-0;0}%\nSpeed {speed:+0.00;-0.00;0.00} m/s · {StressRange($"wheel_{prefix}_speed", "0.00", "m/s")}\nТок {(current is null ? "— A" : $"{current.Value:0.00} A")} · {StressRange($"wheel_{prefix}_current", "0.00", "A")}\nTemp {(temp is null ? "—" : temp.Value.ToString("0.0", CultureInfo.InvariantCulture) + " °C")} · {StressRange($"wheel_{prefix}_temp", "0.0", "°C")}";
    }

    private string StressCutterCard(bool left)
    {
        var prefix = left ? "l" : "r";
        var rpm = left ? _leftCutterSignedRpm : _rightCutterSignedRpm;
        var receivedAt = DashboardCutterFieldAt(prefix + "KMExtCur");
        var direct = FiniteValue(_latestCuttingValues, prefix + "KMExtCur");
        var current = direct is { } amps && Math.Abs(amps) >= 0.05 &&
                      receivedAt is { } rx && DateTimeOffset.Now - rx <= TimeSpan.FromSeconds(3)
            ? ToConsumptionCurrent(Math.Abs(amps)) : (double?)null;
        var temp = TryTemperature(_latestCuttingValues, prefix + "KMTemp");
        TrackStressRange($"cutter_{prefix}_rpm", Math.Abs(rpm));
        TrackStressRange($"cutter_{prefix}_current", current is null ? null : Math.Abs(current.Value));
        TrackStressRange($"cutter_{prefix}_temp", temp);
        return $"CMD {(_stressCutterCommandPercent >= 40 ? "ON" : "OFF")}\nRPM {rpm:+0;-0;0} · {StressRange($"cutter_{prefix}_rpm", "0", "rpm")}\nТок {(current is null ? "— A" : $"{current.Value:0.00} A")} · {StressRange($"cutter_{prefix}_current", "0.00", "A")}\nTemp {(temp is null ? "—" : temp.Value.ToString("0.0", CultureInfo.InvariantCulture) + " °C")} · {StressRange($"cutter_{prefix}_temp", "0.0", "°C")}";
    }

    private void UpdateStressLiveDashboard()
    {
        if (!_stressRecording) return;
        var voltage = FiniteValue(_latestBmsValues, "voltage");
        var current = FiniteValue(_latestBmsValues, "current");
        var soc = FiniteValue(_latestBmsValues, "level");
        var power = voltage is not null && current is not null ? voltage.Value * current.Value : (double?)null;
        TrackStressRange("battery_voltage", voltage);
        TrackStressRange("battery_current_abs", current is null ? null : Math.Abs(current.Value));
        TrackStressRange("power_abs", power is null ? null : Math.Abs(power.Value));
        TrackStressRange("battery_temp", _lastBatteryTemperature);
        TrackStressRange("cpu_temp", _lastCpuTemperature);
        TrackStressRange("imu_temp", _lastImuTemperature);
        TrackStressRange("lidar_temp", _lastLidarTemperature);

        StressBatteryLiveText.Text = $"Profile {_latestBmsProfile.DisplayName}\nSOC {(soc is null ? "—" : soc.Value.ToString("0.0", CultureInfo.InvariantCulture) + "%")}\nVoltage {(voltage is null ? "—" : voltage.Value.ToString("0.00", CultureInfo.InvariantCulture) + " V")}\nCurrent {(current is null ? "—" : current.Value.ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture) + " A")}\nBattery T {TemperatureText(_lastBatteryTemperature)}";
        StressPowerLiveText.Text = $"Power {(power is null ? "—" : power.Value.ToString("+0;-0;0", CultureInfo.InvariantCulture) + " W")}\n{StressRange("battery_voltage", "0.00", "V")}\nI peak {_stressSessionMaximums.GetValueOrDefault("battery_current_abs"):0.00} A\nP peak {_stressSessionMaximums.GetValueOrDefault("power_abs"):0} W";
        StressElectronicsLiveText.Text = $"CPU {TemperatureText(_lastCpuTemperature)}\nIMU {TemperatureText(_lastImuTemperature)}\nLiDAR {TemperatureText(_lastLidarTemperature)}\nResets {_stressResetCount}";
        var pos = _lastPositioningSnapshot;
        var rtk = pos?.RtkText ?? "НЕТ ДАННЫХ";
        var vio = pos?.VioText ?? "Нет данных";
        var ins = pos?.InsStatus is null ? "Нет данных" : pos.InsStatus == 2 ? "НОРМА" : $"Код {pos.InsStatus}";
        StressPositionLiveText.Text = $"GNSS/RTK {rtk}\nVIO {vio}\nINS {ins}\nAGCL {_lastAgcL1?.ToString("0") ?? "—"}/{_lastAgcL2?.ToString("0") ?? "—"}/{_lastAgcL5?.ToString("0") ?? "—"}";
        StressWheelLfLiveText.Text = StressWheelCard("lf", "LF");
        StressWheelRfLiveText.Text = StressWheelCard("rf", "RF");
        StressWheelLrLiveText.Text = StressWheelCard("lb", "LR");
        StressWheelRrLiveText.Text = StressWheelCard("rb", "RR");
        StressCuttingLeftLiveText.Text = StressCutterCard(true);
        StressCuttingRightLiveText.Text = StressCutterCard(false);
        var liftTemp = TryTemperature(_latestLiftValues, "liftTemperature");
        var liftDirectCurrent = FiniteValue(_latestLiftValues, "extendedCurrent");
        var liftShownCurrent = ToConsumptionCurrent(
            liftDirectCurrent is { } ldc && Math.Abs(ldc) >= 0.05 ? ldc : _estimatedLiftCurrent);
        var liftCurrentSource = liftDirectCurrent is { } lds && Math.Abs(lds) >= 0.05 ? "direct" : "оценка";
        TrackStressRange("lift_height", _lastLiftHeight);
        TrackStressRange("lift_current", Math.Abs(liftShownCurrent));
        StressLiftLiveText.Text = $"Target {(_lastLiftCommandTarget?.ToString(CultureInfo.InvariantCulture) ?? "—")} mm\nActual {(_lastLiftHeight?.ToString("0.0", CultureInfo.InvariantCulture) ?? "—")} mm\nState {_liftDirection}\nТок {liftShownCurrent:0.00} A ({liftCurrentSource}) · T {TemperatureText(liftTemp)}";
        StressCommunicationLiveText.Text = $"BLE {(_lastMonitorBluetoothRssi is null ? "—" : _lastMonitorBluetoothRssi.Value.ToString("0", CultureInfo.InvariantCulture) + " dBm")}\nWi-Fi {(_lastMonitorWifiRssi is null ? "—" : _lastMonitorWifiRssi.Value.ToString("0", CultureInfo.InvariantCulture) + " dBm")}\n4G {(_lastMonitorCellularRssi is null ? "—" : _lastMonitorCellularRssi.Value.ToString("0", CultureInfo.InvariantCulture) + " dBm")}\nLoRa {(_liveLoraClientNumber ?? "—")}";
        StressProfileLiveText.Text = $"Stage {Math.Min(_stressStageIndex, 5)}/5 · {_stressStage}\nWheel CMD {_stressWheelCommandPercent:+0;-0;0}%\nCutting {(_stressCutterCommandPercent >= 40 ? "ON" : "OFF")}";
        StressHealthLiveText.Text = $"Errors {_stressErrorEventCount} · Resets {_stressResetCount}\nAnomalies {_stressAnomalyKeys.Count}\nRPM drops {_stressRpmDropCount} · Sags {_stressVoltageSagCount}\nComm loss {_stressCommunicationLossCount}";
        StressAuxLiveText.Text = $"LiDAR {(_lastLidarTelemetryAt is { } la && DateTimeOffset.Now - la <= TimeSpan.FromSeconds(3) ? "LIVE" : "—")}\nCamera {(_activeStressRequest?.MonitorCamera == true ? "MONITOR" : "OFF")}\nSensors {(_activeStressRequest?.MonitorSensors == true ? "MONITOR" : "OFF")}\nIMU {(_lastOrientationTelemetryAt is { } oa && DateTimeOffset.Now - oa <= TimeSpan.FromSeconds(3) ? "LIVE" : "—")}";
        StressExtremesLiveText.Text = $"V {StressRange("battery_voltage", "0.00", "V")}\nI MAX {_stressSessionMaximums.GetValueOrDefault("battery_current_abs"):0.00} A\nP MAX {_stressSessionMaximums.GetValueOrDefault("power_abs"):0} W\nAnomalies {_stressAnomalyKeys.Count}";

        var elapsed = DateTimeOffset.Now - (_stressStartedAt ?? DateTimeOffset.Now);
        var total = _activeStressRequest?.Duration ?? TimeSpan.FromMinutes(10);
        StressOverview.Refresh(new LubaLinkInspector.Controls.BenchStressOverview.Snapshot(
            Timestamp: DateTimeOffset.Now,
            Stage: _stressStage,
            ProgressPercent: total.TotalSeconds <= 0 ? 0 : elapsed.TotalSeconds / total.TotalSeconds * 100,
            Elapsed: elapsed, Total: total,
            LoadIndex: Math.Clamp(Math.Abs(_stressWheelCommandPercent) * 0.45 +
                _stressCutterCommandPercent * 0.45 + (_activeStressRequest?.Lift == true ? 10 : 0), 0, 100),
            AnomalyCount: _stressAnomalyKeys.Count,
            Wheels: _latestWheelValues, Cutting: _latestCuttingValues,
            DirectMotorCurrentsAmps: GetStressDirectMotorCurrents(),
            LeftKnifeRpm: FiniteValue(_latestCuttingValues, "lKMSpe"),
            RightKnifeRpm: FiniteValue(_latestCuttingValues, "rKMSpe"),
            LiftHeightMm: _lastLiftHeight,
            LiftDirectAmps: _lastStressLiftCurrentAt is { } liftRx &&
                DateTimeOffset.Now - liftRx <= TimeSpan.FromSeconds(2) ? liftDirectCurrent : null,
            LiftMoving: _lastLiftAt is { } heightRx &&
                DateTimeOffset.Now - heightRx <= TimeSpan.FromSeconds(2) &&
                _liftDirection is "Поднимается" or "Опускается",
            LiftRawCurrent: _lastLiftAt is { } liftSampleAt &&
                DateTimeOffset.Now - liftSampleAt <= TimeSpan.FromSeconds(2)
                ? FiniteValue(_latestLiftValues, "current") : null,
            WheelTelemetryFresh: _lastWheelTelemetryAt is { } wheelSampleAt &&
                DateTimeOffset.Now - wheelSampleAt <= TimeSpan.FromSeconds(2),
            CuttingTelemetryFresh: _lastCutterSampleAt is { } cutterSampleAt &&
                DateTimeOffset.Now - cutterSampleAt <= TimeSpan.FromSeconds(2),
            UseChassisSpeed: _robotProfile.IsLuba3,
            CpuTemp: _lastCpuTemperature, ImuTemp: _lastImuTemperature,
            BatteryTemp: _lastBatteryTemperature,
            BqTemp: ResolveStoredTemperature(_latestBmsValues, "bq_temperature"),
            MosTemp: ResolveStoredTemperature(_latestBmsValues, "mos_temperature"),
            CellT1: ResolveStoredTemperature(_latestBmsValues, "celltemperature_0"),
            CellT2: ResolveStoredTemperature(_latestBmsValues, "celltemperature_1"),
            BatteryCurrent: _stressPowerPair is { } powerPair &&
                DateTimeOffset.Now - powerPair.At <= TimeSpan.FromSeconds(3) ? powerPair.Current : null,
            BatteryVoltage: _stressPowerPair is { } voltagePair &&
                DateTimeOffset.Now - voltagePair.At <= TimeSpan.FromSeconds(3) ? voltagePair.Voltage : null,
            GroupStatus: _stressSuppressedGroups.Count == 0 ? null :
                "Отключены группы: " + string.Join(", ", _stressSuppressedGroups.OrderBy(x => x)),
            WheelCommandPercent: _stressWheelCommandPercent,
            CuttingCommandOn: _stressCutterCommandPercent >= 40));
    }

    public void RecordStressCommand(string eventName, string details, double loadPercent,
        double? wheelCommandPercent = null, double? cutterCommandPercent = null, double? liftTarget = null)
    {
        if (!_stressRecording) return;
        var now = DateTimeOffset.Now;
        if (wheelCommandPercent is not null)
        {
            if (Math.Abs(wheelCommandPercent.Value - _stressWheelCommandPercent) >= 0.5)
            {
                _stressCommandChangedAt["WHEEL"] = now;
                foreach (var key in _stressMotorMismatchSince.Keys.Where(key => key.StartsWith("WHEEL-", StringComparison.OrdinalIgnoreCase)).ToArray())
                {
                    _stressMotorMismatchSince.Remove(key);
                    _stressMotorMismatchSamples.Remove(key);
                    _stressPreviousMotorSpeed.Remove(key);
                }
            }
            _stressWheelCommandPercent = wheelCommandPercent.Value;
        }
        if (cutterCommandPercent is not null)
        {
            if (Math.Abs(cutterCommandPercent.Value - _stressCutterCommandPercent) >= 0.5)
            {
                _stressCommandChangedAt["CUTTING"] = now;
                foreach (var key in _stressMotorMismatchSince.Keys.Where(key => key.StartsWith("CUTTING-", StringComparison.OrdinalIgnoreCase)).ToArray())
                {
                    _stressMotorMismatchSince.Remove(key);
                    _stressMotorMismatchSamples.Remove(key);
                    _stressPreviousMotorSpeed.Remove(key);
                }
            }
            _stressCutterCommandPercent = cutterCommandPercent.Value;
        }
        if (wheelCommandPercent is not null || cutterCommandPercent is not null || liftTarget is not null) _stressLoadSequence++;
        UpdateStressProgress(now - (_stressStartedAt ?? now), _activeStressRequest?.Duration ?? TimeSpan.Zero,
            loadPercent, _stressPeakCount, $"{eventName} · {details}");
        if (eventName.Equals("COMBINED PEAK", StringComparison.OrdinalIgnoreCase) ||
            eventName.Equals("SUSTAINED LOAD", StringComparison.OrdinalIgnoreCase))
        {
            _stressPeakCount++;
            if (eventName.Equals("COMBINED PEAK", StringComparison.OrdinalIgnoreCase)) _stressCombinedPeakCount++;
            StressPeakText.Text = $"#{_stressPeakCount}";
            _stressPeakStartedAt = now;
            _stressVoltageBeforePeak = _latestBmsValues.TryGetValue("voltage", out var voltage) ? voltage : null;
        }
        if (eventName.Contains("LOAD", StringComparison.OrdinalIgnoreCase) ||
            eventName.Contains("PEAK", StringComparison.OrdinalIgnoreCase) ||
            eventName.Contains("MOTOR", StringComparison.OrdinalIgnoreCase) ||
            eventName.Contains("CUTTING", StringComparison.OrdinalIgnoreCase) ||
            eventName.Contains("LIFT", StringComparison.OrdinalIgnoreCase))
        {
            _lastStressLoadEventAt = now;
            _lastStressLoadEventName = eventName;
        }
        _activeStressRun?.CommandTimeline.Add(new StressCommandRecord(now, eventName, details, loadPercent,
            wheelCommandPercent, cutterCommandPercent, liftTarget));
        RecordStressEvent(eventName, details);
        if (wheelCommandPercent is not null)
            StressWheelChart.AddSample(now, new Dictionary<string, double> { ["wheel_command"] = wheelCommandPercent.Value });
        if (cutterCommandPercent is not null)
            StressCuttingChart.AddSample(now, new Dictionary<string, double> { ["cutting_command"] = cutterCommandPercent.Value });
        if (liftTarget is not null)
            StressLiftChart.AddSample(now, new Dictionary<string, double> { ["lift_target"] = liftTarget.Value });
    }

    public void RecordStressRawEvent(DiagnosticEvent item)
    {
        lock (_stressDataGate)
        {
            if (!_stressRecording || _activeStressRun is null) return;
            _activeStressRun.RawEvents.Add(item);
            if (_activeStressRun.RawEvents.Count > StressRawEventMemoryLimit)
            {
                var remove = Math.Min(StressBufferTrimBatch, _activeStressRun.RawEvents.Count);
                _activeStressRun.RawEvents.RemoveRange(0, remove);
                _stressRawEventsDroppedFromMemory += remove;
            }
        }
    }

    private void RecordStressTelemetryFrame(DateTimeOffset time, string subsystem, IReadOnlyDictionary<string, double> values)
    {
        if (values.Count == 0) return;
        lock (_stressDataGate)
        {
            if (!_stressRecording || _activeStressRun is null) return;
            _activeStressRun.Telemetry.Add(new StressTelemetryFrame(time, subsystem,
                values.ToDictionary(item => item.Key, item => item.Value, StringComparer.OrdinalIgnoreCase)));
            if (_activeStressRun.Telemetry.Count > StressTelemetryFrameMemoryLimit)
            {
                var remove = Math.Min(StressBufferTrimBatch, _activeStressRun.Telemetry.Count);
                _activeStressRun.Telemetry.RemoveRange(0, remove);
                _stressTelemetryFramesDroppedFromMemory += remove;
            }
        }
    }

    public void RecordStressReset(string details)
    {
        if (!_stressRecording) return;
        _stressResetCount++;
        StressResetText.Text = _stressResetCount.ToString(CultureInfo.InvariantCulture);
        var now = DateTimeOffset.Now;
        StressElectronicsChart.AddSample(now, new Dictionary<string, double> { ["reset_count"] = _stressResetCount });
        var correlation = string.Empty;
        if (_lastStressLoadEventAt is { } loadAt && now >= loadAt)
            correlation = $" · +{(now - loadAt).TotalMilliseconds:0} ms after {_lastStressLoadEventName}";
        var power = _latestBmsValues.TryGetValue("voltage", out var voltage) && _latestBmsValues.TryGetValue("current", out var current)
            ? $" · {voltage:0.00} V · {current:+0.0;-0.0;0.0} A" : string.Empty;
        var context = $"{details}{correlation}{power} · wheels {_stressWheelCommandPercent:+0;-0;0}% · cutting {_stressCutterCommandPercent:0}%";
        RecordStressEvent("RESET", context);
        RecordStressAnomaly($"reset-{_stressResetCount}-{now.UtcTicks}", "MAIN BOARD", $"RESET{correlation}{power}", "CRITICAL");
    }

    public void RecordStressCommunicationLoss(string details)
    {
        if (!_stressRecording) return;
        _stressCommunicationLossCount++;
        StressElectronicsChart.AddSample(DateTimeOffset.Now, new Dictionary<string, double> { ["comm_loss_count"] = _stressCommunicationLossCount });
        RecordStressEvent("COMM LOSS", details);
        RecordStressAnomaly($"comm-loss-{_stressCommunicationLossCount}", "COMMUNICATION", details, "CRITICAL");
        SetStressCriticalFault($"comm-loss-abort-{_stressCommunicationLossCount}", "COMMUNICATION", details);
    }

    public void RecordStressRobotError(RobotErrorOccurrence entry)
    {
        if (!_stressRecording) return;
        _stressErrorEventCount++;
        StressErrorText.Text = _stressErrorEventCount.ToString(CultureInfo.InvariantCulture);
        var details = $"{entry.Name} · code {entry.Code} · {entry.Recommendation}";
        RecordStressEvent("ERROR", details);
        var combined = details.ToLowerInvariant();
        if (combined.Contains("reset") || combined.Contains("reboot") || combined.Contains("restart") ||
            combined.Contains("перезагруз"))
            RecordStressReset(details);
        if (combined.Contains("emergency") || combined.Contains("аварийн") || combined.Contains("lifted") ||
            combined.Contains("поднят") || combined.Contains("tilt") || combined.Contains("опрокид"))
            SetStressCriticalFault($"safety-error-{entry.Code}-{_stressErrorEventCount}", "SAFETY SENSOR",
                $"SAFETY SENSOR EVENT · {details}");
    }

    public void RecordStressAnomaly(string key, string subsystem, string description, string severity = "WARN")
    {
        if (!_stressRecording || !_stressAnomalyKeys.Add(key)) return;
        var now = DateTimeOffset.Now;
        var anomaly = new StressAnomalyRecord(now, subsystem, description, severity, key);
        StressAnomaliesList.Items.Insert(0, anomaly);
        _activeStressRun?.Anomalies.Add(anomaly);
        StressLatestNoticeText.Text = $"{now:HH:mm:ss} · {subsystem} · {description}";
        StressLatestNoticeText.Foreground = severity.Equals("CRITICAL", StringComparison.OrdinalIgnoreCase)
            ? (MediaBrush)FindResource("ErrorBrush")
            : (MediaBrush)FindResource("WarnBrush");
        _activeStressRun?.Events.Add($"{now:O} · ANOMALY · {anomaly.DisplayText}");
        var marker = description.Split('·', 2, StringSplitOptions.TrimEntries)[0];
        var operation = new RealtimeChartOperation($"stress-anomaly-{_stressAnomalyKeys.Count}",
            marker, now, now.AddMilliseconds(500), MediaColor.FromRgb(255, 74, 91), severity, description);
        foreach (var chart in StressCharts()) chart.UpsertOperation(operation);
    }

    private void StressAnomaliesList_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (StressAnomaliesList.SelectedItem is not StressAnomalyRecord anomaly) return;
        foreach (var chart in StressCharts()) chart.FocusTime(anomaly.Time, 30);
        StressStatusText.Text = $"Переход к {anomaly.Time:HH:mm:ss.fff} · {anomaly.Subsystem}";
    }

    private void RecordStressEvent(string eventName, string details)
    {
        if (_activeStressRun is null) return;
        var now = DateTimeOffset.Now;
        var line = $"{now:HH:mm:ss.fff} · {eventName} · {details}";
        StressEventsList.Items.Insert(0, line);
        _activeStressRun.Events.Add($"{now:O} · {eventName} · {details}");
        var color = eventName.Contains("PEAK", StringComparison.OrdinalIgnoreCase)
            ? MediaColor.FromRgb(255, 182, 72)
            : eventName.Contains("STOP", StringComparison.OrdinalIgnoreCase) || eventName.Contains("ABORT", StringComparison.OrdinalIgnoreCase)
                ? MediaColor.FromRgb(255, 74, 91) : MediaColor.FromRgb(92, 169, 255);
        var operation = new RealtimeChartOperation($"stress-event-{_activeStressRun.Events.Count}", eventName,
            now, now.AddMilliseconds(350), color, "EVENT", details);
        foreach (var chart in StressCharts()) chart.UpsertOperation(operation);
    }

    private IEnumerable<RealtimeChart> StressCharts()
    {
        yield return StressPowerChart;
        yield return StressWheelChart;
        yield return StressCuttingChart;
        yield return StressLiftChart;
        yield return StressElectronicsChart;
        yield return StressPositioningChart;
    }

    public async Task CompleteStressTestAsync(bool aborted, string details)
    {
        if (_activeStressRun is null)
        {
            _stressRecording = false;
            StressOverview.Reset();
            StartStressButton.IsEnabled = true;
            StopStressButton.IsEnabled = false;
            return;
        }
        var now = DateTimeOffset.Now;
        RecordStressEvent(aborted ? "ABORT" : "STOP", details);
        lock (_stressDataGate) _stressRecording = false;
        _activeStressRun.EndedAt = now;
        var samples = _activeStressRun.Samples;
        var telemetry = _activeStressRun.Telemetry;
        var anomalyCount = _activeStressRun.Anomalies.Count;
        var minVoltage = samples.Count == 0 ? double.NaN : samples.Min(item => item.Voltage);
        var maxCurrent = samples.Count == 0 ? double.NaN : samples.Max(item => Math.Abs(item.Current));
        var maxPower = samples.Count == 0 ? double.NaN : samples.Max(item => Math.Abs(item.Current * item.Voltage));

        static double MaximumTelemetry(IEnumerable<StressTelemetryFrame> frames, Func<string, bool> keyFilter)
        {
            var values = frames.SelectMany(frame => frame.Values)
                .Where(item => keyFilter(item.Key) && double.IsFinite(item.Value))
                .Select(item => Math.Abs(item.Value)).ToArray();
            return values.Length == 0 ? double.NaN : values.Max();
        }

        var maxWheelCurrent = MaximumTelemetry(telemetry,
            key => key.EndsWith("WMCur", StringComparison.OrdinalIgnoreCase) &&
                   !key.EndsWith("WMEstCur", StringComparison.OrdinalIgnoreCase));
        const string wheelCurrentSource = "PDT 130/24 MotorPhaseCurrent";
        var maxWheelTemperature = MaximumTelemetry(telemetry,
            key => key.EndsWith("WMTemp", StringComparison.OrdinalIgnoreCase));
        var maxCuttingCurrent = MaximumTelemetry(telemetry,
            key => key.Equals("lKMCur", StringComparison.OrdinalIgnoreCase) ||
                   key.Equals("rKMCur", StringComparison.OrdinalIgnoreCase));
        const string cuttingCurrentSource = "PDT 130/25 MotorPhaseCurrent";
        var maxCuttingTemperature = MaximumTelemetry(telemetry,
            key => key.EndsWith("KMTemp", StringComparison.OrdinalIgnoreCase));

        _activeStressRun.Metrics["duration_seconds"] = (now - _activeStressRun.StartedAt).TotalSeconds;
        _activeStressRun.Metrics["peak_events"] = _stressPeakCount;
        _activeStressRun.Metrics["combined_peaks"] = _stressCombinedPeakCount;
        _activeStressRun.Metrics["errors"] = _stressErrorEventCount;
        _activeStressRun.Metrics["resets"] = _stressResetCount;
        _activeStressRun.Metrics["communication_losses"] = _stressCommunicationLossCount;
        _activeStressRun.Metrics["rtk_losses"] = _stressRtkLossCount;
        _activeStressRun.Metrics["vio_losses"] = _stressVioLossCount;
        _activeStressRun.Metrics["ins_losses"] = _stressInsLossCount;
        _activeStressRun.Metrics["anomalies"] = anomalyCount;
        _activeStressRun.Metrics["isolated_actuator_groups"] = _stressSuppressedGroups.Count;
        _activeStressRun.Metrics["raw_events_trimmed_from_memory"] = _stressRawEventsDroppedFromMemory;
        _activeStressRun.Metrics["telemetry_frames_trimmed_from_memory"] = _stressTelemetryFramesDroppedFromMemory;
        _activeStressRun.Metrics["raw_capture_external"] = string.IsNullOrWhiteSpace(_activeStressRun.RawCapturePath) ? 0 : 1;
        if (!double.IsNaN(minVoltage)) _activeStressRun.Metrics["min_battery_voltage"] = minVoltage;
        if (!double.IsNaN(maxCurrent)) _activeStressRun.Metrics["max_battery_current_abs"] = maxCurrent;
        if (!double.IsNaN(maxPower)) _activeStressRun.Metrics["max_power_abs"] = maxPower;
        if (!double.IsNaN(maxWheelCurrent)) _activeStressRun.Metrics["max_wheel_current_abs"] = maxWheelCurrent;
        if (!double.IsNaN(maxWheelTemperature)) _activeStressRun.Metrics["max_wheel_temperature"] = maxWheelTemperature;
        if (!double.IsNaN(maxCuttingCurrent)) _activeStressRun.Metrics["max_cutting_current_abs"] = maxCuttingCurrent;
        if (!double.IsNaN(maxCuttingTemperature)) _activeStressRun.Metrics["max_cutting_temperature"] = maxCuttingTemperature;

        var anomalyHeadline = anomalyCount > 0 ? $"DETECTED ANOMALIES · {anomalyCount}" : "NO ANOMALIES DETECTED";
        _activeStressRun.Verdict = aborted ? $"ABORTED · {anomalyHeadline}" : anomalyHeadline;
        static string Metric(double value, string unit) => double.IsNaN(value) ? "—" : $"{value:0.0} {unit}";
        _activeStressRun.Conclusion = string.Join(Environment.NewLine, new[]
        {
            $"Duration: {DurationTextFormatter.Format(now - _activeStressRun.StartedAt)}",
            $"Peak events: {_stressPeakCount} · Combined peaks: {_stressCombinedPeakCount}",
            $"Errors: {_stressErrorEventCount} · Resets: {_stressResetCount} · Communication losses: {_stressCommunicationLossCount}",
            $"Min battery voltage: {Metric(minVoltage, "V")} · Max battery current: {Metric(maxCurrent, "A")} · Max power: {Metric(maxPower, "W")}",
            $"Max wheel current: {Metric(maxWheelCurrent, "A")} ({wheelCurrentSource}) · Max wheel temperature: {Metric(maxWheelTemperature, "°C")}",
            $"Max cutting current: {Metric(maxCuttingCurrent, "A")} ({cuttingCurrentSource}) · Max cutting temperature: {Metric(maxCuttingTemperature, "°C")}",
            $"RTK losses: {_stressRtkLossCount} · VIO losses: {_stressVioLossCount} · INS losses: {_stressInsLossCount}",
            $"Anomalies: {anomalyCount}",
            $"Raw capture: {(string.IsNullOrWhiteSpace(_activeStressRun.RawCapturePath) ? "—" : _activeStressRun.RawCapturePath)}",
            _stressRawEventsDroppedFromMemory > 0 || _stressTelemetryFramesDroppedFromMemory > 0
                ? $"UI/session memory protection: trimmed {_stressRawEventsDroppedFromMemory} raw events and {_stressTelemetryFramesDroppedFromMemory} decoded frames; complete raw stream remains in the external capture when available."
                : "UI/session memory protection: no in-memory trimming required.",
            details
        });
        var path = await _diagnosticRuns.SaveAsync(_activeStressRun);
        StressSummaryText.Text = $"{_activeStressRun.Verdict}\n{_activeStressRun.Conclusion}\n\nStress Session: {path}";
        StressStateText.Text = aborted ? "ABORTED" : anomalyHeadline;
        StressStateText.Foreground = (MediaBrush)FindResource(aborted || anomalyCount > 0 ? "WarnBrush" : "AccentBrush");
        StressStatusText.Text = aborted && details.Contains("COMM", StringComparison.OrdinalIgnoreCase)
            ? "Тест отменён. BLE-связь потеряна: локальные команды прекращены, физическое подтверждение остановки робота недоступно. Stress Session сохранена."
            : "Активные команды теста прекращены. Показания очищены; Stress Session сохранена.";
        StressLoadText.Text = "0%";
        StressOverview.Reset();
        foreach (var chart in StressCharts()) chart.Clear();
        foreach (var text in new[] { StressWheelLfLiveText, StressWheelRfLiveText,
                     StressWheelLrLiveText, StressWheelRrLiveText,
                     StressCuttingLeftLiveText, StressCuttingRightLiveText,
                     StressLiftLiveText, StressBatteryLiveText, StressPowerLiveText,
                     StressElectronicsLiveText, StressPositionLiveText,
                     StressCommunicationLiveText, StressProfileLiveText,
                     StressHealthLiveText, StressAuxLiveText, StressExtremesLiveText })
            text.Text = "—";
        StartStressButton.IsEnabled = true;
        StopStressButton.IsEnabled = false;
        _activeStressRequest = null;
        _activeStressRun = null;
    }

    private void ObserveStressElectronicsSample(IReadOnlyDictionary<string, double> values, DateTimeOffset time, string source)
    {
        if (!_stressRecording || _activeStressRun is null || _activeStressRequest is null || values.Count == 0) return;
        var enabled = source switch
        {
            "lidar" => _activeStressRequest.MonitorLidar,
            "network" => _activeStressRequest.MonitorNetworks,
            "camera" => _activeStressRequest.MonitorCamera,
            "sensor" => _activeStressRequest.MonitorSensors,
            _ => _activeStressRequest.MonitorElectronics
        };
        if (!enabled) return;
        if (values.TryGetValue("emmc_temperature", out var emmcTemp) && emmcTemp is > -40 and < 150)
            _stressEmmcTemperature = emmcTemp;
        RecordStressTelemetryFrame(time, source, values);
        StressElectronicsChart.AddSample(time, values);

        var temperatures = values.Where(item => item.Key.Contains("temp", StringComparison.OrdinalIgnoreCase))
            .Where(item => item.Value is > -40 and < 150)
            .ToDictionary(item => item.Key, item => item.Value, StringComparer.OrdinalIgnoreCase);
        if (temperatures.Count > 0)
        {
            ObserveStressTemperatureTrend(temperatures, time, source.ToUpperInvariant());
            var hottest = temperatures.MaxBy(item => item.Value);
            if (hottest.Value >= _activeStressRequest.CriticalElectronicsTemperature)
                SetStressCriticalFault($"electronics-temp-{hottest.Key}", source.ToUpperInvariant(),
                    $"CRITICAL TEMPERATURE · {hottest.Key} {hottest.Value:0.0} °C >= {_activeStressRequest.CriticalElectronicsTemperature:0.0} °C");
        }
    }

    private void ObserveStressPowerSample(IReadOnlyDictionary<string, double> values, DateTimeOffset time)
    {
        if (!_stressRecording || _activeStressRun is null || _activeStressRequest is null ||
            !values.TryGetValue("voltage", out var voltage) || !values.TryGetValue("current", out var current) ||
            !values.TryGetValue("level", out var soc)) return;
        if (_activeStressRequest.MonitorBms) RecordStressTelemetryFrame(time, "bms", values);
        var batteryTemperature = ResolveBatteryTemperature(values, time);
        var bqTemperature = ResolveStoredTemperature(values, "bq_temperature");
        var mosTemperature = ResolveStoredTemperature(values, "mos_temperature");
        var sample = new DiagnosticPowerSample(time, voltage, current, soc, batteryTemperature, _lastStationTemperature,
            BuildDischargeMotorCurrents(), BuildDischargeMotorTemperatures(), BuildDischargeMotorSpeeds(),
            bqTemperature, mosTemperature, ResolveStateOfHealth(values), ResolveCycleCount(values));
        _activeStressRun.Samples.Add(sample);

        if (_activeStressRequest.MonitorBms && time - _lastStressVisualUpdate >= TimeSpan.FromMilliseconds(200))
        {
            _lastStressVisualUpdate = time;
            var chartValues = new Dictionary<string, double>
            {
                ["voltage"] = voltage, ["current"] = current, ["power"] = voltage * current, ["soc"] = soc
            };
            if (batteryTemperature is not null) chartValues["battery_temperature"] = batteryTemperature.Value;
            if (bqTemperature is not null) chartValues["bq_temperature"] = bqTemperature.Value;
            if (mosTemperature is not null) chartValues["mos_temperature"] = mosTemperature.Value;
            for (var index = 0; index < 6; index++)
                if (values.TryGetValue($"cellvoltage_{index}", out var cell) && double.IsFinite(cell))
                    chartValues[$"cellvoltage_{index}"] = cell;
            StressPowerChart.AddSample(time, chartValues);
        }

        if (batteryTemperature is { } batteryTemp && batteryTemp >= _activeStressRequest.CriticalBatteryTemperature)
            SetStressCriticalFault("critical-battery-temperature", "BMS",
                $"CRITICAL BATTERY TEMPERATURE · {batteryTemp:0.0} °C >= {_activeStressRequest.CriticalBatteryTemperature:0.0} °C");
        var electronicsTemps = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        if (bqTemperature is { } bq) electronicsTemps["bq_temperature"] = bq;
        if (mosTemperature is { } mos) electronicsTemps["mos_temperature"] = mos;
        if (electronicsTemps.Count > 0)
        {
            ObserveStressTemperatureTrend(electronicsTemps, time, "BMS");
            var hottest = electronicsTemps.MaxBy(item => item.Value);
            if (hottest.Value >= _activeStressRequest.CriticalElectronicsTemperature)
                SetStressCriticalFault($"critical-{hottest.Key}", "BMS",
                    $"CRITICAL ELECTRONICS TEMPERATURE · {hottest.Key} {hottest.Value:0.0} °C >= {_activeStressRequest.CriticalElectronicsTemperature:0.0} °C");
        }
        var currentLimit = ResolveStressBatteryCurrentLimit(_activeStressRequest);
        if (Math.Abs(current) >= currentLimit)
            SetStressCriticalFault("critical-battery-current", "POWER",
                $"DANGEROUS CURRENT · {current:+0.0;-0.0;0.0} A · limit ±{currentLimit:0.0} A");

        if (_stressPeakStartedAt is { } peakAt && _stressVoltageBeforePeak is { } before &&
            time - peakAt <= TimeSpan.FromSeconds(Math.Max(6, _activeStressRequest.SustainedLoadSeconds + 2)))
        {
            var drop = before - voltage;
            var sagThreshold = Math.Max(0.8, before * 0.03);
            if (drop >= sagThreshold)
            {
                var description = $"VOLTAGE SAG · ΔV {drop:0.00} V · {before:0.00} → {voltage:0.00} V · I {current:+0.0;-0.0;0.0} A · SOC {soc:0.0}%";
                _stressVoltageSagCount++;
                RecordStressEvent("VOLTAGE SAG", description);
                RecordStressAnomaly($"voltage-sag-{_stressPeakCount}", "POWER", description, "WARN");
            }
        }
    }

    private void ObserveStressPositioning(RobotSnapshot snapshot, DateTimeOffset time)
    {
        if (!_stressRecording || _activeStressRequest?.MonitorPositioning != true) return;
        var values = new Dictionary<string, double>();
        if (snapshot.RtkStatus is { } rtk) values["rtk_status"] = rtk;
        if (snapshot.RtkStatus is not null) values["rtk_link"] = HasConfirmedRtkLink(snapshot) ? 1 : 0;
        if (snapshot.VioQualityStatus is { } vio) values["vio_status"] = vio;
        if (snapshot.InsStatus is { } ins) values["ins_status"] = ins;
        if (snapshot.GnssR is { } r) values["gnss_r"] = r;
        if (snapshot.GnssBl1 is { } bl1) values["gnss_bl1"] = bl1;
        if (snapshot.GnssBl2 is { } bl2) values["gnss_bl2"] = bl2;
        if (snapshot.GnssCl1 is { } cl1) values["gnss_cl1"] = cl1;
        if (snapshot.GnssCl2 is { } cl2) values["gnss_cl2"] = cl2;
        if (snapshot.RtkAge is { } age) values["rtk_age"] = age;
        if (_lastAgcUpdatedAt is { } agcAt && time - agcAt <= AgcSampleStaleAfter)
        {
            if (_lastAgcL1 is { } l1) values["agcl1"] = l1;
            if (_lastAgcL2 is { } l2) values["agcl2"] = l2;
            if (_lastAgcL5 is { } l5) values["agcl5"] = l5;
        }
        if (values.Count > 0)
        {
            RecordStressTelemetryFrame(time, "positioning", values);
            StressPositioningChart.AddSample(time, values);
        }

        var confirmedRtk = snapshot.RtkStatus is not null && HasConfirmedRtkLink(snapshot);
        if (_stressLastConfirmedRtk == true && !confirmedRtk)
            RecordStressNavigationLoss("RTK LOST", "RTK", time);
        if (_stressLastVioStatus == 2 && snapshot.VioQualityStatus != 2)
            RecordStressNavigationLoss("VIO LOST", "VIO", time);
        if (_stressLastInsStatus == 2 && snapshot.InsStatus != 2)
            RecordStressNavigationLoss("INS LOST", "INS/Fusion", time);
        _stressLastConfirmedRtk = snapshot.RtkStatus is null ? _stressLastConfirmedRtk : confirmedRtk;
        _stressLastVioStatus = snapshot.VioQualityStatus ?? _stressLastVioStatus;
        _stressLastInsStatus = snapshot.InsStatus ?? _stressLastInsStatus;
    }

    private void RecordStressNavigationLoss(string eventName, string subsystem, DateTimeOffset time)
    {
        if (eventName.Equals("RTK LOST", StringComparison.OrdinalIgnoreCase)) _stressRtkLossCount++;
        else if (eventName.Equals("VIO LOST", StringComparison.OrdinalIgnoreCase)) _stressVioLossCount++;
        else if (eventName.Equals("INS LOST", StringComparison.OrdinalIgnoreCase)) _stressInsLossCount++;
        var correlation = string.Empty;
        if (_lastStressLoadEventAt is { } loadAt && time >= loadAt && time - loadAt <= TimeSpan.FromSeconds(5))
        {
            var deltaMs = (time - loadAt).TotalMilliseconds;
            correlation = $" · +{deltaMs:0} ms after {_lastStressLoadEventName}";
        }
        RecordStressEvent(eventName, $"{subsystem} state lost{correlation}");
        RecordStressAnomaly($"{eventName}-{time.UtcTicks}", subsystem, $"{eventName}{correlation}", "WARN");
    }

    private async void StartDischargeButton_Click(object sender, RoutedEventArgs e)
    {
        TimeSpan? maximumDuration = null;
        double? minimumSoc = null;
        if (DischargeTimeLimitCheckBox.IsChecked == true)
        {
            if (!int.TryParse(DischargeTimeLimitMinutesBox.Text, NumberStyles.Integer,
                    CultureInfo.CurrentCulture, out var minutes) || minutes is < 1 or > 1440)
            {
                MessageBox.Show(this, "Укажите время от 1 до 1440 минут.",
                    "Предел разрядки", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            maximumDuration = TimeSpan.FromMinutes(minutes);
        }
        if (DischargeSocLimitCheckBox.IsChecked == true)
        {
            if (!double.TryParse(DischargeSocLimitBox.Text, NumberStyles.Float,
                    CultureInfo.CurrentCulture, out var percent) || !double.IsFinite(percent) ||
                percent is < 1 or > 99)
            {
                MessageBox.Show(this, "Укажите порог заряда от 1 до 99%.",
                    "Предел разрядки", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            minimumSoc = percent;
        }
        var options = new DischargeLoadOptions(
            DischargeWheelsCheckBox.IsChecked == true,
            DischargeCuttersCheckBox.IsChecked == true,
            DischargeIncludeLiftCheckBox.IsChecked == true,
            DischargeWheelSpeedSlider.Value, maximumDuration, minimumSoc);
        if (!options.Wheels && !options.CuttingMotors && !options.LiftMechanism)
        {
            MessageBox.Show(WpfApplication.Current.MainWindow ?? this,
                "Выберите хотя бы один исполнительный механизм для нагрузки.",
                "Тест разрядки", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        ApplyDischargeSeriesVisibility(options);

        StartDischargeButton.IsEnabled = false;
        _dischargeSamples.Clear();
        _liveDischargeReferenceCurve = null;
        _liveDischargeReferenceCapacity = null;
        _dischargeEvents.Clear();
        _lastDischargeVisualUpdate = DateTimeOffset.MinValue;
        _showingDischargeHistory = false;
        _activeDischargeOptions = options;
        _dischargeStopInProgress = false;
        _dischargeTimeLimitInputMinutes = DischargeTimeLimitMinutesBox.Text;
        _dischargeLimitClock.Restart();
        _dischargeStartedAt = DateTimeOffset.Now;
        DischargePowerChart.TimeAxisOrigin = _dischargeStartedAt;
        _dischargeRecording = true;
        UpdateDischargeLimitInputs();
        UpdateDischargeCountdown(options);
        SetDischargeActivity(true, string.Empty);
        _dischargeEvents.Add($"{_dischargeStartedAt:O} · запись начата · колёса={options.Wheels} " +
                             $"скорость={options.WheelSpeed:0.0} · ножи={options.CuttingMotors} · подъём={options.LiftMechanism} · " +
                             $"предел времени={maximumDuration?.TotalMinutes.ToString("0", CultureInfo.InvariantCulture) ?? "выкл"} мин · " +
                             $"минимум SOC={minimumSoc?.ToString("0.#", CultureInfo.InvariantCulture) ?? "выкл"}%");
        DischargePowerChart.Clear();
        DischargeStateChart.Clear();
        DischargeMotorCurrentChart.Clear();
        DischargeCuttingChart.Clear();
        DischargeTemperatureChart.Clear();
        DischargeUnifiedChart.Clear();
        DischargeVerdictText.Text = "Запуск нагрузок";
        DischargeDurationText.Text = "00:00";
        DischargeStatusText.Foreground = (MediaBrush)FindResource("WarnBrush");
        DischargeStatusText.Text = "Включаю выбранные нагрузки…";
        DischargeConclusionText.Text = "Телеметрия уже записывается; ожидается подтверждение исполнительных механизмов.";
        try
        {
            if (StartDischargeLoadRequested is not null)
                await StartDischargeLoadRequested(options);
        }
        catch (Exception error)
        {
            _dischargeLimitTimer.Stop();
            _dischargeLimitClock.Stop();
            _dischargeRecording = false;
            RestoreDischargeTimeInput();
            UpdateDischargeLimitInputs();
            SetDischargeActivity(false, "Тест не запущен");
            _activeDischargeOptions = null;
            StartDischargeButton.IsEnabled = true;
            StopDischargeButton.IsEnabled = false;
            DischargeStatusText.Text = $"Тест не запущен: {error.Message}";
            DischargeStatusText.Foreground = (MediaBrush)FindResource("ErrorBrush");
            DischargeConclusionText.Text = $"Записано {_dischargeSamples.Count} точек во время попытки запуска. Нагрузки остановлены.";
            return;
        }

        _dischargeEvents.Add($"{DateTimeOffset.Now:O} · нагрузки подтверждены");
        _dischargeLimitTimer.Start();
        StopDischargeButton.IsEnabled = true;
        DischargeVerdictText.Text = "Тест выполняется";
        DischargeStatusText.Foreground = (MediaBrush)FindResource("AccentBrush");
        DischargeStatusText.Text = string.Empty;
        DischargeLoadStatusText.Foreground = (MediaBrush)FindResource("MutedBrush");
        DischargeLoadStatusText.Text =
            $"Колёса: {(options.Wheels ? "работают" : "выключены")}\n" +
            $"Скорость: {(options.Wheels ? options.WheelSpeed.ToString("0.0", CultureInfo.InvariantCulture) : "—")}\n" +
            $"Ножи: {(options.CuttingMotors ? "работают" : "выключены")}\n" +
            $"Подъём: {(options.LiftMechanism ? $"цикл {_liftMinimum} ↔ {_liftMaximum} мм" : "выключен")}";
        DischargeConclusionText.Text = "Данные сохраняются в реальном времени; итог будет построен после завершения.";
    }

    private async void ApplyDischargeWheelSpeedButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_dischargeRecording || _activeDischargeOptions?.Wheels != true)
        {
            DischargeLoadStatusText.Text = "Скорость можно менять во время активного теста с включёнными колёсами.";
            return;
        }
        if (DischargeWheelSpeedChanged is null) return;
        var speed = DischargeWheelSpeedSlider.Value;
        try
        {
            await DischargeWheelSpeedChanged(speed);
            if (_activeDischargeOptions is not { } activeOptions) return;
            _activeDischargeOptions = activeOptions with { WheelSpeed = speed };
            _dischargeEvents.Add($"{DateTimeOffset.Now:O} · скорость колёс изменена на {speed:0.0}");
            DischargeLoadStatusText.Foreground = (MediaBrush)FindResource("AccentBrush");
            DischargeLoadStatusText.Text = $"Колёса: работают · скорость {speed:0.0} · изменение записано в протокол";
        }
        catch (Exception error)
        {
            DischargeLoadStatusText.Text = $"Не удалось изменить скорость: {error.Message}";
            DischargeLoadStatusText.Foreground = (MediaBrush)FindResource("ErrorBrush");
        }
    }

    private void DischargeWheelSpeedSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized || !_dischargeRecording || _activeDischargeOptions?.Wheels != true) return;
        _dischargeSpeedDebounce?.Cancel();
        _dischargeSpeedDebounce?.Dispose();
        _dischargeSpeedDebounce = new CancellationTokenSource();
        var token = _dischargeSpeedDebounce.Token;
        _ = ApplyDischargeSpeedAfterDelayAsync(e.NewValue, token);
    }

    private async Task ApplyDischargeSpeedAfterDelayAsync(double speed, CancellationToken token)
    {
        try
        {
            await Task.Delay(450, token);
            if (DischargeWheelSpeedChanged is null || token.IsCancellationRequested) return;
            await DischargeWheelSpeedChanged(speed);
            if (_activeDischargeOptions is not { } activeOptions) return;
            _activeDischargeOptions = activeOptions with { WheelSpeed = speed };
            _dischargeEvents.Add($"{DateTimeOffset.Now:O} · скорость колёс автоматически изменена на {speed:0.0}");
            DischargeLoadStatusText.Foreground = (MediaBrush)FindResource("AccentBrush");
            DischargeLoadStatusText.Text = $"Колёса: работают\nСкорость: {speed:0.0}\nИзменение применено автоматически";
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception error)
        {
            DischargeLoadStatusText.Foreground = (MediaBrush)FindResource("ErrorBrush");
            DischargeLoadStatusText.Text = $"Не удалось автоматически изменить скорость: {error.Message}";
        }
    }

    private void DischargeLoadOption_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized || DischargeWheelsCheckBox is null) return;
        ApplyDischargeSeriesVisibility(new DischargeLoadOptions(
            DischargeWheelsCheckBox.IsChecked == true,
            DischargeCuttersCheckBox.IsChecked == true,
            DischargeIncludeLiftCheckBox.IsChecked == true,
            DischargeWheelSpeedSlider.Value));
    }

    private void DischargeLimitOption_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized) return;
        UpdateDischargeLimitInputs();
    }

    private void UpdateDischargeLimitInputs()
    {
        DischargeTimeLimitCheckBox.IsEnabled = !_dischargeRecording;
        DischargeSocLimitCheckBox.IsEnabled = !_dischargeRecording;
        DischargeTimeLimitMinutesBox.IsEnabled = !_dischargeRecording &&
            DischargeTimeLimitCheckBox.IsChecked == true;
        DischargeSocLimitBox.IsEnabled = !_dischargeRecording &&
            DischargeSocLimitCheckBox.IsChecked == true;
        var priorityHint = DischargeTimeLimitCheckBox.IsChecked == true &&
            DischargeSocLimitCheckBox.IsChecked == true
            ? "При включённых двух пределах тест завершается по SOC; время служит отсчётом."
            : null;
        DischargeTimeLimitCheckBox.ToolTip = priorityHint;
        DischargeTimeLimitMinutesBox.ToolTip = priorityHint;
    }

    private void UpdateDischargeCountdown(DischargeLoadOptions options)
    {
        if (options.MaximumDuration is not { } duration) return;
        var seconds = Math.Max(0, (int)Math.Ceiling((duration - _dischargeLimitClock.Elapsed).TotalSeconds));
        var text = $"{seconds / 60:00}:{seconds % 60:00}";
        if (DischargeTimeLimitMinutesBox.Text != text)
            DischargeTimeLimitMinutesBox.Text = text;
    }

    private void RestoreDischargeTimeInput()
    {
        if (_dischargeTimeLimitInputMinutes is not { } minutes) return;
        DischargeTimeLimitMinutesBox.Text = minutes;
        _dischargeTimeLimitInputMinutes = null;
    }

    private void ApplyDischargeSeriesVisibility(DischargeLoadOptions options)
    {
        DischargeWheelCurrentSeriesCheckBox.IsChecked = options.Wheels;
        DischargeWheelSpeedSeriesCheckBox.IsChecked = options.Wheels;
        DischargeActuatorCurrentSeriesCheckBox.IsChecked = options.CuttingMotors || options.LiftMechanism;
        DischargeCutterSpeedSeriesCheckBox.IsChecked = options.CuttingMotors;
        DischargeWheelTemperatureSeriesCheckBox.IsChecked = options.Wheels;
        DischargeCutterTemperatureSeriesCheckBox.IsChecked = options.CuttingMotors;
        DischargeLiftTemperatureSeriesCheckBox.IsChecked = options.LiftMechanism;
        foreach (var key in new[] { "wheel_lf", "wheel_rf", "wheel_lb", "wheel_rb", "wheel_lf_speed", "wheel_rf_speed", "wheel_lb_speed", "wheel_rb_speed" })
            DischargeMotorCurrentChart.SetSeriesVisible(key, options.Wheels);
        foreach (var key in new[] { "cutter_left", "cutter_right", "cutter_left_rpm", "cutter_right_rpm" })
            DischargeCuttingChart.SetSeriesVisible(key, options.CuttingMotors);
        DischargeCuttingChart.SetSeriesVisible("lift", options.LiftMechanism);
        foreach (var key in new[] { "wheel_lf_temp", "wheel_rf_temp", "wheel_lb_temp", "wheel_rb_temp" })
            DischargeTemperatureChart.SetSeriesVisible(key, options.Wheels);
        foreach (var key in new[] { "cutter_left_temp", "cutter_right_temp", "cutter_left_mos_temp", "cutter_right_mos_temp" })
            DischargeTemperatureChart.SetSeriesVisible(key, options.CuttingMotors);
        foreach (var key in new[] { "lift_temperature", "lift_mos_temperature" })
            DischargeTemperatureChart.SetSeriesVisible(key, options.LiftMechanism);
    }

    private void CheckDischargeLimits()
    {
        if (!_dischargeRecording || _dischargeStopInProgress ||
            _activeDischargeOptions is not { } options) return;
        var now = DateTimeOffset.Now;
        UpdateDischargeCountdown(options);
        if (options.MinimumSocPercent is { } minimumSoc)
        {
            if (_dischargeSamples.Count > 0 &&
                _dischargeSamples[^1] is { } latest &&
                now - latest.Time <= TimeSpan.FromSeconds(12) &&
                latest.StateOfCharge <= minimumSoc)
            {
                _ = StopDischargeCoreAsync($"Достигнут предел заряда: {latest.StateOfCharge:0.0}% ≤ {minimumSoc:0.0}%");
                return;
            }
        }
        // When both limits are selected, SOC is the requested completion target.
        // Missing BMS packets do not stop the run; only a fresh SOC sample can
        // satisfy the selected threshold.
        if (options.MinimumSocPercent is null && options.MaximumDuration is { } duration &&
            _dischargeLimitClock.Elapsed >= duration)
            _ = StopDischargeCoreAsync($"Достигнут предел времени: {duration.TotalMinutes:0.#} мин");
    }

    private async void StopDischargeButton_Click(object sender, RoutedEventArgs e) =>
        await StopDischargeCoreAsync("Остановлено оператором");

    private async Task StopDischargeCoreAsync(string reason)
    {
        if (!_dischargeRecording || _dischargeStopInProgress) return;
        _dischargeStopInProgress = true;
        _dischargeLimitTimer.Stop();
        _dischargeLimitClock.Stop();
        _dischargeEvents.Add($"{DateTimeOffset.Now:O} · {reason}");
        _dischargeRecording = false;
        RestoreDischargeTimeInput();
        UpdateDischargeLimitInputs();
        SetDischargeActivity(false, "Тест завершён");
        DischargeStatusText.Text = $"{reason}. Останавливаю все исполнительные механизмы…";
        var stopConfirmed = true;
        if (StopDischargeLoadRequested is not null)
        {
            try { await StopDischargeLoadRequested(); }
            catch (Exception error)
            {
                stopConfirmed = false;
                _dischargeEvents.Add($"{DateTimeOffset.Now:O} · остановка НЕ подтверждена: {error.Message}");
                DischargeStatusText.Text = $"Остановка не подтверждена: {error.Message}";
                DischargeStatusText.Foreground = (MediaBrush)FindResource("ErrorBrush");
            }
        }
        StartDischargeButton.IsEnabled = true;
        StopDischargeButton.IsEnabled = false;
        if (_dischargeSamples.Count < 2)
        {
            DischargeVerdictText.Text = "Недостаточно данных";
            DischargeConclusionText.Text = "Получено меньше двух точек BMS. Повторите тест после появления живой телеметрии.";
            DischargeLoadStatusText.Text = "Все выбранные нагрузки остановлены";
            _activeDischargeOptions = null;
            return;
        }

        var minimumVoltage = _dischargeSamples.Min(sample => sample.Voltage);
        var maximumVoltage = _dischargeSamples.Max(sample => sample.Voltage);
        var sag = maximumVoltage - minimumVoltage;
        var socDrop = Math.Max(0, _dischargeSamples[0].StateOfCharge - _dischargeSamples[^1].StateOfCharge);
        var maximumDischarge = _dischargeSamples.Max(sample => Math.Max(0, -sample.Current));
        var maximumTemperature = _dischargeSamples.Where(sample => sample.BatteryTemperature is not null)
            .Select(sample => sample.BatteryTemperature!.Value).DefaultIfEmpty(double.NaN).Max();
        var failed = minimumVoltage < 18.0 || sag > 2.5 || maximumTemperature > 50;
        var warning = !failed && (minimumVoltage < 19.0 || sag > 1.5 || maximumTemperature > 45);
        var verdict = !stopConfirmed ? "INCONCLUSIVE" : failed ? "FAIL" : warning ? "ВНИМАНИЕ" : "PASS";
        var conclusion = $"{verdict}. Минимум {minimumVoltage:0.0} V; просадка {sag:0.0} V; " +
                         $"максимальный ток разряда {maximumDischarge:0.0} A; расход SOC {socDrop:0.0}%; " +
                         $"максимальная температура {(double.IsNaN(maximumTemperature) ? "нет данных" : $"{maximumTemperature:0.0} °C")}. " +
                         (!stopConfirmed ? "Остановка нагрузок не подтверждена; проверьте робот и остановите его штатными средствами." :
                          failed ? "Проверьте батарею под нагрузкой, разброс ячеек и силовые соединения." :
                             warning ? "Есть пограничные значения — сравните с заведомо исправной батареей." :
                             "Критических отклонений в записанном интервале не обнаружено.") +
                         "\n\nСОБЫТИЯ НАГРУЗКИ\n" + string.Join("\n", _dischargeEvents);
        var run = new DiagnosticRunRecord
        {
            RobotName = _robotName,
            RobotKey = _robotIdentity.StableKey,
            ProductName = _robotIdentity.ProductName,
            HardwareProfile = _robotIdentity.HardwareProfile,
            TestType = "Discharge",
            StartedAt = _dischargeStartedAt ?? _dischargeSamples[0].Time,
            EndedAt = _dischargeSamples[^1].Time,
            Verdict = verdict,
            Conclusion = conclusion,
            LoadOptions = _activeDischargeOptions,
            Events = _dischargeEvents.ToList(),
            Samples = _dischargeSamples.ToList()
        };
        var path = await _diagnosticRuns.SaveAsync(run);
        ApplyDischargeSession(run);
        DischargeVerdictText.Text = verdict;
        DischargeConclusionText.Text = conclusion + $"\n\nПротокол сохранён: {path}";
        DischargeConclusionBorder.BorderBrush = (MediaBrush)FindResource(!stopConfirmed || failed ? "ErrorBrush" : warning ? "WarnBrush" : "AccentBrush");
        if (stopConfirmed) DischargeStatusText.Text = $"{reason} · {run.DurationText}";
        DischargeLoadStatusText.Text = "Все выбранные нагрузки остановлены";
        _activeDischargeOptions = null;
    }

    private void SetDischargeSessions(IEnumerable<DiagnosticRunRecord> sessions)
    {
        _dischargeSessions.Clear();
        _dischargeSessions.AddRange(sessions.OrderByDescending(run => run.StartedAt));
        RefreshDischargeSessionList();
    }

    private void ApplyDischargeSession(DiagnosticRunRecord run)
    {
        var existing = _dischargeSessions.FindIndex(item => item.Id == run.Id);
        if (existing >= 0) _dischargeSessions[existing] = run;
        else _dischargeSessions.Add(run);
        _dischargeSessions.Sort((left, right) => right.StartedAt.CompareTo(left.StartedAt));
        RefreshDischargeSessionList();
    }

    private void RefreshDischargeSessionList()
    {
        var selectedId = (DischargeSessionsGrid.SelectedItem as DiagnosticRunRecord)?.Id;
        DischargeSessionsGrid.ItemsSource = null;
        DischargeSessionsGrid.ItemsSource = _dischargeSessions;
        if (selectedId is not null)
            DischargeSessionsGrid.SelectedItem = _dischargeSessions.FirstOrDefault(run => run.Id == selectedId);
    }

    private void ShowDischargeSession(DiagnosticRunRecord run)
    {
        _showingDischargeHistory = true;
        RenderDischargeSamples(run.Samples);
        UpdateDischargeCards(run.Samples);
        DischargeVerdictText.Text = run.Verdict;
        DischargeStatusText.Foreground = (MediaBrush)FindResource("AccentBrush");
        DischargeStatusText.Text = $"Архивный тест · {run.CreatedText} → {run.EndedText} · {run.LoadsText}";
        DischargeConclusionText.Text = run.Conclusion;
    }

    private void ShowLiveDischarge()
    {
        _showingDischargeHistory = false;
        RenderDischargeSamples(_dischargeSamples);
        if (_dischargeStartedAt is { } started)
            DischargePowerChart.TimeAxisOrigin = started;
        DischargeStatusText.Text = _dischargeRecording ? string.Empty : "Текущие данные теста разрядки";
    }

    private void RenderDischargeSamples(IReadOnlyList<DiagnosticPowerSample> samples)
    {
        DischargePowerChart.Clear();
        DischargePowerChart.TimeAxisOrigin = samples.Count > 0 ? samples[0].Time : null;
        var seconds = samples.Count < 2 ? 180 :
            Math.Max(180, (int)Math.Ceiling((samples[^1].Time - samples[0].Time).TotalSeconds + 10));
        DischargePowerChart.WindowSeconds = seconds;
        foreach (var sample in samples)
        {
            DischargePowerChart.AddSample(sample.Time, new Dictionary<string, double>
            {
                ["voltage"] = sample.Voltage,
                ["discharge_current"] = sample.Current,
                ["power"] = sample.Current * sample.Voltage,
                ["soc"] = sample.StateOfCharge
            });
        }
        UpdateDischargeCards(samples);
    }

    private void RefreshDischargeCurveComparison(IReadOnlyList<DiagnosticPowerSample> samples)
    {
        var code = _robotProfile.HardwareCode.ToUpperInvariant();
        var product = $"{_robotProfile.ProductName} {_robotIdentity.ProductName}";
        var luba2FiveThousand = product.Contains("LUBA 2", StringComparison.OrdinalIgnoreCase) &&
            product.Contains("5000", StringComparison.OrdinalIgnoreCase) && !_robotProfile.IsLuba3;
        var prefix = luba2FiveThousand ? "HM02" :
            code == "LB2PL" && _robotProfile.IsLuba3 ? "HM442" :
            new[] { "HM442", "HM441", "HM430", "HM02", "MN230", "MN241" }
                .FirstOrDefault(item => code.StartsWith(item, StringComparison.Ordinal));
        var capturedCapacity = samples.LastOrDefault(item => item.DesignCapacityMah is > 100 and < 30000)
            ?.DesignCapacityMah;
        var observedCapacity = capturedCapacity is { } historicalCapacity
            ? historicalCapacity / 1000d
            : _latestBmsValues.TryGetValue("design_cap", out var rawCapacity) && rawCapacity is > 100 and < 30000
                ? rawCapacity / 1000d : _robotProfile.Battery.CapacityAh;
        (BatteryReferenceCurve Curve, double? Capacity)[] candidates = prefix is null ? [] : BatteryReferenceCurveCatalog.Curves
            .Where(item => item.Name.StartsWith(prefix + "-", StringComparison.OrdinalIgnoreCase))
            .Select(item => (Curve: item, Capacity: ParseReferenceCapacity(item.Name)))
            .Where(item => item.Capacity is not null)
            .OrderBy(item => item.Capacity).ToArray();
        // A worn pack may report less than the nominal sample capacity. Never
        // select a smaller reference curve or silently cross hardware families.
        var selected = candidates.FirstOrDefault(item => item.Capacity >= observedCapacity - 0.05);
        var curve = selected.Curve;
        if (!_showingDischargeHistory && _dischargeSamples.Count > 0)
        {
            // A later BMS capacity update must not remove or swap the reference
            // during a running test. Lock the first valid selection per run.
            if (_liveDischargeReferenceCurve is null && curve is not null)
            {
                _liveDischargeReferenceCurve = curve;
                _liveDischargeReferenceCapacity = selected.Capacity;
            }
            curve = _liveDischargeReferenceCurve;
            if (curve is not null)
                selected = (curve, _liveDischargeReferenceCapacity);
        }
        UpdateDischargeReferenceSeries(curve, samples);
        DischargeCurveSourceText.Text = curve is null
            ? $"Нет кривой для семейства {prefix ?? code} с ёмкостью не меньше {observedCapacity:0.##} Ah. На графике SOC остаётся только факт."
            : $"{curve.Name} · BMS {observedCapacity:0.##} Ah → ближайший больший справочный номинал {selected.Capacity:0.##} Ah" +
              (luba2FiveThousand ? " · семейство HM02 предположено по LUBA 2 AWD 5000" : "") +
              $" · эталон от SOC в начале теста · на график загружено {DischargePowerChart.SeriesPointCount("reference_soc")} точек" +
              " · MamoSuite 2.13.1.0 · время от старта теста. " +
              "X вероятно секунды; условия OEM-нагрузки неизвестны. Отклонение само по себе не означает неисправность.";
    }

    private static double? ParseReferenceCapacity(string name)
    {
        var suffix = name.Split('-').LastOrDefault();
        if (suffix is null || !suffix.EndsWith("Ah", StringComparison.OrdinalIgnoreCase)) return null;
        return double.TryParse(suffix[..^2], NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? value : null;
    }

    private void UpdateDischargeReferenceSeries(BatteryReferenceCurve? reference,
        IReadOnlyList<DiagnosticPowerSample> samples)
    {
        // Anchor the OEM curve to the SOC at test start and draw only the
        // elapsed portion. The measured series keeps its original timestamps.
        var runSamples = _showingDischargeHistory ? samples : _dischargeSamples;
        if (reference is null || runSamples.Count == 0)
        {
            DischargePowerChart.FutureHorizonSeconds = 0;
            DischargePowerChart.ReplaceSeriesSamples("reference_soc", []);
            return;
        }
        DischargePowerChart.FutureHorizonSeconds = 0;
        var first = runSamples[0];
        var latest = runSamples[^1];
        var startedAt = !_showingDischargeHistory && _dischargeStartedAt is { } liveStart
            ? liveStart : first.Time;
        var initialSoc = Math.Clamp(first.StateOfCharge, 0, 100);
        var templateX = ReferenceTimeAtSoc(reference.Points, initialSoc);
        var elapsed = Math.Max(0, (latest.Time - startedAt).TotalSeconds);
        var projected = new List<(DateTimeOffset Time, double Value)>
        {
            (startedAt, initialSoc)
        };
        foreach (var point in reference.Points)
        {
            var offset = point.RawX - templateX;
            if (offset <= 0 || offset >= elapsed) continue;
            projected.Add((startedAt.AddSeconds(offset), point.SocPercent));
        }
        if (elapsed > 0)
            projected.Add((latest.Time, ReferenceSocAtTime(reference.Points, templateX + elapsed)));
        DischargePowerChart.ReplaceSeriesSamples("reference_soc", projected);
    }

    private static double ReferenceSocAtTime(IReadOnlyList<BatteryReferencePoint> points, double x)
    {
        if (points.Count == 0) return double.NaN;
        if (x <= points[0].RawX) return points[0].SocPercent;
        for (var index = 1; index < points.Count; index++)
        {
            var next = points[index];
            if (x > next.RawX) continue;
            var previous = points[index - 1];
            var span = next.RawX - previous.RawX;
            return span <= 0 ? next.SocPercent : previous.SocPercent +
                (next.SocPercent - previous.SocPercent) * (x - previous.RawX) / span;
        }
        return points[^1].SocPercent;
    }

    private static double ReferenceTimeAtSoc(IReadOnlyList<BatteryReferencePoint> points, double soc)
    {
        if (points.Count == 0 || soc >= points[0].SocPercent) return 0;
        for (var index = 1; index < points.Count; index++)
        {
            var previous = points[index - 1];
            var next = points[index];
            if (soc < next.SocPercent) continue;
            var drop = previous.SocPercent - next.SocPercent;
            return drop <= 0 ? next.RawX : previous.RawX +
                (previous.SocPercent - soc) / drop * (next.RawX - previous.RawX);
        }
        return points[^1].RawX;
    }

    private static double? EstimateCapacityDischargeRateMahPerHour(IReadOnlyList<DiagnosticPowerSample> samples)
    {
        // Fit the measured remaining capacity over the test timeline so a single
        // noisy BMS step does not masquerade as consumed capacity.
        var readings = samples.Where(sample => sample.MeasuredRemainingCapacityMah is > 0 and < 30000)
            .Select(sample => (sample.Time, Capacity: sample.MeasuredRemainingCapacityMah!.Value))
            .ToArray();
        if (readings.Length < 2 || readings[^1].Time - readings[0].Time < TimeSpan.FromSeconds(30))
            return null;
        var origin = readings[0].Time;
        var meanTime = readings.Average(reading => (reading.Time - origin).TotalHours);
        var meanCapacity = readings.Average(reading => reading.Capacity);
        var covariance = readings.Sum(reading =>
            ((reading.Time - origin).TotalHours - meanTime) * (reading.Capacity - meanCapacity));
        var timeVariance = readings.Sum(reading =>
            Math.Pow((reading.Time - origin).TotalHours - meanTime, 2));
        if (timeVariance <= 0) return null;
        var slopeMahPerHour = covariance / timeVariance;
        return Math.Max(0, -slopeMahPerHour);
    }

    private void UpdateDischargeCards(IReadOnlyList<DiagnosticPowerSample> samples)
    {
        RefreshDischargeCurveComparison(samples);
        if (samples.Count == 0)
        {
            DischargeDurationText.Text = DischargeVoltageCardText.Text = DischargeSocCardText.Text =
                DischargeTemperatureCardText.Text = "—";
            DischargeDurationText.Text = "00:00:00";
            DischargeTimeDetailText.Text = "начало —\nконец —";
            DischargeCurrentCardText.Text = "—";
            DischargeCurrentDetailText.Text = "сред. —\nмаксимум —";
            DischargeSagText.Text = "—";
            DischargePowerCardText.Text = "—";
            DischargePowerDetailText.Text = "сред. —\nмаксимум —";
            DischargeRateText.Text = "Разряд — %/ч";
            DischargeCapacityLossText.Text = "Средний разряд — mAh/ч";
            SetTemperatureReadout(DischargeBatteryTemperatureText, "Батарея", null);
            SetTemperatureReadout(DischargeBqTemperatureText, "BQ", null);
            SetTemperatureReadout(DischargeMosTemperatureText, "MOS", null);
            DischargeSocProgress.Value = 0;
            DischargeSocGauge.Value = double.NaN;
            DischargeSocGauge.DisplayText = "— / — mAh";
            DischargeVoltageGauge.Value = double.NaN;
            DischargeTemperatureGauge.Value = double.NaN;
            DischargeVoltageFillTransform.ScaleX = 0;
            DischargeTemperatureFillTransform.ScaleY = 0;
            SetDischargeActivity(false, "Ожидание теста");
            return;
        }

        var last = samples[^1];
        var currents = samples.Select(sample => sample.Current).ToArray();
        var duration = samples[^1].Time - samples[0].Time;
        var run = new DiagnosticRunRecord
        {
            StartedAt = samples[0].Time,
            EndedAt = samples[^1].Time,
            Samples = samples.ToList()
        };
        DischargeDurationText.Text = FormatElapsed(duration);
        DischargeTimeDetailText.Text =
            $"начало {samples[0].Time.ToLocalTime():HH:mm:ss}\nконец {run.EstimatedEndTimeText}";
        var currentPeak = currents.MaxBy(value => Math.Abs(value));
        DischargeCurrentCardText.Text = $"{currents[^1]:+0.0;-0.0;0.0} A";
        DischargeCurrentCardText.Foreground = CurrentBrush(currents[^1]);
        DischargeCurrentDetailText.Text = $"сред. {currents.Average():+0.0;-0.0;0.0} A\n" +
                                          $"пик {currentPeak:+0.0;-0.0;0.0} A";
        DischargeCurrentDetailText.Foreground = CurrentBrush(currents.Average());
        DischargeVoltageCardText.Text = $"{last.Voltage:0.0} V";
        DischargeVoltageCardText.Foreground = VoltageBrush(last.Voltage);
        DischargeVoltageFillTransform.ScaleX = Math.Clamp((last.Voltage - 18d) / 8d, 0, 1);
        DischargeVoltageGauge.Value = last.Voltage;
        DischargeSagText.Text = $"просадка {samples.Max(item => item.Voltage) - samples.Min(item => item.Voltage):0.0} V\n" +
                                $"минимум {samples.Min(item => item.Voltage):0.0} V";
        DischargeSocCardText.Text = $"{last.StateOfCharge:0.0}%";
        DischargeSocProgress.Value = Math.Clamp(last.StateOfCharge, 0, 100);
        DischargeSocGauge.Value = last.StateOfCharge;
        DischargeSocCardText.Foreground = new SolidColorBrush(DischargeSocGauge.DisplayColor);
        var dischargeCapacity = samples.LastOrDefault(item =>
            item.DesignCapacityMah is not null || item.MeasuredRemainingCapacityMah is not null);
        var design = dischargeCapacity?.DesignCapacityMah is { } designCapacity
            ? designCapacity.ToString("0", CultureInfo.InvariantCulture) : "—";
        var remaining = dischargeCapacity?.MeasuredRemainingCapacityMah is { } measuredCapacity
            ? measuredCapacity.ToString("0", CultureInfo.InvariantCulture) : "—";
        // Show the remaining BMS capacity before the design capacity inside the battery.
        DischargeSocGauge.DisplayText = $"{remaining} / {design} mAh";
        DischargeSocGauge.ToolTip = "Остаточная / номинальная ёмкость, mAh";
        DischargeRateText.Text = run.DischargeRateText == "—"
            ? "Разряд — %/ч" : $"Разряд {run.DischargeRateText}";
        DischargeCapacityLossText.Text = EstimateCapacityDischargeRateMahPerHour(samples) is { } rate
            ? $"Средний разряд {rate:0} mAh/ч" : "Средний разряд — mAh/ч";
        DischargeTemperatureCardText.Text =
            $"Батарея {TemperatureText(last.BatteryTemperature)}\n" +
            $"BQ {TemperatureText(last.BqTemperature)}\n" +
            $"MOS {TemperatureText(last.MosTemperature)}";
        DischargeTemperatureCardText.Foreground = TemperatureBrush(new[]
            { last.BatteryTemperature, last.BqTemperature, last.MosTemperature }
            .Where(value => value is not null).Select(value => value!.Value).DefaultIfEmpty().Max());
        SetTemperatureReadout(DischargeBatteryTemperatureText, "Батарея", last.BatteryTemperature);
        SetTemperatureReadout(DischargeBqTemperatureText, "BQ", last.BqTemperature);
        SetTemperatureReadout(DischargeMosTemperatureText, "MOS", last.MosTemperature);
        var powers = samples.Select(sample => sample.Current * sample.Voltage).ToArray();
        var powerPeak = powers.MaxBy(value => Math.Abs(value));
        DischargePowerCardText.Text = $"{powers[^1]:+0.0;-0.0;0.0} W";
        DischargePowerCardText.Foreground = PowerBrush(powers[^1]);
        DischargePowerDetailText.Text = $"сред. {powers.Average():+0.0;-0.0;0.0} W\n" +
                                        $"пик {powerPeak:+0.0;-0.0;0.0} W";
        DischargePowerDetailText.Foreground = PowerBrush(powers.Average());
        SetTemperatureVisual(DischargeTemperatureFill, DischargeTemperatureFillTransform,
            last.BatteryTemperature ?? 0);
        DischargeTemperatureGauge.Value = last.BatteryTemperature ?? double.NaN;
        SetDischargeActivity(_dischargeRecording, _dischargeRecording ? string.Empty : "Наблюдение");
        UpdateDischargeRobotView(last);
    }

    private void SetDischargeActivity(bool active, string text)
    {
        DischargeActivityText.Text = text;
        DischargeActivityIndicator.Fill = new SolidColorBrush(active
            ? MediaColor.FromRgb(255, 74, 91) : MediaColor.FromRgb(83, 100, 122));
        var current = _dischargeSamples.LastOrDefault()?.Current;
        DischargeCurrentBolt.Foreground = active ? CurrentBrush(current) : (MediaBrush)FindResource("MutedBrush");
        SetPulsing(DischargeActivityIndicator, active, 0.48);
        SetPulsing(DischargeCurrentBolt, active && current is not null, 0.46);
        SetPulsing(DischargeVoltageGauge, active && double.IsFinite(DischargeVoltageGauge.Value), 0.90);
    }

    private void UpdateDischargeRobotView(DiagnosticPowerSample sample)
    {
        static double Value(IReadOnlyDictionary<string, double>? source, string key) =>
            source is not null && source.TryGetValue(key, out var value) && double.IsFinite(value) ? value : 0;
        var speeds = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
        {
            ["wheel_lf"] = SignedWheelSpeed("lf"),
            ["wheel_rf"] = SignedWheelSpeed("rf"),
            ["wheel_lr"] = SignedWheelSpeed("lb"),
            ["wheel_rr"] = SignedWheelSpeed("rb")
        };
        var currents = sample.MotorCurrents;
        var temperatures = sample.MotorTemperatures;
        void Wheel(string key, string currentKey, string temperatureKey, System.Windows.Controls.TextBlock label,
            TelemetryGauge gauge, System.Windows.Shapes.Line flow)
        {
            var speed = speeds[key];
            var estimate = Math.Abs(Value(currents, currentKey));
            var temperature = Value(temperatures, temperatureKey);
            var active = Math.Abs(speed) > 0.01 || (_dischargeRecording && _activeDischargeOptions?.Wheels == true && estimate > 0.01);
            var direction = speed > 0.01 ? "Вперёд" : speed < -0.01 ? "Назад" : "Остановлено";
            SetMotorMetricReadout(label, $"➤ {speed:+0.0;-0.0;0.0} м/с · {direction}", estimate,
                temperature > 0 ? temperature : null, speed);
            label.Inlines.Add(new System.Windows.Documents.LineBreak());
            label.Inlines.Add(new System.Windows.Documents.Run($"команда: {_wheelCommandDirection}")
                { Foreground = (MediaBrush)FindResource("MutedBrush") });
            gauge.Value = Math.Abs(speed);
            gauge.SecondaryValue = Math.Clamp(estimate / 2.0 * 100.0, 0, 100);
            gauge.Direction = Math.Sign(speed == 0 ? 1 : speed);
            gauge.IsActive = active;
            SetEnergyFlow(flow, active, estimate);
        }

        Wheel("wheel_lf", "wheel_lf", "wheel_lf_temp", RobotWheelLfText, RobotWheelLfGauge, FlowWheelLf);
        Wheel("wheel_rf", "wheel_rf", "wheel_rf_temp", RobotWheelRfText, RobotWheelRfGauge, FlowWheelRf);
        Wheel("wheel_lr", "wheel_lb", "wheel_lb_temp", RobotWheelLrText, RobotWheelLrGauge, FlowWheelLr);
        Wheel("wheel_rr", "wheel_rb", "wheel_rb_temp", RobotWheelRrText, RobotWheelRrGauge, FlowWheelRr);

        var leftLoad = Math.Abs(Value(currents, "cutter_left"));
        var rightLoad = Math.Abs(Value(currents, "cutter_right"));
        var leftTemperature = Value(temperatures, "cutter_left_temp");
        var rightTemperature = Value(temperatures, "cutter_right_temp");
        RobotLeftCutterRpmText.Text = $"L · {_leftCutterSignedRpm:0.0} rpm";
        var signedLeftLoad = ToConsumptionCurrent(leftLoad);
        RobotLeftCutterCurrentText.Text = $"ϟ {signedLeftLoad:+0.0;-0.0;0.0} A · расчёт";
        RobotLeftCutterCurrentText.Foreground = CurrentBrush(signedLeftLoad);
        RobotLeftCutterTemperatureText.Text = leftTemperature > 0 ? $"{leftTemperature:0.0} °C" : "температура —";
        RobotLeftCutterTemperatureText.Foreground = TemperatureBrush(leftTemperature > 0 ? leftTemperature : null);
        RobotRightCutterRpmText.Text = $"R · {_rightCutterSignedRpm:0.0} rpm";
        var signedRightLoad = ToConsumptionCurrent(rightLoad);
        RobotRightCutterCurrentText.Text = $"ϟ {signedRightLoad:+0.0;-0.0;0.0} A · расчёт";
        RobotRightCutterCurrentText.Foreground = CurrentBrush(signedRightLoad);
        RobotRightCutterTemperatureText.Text = rightTemperature > 0 ? $"{rightTemperature:0.0} °C" : "температура —";
        RobotRightCutterTemperatureText.Foreground = TemperatureBrush(rightTemperature > 0 ? rightTemperature : null);
        RobotLeftCutterGauge.Value = _leftCutterRpm;
        RobotLeftCutterGauge.SecondaryValue = Math.Clamp(leftLoad / 2.0 * 100.0, 0, 100);
        RobotLeftCutterGauge.Direction = Math.Sign(_leftCutterSignedRpm == 0 ? 1 : _leftCutterSignedRpm);
        RobotLeftCutterGauge.IsActive = _leftCutterRpm > 100;
        RobotRightCutterGauge.Value = _rightCutterRpm;
        RobotRightCutterGauge.SecondaryValue = Math.Clamp(rightLoad / 2.0 * 100.0, 0, 100);
        RobotRightCutterGauge.Direction = Math.Sign(_rightCutterSignedRpm == 0 ? 1 : _rightCutterSignedRpm);
        RobotRightCutterGauge.IsActive = _rightCutterRpm > 100;
        SetEnergyFlow(FlowCutterLeft, _leftCutterRpm > 100, leftLoad);
        SetEnergyFlow(FlowCutterRight, _rightCutterRpm > 100, rightLoad);

        var dischargeCurrent = sample.Current;
        RobotBatteryText.Text = $"{sample.StateOfCharge:0.0}% · {sample.Voltage:0.0} V";
        RobotPowerText.Inlines.Clear();
        RobotPowerText.Inlines.Add(new System.Windows.Documents.Run($"↔ {dischargeCurrent:+0.0;-0.0;0.0} A")
            { Foreground = CurrentBrush(dischargeCurrent) });
        RobotPowerText.Inlines.Add(new System.Windows.Documents.LineBreak());
        RobotPowerText.Inlines.Add(new System.Windows.Documents.Run($"ϟ {dischargeCurrent * sample.Voltage:+0.0;-0.0;0.0} W")
            { Foreground = CurrentBrush(dischargeCurrent) });
        if (sample.BatteryTemperature is not null)
        {
            RobotPowerText.Inlines.Add(new System.Windows.Documents.LineBreak());
            RobotPowerText.Inlines.Add(new System.Windows.Documents.Run($"♨ {sample.BatteryTemperature:0.0} °C")
                { Foreground = TemperatureBrush(sample.BatteryTemperature) });
        }
    }

    private void PulseFreshness(FrameworkElement element, string key, DateTimeOffset time)
    {
        if (_freshnessPulseTimes.TryGetValue(key, out var previous) && time - previous < TimeSpan.FromSeconds(1)) return;
        _freshnessPulseTimes[key] = time;
        element.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0.58, 1.0, TimeSpan.FromMilliseconds(280))
            { AutoReverse = true }, HandoffBehavior.SnapshotAndReplace);
    }

    private void SetPulsing(FrameworkElement element, bool active, double seconds)
    {
        if (active)
        {
            if (!_activeVisualAnimations.Add(element)) return;
            var animation = new DoubleAnimation(0.42, 1.0, TimeSpan.FromSeconds(seconds))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever
            };
            element.BeginAnimation(OpacityProperty, animation, HandoffBehavior.SnapshotAndReplace);
        }
        else
        {
            if (!_activeVisualAnimations.Remove(element)) return;
            element.BeginAnimation(OpacityProperty, null);
            element.Opacity = 1;
        }
    }

    private void SetRotating(RotateTransform transform, double rpm)
    {
        var active = rpm >= 100;
        if (active)
        {
            if (!_activeVisualAnimations.Add(transform)) return;
            var seconds = Math.Clamp(60d / Math.Max(60d, rpm), 0.12, 1.0);
            transform.BeginAnimation(RotateTransform.AngleProperty,
                new DoubleAnimation(0, 360, TimeSpan.FromSeconds(seconds))
                { RepeatBehavior = RepeatBehavior.Forever }, HandoffBehavior.SnapshotAndReplace);
        }
        else
        {
            if (!_activeVisualAnimations.Remove(transform)) return;
            transform.BeginAnimation(RotateTransform.AngleProperty, null);
            transform.Angle = 0;
        }
    }

    private void SetEnergyFlow(System.Windows.Shapes.Line line, bool active, double estimatedCurrent)
    {
        line.Stroke = new SolidColorBrush(active
            ? MediaColor.FromRgb(255, 182, 72) : MediaColor.FromRgb(45, 83, 104));
        line.StrokeThickness = active ? Math.Clamp(2.0 + estimatedCurrent * 2.2, 2.5, 9) : 2;
        if (active)
        {
            if (!_activeVisualAnimations.Add(line)) return;
            line.BeginAnimation(System.Windows.Shapes.Shape.StrokeDashOffsetProperty,
                new DoubleAnimation(18, 0, TimeSpan.FromSeconds(0.65))
                { RepeatBehavior = RepeatBehavior.Forever }, HandoffBehavior.SnapshotAndReplace);
        }
        else
        {
            if (!_activeVisualAnimations.Remove(line)) return;
            line.BeginAnimation(System.Windows.Shapes.Shape.StrokeDashOffsetProperty, null);
            line.StrokeDashOffset = 0;
        }
    }

    private static void SetTemperatureVisual(System.Windows.Shapes.Rectangle fill, ScaleTransform transform,
        double temperature)
    {
        transform.ScaleY = Math.Clamp(temperature / 60d, 0.04, 1);
        var color = temperature switch
        {
            >= 50 => MediaColor.FromRgb(255, 74, 91),
            >= 40 => MediaColor.FromRgb(255, 138, 61),
            >= 30 => MediaColor.FromRgb(255, 214, 92),
            _ => MediaColor.FromRgb(92, 169, 255)
        };
        fill.Fill = new SolidColorBrush(color);
    }

    private string DescribeDischargeOptions(DischargeLoadOptions options) => string.Join(" · ",
        new[]
        {
            options.Wheels ? $"колёса {options.WheelSpeed:0.0}" : null,
            options.CuttingMotors ? "режущие моторы" : null,
            options.LiftMechanism ? $"подъём {_liftMinimum} ↔ {_liftMaximum} мм" : null
        }.Where(value => value is not null));

    private void RefreshCutterCurrentCards()
    {
        var leftTemperature = TryTemperature(_latestCuttingValues, "lKMTemp");
        var rightTemperature = TryTemperature(_latestCuttingValues, "rKMTemp");
        var leftShown = _calculatedLeftCutterCurrent;
        var rightShown = _calculatedRightCutterCurrent;
        SetMotorMetricReadout(LeftCutterText, $"↻ {_leftCutterSignedRpm:0.0} rpm",
            leftShown, leftTemperature, _leftCutterSignedRpm, 3000);
        SetMotorMetricReadout(RightCutterText, $"↻ {_rightCutterSignedRpm:0.0} rpm",
            rightShown, rightTemperature, _rightCutterSignedRpm, 3000);
        LeftCutterText.ToolTip = leftShown is null
            ? "Phase Current RAW: N/A — lKMCur не получен"
            : $"Firmware-confirmed leftKnifeMotorPhaseCurrent = {leftShown.Value:0.000} RAW";
        RightCutterText.ToolTip = rightShown is null
            ? "Phase Current RAW: N/A — rKMCur не получен"
            : $"Firmware-confirmed rightKnifeMotorPhaseCurrent = {rightShown.Value:0.000} RAW";
        UpdateMonitorCutterVisual(true, _leftCutterSignedRpm, leftShown ?? 0, leftTemperature);
        UpdateMonitorCutterVisual(false, _rightCutterSignedRpm, rightShown ?? 0, rightTemperature);
    }

    private void SetCutterHealth(string text, bool warning)
    {
        CutterHealthText.Text = text;
        CutterHealthBorder.Background = new SolidColorBrush((MediaColor)MediaColorConverter.ConvertFromString(
            warning ? "#2B1720" : "#122D27"));
        CutterHealthBorder.BorderBrush = (MediaBrush)FindResource(warning ? "ErrorBrush" : "AccentBrush");
    }


    // Service Dashboard uses explicit values rather than binding Text to legacy TextBlocks:
    // many of the old motor readouts contain Inline Runs, so Text is not a reliable binding source.
    // No extra BLE requests or assumptions about the physical health of an actuator.
    private DateTimeOffset _lastServiceDashboardPaintAt = DateTimeOffset.MinValue;
    private DateTimeOffset? _serviceDashboardStationTemperatureAt;
    // Partial BMS frames must not make values from earlier detailed frames look fresh.
    private readonly Dictionary<string, DateTimeOffset> _dashboardBmsFieldRx =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTimeOffset> _dashboardWheelFieldRx =
        new(StringComparer.OrdinalIgnoreCase);
    private void CaptureDashboardWheelFields(IReadOnlyDictionary<string, double> values, DateTimeOffset time)
    {
        foreach (var prefix in new[] { "lf", "rf", "lb", "rb" })
            foreach (var suffix in new[] { "WMSpe", "WMCur", "WMTemp" })
            {
                var key = prefix + suffix;
                if (values.TryGetValue(key, out var measurement) && double.IsFinite(measurement))
                    _dashboardWheelFieldRx[key] = time;
            }
    }
    private DateTimeOffset? DashboardWheelFieldAt(string key) =>
        _dashboardWheelFieldRx.TryGetValue(key, out var at) ? at : null;
    private readonly Dictionary<string, DateTimeOffset> _dashboardCutterFieldRx =
        new(StringComparer.OrdinalIgnoreCase);
    private void CaptureDashboardCutterFields(IReadOnlyDictionary<string, double> values, DateTimeOffset time)
    {
        foreach (var prefix in new[] { "l", "r" })
            foreach (var suffix in new[] { "KMSpe", "KMCur", "KMTemp", "KMExtSpe", "KMExtCur", "KMExtTemp" })
            {
                var key = prefix + suffix;
                if (values.TryGetValue(key, out var sample) && double.IsFinite(sample))
                    _dashboardCutterFieldRx[key] = time;
            }
    }
    private DateTimeOffset? DashboardCutterFieldAt(string key) =>
        _dashboardCutterFieldRx.TryGetValue(key, out var time) ? time : null;

    private DateTimeOffset? DashboardBmsFieldAt(string key) =>
        _dashboardBmsFieldRx.TryGetValue(key, out var time) ? time : null;

    private void RefreshServiceDashboard(DateTimeOffset now)
    {
        var muted = (MediaBrush)FindResource("MutedBrush");
        DateTimeOffset? positioningAt = _lastPositioningUpdatedAt == DateTimeOffset.MinValue
            ? null : _lastPositioningUpdatedAt;

        void Mirror(System.Windows.Controls.TextBlock destination, System.Windows.Controls.TextBlock source,
            DateTimeOffset? lastRx, int ttlSeconds = 25)
        {
            var value = source.Text?.Trim() ?? string.Empty;
            // Partial sensor reports often contain a mix of valid fields and em dashes.
            // Do not discard the entire panel just because one field is missing.
            bool MissingLine(string line)
            {
                var item = line.Trim();
                return item.Length == 0 || item == "—" ||
                       item.StartsWith("— ", StringComparison.Ordinal) ||
                       item.StartsWith("NO DATA", StringComparison.OrdinalIgnoreCase) ||
                       item.Contains("НЕТ ДАННЫХ", StringComparison.OrdinalIgnoreCase) ||
                       item.Contains("Нет подключения", StringComparison.OrdinalIgnoreCase) ||
                       item.EndsWith(" —", StringComparison.Ordinal) ||
                       item.EndsWith("— V", StringComparison.Ordinal) ||
                       item.EndsWith("— A", StringComparison.Ordinal) ||
                       item.EndsWith("— W", StringComparison.Ordinal) ||
                       item.Equals("SOC —", StringComparison.OrdinalIgnoreCase);
            }
            var noValue = value.Split('\n').All(MissingLine);
            var stale = lastRx is { } rx && now - rx > TimeSpan.FromSeconds(ttlSeconds);
            var nextText = noValue || lastRx is null
                ? "NO DATA" : stale ? "STALE · " + value : value;
            var nextColor = noValue || stale || lastRx is null ? muted : source.Foreground;
            var nextTooltip = stale ? $"Последний RX {lastRx:HH:mm:ss} · данные устарели" : source.ToolTip;
            if (!string.Equals(destination.Text, nextText, StringComparison.Ordinal))
                destination.Text = nextText;
            if (!Equals(destination.Foreground, nextColor)) destination.Foreground = nextColor;
            if (!Equals(destination.ToolTip, nextTooltip)) destination.ToolTip = nextTooltip;
        }

        var bmsAt = _lastBmsTelemetryAt;
        var voltageAt = DashboardBmsFieldAt("voltage");
        var currentAt = DashboardBmsFieldAt("current");
        var socAt = DashboardBmsFieldAt("level");
        var powerAt = voltageAt is { } vRx && currentAt is { } cRx
            ? (DateTimeOffset?)(vRx < cRx ? vRx : cRx) : null;
        Mirror(DashboardMonitorVoltageValueText, MonitorVoltageValueText, voltageAt);
        Mirror(DashboardMonitorVoltageValueText2, MonitorVoltageValueText, voltageAt);
        Mirror(DashboardMonitorCurrentValueText, MonitorCurrentValueText, currentAt);
        Mirror(DashboardMonitorCurrentValueText2, MonitorCurrentValueText, currentAt);
        Mirror(DashboardMonitorPowerValueText, MonitorPowerValueText, powerAt);
        Mirror(DashboardMonitorPowerValueText2, MonitorPowerValueText, powerAt);
        Mirror(DashboardMonitorSocValueText, MonitorSocValueText, socAt);
        Mirror(DashboardMonitorSocValueText2, MonitorSocValueText, socAt);
        var currentLevel = 0d;
        var levelAvailable = socAt is { } levelAt && now - levelAt <= TimeSpan.FromSeconds(25) &&
                             _latestBmsValues.TryGetValue("level", out currentLevel) &&
                             currentLevel is >= 0 and <= 100;
        DashboardBatteryBar.Value = levelAvailable ? currentLevel : 0;
        DashboardBatteryBar.Fill = (MediaBrush)FindResource(levelAvailable ? "AccentBrush" : "MutedBrush");
        DashboardBatteryBar.ToolTip = levelAvailable ? $"SOC {currentLevel:0.0}% · BMS RX {socAt:HH:mm:ss}" : "STALE / NO DATA";
        Mirror(DashboardMonitorSchemeBatteryTemperatureText, MonitorSchemeBatteryTemperatureText, _lastBatteryTemperatureAt, 30);
        Mirror(DashboardMonitorSchemeBatteryTemperatureText2, MonitorSchemeBatteryTemperatureText, _lastBatteryTemperatureAt, 30);
        Mirror(DashboardMonitorSchemeBatteryTemperatureText3, MonitorSchemeBatteryTemperatureText, _lastBatteryTemperatureAt, 30);
        Mirror(DashboardMonitorSchemeBqTemperatureText, MonitorSchemeBqTemperatureText, DashboardBmsFieldAt("bq_temperature"));
        Mirror(DashboardMonitorSchemeMosTemperatureText, MonitorSchemeMosTemperatureText, DashboardBmsFieldAt("mos_temperature"));
        Mirror(DashboardMonitorSchemeMosTemperatureText2, MonitorSchemeMosTemperatureText, DashboardBmsFieldAt("mos_temperature"));
        Mirror(DashboardMonitorSchemeStationTemperatureText, MonitorSchemeStationTemperatureText,
            _serviceDashboardStationTemperatureAt, 120);
        // The temperature bars represent confirmed numeric samples, not sensor health.
        void TemperatureMeter(TelemetryProgressBar bar, double? measured, bool fresh)
        {
            if (!fresh || measured is not { } temp || !double.IsFinite(temp))
            {
                bar.Value = 0;
                bar.ToolTip = fresh ? "NO DATA" : "STALE / NO DATA";
                bar.Fill = muted;
                return;
            }
            bar.Value = Math.Clamp(temp, 0, 60);
            bar.Fill = (MediaBrush)FindResource(temp >= 50 ? "ErrorBrush" : temp >= 30 ? "WarnBrush" : "AccentBrush");
            bar.ToolTip = $"{temp:0.0} °C · только измеренная температура";
        }
        var batteryFresh = _lastBatteryTemperatureAt is { } tempRx &&
                           now - tempRx <= TimeSpan.FromSeconds(30);
        TemperatureMeter(DashboardTempBatteryBar, _lastBatteryTemperature, batteryFresh);
        var bqAt = DashboardBmsFieldAt("bq_temperature");
        var mosAt = DashboardBmsFieldAt("mos_temperature");
        TemperatureMeter(DashboardTempBqBar, ResolveStoredTemperature(_latestBmsValues, "bq_temperature"),
            bqAt is { } bqRx && now - bqRx <= TimeSpan.FromSeconds(25));
        TemperatureMeter(DashboardTempMosBar, ResolveStoredTemperature(_latestBmsValues, "mos_temperature"),
            mosAt is { } mosRx && now - mosRx <= TimeSpan.FromSeconds(25));
        var stationFresh = _serviceDashboardStationTemperatureAt is { } stationRx &&
                           now - stationRx <= TimeSpan.FromSeconds(120);
        TemperatureMeter(DashboardTempStationBar, _lastStationTemperature, stationFresh);

        Mirror(DashboardMonitorPositionRtkText, MonitorPositionRtkText, positioningAt, 16);
        Mirror(DashboardMonitorPositionRtkText2, MonitorPositionRtkText, positioningAt, 16);
        Mirror(DashboardMonitorPositionVioText, MonitorPositionVioText, positioningAt, 16);
        Mirror(DashboardMonitorPositionVioText2, MonitorPositionVioText, positioningAt, 16);
        Mirror(DashboardMonitorSchemeRtkQualityText, MonitorSchemeRtkQualityText, positioningAt, 16);
        Mirror(DashboardMonitorSchemeRtkQualityText2, MonitorSchemeRtkQualityText, positioningAt, 16);
        Mirror(DashboardPositioningInsText, PositioningInsText, positioningAt, 16);
        Mirror(DashboardMonitorSchemeLidarText, MonitorSchemeLidarText, _lastLidarTelemetryAt, 16);
        if (!_robotProfile.Capabilities.Lidar)
            DashboardMonitorSchemeLidarText.Text = "N/A · модель без LiDAR";
        Mirror(DashboardMonitorSchemeNetworkText, MonitorSchemeNetworkText, now);
        Mirror(DashboardMonitorRobotStateText, MonitorRobotStateText, now);
        Mirror(DashboardMonitorRecordingStatusText, MonitorRecordingStatusText, now);

        // Source is the model-specific RX cache. Never substitute 0 for an absent speed
        // and never mistake a firmware phase-current report for mechanical motor validation.
        void Wheel(string prefix, System.Windows.Controls.TextBlock destination, System.Windows.Shapes.Ellipse rxDot)
        {
            rxDot.Fill = muted;
            rxDot.ToolTip = "NO DATA · Wheel RX отсутствует";
            var speedKey = prefix + "WMSpe";
            var currentKey = prefix + "WMCur";
            var temperatureKey = prefix + "WMTemp";
            var speedAt = DashboardWheelFieldAt(speedKey);
            var currentAt = DashboardWheelFieldAt(currentKey);
            var tempAt = DashboardWheelFieldAt(temperatureKey);
            var newestAt = new[] { speedAt, currentAt, tempAt }
                .Where(at => at is not null).Select(at => at!.Value)
                .DefaultIfEmpty(DateTimeOffset.MinValue).Max();
            if (newestAt == DateTimeOffset.MinValue)
            {
                destination.Text = "NO DATA";
                destination.Foreground = muted;
                return;
            }
            bool Fresh(DateTimeOffset? at) =>
                at is { } rx && now - rx <= TimeSpan.FromSeconds(12);
            var speedPresent = _latestWheelValues.TryGetValue(speedKey, out var rawSpeed) &&
                               double.IsFinite(rawSpeed);
            var currentPresent = _latestWheelValues.TryGetValue(currentKey, out var rawCurrent) &&
                                 double.IsFinite(rawCurrent);
            var temperature = TryTemperature(_latestWheelValues, temperatureKey);
            var speed = !speedPresent ? "NO DATA" :
                $"{(Fresh(speedAt) ? "" : "STALE ")}{SignedWheelSpeed(prefix):+0.0;-0.0;0.0} м/с";
            var phase = !currentPresent ? "N/A" :
                $"{(Fresh(currentAt) ? "" : "STALE ")}{rawCurrent:0.00} RAW";
            var thermal = temperature is null ? "NO DATA" :
                $"{(Fresh(tempAt) ? "" : "STALE ")}{temperature:0.0} °C";
            destination.Text = $"➤ {speed}\nϟ {phase}\n♨ {thermal}";
            var anyFresh = Fresh(speedAt) || Fresh(currentAt) || Fresh(tempAt);
            destination.Foreground = anyFresh ? (MediaBrush)FindResource("TextBrush") : muted;
            destination.ToolTip = anyFresh ? "Каждое поле имеет собственную метку RX; данные не означают PASS" :
                $"STALE · последнее поле Wheel RX {newestAt:HH:mm:ss}";
            rxDot.Fill = (MediaBrush)FindResource(anyFresh ? "AccentBrush" : "WarnBrush");
            rxDot.ToolTip = anyFresh ?
                $"LIVE RX · последнее измерение {newestAt:HH:mm:ss} · не является PASS" :
                $"STALE · последнее Wheel RX {newestAt:HH:mm:ss}";
        }

        Wheel("lf", DashboardMonitorSchemeWheelLfText, DashboardWheelLfRxDot);
        Wheel("rf", DashboardMonitorSchemeWheelRfText, DashboardWheelRfRxDot);
        Wheel("lb", DashboardMonitorSchemeWheelLrText, DashboardWheelLrRxDot);
        Wheel("rb", DashboardMonitorSchemeWheelRrText, DashboardWheelRrRxDot);
        // The robot silhouette and the adjacent wheel card show exactly the same RX state.
        DashboardRobotLfStatusDot.Fill = DashboardWheelLfRxDot.Fill;
        DashboardRobotRfStatusDot.Fill = DashboardWheelRfRxDot.Fill;
        DashboardRobotLrStatusDot.Fill = DashboardWheelLrRxDot.Fill;
        DashboardRobotRrStatusDot.Fill = DashboardWheelRrRxDot.Fill;
        DashboardRobotLfStatusDot.ToolTip = DashboardWheelLfRxDot.ToolTip;
        DashboardRobotRfStatusDot.ToolTip = DashboardWheelRfRxDot.ToolTip;
        DashboardRobotLrStatusDot.ToolTip = DashboardWheelLrRxDot.ToolTip;
        DashboardRobotRrStatusDot.ToolTip = DashboardWheelRrRxDot.ToolTip;

        // Cutter packets can contain only one side or only one metric. No synthetic
        // 0 RPM / 0 A / healthy state when a particular measurement is absent.
        void Cutter(string prefix, System.Windows.Controls.TextBlock rpmText,
            System.Windows.Controls.TextBlock currentText, System.Windows.Controls.TextBlock tempText)
        {
            var mainSpeed = DashboardCutterFieldAt(prefix + "KMSpe");
            var extSpeed = DashboardCutterFieldAt(prefix + "KMExtSpe");
            var rpmAt = mainSpeed is { } ms && extSpeed is { } es
                ? (DateTimeOffset?)(ms > es ? ms : es) : mainSpeed ?? extSpeed;
            DateTimeOffset? Newest(DateTimeOffset? a, DateTimeOffset? b) =>
                a is { } t1 && b is { } t2 ? (t1 > t2 ? t1 : t2) : a ?? b;
            var currentAt = Newest(DashboardCutterFieldAt(prefix + "KMCur"),
                                   DashboardCutterFieldAt(prefix + "KMExtCur"));
            var temperatureAt = Newest(DashboardCutterFieldAt(prefix + "KMTemp"),
                                       DashboardCutterFieldAt(prefix + "KMExtTemp"));
            bool Fresh(DateTimeOffset? at) => at is { } rx && now - rx <= TimeSpan.FromSeconds(12);
            void Set(System.Windows.Controls.TextBlock text, string content, DateTimeOffset? at,
                string missingLabel = "NO DATA")
            {
                bool known = at is not null && !string.IsNullOrEmpty(content);
                bool fresh = Fresh(at);
                text.Text = !known ? missingLabel : fresh ? content : "STALE · " + content;
                text.Foreground = fresh ? (MediaBrush)FindResource("TextBrush") : muted;
                text.ToolTip = !known ? "НЕТ ДАННЫХ" :
                    $"Последний прямой RX {at:HH:mm:ss} · это не тест исправности";
            }
            var mainSpeedKey = prefix + "KMSpe";
            var extendedSpeedKey = prefix + "KMExtSpe";
            var useExtendedSpeed = extSpeed is { } extRx &&
                (mainSpeed is not { } mainRx || extRx > mainRx);
            var speedKey = useExtendedSpeed ? extendedSpeedKey : mainSpeedKey;
            var selectedSpeedAt = useExtendedSpeed ? extSpeed : mainSpeed;
            var rpm = _latestCuttingValues.TryGetValue(speedKey, out var rpmValue) &&
                      double.IsFinite(rpmValue) ? (double?)rpmValue : null;
            Set(rpmText, rpm is { } sr ? $"↻ {sr:+0;-0;0} rpm" : "", selectedSpeedAt);
            var currentKey = prefix + "KMCur";
            var extCurrentKey = prefix + "KMExtCur";
            var preferExtendedCurrent = DashboardCutterFieldAt(extCurrentKey) is { } recentExt &&
                (DashboardCutterFieldAt(currentKey) is not { } mainAt || recentExt > mainAt);
            var selectedCurrentKey = preferExtendedCurrent ? extCurrentKey : currentKey;
            var hasDirectCurrent = _latestCuttingValues.TryGetValue(selectedCurrentKey, out var amperes) &&
                                   double.IsFinite(amperes);
            Set(currentText, hasDirectCurrent ? $"ϟ {amperes:0.00} A RAW" : "", currentAt);
            var preferExtendedTemperature = DashboardCutterFieldAt(prefix + "KMExtTemp") is { } extTempAt &&
                (DashboardCutterFieldAt(prefix + "KMTemp") is not { } mainTempAt || extTempAt > mainTempAt);
            var temperatureKey = prefix + (preferExtendedTemperature ? "KMExtTemp" : "KMTemp");
            var temp = TryTemperature(_latestCuttingValues, temperatureKey);
            Set(tempText, temp is { } degrees ? $"♨ {degrees:0.0} °C" : "",
                temperatureAt, "♨ NO RX");
        }
        Cutter("l", DashboardMonitorSchemeLeftBladeText,
            DashboardMonitorSchemeLeftBladeCurrentText, DashboardMonitorSchemeLeftBladeTemperatureText);
        Cutter("r", DashboardMonitorSchemeRightBladeText,
            DashboardMonitorSchemeRightBladeCurrentText, DashboardMonitorSchemeRightBladeTemperatureText);
        Mirror(DashboardMonitorSchemeLiftText, MonitorSchemeLiftText, _lastLiftAt, 12);

        // Gauges are now driven by the same fresh numeric RX as their card labels.
        // A fresh temperature packet must not revive an old speed animation.
        void GaugeValue(TelemetryGauge gauge, double? speed, DateTimeOffset? at, double fullScale,
            double runningThreshold)
        {
            var fresh = at is { } rx && now - rx <= TimeSpan.FromSeconds(12);
            var valid = fresh && speed is { } actual && double.IsFinite(actual);
            var measured = valid ? speed!.Value : 0d;
            gauge.Value = valid ? Math.Abs(measured) : double.NaN;
            gauge.SecondaryValue = valid ? Math.Clamp(Math.Abs(measured) / fullScale * 100, 0, 100)
                                          : double.NaN;
            gauge.Direction = valid ? (measured < 0 ? -1 : 1) : 1;
            gauge.IsActive = valid && Math.Abs(measured) >= runningThreshold;
        }
        void WheelGauge(TelemetryGauge gauge, string prefix)
        {
            var key = prefix + "WMSpe";
            var speed = _latestWheelValues.TryGetValue(key, out var value) && double.IsFinite(value)
                ? (double?)SignedWheelSpeed(prefix) : null;
            GaugeValue(gauge, speed, DashboardWheelFieldAt(key), 1.2, 0.01);
        }
        WheelGauge(DashboardWheel1Gauge, "lf");
        WheelGauge(DashboardWheel2Gauge, "rf");
        WheelGauge(DashboardWheel3Gauge, "lb");
        WheelGauge(DashboardWheel4Gauge, "rb");

        void CutterGauge(TelemetryGauge gauge, string prefix)
        {
            var mainAt = DashboardCutterFieldAt(prefix + "KMSpe");
            var extAt = DashboardCutterFieldAt(prefix + "KMExtSpe");
            var useExtended = extAt is { } ext &&
                (mainAt is not { } main || ext > main);
            var key = prefix + (useExtended ? "KMExtSpe" : "KMSpe");
            var rpmAt = useExtended ? extAt : mainAt;
            var rpm = _latestCuttingValues.TryGetValue(key, out var speed) &&
                      double.IsFinite(speed) ? (double?)speed : null;
            GaugeValue(gauge, rpm, rpmAt, 3000, 100);
        }
        CutterGauge(DashboardCutter1Gauge, "l");
        CutterGauge(DashboardCutter2Gauge, "r");

        // Native WPF visual polish: animated halos only while the matching
        // per-field RPM or wheel-speed value is fresh AND physically nonzero.
        // RX activity is not an OEM self-test PASS, and stale frames never pulse.
        void MotionHalo(System.Windows.Shapes.Ellipse halo, bool running)
        {
            if (halo.Tag is bool wasRunning && wasRunning == running) return;
            halo.Tag = running;
            halo.BeginAnimation(UIElement.OpacityProperty, null);
            if (!running)
            {
                halo.Opacity = 0;
                halo.ToolTip = "НЕТ ДВИЖЕНИЯ / STALE / NO DATA · не является PASS";
                return;
            }

            halo.ToolTip = "ДВИЖЕНИЕ ПО СВЕЖЕМУ RX · не является PASS";
            halo.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation
            {
                From = 0.28,
                To = 0.84,
                Duration = TimeSpan.FromMilliseconds(950),
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever
            });
        }
        MotionHalo(DashboardWheelLfMotionHalo, DashboardWheel1Gauge.IsActive);
        MotionHalo(DashboardWheelRfMotionHalo, DashboardWheel2Gauge.IsActive);
        MotionHalo(DashboardWheelLrMotionHalo, DashboardWheel3Gauge.IsActive);
        MotionHalo(DashboardWheelRrMotionHalo, DashboardWheel4Gauge.IsActive);
        MotionHalo(DashboardCutterLeftMotionHalo, DashboardCutter1Gauge.IsActive);
        MotionHalo(DashboardCutterRightMotionHalo, DashboardCutter2Gauge.IsActive);
        RefreshConceptMotion(now); // native tyre-flow and deck-RX visual, no robot commands
        RefreshNodeCentricTelemetry(now);
        if (DashboardNodeInspectorPopup.IsOpen)
            RefreshDashboardNodeInspector(now); // inspect only the selected node; no polling

        bool WheelAnyFresh(string prefix) =>
            new[] { "WMSpe", "WMCur", "WMTemp" }.Any(suffix =>
                DashboardWheelFieldAt(prefix + suffix) is { } rx &&
                now - rx <= TimeSpan.FromSeconds(12));
        bool CutterAnyFresh(string prefix) =>
            new[] { "KMSpe", "KMCur", "KMTemp", "KMExtSpe", "KMExtCur", "KMExtTemp" }.Any(suffix =>
                DashboardCutterFieldAt(prefix + suffix) is { } rx &&
                now - rx <= TimeSpan.FromSeconds(12));
        var freshWheels = new[] { "lf", "rf", "lb", "rb" }.Count(WheelAnyFresh);
        var freshCutters = new[] { "l", "r" }.Count(CutterAnyFresh);
        DashboardDriveSummaryText.Text = freshWheels == 0 && freshCutters == 0
            ? "NO DATA" : $"Колёса {freshWheels}/4 RX\nНожи {freshCutters}/2 RX";
        DashboardDriveSummaryText.Foreground = freshWheels == 0 && freshCutters == 0
            ? muted : (MediaBrush)FindResource("AccentBrush");

        // Count only reported active alerts. RX counts and no errors do not imply PASS.
        var anyRecentRx = (bmsAt is { } bt && now - bt <= TimeSpan.FromSeconds(25)) ||
                          freshWheels > 0 || freshCutters > 0 ||
                          (_lastLiftAt is { } liftRx && now - liftRx <= TimeSpan.FromSeconds(12)) ||
                          (positioningAt is { } pt && now - pt <= TimeSpan.FromSeconds(16));
        var hasAlertEvidence = _activeErrorCount > 0 || anyRecentRx;
        DashboardMonitorHealthText.Text = hasAlertEvidence ? $"Активные проблемы: {_activeErrorCount}" : "NO DATA";
        DashboardMonitorHealthText.Foreground = !hasAlertEvidence ? muted :
            (MediaBrush)FindResource(_activeErrorCount > 0 ? "WarnBrush" : "TextBrush");
        // Header chip is evidence-driven, unlike a decorative permanent LIVE label.
        bool Recent(DateTimeOffset? at, int seconds) =>
            at is { } rx && now - rx <= TimeSpan.FromSeconds(seconds);
        var liveRx = Recent(bmsAt, 25) || freshWheels > 0 || freshCutters > 0 ||
                     Recent(_lastLiftAt, 12) || Recent(positioningAt, 16) ||
                     Recent(_lastLidarTelemetryAt, 16);
        var everRx = bmsAt is not null || _dashboardWheelFieldRx.Count > 0 ||
                     _dashboardCutterFieldRx.Count > 0 || _lastLiftAt is not null ||
                     positioningAt is not null || _lastLidarTelemetryAt is not null;
        var nextStatus = liveRx ? "● LIVE RX · статус телеметрии, не PASS" :
                         everRx ? "● STALE · ожидаем новый RX" : "○ NO DATA · ожидаем RX";
        var nextBrush = (MediaBrush)FindResource(liveRx ? "AccentBrush" : everRx ? "WarnBrush" : "MutedBrush");
        if (DashboardLiveLinkText.Text != nextStatus) DashboardLiveLinkText.Text = nextStatus;
        if (!Equals(DashboardLiveLinkText.Foreground, nextBrush))
            DashboardLiveLinkText.Foreground = nextBrush;
    }

    private void Touch(DateTimeOffset? time = null)
    {
        LastUpdateText.Text = $"Обновлено {(time ?? DateTimeOffset.Now).ToLocalTime():HH:mm:ss}";
        var now = DateTimeOffset.Now;
        if (now - _lastServiceDashboardPaintAt < TimeSpan.FromMilliseconds(200)) return;
        _lastServiceDashboardPaintAt = now;
        if (_lastBmsTelemetryAt is null || now - _lastBmsTelemetryAt.Value > TimeSpan.FromSeconds(25))
        {
            DashboardBatteryBar.Value = 0;
            DashboardBatteryBar.ToolTip = "STALE / NO DATA";
        }
        RefreshServiceDashboard(now);
    }

    public void ConfigureWorkspace(string bindIp, string logFolder, object packetSource)
    {
        BindIpBox.Text = bindIp;
        LogFolderBox.Text = logFolder;
        PacketGrid.ItemsSource = packetSource as System.Collections.IEnumerable;
    }

    public void SetCapturePath(string? path)
    {
        _capturePath = path;
        CapturePathText.Text = string.IsNullOrWhiteSpace(path) ? "Захват ещё не начат." : path;
    }

    public void SetRobotName(string? robotName)
    {
        if (!string.IsNullOrWhiteSpace(robotName)) _robotName = robotName.Trim();
        ConnectedRobotText.Text = _robotName;
        // Pre-fill only while the operator has not supplied a different lookup name.
        // Server history must remain usable even without an active BLE connection.
        if (TestingCloudDeviceNameBox is not null &&
            string.IsNullOrWhiteSpace(TestingCloudDeviceNameBox.Text) &&
            _robotName.Contains('-', StringComparison.Ordinal))
            TestingCloudDeviceNameBox.Text = _robotName;
        LoadWarranty();
    }

    public void SetRobotIdentity(RobotIdentity identity, RobotProfile profile)
    {
        // Hardware and product metadata are re-announced in every firmware snapshot.
        // Full reinitialization re-reads sessions/warranty from disk and rebuilds chart,
        // lift gauge and large catalog bindings on WPF, which blocks scrolling.
        // Identity/setup work is only necessary when an actual robot/profile changes.
        if (string.Equals(_robotIdentity.StableKey, identity.StableKey, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(_robotIdentity.RobotName, identity.RobotName, StringComparison.Ordinal) &&
            string.Equals(_robotIdentity.ProductName, identity.ProductName, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(_robotProfile.HardwareCode, profile.HardwareCode, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(_robotProfile.ProductName, profile.ProductName, StringComparison.OrdinalIgnoreCase))
            return;

        if (!string.Equals(_robotIdentity.StableKey, identity.StableKey, StringComparison.OrdinalIgnoreCase))
        {
            _lidarFactoryPpsPassed = _lidarFactorySleepPassed = null;
            LidarFactoryPpsResultText.Text = LidarFactorySleepResultText.Text = "NO DATA · ещё не запускался";
            RefreshLidarFactorySummary();
            ResetNodeCentricHistory();
            ResetRtkStability();
            _liveChargingSamples.Clear();
            _chargingHasStarted = false;
            _chargingWasActive = false;
            _chargingCandidateStartedAt = null;
            _chargingCandidateSamples = 0;
            _activeChargingOperationKey = null;
            _activeChargingOperationStartedAt = null;
            _chargingOperationSequence = 0;
            CompleteChargingSessionButton.IsEnabled = false;
            ChargingActivityIndicator.Fill = new SolidColorBrush(MediaColor.FromRgb(83, 100, 122));
            ChargingLiveStatusText.Text = "Сеанс не запущен. Ожидание устойчивого положительного тока BMS.";
            RenderChargingSamples([]);
        }
        _robotIdentity = identity;
        _robotProfile = profile;
        ElectronicsUltrasonicCard.Visibility = profile.IsLuba3 ? Visibility.Collapsed : Visibility.Visible;
        ElectronicsSensorCards.Columns = profile.IsLuba3 ? 3 : 4;
        if (profile.IsLuba3)
        {
            UltrasonicAutoPollCheckBox.IsChecked = false;
            ElectronicsUltrasonicAutoPollCheckBox.IsChecked = false;
        }
        ApplyElectronicsModelEligibility();
        RefreshConnectCheckingDetails();
        RefreshMamoSuiteCatalog();
        _liveLoraClientNumber = null;
        _liveLoraSource = null;
        PositioningLoraText.Text = "НОМЕР НЕ ПОЛУЧЕН";
        SetSignalDot(PositioningLoraDot, "MutedBrush");
        MonitorLoraText.Text = "НОМЕР НЕ ПОЛУЧЕН";
        SetSignalDot(MonitorLoraDot, "MutedBrush");
        var lidarVisibility = profile.Capabilities.Lidar ? Visibility.Visible : Visibility.Collapsed;
        LidarFactoryCheckExpander.Visibility = profile.Capabilities.Lidar &&
            MamoSuite210Catalog.Find("lidar442_pps")?.AppliesTo(profile) == true
            ? Visibility.Visible : Visibility.Collapsed;
        PositioningLidarCard.Visibility = lidarVisibility;
        PositioningLidarChartGroup.Visibility = lidarVisibility;
        MonitorSchemeLidarBorder.Visibility = lidarVisibility;
        ClientLoraNumberBox.Text = _positioningSettings.LastClientLoraByRobot.TryGetValue(
            identity.StableKey, out var rememberedLora) ? rememberedLora : string.Empty;
        SetRobotName(identity.RobotName);
        ConfigureProductModel(identity.ProductName, profile.LiftMinimumMillimeters,
            profile.LiftMaximumMillimeters);
        SetDischargeSessions(_diagnosticRuns.Load("Discharge", identity.StableKey, identity.RobotName));
        ChargingHistoryExpander.Header =
            $"История зарядных сессий · {identity.RobotName} · {identity.ProductName}";
    }

    public void ConfigureProductModel(string? productModelName, int liftMinimum, int liftMaximum)
    {
        // Every supported LUBA lift mechanism is operated in the service range
        // 25–70 mm. Do not let a repeatedly reported/guessed profile reset the
        // operator's selected value back to the upper limit.
        _liftMinimum = 25;
        _liftMaximum = 70;
        var selected = _liftRangeInitialized ? LiftHeightSlider.Value : _liftMaximum;
        _liftRangeInitialized = true;
        _suppressLiftSliderCommand = true;
        try
        {
            LiftHeightSlider.Minimum = _liftMinimum;
            LiftHeightSlider.Maximum = _liftMaximum;
            LiftHeightSlider.Value = Math.Clamp(selected, _liftMinimum, _liftMaximum);
        }
        finally
        {
            _suppressLiftSliderCommand = false;
        }
        LiftHeightChart.FixedMinimum = _liftMinimum;
        LiftHeightChart.FixedMaximum = _liftMaximum;
        LiftPositionGauge.Minimum = _liftMinimum;
        LiftPositionGauge.Maximum = _liftMaximum;
        UpdateLiftRulerVisual(LiftHeightSlider.Value, _lastLiftHeight);
        ComplexLiftMinimumBox.Text = _liftMinimum.ToString(CultureInfo.InvariantCulture);
        ComplexLiftMaximumBox.Text = _liftMaximum.ToString(CultureInfo.InvariantCulture);
        DischargeIncludeLiftCheckBox.Content =
            $"Подъём {_liftMaximum} → {_liftMinimum} мм по положению";
        ConnectedRobotText.ToolTip = string.IsNullOrWhiteSpace(productModelName)
            ? "Модель не определена; используется стандартный профиль LUBA."
            : $"Профиль: {productModelName} · подъём {_liftMinimum}–{_liftMaximum} мм";
    }

    /// <summary>
    /// Clears only volatile telemetry that belongs to the disconnected robot. Completed
    /// test records and JSON logs stay on disk and are loaded again for the matching robot.
    /// </summary>
    public void ResetLiveTelemetry()
    {
        ResetRtkStability();
        _lastFirmwareModuleFingerprint = null;
        Luba3FirmwareModulesGrid.ItemsSource = null;
        Luba3FirmwareInfoText.Text = "NO DATA · ожидается отчёт firmware робота";
        _liftCommandDebounce?.Cancel();
        ResetMamoSuiteConnectivityRows();
        _liveChargingSamples.Clear();
        _dischargeSamples.Clear();
        _dischargeEvents.Clear();
        _monitorAlertKeys.Clear();
        _latestBmsValues.Clear();
        _dashboardBmsFieldRx.Clear();
        _latestBmsRawValues.Clear();
        _detailedBmsFieldKeys.Clear();
        _lastPdt53ReceivedAt = null;
        _lastBumperProbeAt = null;
        _electronicsFastProbeTimer.Stop();
        _electronicsFastProbeCancellation?.Cancel();
        _rainAutoPollTimer.Stop();
        _rainAutoPollCancellation?.Cancel();
        _buttonsAutoPollTimer.Stop();
        _buttonsAutoPollCancellation?.Cancel();
        _electronicsFastProbeBusy = false;
        UltrasonicAutoPollCheckBox.IsChecked = false;
        FrontBumperAutoPollCheckBox.IsChecked = false;
        RainAutoPollCheckBox.IsChecked = false;
        ElectronicsButtonsAutoPollCheckBox.IsChecked = false;
        UltrasonicFrontLeftText.Text = UltrasonicFrontRightText.Text =
            UltrasonicLeftText.Text = UltrasonicRightText.Text = "—";
        UltrasonicSensorsStatusText.Text = "NO DATA · ожидается ответ";
        FrontBumperRawText.Text = "—";
        _lastUltrasonicIllustrationRaw = null;
        _lastBumperLeftRaw = _lastBumperRightRaw = null;
        _lastRainIllustrationRaw = null;
        _rainPreviousValue = null;
        BumperLeftValueText.Text = BumperCenterValueText.Text = BumperRightValueText.Text = "—";
        RainDropBodyVisual.Opacity = 0.25;
        RainVisualStatusText.Text = "NO DATA · ждём ответ датчика";
        RainSensorValueText.Text = "—";
        RainSensorChangeText.Text = "Изменение: —";
        ButtonsVisualStatusText.Text = "NO DATA · включите автоопрос";
        foreach (var label in new[] { ElectronicsStopKey, ElectronicsHomeKey, ElectronicsUnlockKey,
                     ElectronicsStartKey, ElectronicsSafetyKey })
            label.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(157, 185, 207));
        foreach (var shape in new System.Windows.UIElement[]
        {
            UltrasonicBeamLeft, UltrasonicBeamMiddle, UltrasonicBeamFrontRight, UltrasonicBeamRight,
            BumperLeftVisual, BumperCenterVisual, BumperRightVisual,
            RainSensorVisual, StopButtonVisual, HomeButtonVisual,
            UnlockButtonVisual, StartButtonVisual
        })
        {
            shape.BeginAnimation(System.Windows.UIElement.OpacityProperty, null);
            shape.Opacity = 0.2;
        }
        FrontBumperStatusText.Text = "NO DATA · нажмите «Повторить опрос» или включите автоопрос";
        FirmwareBmsGroupedGrid.ItemsSource = null;
        FirmwareBmsSourceText.Text = "PDT_INFO 53: NO DATA";
        ElectronicsDriverBoardText.Text = "DriverBoard: NO DATA";
        ElectronicsPdtInfoText.Text = "Network / IMU / Camera: NO DATA";
        ElectronicsMotorPdt50Text.Text = "PDT_INFO 50: NO DATA; comparison with PDT 130/24 is required.";
        BatterySourceText.Text = "NO DATA · подключите робота";
        BatteryStatusRawText.Text = BatteryProtectionRawText.Text = "";
        SetBatteryWearReadout(BatterySohText, null, null, null);
        BatteryOverviewText.Text = "Нет актуальных данных";
        BatteryCellsText.Text = "Нет актуальных данных";
        BatteryProtectionText.Text = "Нет актуальных данных";
        BatteryCapacityText.Text = "Нет актуальных данных";
        _latestBmsProfile = BmsFirmwareProfileCatalog.Unknown;
        MarkLivePowerTelemetryStale();
        _latestWheelRawValues.Clear();
        _dashboardWheelFieldRx.Clear();
        _latestWheelValues.Clear();
        _latestCuttingValues.Clear();
        _dashboardCutterFieldRx.Clear();
        _latestLiftValues.Clear();
        _latestFirmwareChargerValues.Clear();
        _latestFirmwareStationValues.Clear();
        DashboardPowerChart.Clear();
        DashboardBatteryBar.Value = 0;
        DashboardBatteryBar.ToolTip = "NO DATA";
        foreach (var temperatureBar in new[] { DashboardTempBatteryBar, DashboardTempBqBar, DashboardTempMosBar, DashboardTempStationBar })
        {
            temperatureBar.Value = 0;
            temperatureBar.ToolTip = "NO DATA";
        }
        DashboardRecentEventsList.Items.Clear();
        DashboardRecentEventsList.Items.Add("Ожидание подтверждённых событий");
        _serviceDashboardStationTemperatureAt = null;
        _lastServiceDashboardPaintAt = DateTimeOffset.MinValue;
        _estimatedWheelCurrents.Clear();
        _wheelSpeeds.Clear();
        _chargingWasActive = false;
        _chargingHasStarted = false;
        _chargingCandidateStartedAt = null;
        _chargingCandidateSamples = 0;
        _activeChargingOperationKey = null;
        _activeChargingOperationStartedAt = null;
        _chargingOperationSequence = 0;
        _monitorRecording = false;
        _monitorStartedAt = null;
        _dischargeLimitTimer.Stop();
        _dischargeLimitClock.Stop();
        _dischargeRecording = false;
        _dischargeStartedAt = null;
        RestoreDischargeTimeInput();
        UpdateDischargeLimitInputs();
        _activeDischargeOptions = null;
        _cuttersRunning = false;
        _cutterStarts = 0;
        _cutterStartedAt = null;
        _lastCutterSampleAt = null;
        _lastWheelTelemetryAt = null;
        _lastWheelExtendedTelemetryAt = null;
        _lastCutterExtendedTelemetryAt = null;
        _lastNativeMotorSelfCheckAt = null;
        _lastStationIrProbeAt = null;
        _lastWheelNodeSamples.Clear();
        _lastCutterNodeSamples.Clear();
        _lastWheelActiveValidation = null;
        _nativeWheelSelfCheckFault = false;
        _nativeCutterSelfCheckFault = false;
        _lastBmsTelemetryAt = null;
        _stressPowerPair = null;
        _cutterRunSeconds = 0;
        _leftStartPeak = _rightStartPeak = 0;
        _lastSpinUpSeconds = null;
        _cuttingControlRunning = false;
        _wheelControlRunning = false;
        _wheelCommandDirection = "Остановлены";
        _leftCutterRpm = _rightCutterRpm = 0;
        _leftCutterSignedRpm = _rightCutterSignedRpm = 0;
        _lastRawLeftCutterRpm = _lastRawRightCutterRpm = 0;
        _leftCutterDirectCurrent = _rightCutterDirectCurrent = 0;
        _calculatedLeftCutterCurrent = _calculatedRightCutterCurrent = null;
        _estimatedWheelCurrent = _estimatedLeftCutterCurrent = _estimatedRightCutterCurrent = _estimatedLiftCurrent = 0;
        _lastLiftHeight = null;
        _lastLiftAt = null;
        _lastStressLiftCurrentAt = null;
        _liftMovementStartedAt = null;
        _liftDirection = "Остановлен";
        _lastLiftTravelSeconds = null;
        _directLiftCurrentAlwaysZero = true;
        _lastLiftCommandTarget = null;
        _lastLiftCommandAt = null;
        _lastBatteryTemperature = null;
        _lastBatteryTemperatureAt = null;
        _lastStationTemperature = null;
        _lastLidarTemperature = null;
        _lastCpuTemperature = null;
        _lastImuTemperature = null;
        _lastRobotSystemStatus = null;
        _lastChargeState = null;
        _lastSignedBmsCurrent = null;
        _lastAgcL1 = _lastAgcL2 = _lastAgcL5 = null;
        _lastAgcUpdatedAt = null;
        _lastMonitorBluetoothRssi = _lastMonitorWifiRssi = _lastMonitorCellularRssi = null;
        _lastPositioningSnapshot = null;
        _lastPositioningUpdatedAt = DateTimeOffset.MinValue;
        SetAgcBar(AgcL1Bar, null, 70);
        SetAgcBar(AgcL2Bar, null, 80);
        SetAgcBar(AgcL5Bar, null, 70);
        SetAgcBar(MonitorSchemeAgcL1Bar, null, 70);
        SetAgcBar(MonitorSchemeAgcL2Bar, null, 80);
        SetAgcBar(MonitorSchemeAgcL5Bar, null, 70);
        SetAgcValueLabel(MonitorSchemeAgcL1Value, "L1", null, 70);
        SetAgcValueLabel(MonitorSchemeAgcL2Value, "L2", null, 80);
        SetAgcValueLabel(MonitorSchemeAgcL5Value, "L5", null, 70);
        AgcL1ValueText.Text = "—";
        AgcL2ValueText.Text = "—";
        AgcL5ValueText.Text = "—";
        AgcLastUpdateText.Text = "Последнее успешное обновление: —";
        _activeRobotStateKey = null;
        _activeRobotStateLabel = null;
        _activeRobotStateStartedAt = null;

        // Content is hosted by MainWindow, therefore it is no longer a visual child of
        // this hidden donor window. Enumerate generated x:Name fields so disconnect always
        // clears every chart and gauge regardless of the current visual parent.
        foreach (var chart in NamedControls<RealtimeChart>())
            chart.Clear();
        foreach (var gauge in NamedControls<TelemetryGauge>())
        {
            gauge.Value = double.NaN;
            gauge.SecondaryValue = double.NaN;
            gauge.IsActive = false;
            gauge.Direction = 0;
            gauge.DisplayText = "—";
        }
        foreach (var animated in _activeVisualAnimations.ToArray())
        {
            if (animated is RotateTransform rotation)
            {
                rotation.BeginAnimation(RotateTransform.AngleProperty, null);
                rotation.Angle = 0;
            }
            if (animated is System.Windows.Shapes.Shape shape)
            {
                shape.BeginAnimation(System.Windows.Shapes.Shape.StrokeDashOffsetProperty, null);
                shape.StrokeDashOffset = 0;
            }
            if (animated is FrameworkElement element)
            {
                element.BeginAnimation(OpacityProperty, null);
                element.Opacity = 1;
            }
        }
        _activeVisualAnimations.Clear();

        UpdateChargingCards([], false);
        UpdateDischargeCards([]);
        ClientLoraNumberBox.Text = string.Empty;
        _liveLoraClientNumber = null;
        _liveLoraSource = null;
        _lastMonitorBluetoothRssi = null;
        _lastMonitorWifiRssi = null;
        _lastMonitorCellularRssi = null;

        MonitorAlertList.Items.Clear();
        MonitorRobotStateText.Text = "Нет подключения";
        MonitorRobotStateText.Foreground = (MediaBrush)FindResource("MutedBrush");
        MonitorRobotStateBorder.BorderBrush = (MediaBrush)FindResource("MutedBrush");
        BatterySummaryText.Text = "Нет подключения";
        SetTemperatureReadout(MonitorBatteryTemperatureText, "Батарея", null);
        SetTemperatureReadout(MonitorBqTemperatureText, "BQ", null);
        SetTemperatureReadout(MonitorMosTemperatureText, "MOS", null);
        SetTemperatureReadout(StationTemperatureNodeText, "Станция", null);
        MonitorSchemeBatteryText.Text = "ϟ — V\n↔ — A\n▰ SOC —";
        SetTemperatureReadout(MonitorSchemeBatteryTemperatureText, "Батарея", null);
        SetTemperatureReadout(MonitorSchemeBqTemperatureText, "BQ", null);
        SetTemperatureReadout(MonitorSchemeMosTemperatureText, "MOS", null);
        SetTemperatureReadout(MonitorSchemeStationTemperatureText, "Станция", null);
        MonitorSchemeLiftText.Text = "— мм";
        MonitorSchemeLiftText.Foreground = (MediaBrush)FindResource("MutedBrush");
        MonitorSchemeLiftGauge.Value = double.NaN;
        MonitorSchemeLiftGauge.IsActive = false;
        MonitorSchemeNetworkText.Text = "BLE —\nWi‑Fi —\n4G —\nLoRa —";
        MonitorSchemeLeftBladeText.Text = "↻ L · — rpm";
        MonitorSchemeRightBladeText.Text = "↻ R · — rpm";
        MonitorSchemeLeftBladeCurrentText.Text = MonitorSchemeRightBladeCurrentText.Text = "ϟ — A";
        MonitorSchemeLeftBladeTemperatureText.Text = MonitorSchemeRightBladeTemperatureText.Text = "♨ — °C";
        MonitorSchemeWheelLfText.Text = MonitorSchemeWheelRfText.Text =
            MonitorSchemeWheelLrText.Text = MonitorSchemeWheelRrText.Text = "➤ — м/с\nϟ — A\n♨ — °C";
        foreach (var target in new[]
                 {
                     MonitorWheelRfSpeedText, MonitorWheelRfCurrentText, MonitorWheelRfTemperatureText,
                     MonitorWheelLfSpeedText, MonitorWheelLfCurrentText, MonitorWheelLfTemperatureText,
                     MonitorWheelRrSpeedText, MonitorWheelRrCurrentText, MonitorWheelRrTemperatureText,
                     MonitorWheelLrSpeedText, MonitorWheelLrCurrentText, MonitorWheelLrTemperatureText,
                     MonitorCutterLeftSpeedText, MonitorCutterLeftCurrentText, MonitorCutterLeftTemperatureText,
                     MonitorCutterRightSpeedText, MonitorCutterRightCurrentText, MonitorCutterRightTemperatureText
                 })
        {
            target.Text = "—";
            target.Foreground = (MediaBrush)FindResource("TextBrush");
        }
        MonitorSchemePositionText.Text = "⌖ RTK —\n◉ VIO —\n△ Fusion —";
        MonitorSchemeRtkQualityText.Text = "GNSS НЕТ ДАННЫХ · RTK НЕТ ДАННЫХ";
        MonitorSchemeRtkQualityText.Foreground = (MediaBrush)FindResource("MutedBrush");
        MonitorSchemeSatellitesText.Text = "R —  BL1 —  BL2 —  CL1 —  CL2 —";
        MonitorSchemeAgcText.Text = "AGCL1 —  AGCL2 —  AGCL5 —";
        MonitorPositionRtkText.Text = MonitorPositionVioText.Text = MonitorPositionInsText.Text = "—";
        PositioningRtkQualityText.Text = "GNSS НЕТ ДАННЫХ · RTK НЕТ ДАННЫХ";
        PositioningRtkQualityText.Foreground = (MediaBrush)FindResource("MutedBrush");
        MonitorPositionSatellitesText.Text = "R —  BL1 —  BL2 —  CL1 —  CL2 —";
        MonitorPositionAgcText.Text = "AGC L1 —  L2 —  L5 —";
        FirmwareRtkProbeText.Text = "Firmware подтверждает RTK PDT 10 и Rover AGC 60. Ожидание probe.";
        FirmwareBmsDetailsText.Text = "Profile —\nSOC — · SOH — · Cycles — · DesignCap — · ChemID —\nCells —\nAFE V/I — · CFET/DFET — · Protection —";
        FirmwareRainText.Text = "RAIN 47 · ADC — · Voltage —";
        FirmwareTiltText.Text = "TILT 48 · Tilt — · Pitch — · Roll —";
        FirmwareStationIrText.Text = "STATION IR 62 · IR1 — · IR2 — · RSSI — · valid/invalid —";
        FirmwareChargerCircuitText.Text = "CHARGER 67 · Charger V/I — · IC→Battery V/I — · IC T —";
        FirmwareChassisAngleText.Text = "CHASSIS 92 · Pitch — · Roll — · off_check —";
        FirmwareProbeStatusText.Text = "Probe status: ожидание.";
        StressFirmwareProbeText.Text = "Последний firmware probe —";
        FirmwareChargingDetailsText.Text = "Station IR —\nCharger→IC V/I —\nIC→Battery V/I —\nIC temperature —\nStation temperature —";
        FirmwareWheelDetailsText.Text = "LF/RF/LR/RR · ожидание wheelShow 24";
        FirmwareCuttingDetailsText.Text = "LEFT/RIGHT · ожидание knifeShow 25";
        FirmwareLiftDetailsText.Text = "Lift live/extended · ожидание данных";

        // Reset every independent positioning indicator.  These fields are intentionally
        // cleared on disconnect so a freshly selected robot never inherits the previous
        // robot's RTK/VIO/INS/GNSS/AGCL/LoRa state.
        foreach (var dot in new[]
                 {
                     PositioningRtkDot, PositioningRtkQualityDot, PositioningVioDot, PositioningInsDot, PositioningLoraDot,
                     PositioningGnssRDot, PositioningGnssBl1Dot, PositioningGnssBl2Dot, PositioningGnssCl1Dot, PositioningGnssCl2Dot,
                     AgcL1Dot, AgcL2Dot, AgcL5Dot,
                     MonitorPositionRtkDot, MonitorPositionVioDot, MonitorPositionInsDot, MonitorLoraDot,
                     MonitorGnssRDot, MonitorGnssBl1Dot, MonitorGnssBl2Dot, MonitorGnssCl1Dot, MonitorGnssCl2Dot,
                     MonitorAgcL1Dot, MonitorAgcL2Dot, MonitorAgcL5Dot
                 })
            SetSignalDot(dot, "MutedBrush");
        foreach (var target in new[]
                 {
                     PositioningGnssRText, PositioningGnssBl1Text, PositioningGnssBl2Text, PositioningGnssCl1Text, PositioningGnssCl2Text,
                     MonitorGnssRText, MonitorGnssBl1Text, MonitorGnssBl2Text, MonitorGnssCl1Text, MonitorGnssCl2Text,
                     MonitorAgcL1Text, MonitorAgcL2Text, MonitorAgcL5Text
                 })
        {
            target.Text = "НЕТ ДАННЫХ";
            target.Foreground = (MediaBrush)FindResource("MutedBrush");
        }
        PositioningLoraText.Text = "НОМЕР НЕ ПОЛУЧЕН";
        PositioningLoraText.Foreground = (MediaBrush)FindResource("MutedBrush");
        MonitorLoraText.Text = "НОМЕР НЕ ПОЛУЧЕН";
        MonitorLoraText.Foreground = (MediaBrush)FindResource("MutedBrush");
        ResetLiveRtkSignalReadouts();
        MonitorSchemeLidarText.Text = "◎ LiDAR —";
        SetConnectionCheck(Check4GModuleDot, Check4GModuleText, null);
        SetConnectionCheck(Check4GHubDot, Check4GHubText, null);
        SetConnectionCheck(CheckWifiDot, CheckWifiText, null);
        SetConnectionCheck(CheckCameraDot, CheckCameraText, null);
        SetConnectionCheck(CheckMcuDot, CheckMcuText, null);
        SetConnectionCheck(CheckImuDot, CheckImuText, null);
        SetConnectionCheck(CheckIrSensorDot, CheckIrSensorText, null);
        SetConnectionCheck(CheckLoraDot, CheckLoraText, null);
        SetConnectionCheck(CheckBmsDot, CheckBmsText, null);
        SetConnectionCheck(CheckRtkDot, CheckRtkText, null);
        SetConnectionCheck(CheckLeftMotorDot, CheckLeftMotorText, null);
        SetConnectionCheck(CheckRightMotorDot, CheckRightMotorText, null);
        SetConnectionCheck(CheckLfWheelDot, CheckLfWheelText, null);
        SetConnectionCheck(CheckLbWheelDot, CheckLbWheelText, null);
        SetConnectionCheck(CheckRfWheelDot, CheckRfWheelText, null);
        SetConnectionCheck(CheckRbWheelDot, CheckRbWheelText, null);
        SetConnectionCheck(CheckLeftCutterDot, CheckLeftCutterText, null);
        SetConnectionCheck(CheckRightCutterDot, CheckRightCutterText, null);
        MotorSelfCheckSummaryText.Text = "Моторная электроника: нет подключения.";
        SetConnectionCheck(CheckAs5600Dot, CheckAs5600Text, null);
        MonitorWheelCardText.Text = MonitorCuttingCardText.Text =
            MonitorLiftCardText.Text = MonitorPositionCardText.Text = "Нет подключения";
        MonitorRecordingStatusText.Text = "Запись не запущена";
        StartMonitorRecordingButton.IsEnabled = true;
        StopMonitorRecordingButton.IsEnabled = false;
        MonitorHealthText.Text = "Нет подключения";
        MonitorHealthBorder.Background = new SolidColorBrush((MediaColor)MediaColorConverter.ConvertFromString("#172333"));
        MonitorHealthBorder.BorderBrush = (MediaBrush)FindResource("MutedBrush");
        ChargingLiveStatusText.Text = "Сеанс не запущен. Ожидание устойчивого положительного тока BMS.";
        CompleteChargingSessionButton.IsEnabled = false;
        DischargeStatusText.Text = string.Empty;
        DischargeDurationText.Text = "00:00:00";
        SetDischargeActivity(false, "Ожидание теста");
        CutterRunStatusText.Text = "Режущие моторы остановлены";
        CutterRunLiveText.Text = "Левый: — rpm · Правый: — rpm";
        LeftCutterText.Text = RightCutterText.Text = "↻ — rpm\nϟ — A\n♨ — °C";
        CutterLoadText.Text = "Нет подключения";
        CutterStartupText.Text = "Запусков: 0";
        CutterBalanceText.Text = "Нет подключения";
        CutterModeAndUsageText.Text = "наработка —";
        MaintenanceUsageText.Text = "Mileage — · Work time — · Battery cycles —\nBlade used — · Blade interval —";
        WheelLfText.Text = WheelRfText.Text = WheelLbText.Text = WheelRbText.Text =
            "➤ — м/с\nϟ — A\n♨ — °C";
        WheelRunStatusText.Text = "Нет подключения";
        LiftPositionNodeText.Text = string.Empty;
        LiftCommandStatusText.Text = "Управление готово.";
        UpdateLiftRulerVisual(LiftHeightSlider.Value, null);
        UpdateLiftDirectionAnimation(0, null);
        LidarStatusText.Text = "Нет данных";
        LidarTemperatureText.Text = LidarPpsText.Text = LidarBlindZoneText.Text = "—";
        LidarUartText.Text = "Нет данных";
        LidarRawText.Text = string.Empty;
        PositioningRtkText.Text = PositioningVioText.Text = PositioningInsText.Text =
            PositioningLoraText.Text = PositioningLidarText.Text = "Нет подключения";
        PositioningSatellitesText.Text = "R —\nBL1 —\nBL2 —\nCL1 —\nCL2 —";
        SetGuidedDiagnosticState(GuidedDiagnosticKind.Communication, "Ожидание данных",
            "Автоматический опрос MCU, SoC и X3", "MutedBrush");
        SetGuidedDiagnosticState(GuidedDiagnosticKind.Imu, "Ожидание данных",
            "Автоматический опрос IMU", "MutedBrush");
        SetGuidedDiagnosticState(GuidedDiagnosticKind.GnssAgc, "Ожидание данных",
            "Автоматический опрос AGCL1 / AGCL2 / AGCL5", "MutedBrush");
        SystemBluetoothText.Text = SystemWifiText.Text = SystemCellularText.Text = "RSSI —";
        foreach (var target in new[] { PositioningRtkText, PositioningVioText, PositioningInsText,
                     PositioningLoraText, PositioningLidarText, PositioningSatellitesText,
                     MonitorPositionCardText, MonitorPositionRtkText, MonitorPositionVioText,
                     MonitorPositionInsText, MonitorPositionSatellitesText, MonitorPositionAgcText,
                     MonitorSchemePositionText })
            target.Foreground = (MediaBrush)FindResource("TextBrush");
        RobotStateNodeText.Text = "Нет подключения";
        SocNodeText.Text = "— %";
        RtkNodeText.Text = "—";
        CutterOverviewNodeText.Text = "— rpm";
        LiftOverviewNodeText.Text = "— мм";
        LastUpdateText.Text = "Нет подключения";
        // The cumulative error database belongs to the robot and deliberately survives a
        // disconnect; only volatile live telemetry is reset here.
    }

    private IEnumerable<T> NamedControls<T>() where T : DependencyObject =>
        GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
            .Select(field => field.GetValue(this))
            .OfType<T>()
            .Distinct();

    public void SetErrorHistoryLoading(string text)
    {
        RobotErrorHistoryStatusText.Text = text;
        RobotErrorHistoryStatusText.Foreground = (MediaBrush)FindResource("WarnBrush");
    }

    public void SetErrorHistoryStatus(string text, bool error = false)
    {
        RobotErrorHistoryStatusText.Text = text;
        RobotErrorHistoryStatusText.Foreground = (MediaBrush)FindResource(error ? "ErrorBrush" : "MutedBrush");
    }

    public void ApplyErrorHistory(RobotErrorHistorySnapshot history)
    {
        // Snapshots are already materialized by the decoder/store. Keeping the immutable
        // list reference avoids copying a potentially very large history on the WPF thread.
        _errorHistoryEntries = history.Entries;
        QueueNodeCentricHistory(history);
        var version = ++_errorHistoryVersion;
        _errorHistoryPreparationCancellation?.Cancel();
        _errorHistoryPreparationCancellation?.Dispose();
        _errorHistoryPreparationCancellation = new CancellationTokenSource();
        RobotErrorHistoryStatusText.Text = $"Подготавливаю {history.Entries.Count} записей в фоне…";
        RobotErrorHistoryStatusText.Foreground = (MediaBrush)FindResource("WarnBrush");
        _ = PrepareAndApplyErrorHistoryAsync(history, version, _errorHistoryPreparationCancellation.Token);
    }

    private async Task PrepareAndApplyErrorHistoryAsync(RobotErrorHistorySnapshot history, int version,
        CancellationToken token)
    {
        ErrorHistoryPrepared prepared;
        try
        {
            // Robot memory can arrive in several adjacent packets. Coalesce them so an
            // older preparation does not keep competing with the newest snapshot.
            await Task.Delay(140, token);
            prepared = await Task.Run(() => PrepareErrorHistory(history, token), token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception error)
        {
            if (version == _errorHistoryVersion)
                SetErrorHistoryStatus($"Не удалось подготовить историю: {error.Message}", true);
            return;
        }
        if (token.IsCancellationRequested || version != _errorHistoryVersion) return;

        _suppressErrorFilterEvents = true;
        ErrorNodeFilterBox.ItemsSource = new[] { "Все узлы" }.Concat(prepared.Nodes).ToArray();
        ErrorNodeFilterBox.SelectedIndex = 0;
        ErrorTopFilterBox.SelectedIndex = 0;
        _suppressErrorFilterEvents = false;

        _filteredErrorHistoryEntries = _errorHistoryEntries;
        ErrorTotalText.Text = prepared.Total.ToString(CultureInfo.InvariantCulture);
        ErrorUniqueText.Text = prepared.Unique.ToString(CultureInfo.InvariantCulture);
        ErrorNodeCountText.Text = prepared.Nodes.Count.ToString(CultureInfo.InvariantCulture);
        ErrorCriticalText.Text = prepared.Critical.ToString(CultureInfo.InvariantCulture);
        ErrorCrashText.Text = prepared.Crashes.ToString(CultureInfo.InvariantCulture);
        ErrorRangeText.Text = prepared.MinimumTime is null ? "Время не распознано" :
            $"{prepared.MinimumTime.Value.ToLocalTime():dd.MM.yyyy}\n— {prepared.MaximumTime!.Value.ToLocalTime():dd.MM.yyyy}";
        ErrorNodeBarsItems.ItemsSource = prepared.NodeBars;
        ErrorTopItems.ItemsSource = prepared.TopErrors;
        ErrorSelectedNodeText.Text = "Все узлы";
        RobotErrorTimeline.SetSnapshot(prepared.Timeline);
        ShowErrorPage(ErrorPageSize);

        if (prepared.LatestLidarError is null)
        {
            LidarStatusText.Text = "Ошибок LiDAR не обнаружено";
            LidarHealthBorder.BorderBrush = (MediaBrush)FindResource("AccentBrush");
        }
        else
        {
            var latest = prepared.LatestLidarError;
            LidarStatusText.Text = $"{prepared.LidarErrorCount} событий · последнее: {latest.Name}";
            LidarHealthBorder.BorderBrush = (MediaBrush)FindResource("ErrorBrush");
            AddMonitorAlert($"LiDAR:{latest.Code}:{latest.Time}",
                $"LiDAR · {latest.LocalTimeText} · {latest.Name}", latest.Time ?? DateTimeOffset.Now);
        }

        RobotErrorHistoryStatusText.Text = prepared.StatusText;
        RobotErrorHistoryStatusText.Foreground = (MediaBrush)FindResource("AccentBrush");
    }

    private static ErrorHistoryPrepared PrepareErrorHistory(RobotErrorHistorySnapshot history,
        CancellationToken token)
    {
        var entries = history.Entries.ToArray();
        token.ThrowIfCancellationRequested();
        var total = entries.Length;
        var unique = entries.Select(entry => entry.Code).Distinct().Count();
        var nodeGroups = entries.GroupBy(entry => ErrorNodeCategory(entry.Node))
            .Select(group => (Name: group.Key, Count: group.Count()))
            .OrderByDescending(group => group.Count).ToArray();
        token.ThrowIfCancellationRequested();
        var critical = entries.Count(IsCriticalError);
        var crashes = entries.Count(IsCrashError);
        var times = entries.Where(entry => entry.Time is not null).Select(entry => entry.Time!.Value).ToArray();
        var nodeMaximum = Math.Max(1, nodeGroups.FirstOrDefault().Count);
        var nodeBars = nodeGroups.Select(group => new ErrorBarRow(group.Name, group.Count,
            group.Count * 100d / nodeMaximum)).Take(10).ToArray();
        var topGroups = entries.GroupBy(entry => entry.Code)
            .Select(group => (Code: group.Key, Count: group.Count(), Name: group.First().Name))
            .OrderByDescending(group => group.Count).ThenBy(group => group.Code).Take(12).ToArray();
        var topMax = Math.Max(1, topGroups.FirstOrDefault().Count);
        var top = topGroups.Select(group => new ErrorBarRow($"{group.Code} · {group.Name}", group.Count,
            group.Count * 100d / topMax)).ToArray();
        var timeline = entries.Where(entry => entry.Time is not null)
            .Select(entry => new ErrorTimelinePoint(entry, ErrorNodeCategory(entry.Node), ErrorSeverity(entry)))
            .OrderBy(item => item.Occurrence.Time).ToArray();
        var lidarErrors = entries
            .Where(entry => entry.Node.Equals("LiDAR", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(entry => entry.Time)
            .ToArray();
        var withoutTime = entries.Count(entry => entry.Time is null);
        var unrecognized = entries.Count(entry => entry.Name.StartsWith("Unknown error", StringComparison.OrdinalIgnoreCase));
        var recognized = Math.Max(0, entries.Length - unrecognized);
        var cloud = history.SourceLabel == "MAMMOTION_CLOUD";
        var status = entries.Length == 0
            ? cloud ? "Mammotion Service: ошибок для указанного робота не найдено."
                    : "Робот ответил, но сохранённых ошибок не найдено."
            : (cloud ? $"Mammotion Service: получено {entries.Length} событий"
                     : $"Получено {entries.Length} уникальных записей") +
              (cloud ? string.Empty :
                  (history.DeclaredCount is null ? string.Empty : $" · заявлено роботом: {history.DeclaredCount}") +
                  $" · буфер {history.RawValues.Count} знач.") +
              $" · название из справочника: {recognized} · без названия из справочника: {unrecognized}" +
              (withoutTime == 0 ? string.Empty : $" · без распознанного времени: {withoutTime}") +
              ". Повторные ошибки с разным временем сохранены.";
        return new ErrorHistoryPrepared(total, unique, nodeGroups.Select(group => group.Name).ToArray(),
            critical, crashes, times.Length == 0 ? null : times.Min(), times.Length == 0 ? null : times.Max(),
            nodeBars, top, timeline, lidarErrors.FirstOrDefault(), lidarErrors.Length, status);
    }

    private void RobotErrorHistoryGrid_LoadingRow(object? sender, System.Windows.Controls.DataGridRowEventArgs e)
    {
        if (e.Row.DataContext is not RobotErrorOccurrence entry) return;
        var category = ErrorNodeCategory(entry.Node).ToLowerInvariant();
        var background = category.Contains("колёс") ? "#123B57"
            : category.Contains("нож") ? "#51331F"
            : category.Contains("подъ") ? "#3B285A"
            : category.Contains("питан") ? "#164735"
            : category.Contains("связ") || category.Contains("mcu") ? "#3A3A1D"
            : "#203047";
        e.Row.Background = new System.Windows.Media.SolidColorBrush((MediaColor)MediaColorConverter.ConvertFromString(background));
        e.Row.Foreground = new System.Windows.Media.SolidColorBrush(MediaColor.FromRgb(238, 246, 255));
    }

    private void ErrorFilter_Changed(object sender, RoutedEventArgs e)
    {
        if (ErrorSearchHint is not null && ErrorSearchBox is not null)
            ErrorSearchHint.Visibility = string.IsNullOrWhiteSpace(ErrorSearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        if (!_suppressErrorFilterEvents) QueueErrorFilter();
    }

    private void ErrorNodeBarsItems_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        var node = (ErrorNodeBarsItems.SelectedItem as ErrorBarRow)?.Label;
        if (string.IsNullOrWhiteSpace(node)) return;
        ErrorNodeFilterBox.SelectedItem = node;
        QueueErrorFilter();
    }

    private void QueueErrorFilter()
    {
        _errorFilterCancellation?.Cancel();
        _errorFilterCancellation?.Dispose();
        _errorFilterCancellation = new CancellationTokenSource();
        var token = _errorFilterCancellation.Token;
        var version = _errorHistoryVersion;
        var search = ErrorSearchBox?.Text?.Trim() ?? string.Empty;
        var node = ErrorNodeFilterBox?.SelectedItem?.ToString() ?? "Все узлы";
        var topError = ErrorTopFilterBox?.SelectedItem?.ToString() ?? "Все ошибки";
        UpdateTopErrorFilterOptions(node);
        var source = _errorHistoryEntries;
        _ = FilterErrorsAsync(source, search, node, topError, version, token);
    }

    private async Task FilterErrorsAsync(IReadOnlyList<RobotErrorOccurrence> source, string search,
        string node, string topError, int version, CancellationToken token)
    {
        try
        {
            await Task.Delay(180, token);
            var selectedCode = topError == "Все ошибки" ? null : topError.Split('·')[0].Trim();
            var timelineSelection = _timelineSelectedOccurrences;
            var filtered = await Task.Run(() => source.Where(entry =>
                (node == "Все узлы" || ErrorNodeCategory(entry.Node) == node) &&
                (timelineSelection is null || timelineSelection.Contains(entry)) &&
                (selectedCode is null || entry.CodeText == selectedCode || entry.Code.ToString(CultureInfo.InvariantCulture) == selectedCode) &&
                (search.Length == 0 || entry.CodeText.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                 entry.Name.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                 entry.Node.Contains(search, StringComparison.OrdinalIgnoreCase))).ToArray(), token);
            token.ThrowIfCancellationRequested();
            var topGroups = await Task.Run(() => filtered.GroupBy(entry => entry.Code)
                .Select(group => (Code: group.Key, Count: group.Count(), Name: group.First().Name))
                .OrderByDescending(group => group.Count).ThenBy(group => group.Code).Take(12).ToArray(), token);
            var timeline = await Task.Run(() => filtered.Where(entry => entry.Time is not null)
                .Select(entry => new ErrorTimelinePoint(entry, ErrorNodeCategory(entry.Node), ErrorSeverity(entry)))
                .OrderBy(item => item.Occurrence.Time).ToArray(), token);
            if (token.IsCancellationRequested || version != _errorHistoryVersion) return;
            var topMax = Math.Max(1, topGroups.FirstOrDefault().Count);
            ErrorTopItems.ItemsSource = topGroups.Select(group => new ErrorBarRow(
                $"{group.Code} · {group.Name}", group.Count, group.Count * 100d / topMax)).ToArray();
            ErrorSelectedNodeText.Text = node;
            RobotErrorTimeline.SetSnapshot(timeline);
            _filteredErrorHistoryEntries = filtered;
            ShowErrorPage(ErrorPageSize);
        }
        catch (OperationCanceledException)
        {
            // A new keystroke, node selection or robot snapshot replaced this work.
        }
    }

    private void UpdateTopErrorFilterOptions(string node)
    {
        if (ErrorTopFilterBox is null) return;
        var current = ErrorTopFilterBox.SelectedItem?.ToString();
        var options = _errorHistoryEntries
            .Where(entry => node == "Все узлы" || ErrorNodeCategory(entry.Node) == node)
            .GroupBy(entry => entry.CodeText)
            .Select(group => new
            {
                Code = group.Key,
                Count = group.Count(),
                Name = group.First().Name
            })
            .OrderByDescending(group => group.Count)
            .ThenBy(group => group.Code)
            .Take(12)
            .Select(group => $"{group.Code} · {group.Name}")
            .ToArray();
        var values = new[] { "Все ошибки" }.Concat(options).ToArray();

        _suppressErrorFilterEvents = true;
        try
        {
            ErrorTopFilterBox.ItemsSource = values;
            ErrorTopFilterBox.SelectedItem = current is not null && values.Contains(current)
                ? current
                : "Все ошибки";
        }
        finally { _suppressErrorFilterEvents = false; }
    }

    private void ResetErrorFilters_Click(object sender, RoutedEventArgs e) => ResetErrorView();

    private void ErrorHistoryHeader_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        ResetErrorView();
        e.Handled = true;
    }

    private void ErrorTotalCard_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        ResetErrorView();
        e.Handled = true;
    }

    private void ResetErrorView()
    {
        _suppressErrorFilterEvents = true;
        try
        {
            ErrorSearchBox.Text = string.Empty;
            ErrorNodeFilterBox.SelectedIndex = 0;
            ErrorTopFilterBox.SelectedIndex = 0;
            ErrorNodeBarsItems.SelectedItem = null;
            _timelineSelectedOccurrences = null;
            ErrorSelectedNodeText.Text = "Все узлы";
        }
        finally { _suppressErrorFilterEvents = false; }
        RobotErrorTimeline.ResetView();
        QueueErrorFilter();
    }

    private void ShowErrorPage(int requestedCount)
    {
        _visibleErrorCount = Math.Min(Math.Max(requestedCount, 0), _filteredErrorHistoryEntries.Count);
        RobotErrorHistoryGrid.ItemsSource = _filteredErrorHistoryEntries.Take(_visibleErrorCount).ToArray();
        ErrorPageStatusText.Text = $"Показано {_visibleErrorCount} из {_filteredErrorHistoryEntries.Count}";
        LoadMoreErrorsButton.Visibility = _visibleErrorCount < _filteredErrorHistoryEntries.Count
            ? Visibility.Visible : Visibility.Collapsed;
    }

    private void LoadMoreErrorsButton_Click(object sender, RoutedEventArgs e) =>
        ShowErrorPage(_visibleErrorCount + ErrorPageSize);

    private void SelectErrorClusterFromTimeline(IReadOnlyList<RobotErrorOccurrence> occurrences)
    {
        if (occurrences.Count == 0) return;
        _timelineSelectedOccurrences = occurrences.ToHashSet();
        var node = ErrorNodeCategory(occurrences[0].Node);
        _suppressErrorFilterEvents = true;
        try
        {
            ErrorNodeFilterBox.SelectedItem = node;
            ErrorTopFilterBox.SelectedIndex = 0;
        }
        finally { _suppressErrorFilterEvents = false; }

        ErrorSelectedNodeText.Text = $"{node} · выбрана группа событий: {occurrences.Count}";
        QueueErrorFilter();
    }

    private void SelectErrorOccurrenceFromTimeline(RobotErrorOccurrence occurrence)
    {
        var index = Array.IndexOf(_filteredErrorHistoryEntries.ToArray(), occurrence);
        if (index < 0) return;
        if (index >= _visibleErrorCount) ShowErrorPage(index + 1);
        RobotErrorHistoryGrid.SelectedItem = occurrence;
        RobotErrorHistoryGrid.ScrollIntoView(occurrence);
        RobotErrorHistoryGrid.Focus();
    }

    private static string ErrorSeverity(RobotErrorOccurrence entry)
    {
        if (IsCriticalError(entry)) return "critical";
        var combined = $"{entry.Name} {entry.Recommendation}";
        if (combined.Contains("warning", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("предуп", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("low", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("float", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("lost", StringComparison.OrdinalIgnoreCase)) return "warning";
        return entry.Code == 0 ? "info" : "error";
    }

    private static bool IsCrashError(RobotErrorOccurrence entry) =>
        entry.Name.Contains("crash", StringComparison.OrdinalIgnoreCase) ||
        entry.Name.Contains("reboot", StringComparison.OrdinalIgnoreCase) ||
        entry.Name.Contains("restart", StringComparison.OrdinalIgnoreCase) ||
        entry.Name.Contains("OOM", StringComparison.OrdinalIgnoreCase);

    private static bool IsCriticalError(RobotErrorOccurrence entry) => IsCrashError(entry) ||
        entry.Name.Contains("critical", StringComparison.OrdinalIgnoreCase) ||
        entry.Name.Contains("overcurrent", StringComparison.OrdinalIgnoreCase) ||
        entry.Name.Contains("overheat", StringComparison.OrdinalIgnoreCase) ||
        entry.Code >= 9000;

    private static string ErrorNodeCategory(string node)
    {
        var value = node.ToLowerInvariant();
        if (value.Contains("soc") || value.Contains("main")) return "SoC / главная плата";
        if (value.Contains("battery") || value.Contains("power") || value.Contains("charg")) return "Питание / батарея";
        if (value.Contains("mcu") || value.Contains("communication")) return "MCU / связь";
        if (value.Contains("wheel")) return "Колёсные моторы";
        if (value.Contains("cut") || value.Contains("blade")) return "Режущая система";
        if (value.Contains("lift")) return "Подъём";
        if (value.Contains("rtk") || value.Contains("gnss") || value.Contains("vio") || value.Contains("lidar")) return "Позиционирование";
        if (value.Contains("sensor") || value.Contains("safety")) return "Датчики / безопасность";
        if (value.Contains("iot") || value.Contains("network")) return "Сеть / IoT";
        return string.IsNullOrWhiteSpace(node) ? "Неизвестный узел" : node;
    }

    private static int ErrorNodeIndex(string node) => ErrorNodeCategory(node) switch
    {
        "SoC / главная плата" => 1,
        "Питание / батарея" => 2,
        "MCU / связь" => 3,
        "Колёсные моторы" => 4,
        "Режущая система" => 5,
        "Подъём" => 6,
        "Позиционирование" => 7,
        "Датчики / безопасность" => 8,
        "Сеть / IoT" => 9,
        _ => 10
    };

    private sealed record ErrorBarRow(string Label, int Count, double Percent);

    private sealed record ErrorHistoryPrepared(int Total, int Unique, IReadOnlyList<string> Nodes,
        int Critical, int Crashes, DateTimeOffset? MinimumTime, DateTimeOffset? MaximumTime,
        IReadOnlyList<ErrorBarRow> NodeBars, IReadOnlyList<ErrorBarRow> TopErrors,
        IReadOnlyList<ErrorTimelinePoint> Timeline,
        RobotErrorOccurrence? LatestLidarError, int LidarErrorCount, string StatusText);

    private void LoadWarranty()
    {
        var record = _warrantyStore.Load(_robotName);
        if (record is null)
        {
            WarrantyStartPicker.SelectedDate = null;
            WarrantyEndPicker.SelectedDate = null;
            WarrantyStatusText.Text = "Срок ещё не указан";
            WarrantyPeriodText.Text = $"Локальная сервисная запись для {_robotName}; робот не передаёт гарантию по BLE.";
            return;
        }
        WarrantyStartPicker.SelectedDate = record.StartDate;
        WarrantyEndPicker.SelectedDate = record.EndDate;
        UpdateWarrantySummary(record);
    }

    private void SaveWarrantyButton_Click(object sender, RoutedEventArgs e)
    {
        if (WarrantyStartPicker.SelectedDate is not DateTime start ||
            WarrantyEndPicker.SelectedDate is not DateTime end || end < start)
        {
            MessageBox.Show(WpfApplication.Current.MainWindow ?? this, "Укажите корректные даты начала и окончания гарантии.", "Гарантия",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var record = new WarrantyRecord { RobotName = _robotName, StartDate = start, EndDate = end };
        _warrantyStore.Save(record);
        UpdateWarrantySummary(record);
    }

    private void UpdateWarrantySummary(WarrantyRecord record)
    {
        var days = (record.EndDate.Date - DateTime.Today).Days;
        WarrantyStatusText.Text = days >= 0 ? $"Действует · осталось {days} дн." : $"Истекла {Math.Abs(days)} дн. назад";
        WarrantyStatusText.Foreground = (MediaBrush)FindResource(days >= 0 ? "AccentBrush" : "ErrorBrush");
        WarrantyPeriodText.Text = $"{record.StartDate:dd.MM.yyyy} — {record.EndDate:dd.MM.yyyy} · локальная сервисная запись";
    }

    public void SetAnalysisSource(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        _selectedAnalysisPath = path;
        LogArchivePathBox.Text = path;
        ForensicSourceText.Text = path;
        AnalyzeLogButton.IsEnabled = File.Exists(path) || Directory.Exists(path);
        AnalysisStatusText.Text = "Архив получен от робота и готов к анализу.";
    }

    public void SetAutoPollStatus(string text) => AutoPollStatusText.Text = text;
    public void SetChargingRecorderStatus(string text) => ChargingLiveStatusText.Text = text;

    public void MarkTelemetryGap(DateTimeOffset time)
    {
        foreach (var chart in NamedControls<RealtimeChart>())
            chart.MarkTelemetryGap(time);
        if (_activeRobotStateKey is not null && _activeRobotStateStartedAt is not null)
        {
            var completed = new RealtimeChartOperation($"robot-state-{_robotStateSequence}",
                _activeRobotStateLabel ?? _activeRobotStateKey, _activeRobotStateStartedAt.Value, time,
                StateColor(_activeRobotStateKey), "DONE");
            foreach (var chart in RobotStateCharts()) chart.UpsertOperation(completed);
        }
        _activeRobotStateKey = "offline";
        _activeRobotStateLabel = "НЕТ BLE · возможно, робот занят официальным приложением";
        _activeRobotStateStartedAt = time;
        _robotStateSequence++;
        var offline = new RealtimeChartOperation($"robot-state-{_robotStateSequence}",
            _activeRobotStateLabel, time, null, StateColor("offline"));
        foreach (var chart in RobotStateCharts()) chart.UpsertOperation(offline);
        MonitorRobotStateText.Text = _activeRobotStateLabel;
        MonitorRobotStateText.Foreground = new SolidColorBrush(StateColor("offline"));
        MonitorRobotStateBorder.BorderBrush = new SolidColorBrush(StateColor("offline"));
        AddMonitorAlert($"BLE_GAP:{time:O}",
            $"Потеря BLE-телеметрии в {time.ToLocalTime():HH:mm:ss}; возможно, BLE занят официальным приложением. " +
            "Команды приостановлены, кривая разорвана до автоматического восстановления.",
            time);
    }

    public void SetCuttingRunState(bool running, string text, bool error = false)
    {
        _cuttingControlRunning = running;
        StartCuttersButton.IsEnabled = !running;
        StopCuttersButton.IsEnabled = running;
        CutterRunStatusText.Text = text;
        CutterRunStatusText.Foreground = (MediaBrush)FindResource(error ? "ErrorBrush" :
            running ? "WarnBrush" : "AccentBrush");
    }

    public void SetWheelRunState(bool running, string text, bool error = false)
    {
        _wheelControlRunning = running;
        if (!running) _wheelCommandDirection = "Остановлены";
        WheelForwardButton.IsEnabled = !_wheelStartPending;
        WheelBackwardButton.IsEnabled = !_wheelStartPending;
        WheelStopButton.IsEnabled = running || _wheelStartPending;
        WheelRunStatusText.Text = text;
        WheelRunStatusText.Foreground = (MediaBrush)FindResource(error ? "ErrorBrush" :
            running ? "WarnBrush" : "AccentBrush");
    }

    public void SetWheelCommandDirection(double signedSpeed) =>
        _wheelCommandDirection = signedSpeed > 0 ? "Вперёд" : "Назад";

    public void SetLiftCycleState(bool running, string text, bool error = false)
    {
        _liftCycleRunning = running;
        StartLiftCycleButton.IsEnabled = !running;
        StopLiftCycleButton.IsEnabled = running;
        LiftCycleCountBox.IsEnabled = !running;
        LiftCyclePauseBox.IsEnabled = !running;
        LiftCycleStepBox.IsEnabled = !running;
        LiftCycleStatusText.Text = text;
        LiftCycleStatusBorder.BorderBrush = (MediaBrush)FindResource(error ? "ErrorBrush" :
            running ? "WarnBrush" : "AccentBrush");
    }

    public void BeginComplexScenario(ComplexScenarioRequest request, IReadOnlyList<string> stepNames)
    {
        _activeComplexKind = request.Kind;
        _complexRecording = true;
        _lastComplexVisualUpdate = DateTimeOffset.MinValue;
        _activeComplexRun = new DiagnosticRunRecord
        {
            RobotName = _robotName,
            RobotKey = _robotIdentity.StableKey,
            ProductName = _robotIdentity.ProductName,
            HardwareProfile = _robotIdentity.HardwareProfile,
            TestType = "Complex",
            StartedAt = DateTimeOffset.Now,
            Verdict = "RUNNING",
            Steps = stepNames.Select((name, index) => new ComplexScenarioStepRecord
            {
                Index = index + 1,
                Name = name
            }).ToList()
        };
        ComplexPowerChart.Clear();
        ComplexMotorChart.Clear();
        ConfigureComplexScenarioCharts(request.Kind);
        ComplexScenarioStepsGrid.ItemsSource = _activeComplexRun.Steps;
        if (request.Kind == ComplexScenarioKind.ParkingCharge)
        {
            ParkingStageGrid.ItemsSource = _activeComplexRun.Steps;
            _parkingStageView = new System.Windows.Data.CollectionViewSource
            {
                Source = _activeComplexRun.Steps
            }.View;
            _parkingStageView.CustomSort = Comparer<ComplexScenarioStepRecord>.Create((left, right) =>
            {
                var byStatus = ParkingStatusRank(left.Status).CompareTo(ParkingStatusRank(right.Status));
                return byStatus != 0 ? byStatus : left.Index.CompareTo(right.Index);
            });
            ParkingLiveStageText.Text = "Подготовка теста парковки…";
            ParkingLiveDetailsText.Text = "Определяю положение робота по свежей телеметрии и готовлю первый этап.";
            ParkingProgressSummaryText.Text = $"0% · 0/{_activeComplexRun.Steps.Count} этапов";
            ParkingProgressBar.Value = 0;
        }
        ComplexScenarioTitleText.Text = request.DisplayName;
        ComplexScenarioStatusText.Text = "Подготовка автоматического алгоритма и запуск высокочастотной телеметрии…";
        ComplexScenarioStatusText.Foreground = (MediaBrush)FindResource("WarnBrush");
        ComplexScenarioConclusionText.Text = "Сценарий выполняется. Все полученные точки сохраняются в протокол независимо от частоты перерисовки.";
        ComplexScenarioProgress.Value = 0;
        StopComplexScenarioButton.IsEnabled = true;
        ParkingCancelButton.IsEnabled = request.Kind == ComplexScenarioKind.ParkingCharge;
        StopComplexScenarioButton.Content = request.Kind == ComplexScenarioKind.ParkingCharge
            ? "ОТМЕНИТЬ МОНИТОРИНГ" : "НЕМЕДЛЕННО ОСТАНОВИТЬ";
        StopComplexScenarioButton.ToolTip = request.Kind == ComplexScenarioKind.ParkingCharge
            ? "Отмена мониторинга не отменяет автономное OEM движение робота. Остановите робот штатно при необходимости."
            : "Отмена сервисного сценария и остановка активных моторных команд.";
        SetComplexScenarioButtonsEnabled(false);
        _complexTestWindow?.Begin(_activeComplexRun.Steps);
    }

    public void UpdateComplexScenarioStep(int index, string status, string details, double progress)
    {
        if (_activeComplexRun is null || index < 0 || index >= _activeComplexRun.Steps.Count) return;
        var step = _activeComplexRun.Steps[index];
        var statusChanged = !string.Equals(step.Status, status, StringComparison.Ordinal);
        if (step.StartedAt is null && status is "ВЫПОЛНЯЕТСЯ" or "PASS" or "FAIL") step.StartedAt = DateTimeOffset.Now;
        step.Status = status;
        step.Details = details;
        if (status is "PASS" or "FAIL" or "ОТМЕНЁН") step.EndedAt = DateTimeOffset.Now;
        if (statusChanged || status is "PASS" or "FAIL" or "ОТМЕНЁН")
            _activeComplexRun.Events.Add($"{DateTimeOffset.Now:O} · этап {index + 1} · {status} · {details}");
        var operationColor = status switch
        {
            "FAIL" => MediaColor.FromRgb(255, 107, 119),
            "ОТМЕНЁН" => MediaColor.FromRgb(130, 148, 170),
            "PASS" => MediaColor.FromRgb(69, 212, 157),
            "ПЕРЕПАРКОВКА" => MediaColor.FromRgb(255, 214, 92),
            _ => MediaColor.FromRgb(92, 169, 255)
        };
        var operation = new RealtimeChartOperation(
            $"complex-step-{index}", step.Name, step.StartedAt ?? DateTimeOffset.Now,
            step.EndedAt, operationColor, status);
        ComplexPowerChart.UpsertOperation(operation);
        ComplexMotorChart.UpsertOperation(operation);
        ComplexScenarioProgress.Value = Math.Clamp(progress, 0, 100);
        ComplexScenarioStatusText.Text = $"Этап {index + 1}/{_activeComplexRun.Steps.Count}: {step.Name} · {details}";
        if (_activeComplexKind == ComplexScenarioKind.ParkingCharge)
        {
            ParkingLiveStageText.Text = $"Этап {index + 1}/{_activeComplexRun.Steps.Count}: {step.Name}";
            ParkingLiveDetailsText.Text = details;
            ParkingProgressSummaryText.Text = $"{Math.Clamp(progress, 0, 100):0}% · {index + 1}/{_activeComplexRun.Steps.Count} этапов";
            ParkingProgressBar.Value = Math.Clamp(progress, 0, 100);
            _parkingStageView?.Refresh();
            ParkingStageGrid.Items.Refresh();
        }
        ComplexScenarioStepsGrid.Items.Refresh();
        ComplexScenarioStepsGrid.ScrollIntoView(step);
        _complexTestWindow?.UpdateStep(index, status, details, progress);
    }

    private static int ParkingStatusRank(string status) => status switch
    {
        "ВЫПОЛНЯЕТСЯ" or "ПЕРЕПАРКОВКА" => 0,
        "ОЖИДАНИЕ" => 1,
        "PASS" or "FAIL" or "ОТМЕНЁН" => 2,
        _ => 1
    };

    private static int ParkingCycleNumber(string name)
    {
        const string prefix = "Цикл ";
        var start = name.IndexOf(prefix, StringComparison.OrdinalIgnoreCase);
        if (start < 0) return 0;
        start += prefix.Length;
        var end = start;
        while (end < name.Length && char.IsDigit(name[end])) end++;
        return int.TryParse(name[start..end], out var cycle) ? cycle : 0;
    }

    private void ConfigureComplexScenarioCharts(ComplexScenarioKind kind)
    {
        ComplexPowerChart.TimeTickSeconds = 10;
        ComplexPowerChart.PreferredTimeLabelSeconds = 10;
        ComplexMotorChart.TimeTickSeconds = 10;
        ComplexMotorChart.PreferredTimeLabelSeconds = 10;

        var powerKeys = kind switch
        {
            ComplexScenarioKind.ParkingCharge => new HashSet<string>(
                ["voltage", "current", "power", "soc", "battery_temperature", "station_temperature"],
                StringComparer.OrdinalIgnoreCase),
            _ => new HashSet<string>(["voltage", "current", "power", "soc", "battery_temperature"],
                StringComparer.OrdinalIgnoreCase)
        };
        var motorKeys = kind switch
        {
            ComplexScenarioKind.CuttingStartStop => new HashSet<string>(
                ["cutter_left", "cutter_right", "cutter_left_rpm", "cutter_right_rpm"],
                StringComparer.OrdinalIgnoreCase),
            ComplexScenarioKind.WheelDynamics => new HashSet<string>(
                ["wheel_lf", "wheel_rf", "wheel_lb", "wheel_rb", "wheel_lf_speed", "wheel_rf_speed", "wheel_lb_speed", "wheel_rb_speed"],
                StringComparer.OrdinalIgnoreCase),
            ComplexScenarioKind.ParkingCharge => new HashSet<string>(
                ["wheel_lf_speed", "wheel_rf_speed", "wheel_lb_speed", "wheel_rb_speed"],
                StringComparer.OrdinalIgnoreCase),
            ComplexScenarioKind.LiftCycle => new HashSet<string>(["lift", "lift_height"],
                StringComparer.OrdinalIgnoreCase),
            ComplexScenarioKind.PowerStability => new HashSet<string>(
                ["wheel_lf", "wheel_rf", "wheel_lb", "wheel_rb", "cutter_left", "cutter_right", "lift"],
                StringComparer.OrdinalIgnoreCase),
            ComplexScenarioKind.PositionRecovery => new HashSet<string>(
                ["rtk_status", "vio_status", "gnss_r", "gnss_bl1", "gnss_bl2", "gnss_cl1", "gnss_cl2"], StringComparer.OrdinalIgnoreCase),
            _ => new HashSet<string>(
                ["wheel_lf_speed", "wheel_rf_speed", "wheel_lb_speed", "wheel_rb_speed", "cutter_left_rpm", "cutter_right_rpm"],
                StringComparer.OrdinalIgnoreCase)
        };
        foreach (var key in new[] { "voltage", "current", "power", "soc", "battery_temperature", "station_temperature" })
            ComplexPowerChart.SetSeriesVisible(key, powerKeys.Contains(key));
        foreach (var key in new[]
                 {
                     "wheel_lf", "wheel_rf", "wheel_lb", "wheel_rb", "cutter_left", "cutter_right", "lift",
                     "wheel_lf_speed", "wheel_rf_speed", "wheel_lb_speed", "wheel_rb_speed",
                     "cutter_left_rpm", "cutter_right_rpm", "lift_height",
                     "rtk_status", "vio_status", "gnss_r", "gnss_bl1", "gnss_bl2", "gnss_cl1", "gnss_cl2"
                 })
            ComplexMotorChart.SetSeriesVisible(key, motorKeys.Contains(key));
    }

    public void AddComplexScenarioEvent(string details)
    {
        _activeComplexRun?.Events.Add($"{DateTimeOffset.Now:O} · {details}");
        ComplexScenarioStatusText.Text = details;
    }

    public void AddComplexLiftControlPoint(DateTimeOffset time, double target, double? actual, double speed)
    {
        if (!_complexRecording || _activeComplexKind != ComplexScenarioKind.LiftCycle) return;
        var values = new Dictionary<string, double>
        {
            ["lift_target"] = target,
            ["lift_speed"] = speed
        };
        if (actual is not null) values["lift_height"] = actual.Value;
        ComplexMotorChart.AddSample(time, values);
        _complexTestWindow?.AddMotorSample(time, values);
    }

    public async Task CompleteComplexScenarioAsync(string verdict, string conclusion)
    {
        if (_activeComplexRun is null) return;
        _complexRecording = false;
        _activeComplexRun.EndedAt = _activeComplexRun.Samples.LastOrDefault()?.Time ?? DateTimeOffset.Now;
        _activeComplexRun.Verdict = verdict;
        var samples = _activeComplexRun.Samples;
        if (samples.Count > 0)
        {
            _activeComplexRun.Metrics["minimum_voltage"] = samples.Min(sample => sample.Voltage);
            _activeComplexRun.Metrics["maximum_current_absolute"] = samples.Max(sample => Math.Abs(sample.Current));
            _activeComplexRun.Metrics["voltage_sag"] = samples.Max(sample => sample.Voltage) - samples.Min(sample => sample.Voltage);
            _activeComplexRun.Metrics["sample_count"] = samples.Count;
        }
        var measured = samples.Count == 0
            ? "Телеметрия BMS не получена."
            : $"Точек {samples.Count}; Umin {samples.Min(sample => sample.Voltage):0.0} V; " +
              $"|I|max {samples.Max(sample => Math.Abs(sample.Current)):0.0} A; " +
              $"просадка {samples.Max(sample => sample.Voltage) - samples.Min(sample => sample.Voltage):0.0} V; " +
              $"пропусков >8 с: {_activeComplexRun.InterruptionsText}.";
        _activeComplexRun.Conclusion = $"{conclusion}\n\n{measured}";
        var path = await _diagnosticRuns.SaveAsync(_activeComplexRun);
        ComplexScenarioProgress.Value = 100;
        ComplexScenarioStatusText.Text = $"{verdict} · {_activeComplexRun.DurationText}";
        ComplexScenarioStatusText.Foreground = (MediaBrush)FindResource(
            verdict == "PASS" ? "AccentBrush" : verdict == "ОТМЕНЁН" ? "WarnBrush" : "ErrorBrush");
        ComplexScenarioConclusionText.Text = $"{_activeComplexRun.Conclusion}\n\nПротокол: {path}";
        StopComplexScenarioButton.IsEnabled = false;
        ParkingCancelButton.IsEnabled = false;
        StopComplexScenarioButton.Content = "НЕМЕДЛЕННО ОСТАНОВИТЬ";
        StopComplexScenarioButton.ToolTip = null;
        SetComplexScenarioButtonsEnabled(true);
        ComplexScenarioStepsGrid.Items.Refresh();
        _complexTestWindow?.Complete(verdict, $"{_activeComplexRun.Conclusion}\n\nПротокол: {path}");
        _activeComplexKind = null;
    }

    private void ObserveComplexSample(IReadOnlyDictionary<string, double> values, DateTimeOffset time)
    {
        if (!_complexRecording || _activeComplexRun is null ||
            !values.TryGetValue("voltage", out var voltage) ||
            !values.TryGetValue("current", out var current) ||
            !values.TryGetValue("level", out var soc)) return;
        var batteryTemperature = ResolveBatteryTemperature(values, time);
        var motorCurrents = BuildDischargeMotorCurrents();
        var motorTemperatures = BuildDischargeMotorTemperatures();
        var motorSpeeds = BuildComplexMotorSpeeds();
        _activeComplexRun.Samples.Add(new DiagnosticPowerSample(time, voltage, current, soc,
            batteryTemperature, _lastStationTemperature, motorCurrents, motorTemperatures, motorSpeeds,
            ResolveStoredTemperature(values, "bq_temperature"),
            ResolveStoredTemperature(values, "mos_temperature")));
        if (time - _lastComplexVisualUpdate < TimeSpan.FromMilliseconds(250)) return;
        _lastComplexVisualUpdate = time;
        var power = new Dictionary<string, double>
        {
            ["voltage"] = voltage,
            ["current"] = current,
            ["power"] = voltage * current,
            ["soc"] = soc
        };
        if (batteryTemperature is not null) power["battery_temperature"] = batteryTemperature.Value;
        if (_lastStationTemperature is not null) power["station_temperature"] = _lastStationTemperature.Value;
        ComplexPowerChart.AddSample(time, power);
        _complexTestWindow?.AddPowerSample(time, power);
        var motors = new Dictionary<string, double>(motorCurrents, StringComparer.OrdinalIgnoreCase);
        foreach (var item in motorSpeeds) motors[item.Key] = item.Value;
        if (_lastLiftHeight is not null) motors["lift_height"] = _lastLiftHeight.Value;
        ComplexMotorChart.AddSample(time, motors);
        _complexTestWindow?.AddMotorSample(time, motors);
    }

    private Dictionary<string, double> BuildComplexMotorSpeeds()
    {
        var result = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        void Copy(IReadOnlyDictionary<string, double> source, string destination, params string[] aliases)
        {
            foreach (var alias in aliases)
            {
                if (!source.TryGetValue(alias, out var value) || !double.IsFinite(value)) continue;
                result[destination] = value;
                return;
            }
        }
        Copy(_latestWheelValues, "wheel_lf_speed", "lfWMSpe");
        Copy(_latestWheelValues, "wheel_rf_speed", "rfWMSpe");
        Copy(_latestWheelValues, "wheel_lb_speed", "lbWMSpe");
        Copy(_latestWheelValues, "wheel_rb_speed", "rbWMSpe");
        Copy(_latestCuttingValues, "cutter_left_rpm", "lKMSpe", "leftRpm");
        Copy(_latestCuttingValues, "cutter_right_rpm", "rKMSpe", "rightRpm");
        return result;
    }

    private void SetComplexScenarioButtonsEnabled(bool enabled)
    {
        foreach (var button in FindVisualChildrenForCharts<System.Windows.Controls.Button>(ComplexTestsTab))
        {
            if (button.Tag is null || !Enum.TryParse<ComplexScenarioKind>(button.Tag.ToString(), out _)) continue;
            button.IsEnabled = enabled;
        }
    }

    public void SetLogDownloadState(bool active, string text, double? progress = null)
    {
        DownloadLogsButton.IsEnabled = !active;
        DownloadLogsPrimaryButton.IsEnabled = !active;
        DownloadAndAnalyzeButton.IsEnabled = !active;
        CancelDownloadButton.IsEnabled = active;
        LogProgressText.Text = text;
        LogProgress.IsIndeterminate = active && progress is null;
        AnalysisStatusText.Text = text;
        AnalysisStatusText.Foreground = (MediaBrush)FindResource(active ? "WarnBrush" : "AccentBrush");
        AnalysisOverallProgressText.Text = active ? "Общий прогресс: получение архива" : "Общий прогресс: готово";
        AnalysisOperationProgressText.Text = text;
        AnalysisOperationProgressBar.IsIndeterminate = active && progress is null;
        CancelAnalysisButton.IsEnabled = active;
        if (progress is not null)
        {
            LogProgress.IsIndeterminate = false;
            LogProgress.Value = Math.Clamp(progress.Value, 0, 100);
            AnalysisOperationProgressBar.IsIndeterminate = false;
            AnalysisOperationProgressBar.Value = Math.Clamp(progress.Value, 0, 100);
            AnalysisProgressBar.Value = Math.Clamp(progress.Value, 0, 100);
        }
    }

    public void SetLogFolder(string path) => LogFolderBox.Text = path;
    public void SetBindIp(string path) => BindIpBox.Text = path;

    private void UpdateWheelCards(NodeTelemetrySnapshot snapshot)
    {
        foreach (var item in snapshot.Values) _latestWheelValues[item.Key] = item.Value;
        RefreshWheelCards();
    }

    private void RefreshWheelCards()
    {
        void Wheel(string prefix, System.Windows.Controls.TextBlock target)
        {
            var numericSpeed = SignedWheelSpeed(prefix);
            var hasSpeed = _latestWheelValues.ContainsKey(prefix + "WMSpe");
            var speed = hasSpeed ? numericSpeed.ToString("+0.0;-0.0;0.0") : "—";
            var temperature = TryTemperature(_latestWheelValues, prefix + "WMTemp");
            var phaseCurrent = _latestWheelValues.TryGetValue(prefix + "WMCur", out var currentValue)
                ? Math.Abs(currentValue) : (double?)null;
            SetMotorMetricReadout(target, $"➤ {speed} м/с", phaseCurrent, temperature,
                hasSpeed ? numericSpeed : null);
            target.ToolTip = phaseCurrent is null
                ? "Phase Current RAW: N/A — WMCur не получен"
                : $"Firmware-confirmed {prefix} MotorPhaseCurrent = {phaseCurrent.Value:0.000} RAW";
        }
        Wheel("lf", WheelLfText);
        Wheel("rf", WheelRfText);
        Wheel("lb", WheelLbText);
        Wheel("rb", WheelRbText);
        UpdateWheelGauge(WheelLfGauge, "lf");
        UpdateWheelGauge(WheelRfGauge, "rf");
        UpdateWheelGauge(WheelLbGauge, "lb");
        UpdateWheelGauge(WheelRbGauge, "rb");
        RefreshDriveBalanceCard();

        void UpdateWheelGauge(TelemetryGauge gauge, string prefix)
        {
            var speed = _latestWheelValues.TryGetValue(prefix + "WMSpe", out var value) ? value : 0;
            gauge.Value = Math.Abs(speed);
            gauge.Direction = Math.Sign(speed == 0 ? 1 : speed);
            gauge.SecondaryValue = Math.Clamp(Math.Abs(speed) / 1.2d * 100d, 0, 100);
            gauge.IsActive = Math.Abs(speed) > 0.01 || _wheelControlRunning;
        }
    }

    private void RefreshDriveBalanceCard()
    {
        var lf = SignedWheelSpeed("lf");
        var rf = SignedWheelSpeed("rf");
        var lr = SignedWheelSpeed("lb");
        var rr = SignedWheelSpeed("rb");
        var leftAverage = (lf + lr) / 2d;
        var rightAverage = (rf + rr) / 2d;
        var sideDelta = rightAverage - leftAverage;
        var reference = (Math.Abs(leftAverage) + Math.Abs(rightAverage)) / 2d;
        var balancePercent = reference > 0.001 ? Math.Abs(sideDelta) / reference * 100d : 0d;
        var wAng = FiniteValue(_latestWheelValues, "WAng");
        var wAngDeg = wAng is null ? (double?)null : wAng.Value * 180d / Math.PI;
        RefreshAngularDriftGraphic(wAng, leftAverage, rightAverage);

        WheelDriveBalanceText.Text =
            $"Side delta {sideDelta:+0.000;-0.000;0.000} m/s · Balance error {balancePercent:0.0}%\\n" +
            $"Angular drift {(wAng is null ? "—" : wAng.Value.ToString("+0.0000;-0.0000;0.0000", CultureInfo.InvariantCulture))} rad/s" +
            (wAngDeg is null ? string.Empty : $" · {wAngDeg.Value:+0.00;-0.00;0.00} °/s");
    }

    private void RefreshAngularDriftGraphic(double? angularDrift, double? leftAverage = null, double? rightAverage = null)
    {
        if (WheelAngularDriftScale is null) return;
        var width = WheelAngularDriftScale.ActualWidth;
        if (width <= 0) return;

        var value = angularDrift is { } raw && double.IsFinite(raw) ? raw : 0d;
        var ratio = Math.Clamp(Math.Abs(value) / 0.5d, 0d, 1d);
        var halfWidth = Math.Max(0d, width / 2d - 8d);
        WheelAngularDriftLeftBar.Width = value < 0 ? halfWidth * ratio : 0d;
        WheelAngularDriftRightBar.Width = value > 0 ? halfWidth * ratio : 0d;

        if (WheelAngularDriftLeftValue is not null)
            WheelAngularDriftLeftValue.Text = leftAverage is { } left
                ? $"LEFT AVG {left:+0.000;-0.000;0.000} m/s"
                : "LEFT AVG —";
        if (WheelAngularDriftRightValue is not null)
            WheelAngularDriftRightValue.Text = rightAverage is { } right
                ? $"RIGHT AVG {right:+0.000;-0.000;0.000} m/s"
                : "RIGHT AVG —";
    }

    private void WheelAngularDriftScale_SizeChanged(object sender, System.Windows.SizeChangedEventArgs e) =>
        RefreshAngularDriftGraphic(FiniteValue(_latestWheelValues, "WAng"),
            (SignedWheelSpeed("lf") + SignedWheelSpeed("lb")) / 2d,
            (SignedWheelSpeed("rf") + SignedWheelSpeed("rb")) / 2d);

    private async Task InvokeAsync(Func<Task>? action)
    {
        if (action is not null) await action();
    }

    private void NavigateModeButton_Click(object sender, RoutedEventArgs e)
    {
        var mode = (sender as System.Windows.Controls.Button)?.Tag?.ToString();
        NodeTabs.SelectedItem = mode switch
        {
            "monitor" => NodeTabs.Items[1],
            "testing" => TestingLabTab,
            "stress" => StressTestTab,
            "charging" => ChargingTestTab,
            "discharge" => DischargeTestTab,
            "wheel" => WheelTestTab,
            "cutting" => CuttingTab,
            "lift" => LiftTestTab,
            "positioning" or "rtk" => PositioningTestTab,
            "electronics" => SystemMonitorTab,
            "battery" => SystemMonitorTab,
            "history" or "errors" => ErrorHistoryTab,
            "ai" => AiDiagnosticsTab,
            "forensic" => ForensicLabTab,
            _ => NodeTabs.SelectedItem
        };
        if (mode == "battery")
            Dispatcher.InvokeAsync(() => ElectronicsBatteryCard.BringIntoView(),
                System.Windows.Threading.DispatcherPriority.Loaded);
        if (!string.IsNullOrWhiteSpace(mode)) NavigationChanged?.Invoke(mode);
    }

    private async void StartComplexScenarioButton_Click(object sender, RoutedEventArgs e)
    {
        if (_complexRecording)
        {
            RestoreComplexTestWindow();
            return;
        }
        var tag = (sender as System.Windows.Controls.Button)?.Tag?.ToString();
        if (!Enum.TryParse<ComplexScenarioKind>(tag, out var kind)) return;
        var usesMotors = kind is ComplexScenarioKind.CuttingStartStop or ComplexScenarioKind.WheelDynamics or
            ComplexScenarioKind.PowerStability or ComplexScenarioKind.LiftCycle;
        var title = kind switch
        {
            ComplexScenarioKind.CuttingStartStop => "Пуск и остановка ножей",
            ComplexScenarioKind.WheelDynamics => "Динамика колёс",
            ComplexScenarioKind.ParkingCharge => "Парковка и начало зарядки",
            ComplexScenarioKind.PowerStability => "Стабильность питания под нагрузкой",
            ComplexScenarioKind.PositionRecovery => "RTK, VIO и LiDAR",
            ComplexScenarioKind.LiftCycle => "Циклический тест подъёмного механизма",
            _ => "Стабильность контроллеров и связи"
        };
        try
        {
            var request = new ComplexScenarioRequest(kind, title);
            if (kind == ComplexScenarioKind.PositionRecovery)
            {
                var clientLora = ClientLoraNumberBox.Text.Trim();
                var testLora = TestLoraNumberBox.Text.Trim();
                var switchLora = TemporaryLoraSwitchCheckBox.IsChecked == true;
                if (switchLora && (!IsValidLoraNumber(clientLora) || !IsValidLoraNumber(testLora)))
                {
                    MessageBox.Show(WpfApplication.Current.MainWindow ?? this,
                        "Для временной замены укажите исходный LoRa клиента и LoRa тестовой RTK. Разрешены цифры, точки, дефисы и двоеточия.",
                        "RTK / VIO / LiDAR", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                if (!string.IsNullOrWhiteSpace(testLora))
                {
                    _positioningSettings.TestLoraNumber = testLora;
                    TestLoraNumberBox.Text = testLora;
                }
                if (!string.IsNullOrWhiteSpace(clientLora))
                    _positioningSettings.LastClientLoraByRobot[_robotIdentity.StableKey] = clientLora;
                _positioningSettingsStore.Save(_positioningSettings);
                request = request with
                {
                    ClientLoraNumber = string.IsNullOrWhiteSpace(clientLora) ? null : clientLora,
                    TestLoraNumber = string.IsNullOrWhiteSpace(testLora) ? null : testLora,
                    TemporarilySwitchLora = switchLora
                };
            }
            if (kind == ComplexScenarioKind.ParkingCharge)
            {
                if (!int.TryParse(ParkingCyclesBox.Text, out var parkingCycles) || parkingCycles is < 1 or > 100 ||
                    !int.TryParse(ParkingStabilitySecondsBox.Text, out var stabilitySeconds) || stabilitySeconds is < 5 or > 300 ||
                    !double.TryParse(ParkingExitDistanceBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var exitDistance) || exitDistance is < 0.2 or > 5.0 ||
                    !double.TryParse(ParkingExitSpeedBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var exitSpeed) || exitSpeed is < 0.2 or > 0.5)
                {
                    MessageBox.Show(WpfApplication.Current.MainWindow ?? this,
                        "Проверьте параметры: циклы 1–100, стабильность 5–300 с, выезд 0.2–5.0 м, скорость 0.2–0.5 м/с.",
                        "Парковка и начало зарядки", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                request = request with
                {
                    ParkingCycles = parkingCycles,
                    ParkingChargeStabilitySeconds = stabilitySeconds,
                    ParkingExitDistanceMeters = exitDistance,
                    ParkingExitSpeed = exitSpeed
                };
            }
            if (kind == ComplexScenarioKind.LiftCycle)
            {
                if (!int.TryParse(ComplexLiftMinimumBox.Text, out var minimum) || minimum < _liftMinimum || minimum > _liftMaximum ||
                    !int.TryParse(ComplexLiftMaximumBox.Text, out var maximum) || maximum < _liftMinimum || maximum > _liftMaximum ||
                    maximum <= minimum ||
                    !int.TryParse(ComplexLiftStepBox.Text, out var step) || step is < 1 or > 45 ||
                    !int.TryParse(ComplexLiftCyclesBox.Text, out var cycles) || cycles is < 1 or > 100 ||
                    !int.TryParse(ComplexLiftPauseBox.Text, out var pause) || pause is < 0 or > 30)
                {
                    MessageBox.Show(WpfApplication.Current.MainWindow ?? this,
                        $"Проверьте параметры: диапазон {_liftMinimum}–{_liftMaximum} мм, минимум меньше максимума, шаг 1–45 мм, циклы 1–100, пауза 0–30 с.",
                        "Циклический тест подъёма", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                request = new ComplexScenarioRequest(kind, title, minimum, maximum, step, cycles, pause);
            }
            var warning = kind switch
            {
                ComplexScenarioKind.CuttingStartStop =>
                    "Приложение автоматически запустит и остановит оба режущих диска, измерит разгон, установившиеся обороты и выбег.",
                ComplexScenarioKind.WheelDynamics =>
                    "Приложение автоматически запустит колёса вперёд, изменит скорость, остановит их и выполнит реверс.",
                ComplexScenarioKind.ParkingCharge =>
                    $"Запрашивается {request.ParkingCycles} стендовый цикл(ов): док → плавный выезд колёсами до {request.ParkingExitDistanceMeters:0.0} м → остановка → PARK → зарядка. Расчётное время {request.ParkingExitDistanceMeters / request.ParkingExitSpeed:0.0} с; остановка по измеренному WLine. Нужна свободная зона перед станцией.",
                ComplexScenarioKind.PowerStability =>
                    "Сценарий последовательно включит колёса и режущие моторы, затем создаст совместную нагрузку на питание.",
                ComplexScenarioKind.LiftCycle =>
                    $"Подъёмный механизм автоматически выполнит {request.LiftCycles} циклов в диапазоне {request.LiftMinimum}–{request.LiftMaximum} мм.",
                ComplexScenarioKind.PositionRecovery =>
                    request.TemporarilySwitchLora
                        ? $"Начнётся запись RTK, VIO, Fusion/VSLAM и LiDAR. Запрошена временная тестовая RTK {request.TestLoraNumber}; исходный LoRa {request.ClientLoraNumber} должен быть возвращён при любом завершении."
                        : "Начнётся запись RTK, VIO, Fusion/VSLAM и LiDAR без изменения привязки LoRa.",
                _ =>
                    "Начнётся высокочастотная проверка контроллеров, ответов и пропусков телеметрии."
            };
            if (!usesMotors && kind != ComplexScenarioKind.ParkingCharge)
            {
                var confirmation = new TestConfirmationDialog(title, warning, false)
                {
                    Owner = WpfApplication.Current.MainWindow ?? this
                };
                if (confirmation.ShowDialog() != true) return;
            }

            // Parking and lift-cycle are launched from their dedicated workspace tabs.
            // Other legacy complex scenarios still use the dedicated scenario window.
            if (kind is not (ComplexScenarioKind.ParkingCharge or ComplexScenarioKind.LiftCycle) &&
                !TryOpenComplexTestWindow(request)) return;
            if (StartComplexScenarioRequested is null)
                throw new InvalidOperationException("Обработчик автоматического сценария не подключён.");
            await StartComplexScenarioRequested(request);
        }
        catch (Exception error)
        {
            ComplexScenarioStatusText.Text = $"Сценарий завершён с ошибкой: {error.Message}";
            ComplexScenarioStatusText.Foreground = (MediaBrush)FindResource("ErrorBrush");
            _complexTestWindow?.Complete("FAIL", $"Тест не запущен или был прерван: {error.Message}");
            StopComplexScenarioButton.IsEnabled = false;
            SetComplexScenarioButtonsEnabled(true);
            ShowComplexTestError("Комплексный тест не запущен", error);
        }
    }

    private static bool IsValidLoraNumber(string value) =>
        value.Length is >= 3 and <= 64 && value.All(character =>
            char.IsDigit(character) || character is '.' or '-' or ':' or '_');

    private bool TryOpenComplexTestWindow(ComplexScenarioRequest request)
    {
        try
        {
            var previous = _complexTestWindow;
            if (previous is not null)
            {
                previous.Close();
                if (ReferenceEquals(_complexTestWindow, previous)) _complexTestWindow = null;
            }

            var window = new ComplexTestWindow(request)
            {
                ShowActivated = true,
                WindowStartupLocation = WindowStartupLocation.Manual,
                WindowState = WindowState.Normal,
                Width = 980,
                Height = 760,
                MinWidth = 760,
                MinHeight = 560
            };
            var mainWindow = WpfApplication.Current?.MainWindow;
            if (mainWindow is { IsLoaded: true })
            {
                window.Owner = mainWindow;
                window.Width = Math.Max(760, mainWindow.ActualWidth * 0.62);
                window.Height = Math.Max(560, mainWindow.ActualHeight - 70);
                window.Left = mainWindow.Left + mainWindow.ActualWidth - window.Width - 12;
                window.Top = mainWindow.Top + 35;
            }
            else
            {
                window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }

            window.StopRequested += async () =>
            {
                if (StopComplexScenarioRequested is not null) await StopComplexScenarioRequested();
            };
            window.Closed += (_, _) =>
            {
                if (!ReferenceEquals(_complexTestWindow, window)) return;
                _complexTestWindow = null;
                if (_complexRecording && StopComplexScenarioRequested is not null)
                    _ = StopComplexScenarioRequested();
            };

            _complexTestWindow = window;
            window.Show();
            RestoreComplexTestWindow();
            _ = window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,
                new Action(() =>
                {
                    if (!window.IsVisible) return;
                    if (window.WindowState == WindowState.Minimized)
                        window.WindowState = WindowState.Normal;
                    window.Activate();
                    window.Focus();
                }));

            if (window.IsReady) return true;
            var initializationError = window.InitializationException ??
                                      new InvalidOperationException("Неизвестная ошибка инициализации окна.");
            ShowComplexTestError("Интерфейс комплексного теста не инициализирован", initializationError);
            return false;
        }
        catch (Exception error)
        {
            _complexTestWindow = null;
            ShowComplexTestError("Не удалось открыть окно комплексного теста", error);
            return false;
        }
    }

    public async Task StartDedicatedComplexScenarioAsync(ComplexScenarioRequest request)
    {
        if (_complexRecording)
        {
            RestoreComplexTestWindow();
            return;
        }

        // Navigation only: the dedicated workspace tab must not start a test.
        // The operator starts the scenario explicitly with its tab button.
        ShowAndActivate(WpfApplication.Current?.MainWindow ?? this,
            request.Kind == ComplexScenarioKind.ParkingCharge ? "parking" : "lift-cycle");
    }

    private void RestoreComplexTestWindow()
    {
        var window = _complexTestWindow;
        if (window is null)
        {
            MessageBox.Show(WpfApplication.Current?.MainWindow ?? this,
                "Комплексный сценарий уже отмечен как выполняющийся, но его окно недоступно. Нажмите «НЕМЕДЛЕННО ОСТАНОВИТЬ» и запустите тест повторно.",
                "Комплексные тесты", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            if (!window.IsVisible) window.Show();
            if (window.WindowState == WindowState.Minimized)
                window.WindowState = WindowState.Normal;
            window.Activate();
            window.Focus();
        }
        catch (Exception error)
        {
            ShowComplexTestError("Не удалось восстановить окно комплексного теста", error);
        }
    }

    private void ShowComplexTestError(string title, Exception error)
    {
        var logPath = SaveComplexTestError(error);
        var logText = string.IsNullOrWhiteSpace(logPath) ? string.Empty : $"\n\nДиагностический журнал:\n{logPath}";
        MessageBox.Show(WpfApplication.Current?.MainWindow ?? this,
            $"{error.Message}{logText}", title, MessageBoxButton.OK, MessageBoxImage.Error);
    }

    private static string? SaveComplexTestError(Exception error)
    {
        try
        {
            var folder = Path.Combine(AppPaths.Root, "Diagnostics");
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, "complex-test-errors.log");
            File.AppendAllText(path,
                $"[{DateTimeOffset.Now:O}] ComplexTestWindow{Environment.NewLine}{error}{Environment.NewLine}{Environment.NewLine}");
            return path;
        }
        catch
        {
            return null;
        }
    }

    private async void StopComplexScenarioButton_Click(object sender, RoutedEventArgs e)
    {
        StopComplexScenarioButton.IsEnabled = false;
        ComplexScenarioStatusText.Text = "Запрошена безопасная остановка всех этапов…";
        if (StopComplexScenarioRequested is not null) await StopComplexScenarioRequested();
    }

    private async void ParkingCancelButton_Click(object sender, RoutedEventArgs e)
    {
        ParkingCancelButton.IsEnabled = false;
        if (StopComplexScenarioRequested is not null) await StopComplexScenarioRequested();
        ResetParkingTestUi();
    }

    private void ResetParkingTestUi()
    {
        ParkingStageGrid.ItemsSource = null;
        _parkingStageView = null;
        ParkingLiveStageText.Text = "Тест отменён. Готов к запуску.";
        ParkingLiveDetailsText.Text = "Счётчики и состояние парковочного цикла сброшены.";
        ParkingProgressSummaryText.Text = "0% · 0/0 этапов";
        ParkingProgressBar.Value = 0;
    }

    private async void SyncButton_Click(object sender, RoutedEventArgs e) => await InvokeAsync(SyncRequested);
    private async void SnapshotButton_Click(object sender, RoutedEventArgs e) => await InvokeAsync(SnapshotRequested);
    private async void BatteryButton_Click(object sender, RoutedEventArgs e) => await InvokeAsync(BatteryRequested);
    private async void WheelsButton_Click(object sender, RoutedEventArgs e) => await InvokeAsync(WheelsRequested);
    private async void CuttersButton_Click(object sender, RoutedEventArgs e) => await InvokeAsync(CuttersRequested);
    private async void LiftButton_Click(object sender, RoutedEventArgs e) => await InvokeAsync(LiftRequested);
    private async void ErrorHistoryButton_Click(object sender, RoutedEventArgs e) => await InvokeAsync(ErrorHistoryRequested);
    private async void LidarModelButton_Click(object sender, RoutedEventArgs e)
    {
        LidarStatusText.Text = "Запрашиваю модель и активирую мост LiDAR…";
        LidarHealthBorder.BorderBrush = (MediaBrush)FindResource("WarnBrush");
        await InvokeAsync(LidarModelRequested);
    }

    private async void LidarHealthButton_Click(object sender, RoutedEventArgs e)
    {
        LidarStatusText.Text = "Запрашиваю состояние LiDAR; для LUBA 3 выполняется совместимый повтор…";
        LidarHealthBorder.BorderBrush = (MediaBrush)FindResource("WarnBrush");
        await InvokeAsync(LidarHealthRequested);
    }

    private async void LidarUartButton_Click(object sender, RoutedEventArgs e)
    {
        LidarStatusText.Text = "Запущен UART-тест LiDAR…";
        LidarHealthBorder.BorderBrush = (MediaBrush)FindResource("WarnBrush");
        await InvokeAsync(LidarUartRequested);
    }

    private void LiftHeightSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (IsLoaded) UpdateLiftRulerVisual(e.NewValue, _lastLiftHeight);
        if (_suppressLiftSliderCommand || !IsLoaded || LiftHeightRequested is null) return;
        QueueLiftHeightCommand((int)Math.Round(e.NewValue), immediate: false);
    }

    private void BuildLiftRuler()
    {
        LiftRulerTicksCanvas.Children.Clear();
        for (var height = 70; height >= 25; height--)
        {
            var y = LiftHeightToY(height);
            var major = height % 5 == 0;
            var line = new System.Windows.Shapes.Line
            {
                X1 = major ? 54 : 76,
                X2 = 126,
                Y1 = y,
                Y2 = y,
                Stroke = new SolidColorBrush(major ? MediaColor.FromRgb(125, 211, 252) : MediaColor.FromRgb(73, 98, 126)),
                StrokeThickness = major ? 1.6 : 0.8
            };
            LiftRulerTicksCanvas.Children.Add(line);
            if (!major) continue;
            var label = new System.Windows.Controls.TextBlock
            {
                Text = $"{height} мм",
                Foreground = (MediaBrush)FindResource("MutedBrush"),
                FontSize = 11
            };
            System.Windows.Controls.Canvas.SetLeft(label, 4);
            System.Windows.Controls.Canvas.SetTop(label, y - 8);
            LiftRulerTicksCanvas.Children.Add(label);
        }
    }

    private static double LiftHeightToY(double height) => 18 + (70 - Math.Clamp(height, 25, 70)) / 45d * 245;

    private static int LiftYToHeight(double y) =>
        (int)Math.Round(70 - (Math.Clamp(y, 18, 263) - 18) / 245d * 45);

    private void UpdateLiftRulerVisual(double target, double? actual)
    {
        var targetY = LiftHeightToY(target);
        LiftTargetMarkerTranslate.Y = targetY - 18;
        LiftTargetMarkerTextTranslate.Y = Math.Clamp(targetY - 42, -12, 221);
        LiftTargetMarkerText.Text = $"цель {target:0.0} мм";
        LiftTargetVisualText.Text = $"Цель {target:0.0} мм";
        LiftActualVisualText.Text = actual is { } currentHeight ? $"Фактически {currentHeight:0.0} мм" : "Фактически —";
        if (actual is null)
        {
            LiftActualVisualText.Text = "Нет данных";
            LiftActualMarkerText.Text = "— мм";
            LiftDeckBody.Opacity = 0.45;
            LiftMovementRangeFill.Visibility = Visibility.Collapsed;
            SetPulsing(LiftMovementRangeFill, false, 0.55);
            UpdateLiftDirectionAnimation(0, null);
            return;
        }
        var actualY = LiftHeightToY(actual.Value);
        var delta = Math.Abs(target - actual.Value);
        LiftDeckTranslate.Y = actualY - 25;
        LiftActualMarkerTranslate.Y = actualY - 15;
        LiftActualVisualText.Text = $"{actual.Value:0.0} мм";
        LiftActualMarkerText.Text = $"{actual.Value:0.0} мм";
        System.Windows.Controls.Canvas.SetTop(LiftMovementRangeFill, Math.Min(targetY, actualY));
        LiftMovementRangeFill.Height = Math.Abs(targetY - actualY);
        LiftMovementRangeFill.Visibility = delta > 0.25 ? Visibility.Visible : Visibility.Collapsed;
        LiftDeckBody.Opacity = 1;
        var reached = delta <= 1.0;
        LiftActualMarker.BorderBrush = (MediaBrush)FindResource(reached ? "AccentBrush" : "ErrorBrush");
    }

    private void UpdateLiftDirectionAnimation(double speed, double? actualHeight)
    {
        var movingUp = actualHeight is not null && speed >= 0.2;
        var movingDown = actualHeight is not null && speed <= -0.2;
        var actualY = actualHeight is null ? 130 : LiftHeightToY(actualHeight.Value);
        System.Windows.Controls.Canvas.SetTop(LiftUpArrow, Math.Clamp(actualY - 52, 0, 235));
        System.Windows.Controls.Canvas.SetTop(LiftDownArrow, Math.Clamp(actualY + 24, 0, 245));
        LiftUpArrow.Visibility = movingUp ? Visibility.Visible : Visibility.Collapsed;
        LiftDownArrow.Visibility = movingDown ? Visibility.Visible : Visibility.Collapsed;
        SetPulsing(LiftUpArrow, movingUp, 0.38);
        SetPulsing(LiftDownArrow, movingDown, 0.38);
        var delta = actualHeight is null ? 0 : Math.Abs(LiftHeightSlider.Value - actualHeight.Value);
        var commandPending = _lastLiftCommandAt is not null &&
                             DateTimeOffset.Now - _lastLiftCommandAt.Value <= TimeSpan.FromSeconds(6);
        var animateRange = actualHeight is not null && delta > 1.0 &&
                           (movingUp || movingDown || commandPending);
        SetPulsing(LiftMovementRangeFill, animateRange, 0.55);
        if (!animateRange) LiftMovementRangeFill.Opacity = 0.55;
    }

    private void LiftDeckRuler_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        _liftRulerDragging = true;
        LiftDeckCanvas.CaptureMouse();
        ApplyLiftRulerPointer(e.GetPosition(LiftDeckCanvas).Y);
        e.Handled = true;
    }

    private void LiftDeckRuler_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_liftRulerDragging || e.LeftButton != System.Windows.Input.MouseButtonState.Pressed) return;
        ApplyLiftRulerPointer(e.GetPosition(LiftDeckCanvas).Y);
    }

    private void LiftDeckRuler_MouseLeftButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (!_liftRulerDragging) return;
        _liftRulerDragging = false;
        LiftDeckCanvas.ReleaseMouseCapture();
        ApplyLiftRulerPointer(e.GetPosition(LiftDeckCanvas).Y);
        QueueLiftHeightCommand((int)Math.Round(LiftHeightSlider.Value), immediate: true);
        e.Handled = true;
    }

    private void ApplyLiftRulerPointer(double y)
    {
        var height = LiftYToHeight(y);
        _suppressLiftSliderCommand = true;
        LiftHeightSlider.Value = height;
        _suppressLiftSliderCommand = false;
        UpdateLiftRulerVisual(height, _lastLiftHeight);
        LiftCommandStatusText.Foreground = (MediaBrush)FindResource("WarnBrush");
        LiftCommandStatusText.Text = $"Выбрано {height} мм · отпустите кнопку мыши для отправки.";
    }

    private void AdjustLiftHeightButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not WpfButton { Tag: string raw } ||
            !double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var delta)) return;
        var target = Math.Clamp(LiftHeightSlider.Value + delta,
            LiftHeightSlider.Minimum, LiftHeightSlider.Maximum);
        _suppressLiftSliderCommand = true;
        LiftHeightSlider.Value = target;
        _suppressLiftSliderCommand = false;
        QueueLiftHeightCommand((int)Math.Round(target), immediate: true);
    }

    private void SetLiftPresetButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not WpfButton { Tag: string raw } ||
            !double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var target)) return;
        target = Math.Clamp(target, LiftHeightSlider.Minimum, LiftHeightSlider.Maximum);
        _suppressLiftSliderCommand = true;
        LiftHeightSlider.Value = target;
        _suppressLiftSliderCommand = false;
        QueueLiftHeightCommand((int)Math.Round(target), immediate: true);
    }

    private void QueueLiftHeightCommand(int height, bool immediate)
    {
        _liftCommandDebounce?.Cancel();
        _liftCommandDebounce?.Dispose();
        _liftCommandDebounce = new CancellationTokenSource();
        _lastLiftCommandTarget = height;
        _lastLiftCommandAt = DateTimeOffset.Now;
        UpdateLiftRulerVisual(height, _lastLiftHeight);
        if (_lastLiftHeight is not null && Math.Abs(height - _lastLiftHeight.Value) > 1.0)
            SetPulsing(LiftMovementRangeFill, true, 0.55);
        LiftCommandStatusText.Foreground = (MediaBrush)FindResource("WarnBrush");
        LiftCommandStatusText.Text = immediate
            ? $"Применяю {height} мм…"
            : $"Выбрано {height} мм · команда будет отправлена автоматически…";
        _ = SendLiftHeightAfterDelayAsync(height, immediate ? 0 : 280, _liftCommandDebounce.Token);
    }

    private async Task SendLiftHeightAfterDelayAsync(int height, int delayMilliseconds, CancellationToken token)
    {
        try
        {
            if (delayMilliseconds > 0) await Task.Delay(delayMilliseconds, token);
            await ExecuteLiftHeightAsync(height, token);
        }
        catch (OperationCanceledException) { }
    }

    private async Task ExecuteLiftHeightAsync(int height, CancellationToken token)
    {
        if (LiftHeightRequested is null)
        {
            LiftCommandStatusText.Foreground = (MediaBrush)FindResource("ErrorBrush");
            LiftCommandStatusText.Text = "ОШИБКА UI · обработчик liftMotorSet не подключён";
            MessageBox.Show(WpfApplication.Current.MainWindow ?? this,
                "Обработчик управления подъёмом не подключён к рабочему пространству робота.",
                "Установка высоты", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        var gateEntered = false;
        try
        {
            await _liftCommandGate.WaitAsync(token);
            gateEntered = true;
            token.ThrowIfCancellationRequested();
            LiftCommandStatusText.Foreground = (MediaBrush)FindResource("WarnBrush");
            LiftCommandStatusText.Text = $"Отправляю {height} мм · проверяю PDT и ожидаю ответ…";
            _lastLiftCommandTarget = height;
            _lastLiftCommandAt = DateTimeOffset.Now;
            await LiftHeightRequested(height);
            if (token.IsCancellationRequested) return;
            LiftCommandStatusText.Foreground = (MediaBrush)FindResource("AccentBrush");
            LiftCommandStatusText.Text = $"Задано {height} мм · ожидаю подтверждение фактического положения.";
        }
        catch (OperationCanceledException) { }
        catch (Exception error)
        {
            SetPulsing(LiftMovementRangeFill, false, 0.55);
            LiftCommandStatusText.Foreground = (MediaBrush)FindResource("ErrorBrush");
            LiftCommandStatusText.Text = $"Команда не выполнена: {error.Message}";
            MessageBox.Show(WpfApplication.Current.MainWindow ?? this, error.Message,
                "Установка высоты", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            if (gateEntered) _liftCommandGate.Release();
        }
    }

    private async void StartLiftCycleButton_Click(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(LiftCycleCountBox.Text, out var cycles) || cycles is < 1 or > 100)
        {
            MessageBox.Show(WpfApplication.Current.MainWindow ?? this, "Количество циклов должно быть от 1 до 100.", "Тест подъёма",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (!int.TryParse(LiftCyclePauseBox.Text, out var pauseSeconds) || pauseSeconds is < 0 or > 30)
        {
            MessageBox.Show(WpfApplication.Current.MainWindow ?? this, "Пауза должна быть от 0 до 30 секунд.", "Тест подъёма",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (!int.TryParse(LiftCycleStepBox.Text, out var stepMillimeters) || stepMillimeters is < 1 or > 45)
        {
            MessageBox.Show(WpfApplication.Current.MainWindow ?? this, "Шаг должен быть целым числом от 1 до 45 мм.", "Тест подъёма",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (LiftCycleRequested is null) return;
        await LiftCycleRequested(cycles, pauseSeconds, stepMillimeters);
    }

    private async void StopLiftCycleButton_Click(object sender, RoutedEventArgs e) =>
        await InvokeAsync(StopLiftCycleRequested);

    private async void StartCuttersButton_Click(object sender, RoutedEventArgs e)
    {
        if (StartCuttersRequested is null)
        {
            SetCuttingRunState(false, "ОШИБКА UI · обработчик запуска ножей не подключён", true);
            MessageBox.Show(WpfApplication.Current.MainWindow ?? this,
                "Обработчик запуска ножей не подключён к рабочему пространству робота.",
                "Тест ножей", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        await StartCuttersRequested.Invoke();
    }

    private async void StopCuttersButton_Click(object sender, RoutedEventArgs e) =>
        await InvokeAsync(StopCuttersRequested);

    private async void WheelForwardButton_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        e.Handled = true;
        await WheelButtonDownAsync(+1, e.ClickCount);
    }

    private async void WheelForwardButton_MouseLeftButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        e.Handled = true;
        await WheelButtonUpAsync(+1);
    }

    private async void WheelBackwardButton_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        e.Handled = true;
        await WheelButtonDownAsync(-1, e.ClickCount);
    }

    private async void WheelBackwardButton_MouseLeftButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        e.Handled = true;
        await WheelButtonUpAsync(-1);
    }

    private async Task WheelButtonDownAsync(int direction, int clickCount)
    {
        _wheelSpeedChangeCancellation?.Cancel();

        if (clickCount >= 2)
        {
            _wheelPressActive = false;
            if (_wheelPersistent && _wheelHeldDirection == direction)
            {
                _wheelPersistent = false;
                await InvokeAsync(StopWheelsRequested);
                return;
            }

            if (_wheelPersistent && _wheelHeldDirection != direction)
            {
                // The opposite direction is an explicit cancellation, never an
                // implicit reversal while the robot is moving continuously.
                _wheelPersistent = false;
                await InvokeAsync(StopWheelsRequested);
                return;
            }

            _wheelPersistent = true;
            _wheelHeldDirection = direction;
            // The first click may still be awaiting wheelSet confirmation.
            // Keep the persistent intent; its completion will update the status.
            if (_wheelStartPending) return;
            await StartWheelDirectionAsync(direction);
            return;
        }

        if (_wheelStartPending) return;

        if (_wheelPersistent)
        {
            if (_wheelHeldDirection == direction) return;
            _wheelPersistent = false;
            _wheelPressActive = false;
            await InvokeAsync(StopWheelsRequested);
            return;
        }

        _wheelHeldDirection = direction;
        _wheelPressActive = true;
        await StartWheelDirectionAsync(direction);
    }

    private async Task WheelButtonUpAsync(int direction)
    {
        if (!_wheelPressActive || _wheelPersistent || _wheelHeldDirection != direction) return;
        _wheelPressActive = false;
        await InvokeAsync(StopWheelsRequested);
    }

    private async Task StartWheelDirectionAsync(int direction)
    {
        var signedSpeed = direction > 0 ? WheelSpeedSlider.Value : -WheelSpeedSlider.Value;
        _wheelCommandDirection = direction > 0 ? "Вперёд" : "Назад";

        if (_wheelControlRunning)
        {
            if (WheelCommandChanged is not null)
                await WheelCommandChanged.Invoke(signedSpeed);
            return;
        }

        var request = direction > 0 ? WheelForwardRequested : WheelBackwardRequested;
        if (request is null)
        {
            SetWheelRunState(false, "ОШИБКА UI · обработчик запуска колёс не подключён", true);
            MessageBox.Show(WpfApplication.Current.MainWindow ?? this,
                "Обработчик запуска колёс не подключён к рабочему пространству робота.",
                "Тест колёс", MessageBoxButton.OK, MessageBoxImage.Error);
            _wheelPersistent = false;
            return;
        }

        _wheelStartPending = true;
        WheelForwardButton.IsEnabled = WheelBackwardButton.IsEnabled = false;
        WheelStopButton.IsEnabled = true;
        try
        {
            await request.Invoke(WheelSpeedSlider.Value);
            if (_wheelControlRunning)
            {
                var mode = _wheelPersistent ? " · ПОСТОЯННЫЙ РЕЖИМ" : " · УДЕРЖАНИЕ";
                SetWheelRunState(true,
                    $"КОЛЁСА ЗАПУЩЕНЫ {(direction > 0 ? "ВПЕРЁД" : "НАЗАД")} · скорость {WheelSpeedSlider.Value:0.0}{mode}");
            }
        }
        finally
        {
            _wheelStartPending = false;
            WheelForwardButton.IsEnabled = true;
            WheelBackwardButton.IsEnabled = true;
            WheelStopButton.IsEnabled = _wheelControlRunning;
        }
    }

    private async void WheelStopButton_Click(object sender, RoutedEventArgs e)
    {
        _wheelSpeedChangeCancellation?.Cancel();
        _wheelPersistent = false;
        _wheelPressActive = false;
        _wheelHeldDirection = 0;
        _wheelCommandDirection = "Остановлены";
        await InvokeAsync(StopWheelsRequested);
    }

    private async void WheelSpeedSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized || !_wheelControlRunning || WheelCommandChanged is null) return;
        _wheelSpeedChangeCancellation?.Cancel();
        _wheelSpeedChangeCancellation?.Dispose();
        var cancellation = new CancellationTokenSource();
        _wheelSpeedChangeCancellation = cancellation;
        try
        {
            await Task.Delay(250, cancellation.Token);
            if (!_wheelControlRunning || cancellation.IsCancellationRequested) return;
            var signedSpeed = _wheelCommandDirection == "Назад" ? -WheelSpeedSlider.Value : WheelSpeedSlider.Value;
            await WheelCommandChanged.Invoke(signedSpeed);
        }
        catch (OperationCanceledException) { }
    }

    private void AutoPollCheckBox_Click(object sender, RoutedEventArgs e) =>
        AutoPollingChanged?.Invoke(AutoPollEnabled);

    private void ChooseLogFolderButton_Click(object sender, RoutedEventArgs e) => ChooseLogFolderRequested?.Invoke();
    private async void DownloadLogsButton_Click(object sender, RoutedEventArgs e) => await InvokeAsync(DownloadLogsRequested);
    private async void DownloadAndAnalyzeButton_Click(object sender, RoutedEventArgs e) =>
        await InvokeAsync(DownloadAndAnalyzeLogsRequested);
    private void CancelDownloadButton_Click(object sender, RoutedEventArgs e) => CancelDownloadRequested?.Invoke();
    private void OpenCaptureFolderButton_Click(object sender, RoutedEventArgs e) => OpenCaptureFolderRequested?.Invoke();
    private void OpenChargingFolderButton_Click(object sender, RoutedEventArgs e) => OpenChargingFolderRequested?.Invoke();

    private async void CompleteChargingSessionButton_Click(object sender, RoutedEventArgs e)
    {
        if (CompleteChargingSessionRequested is null) return;
        var confirm = MessageBox.Show(WpfApplication.Current.MainWindow ?? this,
            "Завершить диагностическую запись текущего зарядного сеанса и перенести её в историю? " +
            "Физическая зарядка робота остановлена не будет.",
            "Завершить сеанс зарядки", MessageBoxButton.YesNo, MessageBoxImage.Question,
            MessageBoxResult.No);
        if (confirm != MessageBoxResult.Yes) return;
        CompleteChargingSessionButton.IsEnabled = false;
        await CompleteChargingSessionRequested();
    }

    private void OpenChargingSessionButton_Click(object sender, RoutedEventArgs e)
    {
        if (ChargingSessionsGrid.SelectedItem is ChargingSessionRecord session)
            ShowChargingSession(session);
    }

    private void ChargingSessionsGrid_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (ChargingSessionsGrid.SelectedItem is ChargingSessionRecord session)
            ShowChargingSession(session);
    }

    private void ChargingSessionsGrid_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (DeleteChargingSessionButton is not null)
            DeleteChargingSessionButton.IsEnabled = ChargingSessionsGrid.SelectedItem is ChargingSessionRecord { IsActive: false };
    }

    private async void DeleteChargingSessionButton_Click(object sender, RoutedEventArgs e)
    {
        if (ChargingSessionsGrid.SelectedItem is not ChargingSessionRecord session || session.IsActive) return;
        var answer = MessageBox.Show(WpfApplication.Current.MainWindow ?? this,
            $"Удалить зарядную сессию {session.RobotName}\n{session.StartedText}?\n\nФайл журнала и сохранённые точки будут удалены.",
            "Удаление зарядной сессии", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (answer != MessageBoxResult.Yes) return;
        try
        {
            if (DeleteChargingSessionRequested is not null) await DeleteChargingSessionRequested(session.Id);
            _chargingSessions.RemoveAll(item => item.Id == session.Id);
            RefreshChargingSessionList();
            ShowLiveCharging();
        }
        catch (Exception error)
        {
            MessageBox.Show(WpfApplication.Current.MainWindow ?? this, error.Message,
                "Не удалось удалить запись", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ShowLiveChargingButton_Click(object sender, RoutedEventArgs e) => ShowLiveCharging();

    private void OpenDischargeSessionButton_Click(object sender, RoutedEventArgs e)
    {
        if (DischargeSessionsGrid.SelectedItem is DiagnosticRunRecord run) ShowDischargeSession(run);
    }

    private void DischargeSessionsGrid_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (DischargeSessionsGrid.SelectedItem is DiagnosticRunRecord run) ShowDischargeSession(run);
    }

    private void DischargeSessionsGrid_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (DeleteDischargeSessionButton is not null)
            DeleteDischargeSessionButton.IsEnabled = DischargeSessionsGrid.SelectedItem is DiagnosticRunRecord;
    }

    private async void DeleteDischargeSessionButton_Click(object sender, RoutedEventArgs e)
    {
        if (DischargeSessionsGrid.SelectedItem is not DiagnosticRunRecord run) return;
        var answer = MessageBox.Show(WpfApplication.Current.MainWindow ?? this,
            $"Удалить тест разрядки {run.RobotName}\n{run.CreatedText}?\n\nФайл протокола и сохранённые точки будут удалены.",
            "Удаление теста разрядки", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (answer != MessageBoxResult.Yes) return;
        try
        {
            if (!await _diagnosticRuns.DeleteAsync("Discharge", run.Id))
                throw new InvalidOperationException("Файл выбранного теста не найден.");
            _dischargeSessions.RemoveAll(item => item.Id == run.Id);
            RefreshDischargeSessionList();
            ShowLiveDischarge();
        }
        catch (Exception error)
        {
            MessageBox.Show(WpfApplication.Current.MainWindow ?? this, error.Message,
                "Не удалось удалить запись", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ShowLiveDischargeButton_Click(object sender, RoutedEventArgs e) => ShowLiveDischarge();

    private void OpenDischargeFolderButton_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(_diagnosticRuns.DirectoryPath);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = _diagnosticRuns.DirectoryPath,
            UseShellExecute = true
        });
    }

    private void ChooseAnalysisArchiveButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Выберите архив или журнал LUBA",
            Filter = "Логи LUBA (*.zip;*.zst;*.jsonl;*.log;*.txt)|*.zip;*.zst;*.jsonl;*.log;*.txt|Все файлы (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false
        };
        if (dialog.ShowDialog(WpfApplication.Current.MainWindow) != true) return;
        _selectedAnalysisPath = dialog.FileName;
        LogArchivePathBox.Text = dialog.FileName;
        AnalyzeLogButton.IsEnabled = true;
        AnalysisStatusText.Text = "Источник выбран. Нажмите «Запустить анализ».";
    }

    private void ChooseAnalysisFolderButton_Click(object sender, RoutedEventArgs e)
    {
        using var dialog = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = "Выберите папку с распакованными логами LUBA",
            UseDescriptionForTitle = true
        };
        if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
        _selectedAnalysisPath = dialog.SelectedPath;
        LogArchivePathBox.Text = dialog.SelectedPath;
        AnalyzeLogButton.IsEnabled = true;
        AnalysisStatusText.Text = "Папка выбрана. Нажмите «Запустить анализ».";
    }

    private async void AnalyzeLogButton_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(_selectedAnalysisPath))
            await AnalyzeSourceAsync(_selectedAnalysisPath);
    }

    public async Task AnalyzeSourceAsync(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        SetAnalysisSource(path);
        _analysisCancellation?.Cancel();
        _analysisCancellation?.Dispose();
        _analysisCancellation = new CancellationTokenSource();
        _analysisStartedAt = DateTimeOffset.Now;
        AnalyzeLogButton.IsEnabled = false;
        DownloadAndAnalyzeButton.IsEnabled = false;
        DownloadLogsPrimaryButton.IsEnabled = false;
        CancelAnalysisButton.IsEnabled = true;
        AnalysisProgressBar.Value = 0;
        AnalysisOperationProgressBar.Value = 0;
        AnalysisTechnicalExpander.Visibility = Visibility.Collapsed;
        AnalysisTechnicalExpander.IsExpanded = false;
        AnalysisTechnicalLogText.Clear();
        AnalysisStatusText.Foreground = (MediaBrush)FindResource("WarnBrush");
        var progress = new Progress<AnalysisProgress>(update =>
        {
            AnalysisProgressBar.Value = update.Percent;
            AnalysisStatusText.Text = update.Status;
            var elapsed = _analysisStartedAt is null ? TimeSpan.Zero : DateTimeOffset.Now - _analysisStartedAt.Value;
            AnalysisOverallProgressText.Text = $"Общий прогресс: {update.Percent}% · прошло {FormatElapsed(elapsed)}";
            AnalysisOperationProgressBar.IsIndeterminate = update.OperationIndeterminate;
            if (update.OperationPercent is int operationPercent)
                AnalysisOperationProgressBar.Value = Math.Clamp(operationPercent, 0, 100);
            AnalysisOperationProgressText.Text = "Текущая операция: " +
                (string.IsNullOrWhiteSpace(update.OperationDetails) ? update.Status : update.OperationDetails);
        });
        try
        {
            var fullAnalysis = AnalysisModeBox.SelectedIndex == 1;
            var result = await _logAnalysis.AnalyzeAsync(path, progress,
                _analysisCancellation.Token, fullAnalysis);
            AnalysisSummaryText.Text = result.Summary;
            AnalysisFindingGrid.ItemsSource = result.Findings;
            AnalysisSessionGrid.ItemsSource = result.Sessions;
            AnalysisErrorGrid.ItemsSource = result.Errors;
            _aglxArchiveCancellation?.Cancel();
            _aglxArchiveSegments = [];
            AglxSegmentBox.ItemsSource = null;
            AglxChartsPanel.Children.Clear();
            LoadAglxButton.IsEnabled = result.Findings.Any(item => item.Node == "MCU/AGLX");
            AglxArchiveStatusText.Text = LoadAglxButton.IsEnabled
                ? "ARCHIVE · AGLX найден. Нажмите «Построить графики AGLX»."
                : "ARCHIVE · в этом источнике AGLX не обнаружен.";
            AnalysisStatusText.Text = $"Анализ завершён · прочитано {result.FilesScanned} · " +
                                      $"пропущено {result.FilesSkipped} · повреждено {result.FilesDamaged}";
            AnalysisStatusText.Foreground = (MediaBrush)FindResource("AccentBrush");
            RefreshAnalysisHistory();
        }
        catch (OperationCanceledException)
        {
            AnalysisStatusText.Text = "Анализ отменён пользователем";
            AnalysisStatusText.Foreground = (MediaBrush)FindResource("WarnBrush");
            AnalysisOperationProgressText.Text = "Текущая операция остановлена";
        }
        catch (Exception error)
        {
            AnalysisStatusText.Text = "Анализ не выполнен. Откройте технический журнал для подробностей.";
            AnalysisStatusText.Foreground = (MediaBrush)FindResource("ErrorBrush");
            AnalysisOperationProgressText.Text = "Ошибка текущей операции";
            AnalysisTechnicalLogText.Text = error.ToString();
            AnalysisTechnicalExpander.Visibility = Visibility.Visible;
            AnalysisTechnicalExpander.IsExpanded = true;
            MessageBox.Show(WpfApplication.Current.MainWindow ?? this,
                "Не удалось обработать архив. Подробности сохранены в техническом журнале на экране.",
                "Анализ логов", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            AnalysisOperationProgressBar.IsIndeterminate = false;
            AnalyzeLogButton.IsEnabled = File.Exists(path) || Directory.Exists(path);
            DownloadAndAnalyzeButton.IsEnabled = true;
            DownloadLogsPrimaryButton.IsEnabled = true;
            CancelAnalysisButton.IsEnabled = false;
            _analysisStartedAt = null;
        }
    }

    private void CancelAnalysisButton_Click(object sender, RoutedEventArgs e)
    {
        _analysisCancellation?.Cancel();
        _aglxArchiveCancellation?.Cancel();
        CancelDownloadRequested?.Invoke();
        AnalysisStatusText.Text = "Отменяю текущую операцию…";
    }

    private static string FormatElapsed(TimeSpan elapsed) => DurationTextFormatter.Format(elapsed);

    private static string FormatSeconds(double seconds) =>
        FormatElapsed(TimeSpan.FromSeconds(Math.Max(0, seconds)));

    private void RefreshAnalysisHistoryButton_Click(object sender, RoutedEventArgs e) => RefreshAnalysisHistory();

    private void RefreshAnalysisHistory() => AnalysisHistoryGrid.ItemsSource = _logAnalysis.LoadHistory();

    private async void LoadAglxButton_Click(object sender, RoutedEventArgs e)
    {
        var path = _selectedAnalysisPath;
        if (string.IsNullOrWhiteSpace(path)) return;
        _aglxArchiveCancellation?.Cancel();
        _aglxArchiveCancellation?.Dispose();
        _aglxArchiveCancellation = new CancellationTokenSource();
        var token = _aglxArchiveCancellation.Token;
        LoadAglxButton.IsEnabled = false;
        AglxArchiveStatusText.Text = "ARCHIVE · Читаю mcu_nav RAW и проверяю CRC8/CRC16…";
        AglxSegmentBox.ItemsSource = null;
        AglxChartsPanel.Children.Clear();
        try
        {
            // The large archive scanner must never block WPF or another robot workspace.
            _aglxArchiveSegments = await Task.Run(
                () => _aglxArchiveReader.ReadAsync(path, token), token);
            token.ThrowIfCancellationRequested();
            AglxSegmentBox.ItemsSource = _aglxArchiveSegments;
            if (_aglxArchiveSegments.Count == 0)
                AglxArchiveStatusText.Text = "AGLX ARCHIVE: подтверждённых записей 0x190/0x191/0x78 нет.";
            else
            {
                AglxSegmentBox.SelectedIndex = 0;
                AnalysisTabs.SelectedItem = AglxArchiveTab;
            }
        }
        catch (OperationCanceledException)
        {
            AglxArchiveStatusText.Text = "ARCHIVE · построение отменено.";
        }
        catch (Exception error)
        {
            AglxArchiveStatusText.Text = "ARCHIVE · ошибка чтения: " + error.Message;
        }
        finally
        {
            LoadAglxButton.IsEnabled = File.Exists(path) || Directory.Exists(path);
        }
    }

    private void AglxSegmentBox_SelectionChanged(object sender,
        System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (AglxSegmentBox.SelectedItem is AglxArchiveSegment selected)
            RenderAglxArchiveCharts(selected);
    }

    private void RenderAglxArchiveCharts(AglxArchiveSegment segment)
    {
        AglxChartsPanel.Children.Clear();
        AglxArchiveStatusText.Text =
            $"ARCHIVE · {segment.Title}\n" +
            $"CRC-valid {segment.ValidFrames:N0}, decoded {segment.DecodedFrames:N0}; " +
            $"CRC8 bad {segment.Crc8Failures:N0}, CRC16 bad {segment.Crc16Failures:N0}; " +
            $"gaps (>15 s) {segment.GapMicroseconds.Count}; {segment.TimeBasis}.\n" +
            (segment.DisplayCompacted
                ? "Графики прорежены только для отображения: исходный архив не изменён. "
                : "Графики построены из подтверждённых CRC кадров. ") +
            "Phase Current, wheel speed и motor commands показаны RAW без догадок об единицах.";

        static MediaColor Color(byte r, byte g, byte b) => MediaColor.FromRgb(r, g, b);
        void Chart(string title, params RealtimeSeriesDefinition[] series)
        {
            if (!segment.Samples.Any(sample => series.Any(channel =>
                    sample.Values.ContainsKey(channel.Key)))) return;
            var heading = new System.Windows.Controls.TextBlock
            {
                Text = "ARCHIVE · " + title,
                Foreground = new SolidColorBrush(Color(138, 200, 255)),
                FontWeight = FontWeights.SemiBold,
                FontSize = 16,
                Margin = new Thickness(4, 16, 4, 5),
                TextWrapping = TextWrapping.Wrap
            };
            var view = new RealtimeChart
            {
                CursorGroup = _aglxArchiveCursorGroup,
                BreakLineAfterSeconds = 15,
                MaximumStoredSamplesPerSeries = 7_000,
                ShowLatestValueLabels = true,
                ShowPeakValueLabels = true,
                Unit = series[0].Unit ?? "",
                Height = 390,
                MinHeight = 390
            };
            view.Configure(series);
            var keys = new HashSet<string>(series.Select(entry => entry.Key),
                StringComparer.OrdinalIgnoreCase);
            foreach (var sample in segment.Samples)
                if (sample.Values.Keys.Any(keys.Contains))
                    view.AddSample(segment.ToChartTime(sample.Microseconds), sample.Values);
            foreach (var gap in segment.GapMicroseconds)
                view.MarkTelemetryGap(segment.ToChartTime(gap));
            AglxChartsPanel.Children.Add(heading);
            AglxChartsPanel.Children.Add(view);
        }

        Chart("4 wheel motor temperatures · °C",
            new("lfTemp", "LF", Color(63, 191, 166), "°C"),
            new("rfTemp", "RF", Color(252, 177, 99), "°C"),
            new("lbTemp", "LB", Color(108, 148, 254), "°C"),
            new("rbTemp", "RB", Color(233, 123, 204), "°C"));
        Chart("6 drive MOS temperatures · °C (NO LIVE BLE getter)",
            new("lMos1", "L MOS1", Color(63, 191, 166), "°C"),
            new("lMos2", "L MOS2", Color(101, 156, 255), "°C"),
            new("lMos3", "L MOS3", Color(207, 126, 240), "°C"),
            new("rMos1", "R MOS1", Color(252, 177, 99), "°C"),
            new("rMos2", "R MOS2", Color(252, 110, 135), "°C"),
            new("rMos3", "R MOS3", Color(218, 209, 108), "°C"));
        Chart("6 motor phase currents · RAW (NOT amperes)",
            new("lfPhaseRaw", "LF", Color(63, 191, 166), "RAW"),
            new("lbPhaseRaw", "LB", Color(108, 148, 254), "RAW"),
            new("leftKnifePhaseRaw", "L blade", Color(207, 126, 240), "RAW"),
            new("rfPhaseRaw", "RF", Color(252, 177, 99), "RAW"),
            new("rbPhaseRaw", "RB", Color(252, 110, 135), "RAW"),
            new("rightKnifePhaseRaw", "R blade", Color(218, 209, 108), "RAW"));
        Chart("Wheel motor speed & service commands · RAW",
            new("leftMotorSpeedRaw", "L measured RAW", Color(63, 191, 166), "RAW"),
            new("rightMotorSpeedRaw", "R measured RAW", Color(252, 177, 99), "RAW"),
            new("leftWheelCommandRaw", "L command RAW", Color(108, 148, 254), "RAW"),
            new("rightWheelCommandRaw", "R command RAW", Color(233, 123, 204), "RAW"));
        Chart("Cutting motor RPM",
            new("leftKnifeRpm", "L knife RPM", Color(63, 191, 166), "RPM"),
            new("rightKnifeRpm", "R knife RPM", Color(252, 177, 99), "RPM"));
        Chart("Battery and charging voltage · V",
            new("batteryVoltage", "Battery", Color(63, 191, 166), "V"),
            new("chargingVoltage", "Charging input", Color(252, 177, 99), "V"));
        Chart("Battery current · A",
            new RealtimeSeriesDefinition("batteryCurrent", "Signed current", Color(108, 148, 254), "A"));
        Chart("Battery SOC · % (actual archive sample)",
            new RealtimeSeriesDefinition("batteryLevel", "SOC", Color(63, 191, 166), "%"));
        if (AglxChartsPanel.Children.Count == 0)
            AglxChartsPanel.Children.Add(new System.Windows.Controls.TextBlock
            {
                Text = "В выбранном фрагменте не найдено пригодных для построения архивных значений."
            });
    }

    private void PacketGrid_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (PacketGrid.SelectedItem is not DiagnosticEvent item) return;
        PacketDetailsBox.Text = $"{item.Time:O}\r\n{item.Summary}\r\n{item.PayloadText}\r\n\r\nHEX:\r\n{item.Hex}";
    }

    public void AllowClose() => _allowClose = true;

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_allowClose)
        {
            if (_cuttingControlRunning || _wheelControlRunning || _liftCycleRunning)
            {
                e.Cancel = true;
                MessageBox.Show(WpfApplication.Current.MainWindow ?? this,
                    "Сначала остановите активные моторы. Окно нельзя скрыть, пока в нём находятся кнопки немедленной остановки.",
                    "Моторы активны", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnClosing(e);
    }

    private static Dictionary<string, double> ToNumeric(IReadOnlyDictionary<string, string> values)
    {
        var numeric = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in values)
            if (double.TryParse(item.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                numeric[item.Key] = value;
        return numeric;
    }

    private static double? ExtractBatteryTemperature(IReadOnlyDictionary<string, double> values)
    {
        foreach (var key in new[]
                 {
                     "temperature", "battery_temperature", "battery_temp", "bat_temperature",
                     "bms_temperature", "bq_temperature", "mos_temperature", "bms_temp",
                     "temp", "bat_temp", "pack_temperature", "pack_temp", "cell_temperature",
                     "battery_temperature_1", "bat_max_temp", "bat_min_temp", "temperature1",
                     "temp1", "batteryTemperature", "batTemp", "packTemperature",
                     "celltemperature_0", "celltemperature_1", "cell_temperature_0", "cell_temperature_1"
                 })
        {
            if (!values.TryGetValue(key, out var value) || !double.IsFinite(value))
                continue;
            // HM442/LUBA 3 firmware variants may report deci-degrees.
            if (Math.Abs(value) > 150 && Math.Abs(value) <= 1500) value /= 10d;
            if (value is < -40 or > 150) continue;
            return value;
        }
        return null;
    }

    private static double? TryTemperature(IReadOnlyDictionary<string, double> values, string key)
    {
        if (!values.TryGetValue(key, out var value) || !double.IsFinite(value)) return null;
        if (Math.Abs(value) > 150 && Math.Abs(value) <= 1500) value /= 10d;
        return value is < -40 or > 150 ? null : value;
    }

    private double? ResolveStoredTemperature(IReadOnlyDictionary<string, double> values, string key) =>
        TryTemperature(values, key) ?? TryTemperature(_latestBmsValues, key);

    private static string TemperatureText(double? value) =>
        value is null ? "нет данных" : $"{value.Value:0.0} °C";

    private void SetTemperatureReadout(System.Windows.Controls.TextBlock target, string label, double? value)
    {
        target.Text = value is null ? $"♨  {label} —" : $"♨  {label} {value.Value:0.0} °C";
        target.Foreground = value switch
        {
            >= 50 => (MediaBrush)FindResource("ErrorBrush"),
            >= 40 => new SolidColorBrush(MediaColor.FromRgb(255, 138, 61)),
            >= 30 => (MediaBrush)FindResource("WarnBrush"),
            _ => value is null ? (MediaBrush)FindResource("MutedBrush") : (MediaBrush)FindResource("TextBrush")
        };
        // Temperature indicators are static in normal operation. Only warning/critical
        // values get a soft pulse; no-data explicitly stops animation.
        SetPulsing(target, value is >= 40, value is >= 50 ? 0.60 : 1.05);
    }

    private double? ResolveBmsCapacityMah(IReadOnlyDictionary<string, double> values, string key)
    {
        // Electronics battery details use these same raw BMS fields. A value
        // below 100 cannot be safely labelled mAh without a confirmed unit.
        if (!values.TryGetValue(key, out var capacity) &&
            !_latestBmsValues.TryGetValue(key, out capacity)) return null;
        return double.IsFinite(capacity) && capacity is > 100 and < 30000 ? capacity : null;
    }

    private double? ResolveStateOfHealth(IReadOnlyDictionary<string, double> values)
    {
        if (values.TryGetValue("soh", out var direct) && direct is >= 0 and <= 100) return direct;
        if (_latestBmsValues.TryGetValue("soh", out direct) && direct is >= 0 and <= 100) return direct;
        var source = values.ContainsKey("design_cap") ? values : _latestBmsValues;
        if (source.TryGetValue("full_charge_capacity", out var capacity) &&
            source.TryGetValue("design_cap", out var design) && design > 0)
            return Math.Clamp(capacity / design * 100, 0, 100);
        var cycles = ResolveCycleCount(values);
        if (cycles is null) return null;
        var estimate = cycles <= 700 ? 100 - cycles.Value * 20d / 700d :
            cycles <= 1200 ? 80 - (cycles.Value - 700) * 60d / 500d : 10;
        return Math.Round(Math.Clamp(estimate, 0, 100), 1);
    }

    private string? ResolveStateOfHealthSource(IReadOnlyDictionary<string, double> values, int? cycles)
    {
        if (values.ContainsKey("soh") || _latestBmsValues.ContainsKey("soh")) return "bms";
        if ((values.ContainsKey("full_charge_capacity") && values.ContainsKey("design_cap")) ||
            (_latestBmsValues.ContainsKey("full_charge_capacity") && _latestBmsValues.ContainsKey("design_cap")))
            return "capacity_ratio";
        return cycles is null ? null : "cycle_estimate";
    }

    private int? ResolveCycleCount(IReadOnlyDictionary<string, double> values)
    {
        if (!values.TryGetValue("cycle_times", out var cycles) &&
            !_latestBmsValues.TryGetValue("cycle_times", out cycles)) return null;
        return cycles is >= 0 and < 1_000_000 ? (int)Math.Round(cycles) : null;
    }

    private double? ResolveBatteryTemperature(IReadOnlyDictionary<string, double> values, DateTimeOffset time)
    {
        var current = ExtractBatteryTemperature(values);
        if (current is not null)
        {
            _lastBatteryTemperature = current;
            _lastBatteryTemperatureAt = time;
            return current;
        }
        return _lastBatteryTemperatureAt is not null &&
               time - _lastBatteryTemperatureAt.Value <= TimeSpan.FromSeconds(30)
            ? _lastBatteryTemperature
            : null;
    }

    private static Dictionary<string, double> PreserveSignedTelemetry(IReadOnlyDictionary<string, double> values) =>
        values.ToDictionary(item => item.Key, item => item.Value, StringComparer.OrdinalIgnoreCase);

    private Dictionary<string, double> NormalizeWheelTelemetry(IReadOnlyDictionary<string, double> values)
    {
        var result = PreserveSignedTelemetry(values);
        if (!_robotProfile.IsLuba3) return result;
        // On LUBA 3 the right motors are physically mirrored. Their electrical sign is
        // opposite even during straight travel; the UI sign is normalized to chassis motion.
        foreach (var key in new[] { "rfWMSpe", "rbWMSpe" })
            if (result.TryGetValue(key, out var value)) result[key] = -value;
        return result;
    }

    private Dictionary<string, double> NormalizeCuttingTelemetry(IReadOnlyDictionary<string, double> values)
    {
        var result = PreserveSignedTelemetry(values);
        if (!_robotProfile.IsLuba3) return result;
        foreach (var key in new[] { "lKMSpe", "rKMSpe" })
            if (result.TryGetValue(key, out var value)) result[key] = NormalizeCutterRpmValue(value);
        return result;
    }

    private double NormalizeCutterRpmValue(double value) =>
        _robotProfile.IsLuba3 && Math.Abs(value) > 6000
            ? value / 5d // HM442 reports five electrical revolutions per mechanical revolution.
            : value;

    private void UpdateMonitorWheelScheme(DateTimeOffset time)
    {
        void Wheel(string prefix, System.Windows.Controls.TextBlock target, TelemetryGauge gauge,
            System.Windows.Shapes.Line flow, System.Windows.Controls.TextBlock speedText,
            System.Windows.Controls.TextBlock currentText, System.Windows.Controls.TextBlock temperatureText)
        {
            var speed = SignedWheelSpeed(prefix);
            var temperature = TryTemperature(_latestWheelValues, prefix + "WMTemp");
            SetMotorMetricReadout(target, $"➤ {speed:+0.0;-0.0;0.0} м/с", null, temperature, speed);
            speedText.Text = $"{speed:+0.0;-0.0;0.0}";
            speedText.Foreground = SpeedBrush(speed);
            currentText.Text = "N/A";
            currentText.Foreground = (MediaBrush)FindResource("MutedBrush");
            temperatureText.Text = temperature is null ? "—" : temperature.Value.ToString("0.0");
            temperatureText.Foreground = TemperatureBrush(temperature);
            gauge.Value = Math.Abs(speed);
            gauge.SecondaryValue = Math.Clamp(Math.Abs(speed) / 1.2d * 100d, 0, 100);
            gauge.Direction = Math.Sign(speed == 0 ? 1 : speed);
            gauge.IsActive = Math.Abs(speed) > 0.01 || _wheelControlRunning;
            SetEnergyFlow(flow, gauge.IsActive, 0);
            var raw = _latestWheelRawValues.GetValueOrDefault(prefix + "WMSpe");
            target.ToolTip = _robotProfile.IsLuba3
                ? $"Направление относительно корпуса; raw прошивки {raw:+0.0;-0.0;0.0} м/с"
                : "Знак скорости задан относительно движения корпуса";
        }
        Wheel("lf", MonitorSchemeWheelLfText, MonitorSchemeWheelLfGauge, MonitorFlowWheelLf,
            MonitorWheelLfSpeedText, MonitorWheelLfCurrentText, MonitorWheelLfTemperatureText);
        Wheel("rf", MonitorSchemeWheelRfText, MonitorSchemeWheelRfGauge, MonitorFlowWheelRf,
            MonitorWheelRfSpeedText, MonitorWheelRfCurrentText, MonitorWheelRfTemperatureText);
        Wheel("lb", MonitorSchemeWheelLrText, MonitorSchemeWheelLrGauge, MonitorFlowWheelLr,
            MonitorWheelLrSpeedText, MonitorWheelLrCurrentText, MonitorWheelLrTemperatureText);
        Wheel("rb", MonitorSchemeWheelRrText, MonitorSchemeWheelRrGauge, MonitorFlowWheelRr,
            MonitorWheelRrSpeedText, MonitorWheelRrCurrentText, MonitorWheelRrTemperatureText);
        if (_monitorRecording)
        {
            var detail = new Dictionary<string, double>
            {
                ["monitor_wheel_lf"] = SignedWheelSpeed("lf"),
                ["monitor_wheel_rf"] = SignedWheelSpeed("rf"),
                ["monitor_wheel_lr"] = SignedWheelSpeed("lb"),
                ["monitor_wheel_rr"] = SignedWheelSpeed("rb")
            };
            void Temperature(string prefix, string key)
            {
                if (TryTemperature(_latestWheelValues, prefix + "WMTemp") is { } value) detail[key] = value;
            }
            Temperature("lf", "monitor_wheel_lf_temp");
            Temperature("rf", "monitor_wheel_rf_temp");
            Temperature("lb", "monitor_wheel_lr_temp");
            Temperature("rb", "monitor_wheel_rr_temp");
            MonitorWheelDetailChart.AddSample(time, detail);
        }
        UpdateRobotOperatingState(time, null);
    }

    private void UpdateMonitorCutterVisual(bool left, double rpm, double current, double? temperature)
    {
        var speedText = left ? MonitorCutterLeftSpeedText : MonitorCutterRightSpeedText;
        var currentText = left ? MonitorCutterLeftCurrentText : MonitorCutterRightCurrentText;
        var temperatureText = left ? MonitorCutterLeftTemperatureText : MonitorCutterRightTemperatureText;
        var schemeRpm = left ? MonitorSchemeLeftBladeText : MonitorSchemeRightBladeText;
        var schemeCurrent = left ? MonitorSchemeLeftBladeCurrentText : MonitorSchemeRightBladeCurrentText;
        var schemeTemperature = left ? MonitorSchemeLeftBladeTemperatureText : MonitorSchemeRightBladeTemperatureText;
        var gauge = left ? MonitorSchemeLeftBladeGauge : MonitorSchemeRightBladeGauge;
        var flow = left ? MonitorFlowCutterLeft : MonitorFlowCutterRight;
        speedText.Text = $"{rpm:0.0}";
        speedText.Foreground = SpeedBrush(rpm, 3000);
        var signedCurrent = ToConsumptionCurrent(current);
        currentText.Text = $"{signedCurrent:+0.0;-0.0;0.0}";
        currentText.Foreground = CurrentBrush(signedCurrent);
        temperatureText.Text = temperature is null ? "—" : temperature.Value.ToString("0.0");
        temperatureText.Foreground = TemperatureBrush(temperature);
        schemeRpm.Text = $"↻ {(left ? "L" : "R")} · {rpm:0.0} rpm";
        schemeRpm.Foreground = SpeedBrush(rpm, 3000);
        schemeCurrent.Text = $"ϟ {signedCurrent:+0.0;-0.0;0.0} A";
        schemeCurrent.Foreground = CurrentBrush(signedCurrent);
        schemeTemperature.Text = temperature is null ? "♨ — °C" : $"♨ {temperature:0.0} °C";
        schemeTemperature.Foreground = TemperatureBrush(temperature);
        gauge.Value = rpm;
        gauge.SecondaryValue = Math.Clamp(Math.Abs(rpm) / 3000d * 100d, 0, 100);
        gauge.Direction = Math.Sign(rpm == 0 ? 1 : rpm);
        gauge.IsActive = Math.Abs(rpm) >= 100;
        SetEnergyFlow(flow, gauge.IsActive, current);
    }

    private MediaBrush TemperatureBrush(double? temperature) => temperature switch
    {
        >= 50 => (MediaBrush)FindResource("ErrorBrush"),
        >= 40 => new SolidColorBrush(MediaColor.FromRgb(255, 138, 61)),
        >= 30 => (MediaBrush)FindResource("WarnBrush"),
        _ => (MediaBrush)FindResource("TextBrush")
    };

    private MediaBrush CurrentBrush(double? current) => SignedGradientBrush(current, 5);
    private MediaBrush PowerBrush(double? power) => SignedGradientBrush(power, 120);
    private MediaBrush SpeedBrush(double? speed, double fullScale = 1.2) => SignedGradientBrush(speed, fullScale);
    private MediaBrush VoltageBrush(double? voltage) => voltage switch
    {
        null => (MediaBrush)FindResource("MutedBrush"),
        < 18 or > 29 => (MediaBrush)FindResource("ErrorBrush"),
        < 20 or > 27 => new SolidColorBrush(MediaColor.FromRgb(255, 138, 61)),
        _ => (MediaBrush)FindResource("AccentBrush")
    };

    private MediaBrush SignedGradientBrush(double? value, double fullScale)
    {
        if (value is null) return (MediaBrush)FindResource("MutedBrush");
        if (Math.Abs(value.Value) < 0.004) return (MediaBrush)FindResource("TextBrush");
        var amount = Math.Clamp(Math.Abs(value.Value) / Math.Max(0.001, fullScale), 0, 1);
        var start = value > 0 ? MediaColor.FromRgb(184, 243, 217) : MediaColor.FromRgb(255, 193, 199);
        var end = value > 0 ? MediaColor.FromRgb(22, 163, 111) : MediaColor.FromRgb(224, 41, 61);
        byte Mix(byte left, byte right) => (byte)Math.Round(left + (right - left) * amount);
        return new SolidColorBrush(MediaColor.FromRgb(Mix(start.R, end.R), Mix(start.G, end.G),
            Mix(start.B, end.B)));
    }

    private MediaBrush StateOfHealthBrush(double? stateOfHealth) => stateOfHealth switch
    {
        null => (MediaBrush)FindResource("MutedBrush"),
        < 60 => (MediaBrush)FindResource("ErrorBrush"),
        < 70 => new SolidColorBrush(MediaColor.FromRgb(255, 138, 61)),
        < 80 => (MediaBrush)FindResource("WarnBrush"),
        _ => (MediaBrush)FindResource("AccentBrush")
    };

    private MediaBrush CycleCountBrush(int? cycles) => cycles switch
    {
        null => (MediaBrush)FindResource("MutedBrush"),
        >= 1000 => (MediaBrush)FindResource("ErrorBrush"),
        >= 700 => new SolidColorBrush(MediaColor.FromRgb(255, 138, 61)),
        >= 500 => (MediaBrush)FindResource("WarnBrush"),
        _ => (MediaBrush)FindResource("AccentBrush")
    };

    private void SetBatteryWearReadout(System.Windows.Controls.TextBlock target,
        double? stateOfHealth, string? stateOfHealthSource, int? cycles)
    {
        target.Inlines.Clear();
        var healthText = stateOfHealth is null
            ? "SOH —"
            : $"SOH {stateOfHealth:0.0}%" +
              (string.Equals(stateOfHealthSource, "cycle_estimate", StringComparison.OrdinalIgnoreCase)
                  ? " (оценка)" : string.Empty);
        target.Inlines.Add(new System.Windows.Documents.Run(healthText)
            { Foreground = StateOfHealthBrush(stateOfHealth) });
        target.Inlines.Add(new System.Windows.Documents.LineBreak());
        target.Inlines.Add(new System.Windows.Documents.Run(cycles is null ? "циклы —" : $"циклы {cycles}")
            { Foreground = CycleCountBrush(cycles) });
    }

    private static double ToConsumptionCurrent(double current) => Math.Abs(current) < 0.004 ? 0 : -Math.Abs(current);

    private void SetMotorMetricReadout(System.Windows.Controls.TextBlock target, string speedLine,
        double? current, double? temperature, double? signedSpeed = null, double speedFullScale = 1.2)
    {
        var signedCurrent = current is double c ? ToConsumptionCurrent(c) : 0d;
        target.Inlines.Clear();
        target.Inlines.Add(new System.Windows.Documents.Run(speedLine)
            { Foreground = signedSpeed is null ? (MediaBrush)FindResource("TextBrush") : SpeedBrush(signedSpeed, speedFullScale) });
        target.Inlines.Add(new System.Windows.Documents.LineBreak());
        target.Inlines.Add(new System.Windows.Documents.Run(current is null ? "ϟ N/A" : $"ϟ {signedCurrent:+0.0;-0.0;0.0} A")
            { Foreground = current is null ? (MediaBrush)FindResource("MutedBrush") : CurrentBrush(signedCurrent) });
        target.Inlines.Add(new System.Windows.Documents.LineBreak());
        target.Inlines.Add(new System.Windows.Documents.Run(temperature is null ? "♨ — °C" : $"♨ {temperature:0.0} °C")
            { Foreground = TemperatureBrush(temperature) });
    }

    private void SetMonitorPowerReadout(double? voltage, double? current, double? soc, bool fresh)
    {
        _powerReadoutStaleApplied = !fresh;
        var muted = (MediaBrush)FindResource("MutedBrush");
        var voltageBrush = fresh ? VoltageBrush(voltage) : muted;
        var currentBrush = fresh ? CurrentBrush(current) : muted;
        var power = voltage is not null && current is not null ? voltage * current : null;
        var powerBrush = fresh ? PowerBrush(power) : muted;
        var socBrush = !fresh || soc is null ? muted : soc < 15 ? (MediaBrush)FindResource("ErrorBrush")
            : soc < 35 ? new SolidColorBrush(MediaColor.FromRgb(255, 138, 61))
            : soc < 60 ? (MediaBrush)FindResource("WarnBrush") : (MediaBrush)FindResource("AccentBrush");

        MonitorVoltageIcon.Foreground = MonitorVoltageValueText.Foreground = voltageBrush;
        MonitorCurrentIcon.Foreground = MonitorCurrentValueText.Foreground = currentBrush;
        MonitorSocIcon.Foreground = MonitorSocValueText.Foreground = socBrush;
        MonitorPowerIcon.Foreground = MonitorPowerValueText.Foreground = powerBrush;
        MonitorVoltageValueText.Text = fresh && voltage is not null ? $"{voltage:0.0} V" : "— V";
        MonitorCurrentValueText.Text = fresh && current is not null ? $"{current:+0.0;-0.0;0.0} A" : "— A";
        MonitorSocValueText.Text = fresh && soc is not null ? $"SOC {soc:0.0}%" : "SOC —";
        MonitorPowerValueText.Text = fresh && power is not null ? $"{power:+0.0;-0.0;0.0} W" : "— W";
        if (fresh)
        {
            MonitorVoltageValueText.ToolTip = null;
            MonitorCurrentValueText.ToolTip = null;
            MonitorSocValueText.ToolTip = null;
            MonitorPowerValueText.ToolTip = null;
        }
        SetPulsing(MonitorVoltageIcon, fresh && voltage is not null, 0.9);
        SetPulsing(MonitorCurrentIcon, fresh && current is not null, 0.9);
    }

    public void MarkLivePowerTelemetryStale()
    {
        if (!Dispatcher.CheckAccess())
        {
            _ = Dispatcher.BeginInvoke(new Action(MarkLivePowerTelemetryStale));
            return;
        }
        // Without this guard the 1-Hz connection-health timer redundantly rewrites
        // every power indicator even after it has already shown NO DATA.
        if (_powerReadoutStaleApplied) return;
        _powerReadoutStaleApplied = true;
        // Preserve the last measured numbers; stale is not the same as never received.
        var muted = (MediaBrush)FindResource("MutedBrush");
        MonitorVoltageValueText.Foreground = muted;
        MonitorCurrentValueText.Foreground = muted;
        MonitorSocValueText.Foreground = muted;
        MonitorPowerValueText.Foreground = muted;
        var hint = $"STALE · последнее BMS RX {_lastBmsTelemetryAt:HH:mm:ss}";
        MonitorVoltageValueText.ToolTip = hint;
        MonitorCurrentValueText.ToolTip = hint;
        MonitorSocValueText.ToolTip = hint;
        MonitorPowerValueText.ToolTip = hint;
        SetPulsing(MonitorVoltageIcon, false, 0.9);
        SetPulsing(MonitorCurrentIcon, false, 0.9);
    }

    private void SetBatteryPowerReadout(System.Windows.Controls.TextBlock target, double? voltage,
        double? current, double? soc)
    {
        target.Inlines.Clear();
        var voltageBrush = VoltageBrush(voltage);
        var socBrush = soc switch
        {
            null => (MediaBrush)FindResource("MutedBrush"),
            < 15 => (MediaBrush)FindResource("ErrorBrush"),
            < 35 => new SolidColorBrush(MediaColor.FromRgb(255, 138, 61)),
            < 60 => (MediaBrush)FindResource("WarnBrush"),
            _ => (MediaBrush)FindResource("AccentBrush")
        };
        target.Inlines.Add(new System.Windows.Documents.Run(voltage is null ? "ϟ — V" : $"ϟ {voltage:0.0} V")
            { Foreground = voltageBrush });
        target.Inlines.Add(new System.Windows.Documents.LineBreak());
        target.Inlines.Add(new System.Windows.Documents.Run(current is null ? "↔ — A" : $"↔ {current:+0.0;-0.0;0.0} A")
            { Foreground = CurrentBrush(current) });
        target.Inlines.Add(new System.Windows.Documents.LineBreak());
        target.Inlines.Add(new System.Windows.Documents.Run(soc is null ? "▰ SOC —" : $"▰ SOC {soc:0.0}%")
            { Foreground = socBrush });
        target.Inlines.Add(new System.Windows.Documents.LineBreak());
        var power = voltage is not null && current is not null ? voltage * current : null;
        target.Inlines.Add(new System.Windows.Documents.Run(power is null ? "⏱ — W" : $"⏱ {power:+0.0;-0.0;0.0} W")
            { Foreground = PowerBrush(power) });
    }

    public void RefreshLiveTelemetryFreshness(DateTimeOffset now)
    {
        if (!Dispatcher.CheckAccess())
        {
            _ = Dispatcher.BeginInvoke(new Action(() => RefreshLiveTelemetryFreshness(now)));
            return;
        }
        // The service capture shows a median motor poll interval around 3.3s and
        // deliberate long diagnostics. A 3s timeout made cards blank between valid RX.
        var staleAfter = TimeSpan.FromSeconds(12);
        if (_lastPdt7At is { } lastRtkInfo && (now - lastRtkInfo).TotalSeconds > 130 &&
            !MonitorPdt7StatusText.Text.StartsWith("STALE", StringComparison.Ordinal))
        {
            MonitorPdt7StatusText.Text = "STALE · " + MonitorPdt7StatusText.Text;
            RtkPdt7StatusText.Text = "STALE · " + RtkPdt7StatusText.Text;
            MonitorPdt7StatusText.Foreground = (MediaBrush)FindResource("MutedBrush");
            RtkPdt7StatusText.Foreground = (MediaBrush)FindResource("MutedBrush");
        }
        if (_lastPdt60At is { } lastRtkAgc && (now - lastRtkAgc).TotalSeconds > 130 &&
            !RtkPdt60StatusText.Text.StartsWith("STALE", StringComparison.Ordinal))
        {
            RtkPdt60StatusText.Text = "STALE · " + RtkPdt60StatusText.Text;
            RtkPdt60StatusText.Foreground = (MediaBrush)FindResource("MutedBrush");
        }
        // Re-check only when an 8-second freshness window or the active validation
        // window transitions. Incoming RX already refreshes the actual motor cards.
        // Recomputing dozens of WPF bindings on every 1-Hz tick causes scrolling jank.
        var timedMotorFreshnessMask =
            (_lastWheelTelemetryAt is { } w && (now - w).TotalSeconds <= 8 ? 1 : 0) |
            (_lastCutterSampleAt is { } c && (now - c).TotalSeconds <= 8 ? 2 : 0) |
            (_lastWheelExtendedTelemetryAt is { } ew && (now - ew).TotalSeconds <= 8 ? 4 : 0) |
            (_lastCutterExtendedTelemetryAt is { } ec && (now - ec).TotalSeconds <= 8 ? 8 : 0) |
            (_lastWheelActiveValidation is { } v && (now - v.Time).TotalSeconds <= 20 ? 16 : 0);
        if (_lastTimedMotorFreshnessMask != timedMotorFreshnessMask)
        {
            _lastTimedMotorFreshnessMask = timedMotorFreshnessMask;
            if (_lastWheelTelemetryAt is not null || _lastCutterSampleAt is not null ||
                _nativeWheelSelfCheckFault || _nativeCutterSelfCheckFault)
                RefreshMotorSelfChecks(now);
        }
        if (_lastStationIrProbeAt is { } irTimestamp && (now - irTimestamp).TotalSeconds > 8 &&
            CheckIrSensorText.Text == "PASS")
            SetConnectionCheck(CheckIrSensorDot, CheckIrSensorText, null,
                "PDT 62: последний подтверждённый IR-пакет устарел (STALE), новые данные отсутствуют.");
        if (_lastPdt53ReceivedAt is { } bmsAt && (now - bmsAt).TotalSeconds > 12 &&
            FirmwareBmsSourceText.Text.StartsWith("PDT_INFO 53: LIVE", StringComparison.Ordinal))
            RefreshGroupedFirmwareBmsFields(_latestBmsRawValues);
        if (_lastBmsTelemetryAt is null || now - _lastBmsTelemetryAt.Value > TimeSpan.FromSeconds(25))
            MarkLivePowerTelemetryStale();
        RefreshServiceDashboard(now);

        // The stale routine resets dozens of texts, signal dots and animations.
        // Once it has cleared the state (timestamp MinValue), do not repeat each second.
        if (_lastPositioningUpdatedAt != DateTimeOffset.MinValue &&
            now - _lastPositioningUpdatedAt > staleAfter)
            MarkPositioningTelemetryStale();

        // AGCL arrives from a dedicated sampled diagnostic request (normally every ~60 s).
        // Do not apply the 3-second streaming-telemetry timeout to it, otherwise the bars
        // visibly fill and then disappear before the next legitimate AGCL poll.
        if (_lastAgcUpdatedAt is { } agcAt && now - agcAt > AgcSampleStaleAfter)
        {
            _lastAgcUpdatedAt = null;
            _lastAgcL1 = _lastAgcL2 = _lastAgcL5 = null;
            SetAgcBar(AgcL1Bar, null, 70);
            SetAgcBar(AgcL2Bar, null, 80);
            SetAgcBar(AgcL5Bar, null, 70);
            SetAgcBar(MonitorSchemeAgcL1Bar, null, 70);
            SetAgcBar(MonitorSchemeAgcL2Bar, null, 80);
            SetAgcBar(MonitorSchemeAgcL5Bar, null, 70);
            SetAgcInlineReadout(MonitorPositionAgcText);
            SetAgcInlineReadout(MonitorSchemeAgcText, multiline: true);
            foreach (var dot in new[] { AgcL1Dot, AgcL2Dot, AgcL5Dot, MonitorAgcL1Dot, MonitorAgcL2Dot, MonitorAgcL5Dot })
                SetSignalDot(dot, "MutedBrush");
        }

        if (_lastWheelTelemetryAt is null)
        {
            foreach (var gauge in new[] { MonitorSchemeWheelLfGauge, MonitorSchemeWheelRfGauge, MonitorSchemeWheelLrGauge, MonitorSchemeWheelRrGauge })
            {
                gauge.IsActive = false;
                gauge.Value = 0;
                gauge.SecondaryValue = 0;
            }
            foreach (var flow in new[] { MonitorFlowWheelLf, MonitorFlowWheelRf, MonitorFlowWheelLr, MonitorFlowWheelRr })
                SetEnergyFlow(flow, false, 0);
            foreach (var target in new[] { MonitorSchemeWheelLfText, MonitorSchemeWheelRfText, MonitorSchemeWheelLrText, MonitorSchemeWheelRrText })
            {
                target.Text = "➤ НЕТ ДАННЫХ\nϟ НЕТ ДАННЫХ\n♨ НЕТ ДАННЫХ";
                target.Foreground = (MediaBrush)FindResource("MutedBrush");
            }
        }

        if (_lastCutterSampleAt is null)
        {
            _leftCutterRpm = _rightCutterRpm = 0;
            _leftCutterSignedRpm = _rightCutterSignedRpm = 0;
            MonitorSchemeLeftBladeGauge.IsActive = MonitorSchemeRightBladeGauge.IsActive = false;
            MonitorSchemeLeftBladeGauge.Value = MonitorSchemeRightBladeGauge.Value = 0;
            SetEnergyFlow(MonitorFlowCutterLeft, false, 0);
            SetEnergyFlow(MonitorFlowCutterRight, false, 0);
            foreach (var target in new[] { MonitorSchemeLeftBladeText, MonitorSchemeRightBladeText })
            {
                target.Text = "↻ НЕТ ДАННЫХ";
                target.Foreground = (MediaBrush)FindResource("MutedBrush");
            }
        }

        if (_lastLiftAt is null)
        {
            LiftUpArrow.Visibility = Visibility.Collapsed;
            LiftDownArrow.Visibility = Visibility.Collapsed;
            SetPulsing(LiftUpArrow, false, 0.4);
            SetPulsing(LiftDownArrow, false, 0.4);
            MonitorLiftCardText.Text = "НЕТ ДАННЫХ";
            MonitorLiftCardText.Foreground = (MediaBrush)FindResource("MutedBrush");
        }

        if (_lastOrientationTelemetryAt is null)
        {
            MonitorOrientationText.Text = "roll — · pitch — · yaw —";
            MonitorOrientationText.Foreground = (MediaBrush)FindResource("MutedBrush");
            SetPulsing(MonitorOrientationText, false, 1);
        }

        if (_lastWheelTelemetryAt is { } wheelAt && now - wheelAt > staleAfter)
        {
            foreach (var target in new[] { MonitorSchemeWheelLfText, MonitorSchemeWheelRfText,
                         MonitorSchemeWheelLrText, MonitorSchemeWheelRrText })
            {
                if (target.ToolTip is not string previous ||
                    !previous.StartsWith("STALE", StringComparison.Ordinal))
                {
                    target.Foreground = (MediaBrush)FindResource("MutedBrush");
                    target.ToolTip = $"STALE · последнее Wheel RX {wheelAt:HH:mm:ss}";
                }
            }
        }
        if (_lastCutterSampleAt is { } cutterAt && now - cutterAt > staleAfter)
        {
            foreach (var target in new[] { MonitorSchemeLeftBladeText, MonitorSchemeRightBladeText })
            {
                if (target.ToolTip is not string previous ||
                    !previous.StartsWith("STALE", StringComparison.Ordinal))
                {
                    target.Foreground = (MediaBrush)FindResource("MutedBrush");
                    target.ToolTip = $"STALE · последнее Cutter RX {cutterAt:HH:mm:ss}";
                }
            }
        }
        if (_lastLiftAt is { } liftAt && now - liftAt > staleAfter)
        {
            if (MonitorLiftCardText.ToolTip is not string previous ||
                !previous.StartsWith("STALE", StringComparison.Ordinal))
            {
                MonitorLiftCardText.Foreground = (MediaBrush)FindResource("MutedBrush");
                MonitorLiftCardText.ToolTip = $"STALE · последнее Lift RX {liftAt:HH:mm:ss}";
            }
        }
        if (_lastOrientationTelemetryAt is { } imuAt && now - imuAt > staleAfter)
        {
            if (MonitorOrientationText.ToolTip is not string previous ||
                !previous.StartsWith("STALE", StringComparison.Ordinal))
            {
                MonitorOrientationText.Foreground = (MediaBrush)FindResource("MutedBrush");
                MonitorOrientationText.ToolTip = $"STALE · последнее IMU RX {imuAt:HH:mm:ss}";
            }
        }
        if (_lastLidarTelemetryAt is { } lidarAt && now - lidarAt > staleAfter)
        {
            if (MonitorSchemeLidarText.ToolTip is not string previous ||
                !previous.StartsWith("STALE", StringComparison.Ordinal))
            {
                MonitorSchemeLidarText.Foreground = (MediaBrush)FindResource("MutedBrush");
                MonitorSchemeLidarText.ToolTip = $"STALE · последнее LiDAR RX {lidarAt:HH:mm:ss}";
            }
        }
        if (_robotProfile.Capabilities.Lidar && _lastLidarTelemetryAt is null)
        {
            SetPulsing(MonitorSchemeLidarBorder, false, 0.85);
            MonitorSchemeLidarBorder.BorderBrush = (MediaBrush)FindResource("MutedBrush");
            MonitorSchemeLidarText.Foreground = (MediaBrush)FindResource("MutedBrush");
            MonitorSchemeLidarText.Text = "LiDAR: НЕТ ДАННЫХ";
        }
    }

    public void MarkPositioningTelemetryStale()
    {
        if (!Dispatcher.CheckAccess())
        {
            _ = Dispatcher.BeginInvoke(new Action(MarkPositioningTelemetryStale));
            return;
        }

        // This function was called once every second while positioning was missing,
        // invalidating more than 30 WPF elements each time. Once cleared, no work.
        if (_lastPositioningUpdatedAt == DateTimeOffset.MinValue &&
            _lastPositioningSnapshot is null) return;
        MarkRtkStabilityStale(DateTimeOffset.Now);
        _lastPositioningSnapshot = null;
        _lastPositioningUpdatedAt = DateTimeOffset.MinValue;
        ResetLiveRtkSignalReadouts();
        foreach (var animated in new FrameworkElement[]
                 { RtkLinkSignalText, MonitorPositionRtkText, PositioningVioDot, MonitorPositionVioDot, PositioningInsDot, MonitorPositionInsDot })
            SetPulsing(animated, false, 1);

        PositioningRtkText.Text = "НЕТ ДАННЫХ";
        RtkExtendedInfoText.Text = "pos_level — · age — · std lat/lon —/—\ntop4 mean — · co-view — · rtcm_ready — · reset —\nLoRa —\nMQTT RTK —\nScore —";
        PositioningRtkQualityText.Text = "Сигнал: НЕТ ДАННЫХ";
        PositioningVioText.Text = "НЕТ ДАННЫХ";
        PositioningInsText.Text = "НЕТ ДАННЫХ";
        MonitorPositionRtkText.Text = MonitorPositionVioText.Text = MonitorPositionInsText.Text = "НЕТ ДАННЫХ";
        MonitorSchemePositionText.Text = "RTK НЕТ ДАННЫХ\nVIO НЕТ ДАННЫХ\nFusion НЕТ ДАННЫХ";
        MonitorSchemeRtkQualityText.Text = "GNSS НЕТ ДАННЫХ · RTK НЕТ ДАННЫХ";

        foreach (var target in new[]
                 {
                     PositioningRtkText, PositioningRtkQualityText, PositioningVioText, PositioningInsText,
                     MonitorPositionRtkText, MonitorPositionVioText, MonitorPositionInsText,
                     MonitorSchemePositionText, MonitorSchemeRtkQualityText
                 })
        {
            target.Foreground = (MediaBrush)FindResource("MutedBrush");
            target.Background = System.Windows.Media.Brushes.Transparent;
        }

        foreach (var dot in new[]
                 {
                     PositioningRtkDot, PositioningRtkQualityDot, PositioningVioDot, PositioningInsDot,
                     MonitorPositionRtkDot, MonitorPositionVioDot, MonitorPositionInsDot,
                     PositioningGnssRDot, PositioningGnssBl1Dot, PositioningGnssBl2Dot,
                     PositioningGnssCl1Dot, PositioningGnssCl2Dot,
                     MonitorGnssRDot, MonitorGnssBl1Dot, MonitorGnssBl2Dot, MonitorGnssCl1Dot, MonitorGnssCl2Dot
                 })
            SetSignalDot(dot, "MutedBrush");

        foreach (var pair in new (System.Windows.Shapes.Ellipse Dot, System.Windows.Controls.TextBlock Text)[]
                 {
                     (PositioningGnssRDot, PositioningGnssRText), (PositioningGnssBl1Dot, PositioningGnssBl1Text),
                     (PositioningGnssBl2Dot, PositioningGnssBl2Text), (PositioningGnssCl1Dot, PositioningGnssCl1Text),
                     (PositioningGnssCl2Dot, PositioningGnssCl2Text), (MonitorGnssRDot, MonitorGnssRText),
                     (MonitorGnssBl1Dot, MonitorGnssBl1Text), (MonitorGnssBl2Dot, MonitorGnssBl2Text),
                     (MonitorGnssCl1Dot, MonitorGnssCl1Text), (MonitorGnssCl2Dot, MonitorGnssCl2Text)
                 })
        {
            pair.Text.Text = "НЕТ ДАННЫХ";
            pair.Text.Foreground = (MediaBrush)FindResource("MutedBrush");
        }
    }

    private void ResetLiveRtkSignalReadouts()
    {
        foreach (var item in new[] {
            RtkCcFusionText, RtkCcRtkText, RtkCcSatellitesText,
            RtkCcQualityText, RtkCcModeText, RtkCcReferenceText,
            RtkCcLoraText, RtkCcVisionText, RtkCcBrightnessText })
        {
            item.Text = "НЕТ ДАННЫХ";
            item.Foreground = (MediaBrush)FindResource("MutedBrush");
            item.ToolTip = null;
        }
        RtkCcScopeText.Text = "Ожидание свежих RTK/GNSS/VIO данных";
        RobotGnssSignalText.Text = "GNSS РОБОТА · НЕТ ДАННЫХ\nBL1 — · BL2 —";
        BaseGnssSignalText.Text = "GNSS RTK · НЕТ ДАННЫХ\nCL1 — · CL2 —";
        RtkLinkSignalText.Text = "РОБОТ ↔ RTK · НЕТ ДАННЫХ\ncorrection age —";
        RobotGnssSignalText.Foreground = BaseGnssSignalText.Foreground = RtkLinkSignalText.Foreground =
            (MediaBrush)FindResource("MutedBrush");
    }

    private RobotSnapshot MergePositioningSnapshot(RobotSnapshot current, DateTimeOffset now)
    {
        // Count only protocol reports which actually contain RTK solution status.
        // The merged display snapshot may inherit an older RTK state from VIO/INS updates.
        if (current.RtkStatus is { } freshRtk && now > _lastRtkStabilitySample)
        {
            _rtkStability.Observe(now, freshRtk);
            _lastRtkStabilitySample = now;
        }
        var hasFreshPositioning = current.RtkStatus is not null || current.PositionLevel is not null ||
            current.VslamStatus is not null || current.VioStatus is not null || current.InsStatus is not null ||
            current.GpsStars is not null || current.L2Stars is not null || current.GnssR is not null ||
            current.GnssBl1 is not null || current.GnssBl2 is not null || current.GnssCl1 is not null ||
            current.GnssCl2 is not null || current.RtkAge is not null || current.RtkLatitudeStdRaw is not null ||
            current.RtkLongitudeStdRaw is not null || current.RtkTop4TotalMean is not null || current.RtkCoViewStars is not null ||
            current.RtkReset is not null || current.RtkRtcmReady is not null || !string.IsNullOrWhiteSpace(current.RtkLoraInfo) ||
            !string.IsNullOrWhiteSpace(current.RtkMqttInfo) || !string.IsNullOrWhiteSpace(current.RtkScoreInfo) ||
            current.VioX is not null || current.VioY is not null || current.VioHeading is not null ||
            current.VioBrightness is not null || current.VioDetectedFeatures is not null ||
            current.VioTrackedFeatures is not null || current.VioSurvivalDistance is not null;
        if (hasFreshPositioning) _lastPositioningUpdatedAt = now;

        var previous = _lastPositioningSnapshot;
        if (previous is null)
        {
            _lastPositioningSnapshot = current;
            return current;
        }

        // One shared live positioning state feeds both RTK Test and Field Monitor.
        // Previous values may bridge short packet gaps, but after 3 s every live field
        // becomes NO DATA instead of being presented indefinitely as current telemetry.
        var keepPrevious = hasFreshPositioning ||
                           (_lastPositioningUpdatedAt != DateTimeOffset.MinValue &&
                            now - _lastPositioningUpdatedAt <= TimeSpan.FromSeconds(3));

        T? Keep<T>(T? currentValue, T? previousValue) where T : struct =>
            currentValue ?? (keepPrevious ? previousValue : null);
        string? KeepText(string? currentValue, string? previousValue) =>
            !string.IsNullOrWhiteSpace(currentValue) ? currentValue : keepPrevious ? previousValue : null;

        var merged = current with
        {
            RtkStatus = Keep(current.RtkStatus, previous.RtkStatus),
            PositionLevel = Keep(current.PositionLevel, previous.PositionLevel),
            VslamStatus = Keep(current.VslamStatus, previous.VslamStatus),
            VioStatus = Keep(current.VioStatus, previous.VioStatus),
            InsStatus = Keep(current.InsStatus, previous.InsStatus),
            GpsStars = Keep(current.GpsStars, previous.GpsStars),
            L2Stars = Keep(current.L2Stars, previous.L2Stars),
            GnssR = Keep(current.GnssR, previous.GnssR),
            GnssBl1 = Keep(current.GnssBl1, previous.GnssBl1),
            GnssBl2 = Keep(current.GnssBl2, previous.GnssBl2),
            GnssCl1 = Keep(current.GnssCl1, previous.GnssCl1),
            GnssCl2 = Keep(current.GnssCl2, previous.GnssCl2),
            RtkRobotSignal = Keep(current.RtkRobotSignal, previous.RtkRobotSignal),
            RtkBaseSignal = Keep(current.RtkBaseSignal, previous.RtkBaseSignal),
            RtkConnectionStatus = Keep(current.RtkConnectionStatus, previous.RtkConnectionStatus),
            RtkMode = Keep(current.RtkMode, previous.RtkMode),
            RtkAge = Keep(current.RtkAge, previous.RtkAge),
            RtkLatitudeStdRaw = Keep(current.RtkLatitudeStdRaw, previous.RtkLatitudeStdRaw),
            RtkLongitudeStdRaw = Keep(current.RtkLongitudeStdRaw, previous.RtkLongitudeStdRaw),
            RtkDistributionStatus = Keep(current.RtkDistributionStatus, previous.RtkDistributionStatus),
            RtkTop4TotalMean = Keep(current.RtkTop4TotalMean, previous.RtkTop4TotalMean),
            RtkCoViewStars = Keep(current.RtkCoViewStars, previous.RtkCoViewStars),
            RtkReset = Keep(current.RtkReset, previous.RtkReset),
            RtkRtcmReady = Keep(current.RtkRtcmReady, previous.RtkRtcmReady),
            RtkLoraInfo = KeepText(current.RtkLoraInfo, previous.RtkLoraInfo),
            RtkMqttInfo = KeepText(current.RtkMqttInfo, previous.RtkMqttInfo),
            RtkScoreInfo = KeepText(current.RtkScoreInfo, previous.RtkScoreInfo),
            VioX = Keep(current.VioX, previous.VioX),
            VioY = Keep(current.VioY, previous.VioY),
            VioHeading = Keep(current.VioHeading, previous.VioHeading),
            VioBrightness = Keep(current.VioBrightness, previous.VioBrightness),
            VioDetectedFeatures = Keep(current.VioDetectedFeatures, previous.VioDetectedFeatures),
            VioTrackedFeatures = Keep(current.VioTrackedFeatures, previous.VioTrackedFeatures),
            VioSurvivalDistance = Keep(current.VioSurvivalDistance, previous.VioSurvivalDistance)
        };
        _lastPositioningSnapshot = merged;
        return merged;
    }

    private static string DescribeVio(int? code) => code switch
    {
        null => "Нет данных",
        0 => "НЕТ СИГНАЛА",
        1 => "ИНИЦИАЛИЗАЦИЯ",
        2 => "НОРМА",
        3 => "ПЛОХОЙ СИГНАЛ",
        _ => "НЕИЗВЕСТНО"
    };

    private static (string Label, string Key, int? Value)[] GnssValues(RobotSnapshot snapshot) =>
    [
        ("R", "gnss_r", snapshot.GnssR ?? snapshot.GpsStars),
        ("BL1", "gnss_bl1", snapshot.GnssBl1),
        ("BL2", "gnss_bl2", snapshot.GnssBl2),
        ("CL1", "gnss_cl1", snapshot.GnssCl1),
        ("CL2", "gnss_cl2", snapshot.GnssCl2 ?? snapshot.L2Stars)
    ];

    private static string FormatAgc(double? value) => value?.ToString("0.0", CultureInfo.InvariantCulture) ?? "—";

    private static void AddGnssValues(IDictionary<string, double> target, RobotSnapshot snapshot)
    {
        foreach (var item in GnssValues(snapshot))
            if (item.Value is not null) target[item.Key] = item.Value.Value;
    }

    private static void AddRtkSignalValues(IDictionary<string, double> target, RobotSnapshot snapshot)
    {
        if (snapshot.RtkAge is not null) target["rtk_age"] = snapshot.RtkAge.Value;
        if (snapshot.PositionLevel is not null) target["rtk_pos_level"] = snapshot.PositionLevel.Value;
        if (snapshot.RtkLatitudeStdRaw is not null) target["rtk_lat_std"] = snapshot.RtkLatitudeStdRaw.Value;
        if (snapshot.RtkLongitudeStdRaw is not null) target["rtk_lon_std"] = snapshot.RtkLongitudeStdRaw.Value;
        if (snapshot.RtkTop4TotalMean is not null) target["rtk_top4_mean"] = snapshot.RtkTop4TotalMean.Value;
        if (snapshot.RtkCoViewStars is not null) target["rtk_co_view"] = snapshot.RtkCoViewStars.Value;
        if (snapshot.RtkRtcmReady is not null) target["rtk_rtcm_ready"] = snapshot.RtkRtcmReady.Value;
        if (snapshot.RtkReset is not null) target["rtk_reset"] = snapshot.RtkReset.Value;
    }

    private void SetGnssAntennaReadout(System.Windows.Controls.TextBlock target, RobotSnapshot snapshot,
        bool inline = false)
    {
        target.Inlines.Clear();
        var values = GnssValues(snapshot);
        for (var index = 0; index < values.Length; index++)
        {
            var item = values[index];
            target.Inlines.Add(new System.Windows.Documents.Run($"{item.Label} {item.Value?.ToString() ?? "—"}")
            {
                Foreground = SatelliteBrush(item.Value)
            });
            if (index < values.Length - 1)
                target.Inlines.Add(inline ? new System.Windows.Documents.Run("  ")
                    : new System.Windows.Documents.LineBreak());
        }
        target.ToolTip = "GNSS: меньше 10 — красный; 10–20 — оранжевый; больше 20 — зелёный.";
    }

    private MediaBrush SatelliteBrush(int? value) => value switch
    {
        null => (MediaBrush)FindResource("MutedBrush"),
        < 10 => (MediaBrush)FindResource("ErrorBrush"),
        <= 20 => new SolidColorBrush(MediaColor.FromRgb(255, 138, 61)),
        _ => (MediaBrush)FindResource("AccentBrush")
    };

    private void SetAgcInlineReadout(System.Windows.Controls.TextBlock target, bool multiline = false)
    {
        target.Inlines.Clear();
        target.Inlines.Add(new System.Windows.Documents.Run("AGC ")
            { Foreground = (MediaBrush)FindResource("MutedBrush") });
        var values = new[] { ("L1", _lastAgcL1, 70d), ("L2", _lastAgcL2, 80d), ("L5", _lastAgcL5, 70d) };
        for (var index = 0; index < values.Length; index++)
        {
            var item = values[index];
            target.Inlines.Add(new System.Windows.Documents.Run($"{item.Item1} {FormatAgc(item.Item2)}")
            {
                Foreground = (MediaBrush)FindResource(AgcBrushKey(item.Item2, item.Item3))
            });
            if (index < values.Length - 1)
                target.Inlines.Add(multiline ? new System.Windows.Documents.LineBreak()
                    : new System.Windows.Documents.Run("  "));
        }
    }

    private void SetMonitorSchemeNetworkReadout()
    {
        MonitorSchemeNetworkText.Inlines.Clear();
        AddSignalLine("BLE", _lastMonitorBluetoothRssi);
        MonitorSchemeNetworkText.Inlines.Add(new System.Windows.Documents.LineBreak());
        AddSignalLine("Wi‑Fi", _lastMonitorWifiRssi);
        MonitorSchemeNetworkText.Inlines.Add(new System.Windows.Documents.LineBreak());
        AddSignalLine("4G", _lastMonitorCellularRssi);
        MonitorSchemeNetworkText.Inlines.Add(new System.Windows.Documents.LineBreak());
        MonitorSchemeNetworkText.Inlines.Add(new System.Windows.Documents.Run(
            _liveLoraClientNumber is null ? "LoRa —" : $"LoRa {_liveLoraClientNumber}")
        {
            Foreground = (MediaBrush)FindResource(_liveLoraClientNumber is null ? "MutedBrush" : "AccentBrush")
        });

        void AddSignalLine(string label, double? rssi)
        {
            MonitorSchemeNetworkText.Inlines.Add(new System.Windows.Documents.Run(
                rssi is null ? $"{label} —" : $"{label} {rssi.Value:0.0} dBm")
            {
                Foreground = NetworkSignalBrush(rssi)
            });
        }
    }

    private MediaBrush NetworkSignalBrush(double? rssi) => rssi switch
    {
        null => (MediaBrush)FindResource("MutedBrush"),
        >= -70 => (MediaBrush)FindResource("AccentBrush"),
        >= -85 => (MediaBrush)FindResource("WarnBrush"),
        _ => (MediaBrush)FindResource("ErrorBrush")
    };

    private void SetMonitorSchemePositionReadout(RobotSnapshot snapshot, string monitorIns)
    {
        MonitorSchemePositionText.Inlines.Clear();
        AddPositionValue($"RTK {snapshot.RtkText}", snapshot.RtkStatus switch
        {
            null => "MutedBrush",
            4 => "AccentBrush",
            5 => "WarnBrush",
            _ => "ErrorBrush"
        });
        MonitorSchemePositionText.Inlines.Add(new System.Windows.Documents.LineBreak());
        AddPositionValue($"VIO {snapshot.VioText}", snapshot.VioQualityStatus switch
        {
            null => "MutedBrush",
            2 => "AccentBrush",
            1 => "WarnBrush",
            _ => "ErrorBrush"
        });
        MonitorSchemePositionText.Inlines.Add(new System.Windows.Documents.LineBreak());
        AddPositionValue($"Fusion {monitorIns}", snapshot.InsStatus switch
        {
            null => "MutedBrush",
            2 => "AccentBrush",
            1 => "WarnBrush",
            _ => "ErrorBrush"
        });

        void AddPositionValue(string text, string brushKey) =>
            MonitorSchemePositionText.Inlines.Add(new System.Windows.Documents.Run(text)
                { Foreground = (MediaBrush)FindResource(brushKey) });
    }

    private void SetRtkSignalQuality(System.Windows.Controls.TextBlock target, RobotSnapshot snapshot)
    {
        var link = RtkLinkState(snapshot);
        target.Text = $"GNSS {snapshot.RtkText} · RTK {link.Label}";
        target.Foreground = (MediaBrush)FindResource(snapshot.RtkStatus is null ? "MutedBrush" : RtkStateBrush(snapshot.RtkStatus));
        target.ToolTip = "Только фактическое GNSS-состояние и подтверждённая RTK/corrections-связь; внутренние R/B/LINK byte-коды не отображаются.";
    }

    private void ApplyPositioningStatusColors(RobotSnapshot snapshot)
    {
        string RtkBrush() => snapshot.RtkStatus switch { null or 0 => "MutedBrush", 4 => "AccentBrush", 5 => "WarnBrush", _ => "ErrorBrush" };
        string VioBrush() => snapshot.VioQualityStatus switch { null or 0 => "MutedBrush", 2 => "AccentBrush", 1 => "WarnBrush", _ => "ErrorBrush" };
        string InsBrush() => snapshot.InsStatus switch { null or 0 => "MutedBrush", 2 => "AccentBrush", 1 => "WarnBrush", _ => "ErrorBrush" };
        MediaBrush Resolve(string key)
        {
            try { return (MediaBrush)FindResource(key); }
            catch { return (MediaBrush)FindResource("MutedBrush"); }
        }
        PositioningRtkText.Foreground = Resolve(RtkBrush());
        PositioningRtkQualityText.Foreground = Resolve(RtkBrush());
        SetSignalDot(PositioningRtkDot, RtkBrush());
        SetSignalDot(PositioningRtkQualityDot, RtkBrush());
        PositioningVioText.Foreground = Resolve(VioBrush());
        SetSignalDot(PositioningVioDot, VioBrush());
        PositioningInsText.Foreground = Resolve(InsBrush());
        SetSignalDot(PositioningInsDot, InsBrush());
        if (_liveLoraClientNumber is null)
        {
            PositioningLoraText.Foreground = (MediaBrush)FindResource("MutedBrush");
            SetSignalDot(PositioningLoraDot, "MutedBrush");
        }
        MonitorPositionRtkText.Foreground = PositioningRtkText.Foreground;
        MonitorPositionVioText.Foreground = PositioningVioText.Foreground;
        MonitorPositionInsText.Foreground = PositioningInsText.Foreground;
        SetStatusBadge(MonitorPositionRtkText, RtkBrush());
        SetStatusBadge(MonitorPositionVioText, VioBrush());
        SetStatusBadge(MonitorPositionInsText, InsBrush());
        SetSignalDot(MonitorPositionRtkDot, RtkBrush());
        SetSignalDot(MonitorPositionVioDot, VioBrush());
        SetSignalDot(MonitorPositionInsDot, InsBrush());
        MonitorLoraText.Foreground = _liveLoraClientNumber is null ? (MediaBrush)FindResource("MutedBrush") : (MediaBrush)FindResource("TextBrush");
        SetStatusBadge(MonitorLoraText, "MutedBrush");
        SetSignalDot(MonitorLoraDot, "MutedBrush");
        var satelliteValues = GnssValues(snapshot).Where(item => item.Value is not null).Select(item => item.Value!.Value).ToArray();
        var goodSatellites = satelliteValues.Length > 0 && satelliteValues.All(value => value >= 20);
        var goodRtk = snapshot.RtkStatus == 4;
        var goodVio = snapshot.VioQualityStatus == 2;
        var anyMissing = snapshot.RtkStatus is null || snapshot.VioQualityStatus is null || satelliteValues.Length == 0;
        MonitorSchemePositionText.Foreground = (MediaBrush)FindResource(anyMissing ? "MutedBrush" : goodRtk && goodVio && goodSatellites ? "AccentBrush" : "ErrorBrush");
    }

    private void SetStatusBadge(System.Windows.Controls.TextBlock target, string brushKey)
    {
        var foreground = (MediaBrush)FindResource(brushKey);
        target.Foreground = foreground;
        target.Background = foreground.Clone();
        target.Background.Opacity = 0.16;
        target.Padding = new Thickness(6, 2, 6, 2);
    }

    /// <summary>
    /// Show actual robot notifications from the connected workspace, separate from
    /// inferred working-mode transitions. The event's original code and timestamp
    /// are displayed without promoting any event to a hardware PASS.
    /// </summary>
    public void SetDashboardNotifications(IEnumerable<RobotErrorOccurrence> notifications)
    {
        if (!Dispatcher.CheckAccess())
        {
            var copy = notifications.ToArray();
            _ = Dispatcher.BeginInvoke(new Action(() => SetDashboardNotifications(copy)));
            return;
        }
        var recent = notifications
            .OrderByDescending(entry => entry.Time ?? DateTimeOffset.MinValue)
            .Take(5)
            .ToArray();
        if (recent.Length == 0) return;
        DashboardRecentEventsList.Items.Clear();
        foreach (var entry in recent)
        {
            var stamp = entry.Time?.ToLocalTime().ToString("dd.MM HH:mm") ?? "—";
            var code = entry.Code != 0 ? $" · код {entry.Code}" : string.Empty;
            DashboardRecentEventsList.Items.Add($"{stamp}  {entry.Name}{code}");
        }
    }

    public void SetActiveErrorCount(int count)
    {
        _activeErrorCount = Math.Max(0, count);
        if (_stressRecording) StressErrorText.Text = _stressErrorEventCount.ToString(CultureInfo.InvariantCulture);
        UpdateRobotOperatingState(DateTimeOffset.Now, null);
        RefreshServiceDashboard(DateTimeOffset.Now);
    }

    private IEnumerable<RealtimeChart> RobotStateCharts()
    {
        yield return MonitorPowerChart;
        yield return MonitorActivityChart;
        yield return MonitorWheelDetailChart;
        yield return MonitorCuttingDetailChart;
        yield return MonitorTemperatureChart;
        yield return MonitorNavigationChart;
        yield return PositioningStateChart;
        yield return PositioningSatelliteChart;
        if (_robotProfile.Capabilities.Lidar) yield return PositioningLidarChart;
    }

    private void UpdateRobotOperatingState(DateTimeOffset time, string? systemText)
    {
        var wheelActive = _wheelSpeeds.Values.Any(value => Math.Abs(value) > 0.02);
        var cutterActive = Math.Max(Math.Abs(_leftCutterSignedRpm), Math.Abs(_rightCutterSignedRpm)) > 100;
        var firmwareWorking = _lastRobotSystemStatus is 3 or 7 or 8;
        var firmwareCharging = _lastRobotSystemStatus == 6 || _lastChargeState is >= 2;
        var firmwareTransition = _lastRobotSystemStatus is 1 or 4 or 5;
        var signedCurrentText = _lastSignedBmsCurrent is { } amps
            ? $"{amps:+0.0;-0.0;0.0} A" : "— A";
        var (key, label, color) = _activeErrorCount > 0
            ? ("error", $"ОСТАНОВЛЕН С ОШИБКОЙ · {_activeErrorCount}", MediaColor.FromRgb(255, 74, 91))
            : firmwareCharging || _lastSignedBmsCurrent is > 0.10
                ? ("charging", $"ЗАРЯЖАЕТСЯ · {signedCurrentText}", MediaColor.FromRgb(92, 169, 255))
                : firmwareWorking || wheelActive || cutterActive
                    ? ("working", "РАБОТАЕТ", MediaColor.FromRgb(69, 212, 157))
                    : firmwareTransition || _lastRobotSystemStatus is null
                        ? ("transition", "ПЕРЕХОД / НЕТ СТАТУСА", MediaColor.FromRgb(255, 214, 92))
                        : ("idle", "ОСТАНОВЛЕН / ОЖИДАНИЕ", MediaColor.FromRgb(130, 148, 170));
        var detail = string.IsNullOrWhiteSpace(systemText) ? string.Empty : $" · {systemText}";
        EvaluateUnexpectedStop(time, key, label + detail, wheelActive, cutterActive);
        MonitorRobotStateText.Text = label + detail;
        MonitorRobotStateBorder.BorderBrush = new SolidColorBrush(color);
        MonitorRobotStateText.Foreground = new SolidColorBrush(color);
        MonitorRobotStateText.Background = new SolidColorBrush(MediaColor.FromArgb(42, color.R, color.G, color.B));
        MonitorRobotStateText.Padding = new Thickness(8, 4, 8, 4);
        if (_activeRobotStateKey == key && _activeRobotStateStartedAt is not null) return;
        if (_activeRobotStateKey is not null && _activeRobotStateStartedAt is not null)
        {
            var completed = new RealtimeChartOperation($"robot-state-{_robotStateSequence}",
                _activeRobotStateLabel ?? _activeRobotStateKey, _activeRobotStateStartedAt.Value, time,
                StateColor(_activeRobotStateKey), "DONE");
            foreach (var chart in RobotStateCharts()) chart.UpsertOperation(completed);
        }
        _activeRobotStateKey = key;
        _activeRobotStateLabel = label + detail;
        _activeRobotStateStartedAt = time;
        // Timeline only reports decoded transitions; firmware status/telemetry has to exist.
        if (key != "transition" || _lastRobotSystemStatus is not null)
        {
            if (DashboardRecentEventsList.Items.Count == 1 &&
                DashboardRecentEventsList.Items[0] is string placeholder &&
                placeholder.StartsWith("Ожидание", StringComparison.Ordinal))
                DashboardRecentEventsList.Items.Clear();
            DashboardRecentEventsList.Items.Insert(0,
                $"{time.ToLocalTime():HH:mm:ss}  ·  {label}");
            while (DashboardRecentEventsList.Items.Count > 5)
                DashboardRecentEventsList.Items.RemoveAt(DashboardRecentEventsList.Items.Count - 1);
        }
        _robotStateSequence++;
        var active = new RealtimeChartOperation($"robot-state-{_robotStateSequence}", _activeRobotStateLabel,
            time, null, color);
        foreach (var chart in RobotStateCharts()) chart.UpsertOperation(active);
    }

    private void EvaluateUnexpectedStop(DateTimeOffset time, string key, string label,
        bool wheelActive, bool cutterActive)
    {
        if (key == "working")
        {
            if (_workingStateStartedAt is null) _workingStateStartedAt = time;
            if (_unexpectedStopNotified)
                RuntimeNotificationRaised?.Invoke("Работа робота возобновилась после ненормальной остановки.", false);
            _unexpectedStopCandidateAt = null;
            _unexpectedStopNotified = false;
            return;
        }

        if (key is "charging" or "error")
        {
            _workingStateStartedAt = null;
            _unexpectedStopCandidateAt = null;
            _unexpectedStopNotified = false;
            return;
        }

        if (_workingStateStartedAt is null || time - _workingStateStartedAt < TimeSpan.FromSeconds(15)) return;
        if (wheelActive || cutterActive) return;
        _unexpectedStopCandidateAt ??= time;
        if (_unexpectedStopNotified || time - _unexpectedStopCandidateAt < TimeSpan.FromSeconds(10)) return;

        _unexpectedStopNotified = true;
        var cause = _activeErrorCount > 0 ? $"активных ошибок: {_activeErrorCount}" :
            _lastRobotSystemStatus is null ? "системный статус потерян" : $"статус {_lastRobotSystemStatus}";
        AddMonitorAlert("unexpected_work_stop",
            $"Ненормальная остановка: задача прервалась, колёса и ножи остановлены ({cause}).", time);
        foreach (var chart in RobotStateCharts())
            chart.UpsertOperation(new RealtimeChartOperation($"unexpected-stop-{time:O}",
                "НЕНОРМАЛЬНАЯ ОСТАНОВКА", _unexpectedStopCandidateAt.Value, null,
                MediaColor.FromRgb(255, 74, 91), label));
    }

    private static MediaColor StateColor(string state) => state switch
    {
        "error" => MediaColor.FromRgb(255, 74, 91),
        "charging" => MediaColor.FromRgb(92, 169, 255),
        "working" => MediaColor.FromRgb(69, 212, 157),
        "transition" => MediaColor.FromRgb(255, 214, 92),
        "offline" => MediaColor.FromRgb(62, 72, 88),
        _ => MediaColor.FromRgb(130, 148, 170)
    };

    private static double Imbalance(double left, double right)
    {
        var maximum = Math.Max(Math.Abs(left), Math.Abs(right));
        return maximum < 0.001 ? 0 : Math.Abs(left - right) / maximum * 100;
    }

    private static string DescribeLoad(double value) => value switch
    {
        < 15 => "Свободное вращение / малая нагрузка",
        < 45 => "Средняя нагрузка",
        < 75 => "Высокая нагрузка",
        _ => "Критически высокая нагрузка"
    };

    private static string FormatDuration(double seconds) => DurationTextFormatter.FormatSeconds(seconds);

    private static string FormatMileage(double? mileage, string unit)
    {
        if (mileage is null) return "Нет данных";
        if (unit.Contains("km", StringComparison.OrdinalIgnoreCase)) return $"{mileage:0.0} км";
        return mileage >= 1000 ? $"{mileage / 1000d:0.0} км" : $"{mileage:0.0} м";
    }



}
