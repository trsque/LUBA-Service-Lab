using System.Diagnostics;
using System.Collections.Concurrent;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using LubaLinkInspector.Models;
using LubaLinkInspector.Protocol;
using Windows.Devices.Enumeration;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Storage.Streams;

namespace LubaLinkInspector.Services;

public sealed record BlePerformanceSnapshot(double PacketsPerSecond, double AverageDecodeMilliseconds, int DecodeQueueSize, long TotalPackets);

public sealed class BleRobotClient : IAsyncDisposable
{
    private sealed record IncomingPayload(byte[] Payload, DateTimeOffset FirstFrameAt, DateTimeOffset CompleteFrameAt, long Generation);
    private readonly ConcurrentDictionary<ulong, BleDeviceItem> _devices = new();
    private readonly BlufiFrameAssembler _frames = new();
    private readonly SemaphoreSlim _operationGate = new(1, 1);
    private readonly BleTxScheduler _txScheduler = new();
    private readonly ConcurrentDictionary<(int Type, int SubCommand), TaskCompletionSource<string?>>
        _messageBusWaiters = new();
    // MamoSuite service replies are often multipart: an empty ACK arrives first and the
    // actual factory-test data follows later. Keep a target-aware collector alongside the
    // legacy first-response waiter so normal telemetry paths are not changed.
    private readonly ConcurrentDictionary<(int Type, int SubCommand, int Sender), ConcurrentQueue<string>>
        _mamoSuiteResponseCollectors = new();
    private readonly ConcurrentDictionary<string, TaskCompletionSource<AgcSnapshot>> _agcWaiters = new();
    private readonly ConcurrentDictionary<string, TaskCompletionSource<PdtInfoSnapshot>> _pdtInfoWaiters = new();
    private readonly PdtInfoCorrelationLedger _pdtInfoCorrelation = new();
    private readonly Pdt54Backoff _pdt54Backoff = new();
    private readonly SemaphoreSlim _connectivityGate = new(1, 1);
    private long _connectionGeneration;
    private long _lastRawFrameUtcTicks;
    private long _lastSuccessfulWriteUtcTicks;
    private int _discoveryRxWindowActive;
    public long ConnectionGeneration => Volatile.Read(ref _connectionGeneration);
    public bool DiscoveryRxWindowActive => Volatile.Read(ref _discoveryRxWindowActive) != 0;
    public DateTimeOffset? LastSuccessfulWriteAt
    {
        get
        {
            var ticks = Interlocked.Read(ref _lastSuccessfulWriteUtcTicks);
            return ticks == 0 ? null : new DateTimeOffset(ticks, TimeSpan.Zero);
        }
    }
    public DateTimeOffset? LastRawFrameAt
    {
        get
        {
            var ticks = Interlocked.Read(ref _lastRawFrameUtcTicks);
            return ticks == 0 ? null : new DateTimeOffset(ticks, TimeSpan.Zero);
        }
    }
    private int _transportFaulted;
    private TaskCompletionSource<BmsSnapshot>? _detailedBmsWaiter;
    private string? _detailedBmsExpectedSessionId;
    private bool _detailedBmsTransportUnavailable;
    private DateTimeOffset _nextDetailedBmsRetryAt;
    private readonly SemaphoreSlim _agcGate = new(1, 1);
    private readonly Channel<IncomingPayload> _incomingPayloads = Channel.CreateUnbounded<IncomingPayload>(new UnboundedChannelOptions
    {
        SingleReader = true,
        SingleWriter = false,
        AllowSynchronousContinuations = false
    });
    private readonly CancellationTokenSource _incomingProcessorCancellation = new();
    private readonly Task _incomingProcessorTask;
    private long _incomingTotalPackets;
    private long _incomingWindowPackets;
    private long _incomingWindowDecodeTicks;
    private int _incomingQueueSize;
    private DateTimeOffset _incomingWindowStartedAt = DateTimeOffset.UtcNow;
    private readonly object _cuttingTelemetryLock = new();
    private readonly object _wheelTelemetryLock = new();
    private readonly object _errorHistoryLock = new();
    private BluetoothLEAdvertisementWatcher? _watcher;
    private BluetoothLEDevice? _device;
    private GattSession? _gattSession;
    private GattDeviceService? _service;
    private GattCharacteristic? _writeCharacteristic;
    private GattCharacteristic? _notifyCharacteristic;
    private byte _outerSequence;
    private int _protobufSequence = 1;
    private bool _pdtModeActive;
    private volatile bool _parkingNavigationActive;
    private bool _cuttingTestActive;
    private bool _wheelTestActive;
    private bool _autoMapRunActive;
    private AutoMapRunVariant? _autoMapRunVariant;
    private DateTimeOffset _serviceUndockCommandAt = DateTimeOffset.MinValue;
    private double _lastLeftCuttingRpm;
    private double _lastRightCuttingRpm;
    private double _lastLeftCuttingCurrent;
    private double _lastRightCuttingCurrent;
    private double _lastWheelSpeed;
    private double _lastWheelCurrent;
    private WheelMotorValidationSnapshot? _lastWheelValidation;
    private TaskCompletionSource<RobotErrorHistorySnapshot>? _errorHistoryWaiter;
    private DateTimeOffset? _lastErrorHistoryAckAt;
    private RobotErrorHistorySnapshot? _reportErrorHistoryFallback;
    private bool _errorHistoryRequestActive;
    private int _fastTelemetryCycle;
    private RobotProfile _profile = RobotProfileCatalog.Resolve(null, null);
    private BleDeviceItem? _lastDeviceItem;
    private bool _readOnlyFieldMode;
    private int _wifiRequestId;
    private TaskCompletionSource<RobotWifiScanResult>? _wifiScanWaiter;
    private TaskCompletionSource<RobotWifiNetworkInfo>? _wifiInfoWaiter;
    private TaskCompletionSource<RobotWifiConnectResult>? _wifiConnectWaiter;
    private TaskCompletionSource<RobotTaskControlAck>? _endTaskWaiter;
    private int _agcTransportMode; // 0 unknown, 1 direct MessageBus, 2 legacy PDT_INFO
    private DateTimeOffset _nextAgcProbeAt = DateTimeOffset.MinValue;
    private DateTimeOffset _nextLoraReadAt = DateTimeOffset.MinValue;
    private TaskCompletionSource<string>? _loraNumberWaiter;

    public BleRobotClient()
    {
        _txScheduler.Profiled += TxSchedulerOnProfiled;
        _incomingProcessorTask = Task.Run(() => ProcessIncomingPayloadsAsync(_incomingProcessorCancellation.Token));
    }

    public bool IsConnected
    {
        get
        {
            if (Volatile.Read(ref _transportFaulted) != 0) return false;
            try
            {
                return _device?.ConnectionStatus == BluetoothConnectionStatus.Connected &&
                       _writeCharacteristic is not null && _notifyCharacteristic is not null;
            }
            catch (ObjectDisposedException) { return false; }
        }
    }

    public string? ConnectedName => _device?.Name;
    public bool IsHm442 => _profile.HardwareCode.Equals("HM442", StringComparison.OrdinalIgnoreCase);
    // Retail model can be resolved before an explicit HM442 hardware report.
    // LB2PL is the same confirmed VA family; exclude Mini, later generations and other HM profiles.
    public bool SupportsBmsDiscovery => IsHm442 ||
        (_profile.Generation == 3 && !_profile.IsMini &&
         (_profile.HardwareCode.Equals("LB2PL", StringComparison.OrdinalIgnoreCase) ||
          (_profile.HardwareCode.Equals("UNKNOWN", StringComparison.OrdinalIgnoreCase) &&
           _profile.ProductName.StartsWith("LUBA 3", StringComparison.OrdinalIgnoreCase))));
    public RobotProfile Profile => _profile;
    public bool IsPdtModeActive => _pdtModeActive;
    public bool ReadOnlyFieldMode => _readOnlyFieldMode;
    public bool IsErrorHistoryReadActive
    {
        get
        {
            lock (_errorHistoryLock) return _errorHistoryRequestActive;
        }
    }

    public void ConfigureProductModel(string? productModelName, string? hardwareProfile = null) =>
        _profile = RobotProfileCatalog.Resolve(productModelName, hardwareProfile);

    public event Action<BleDeviceItem>? DeviceSeen;
    public event Action<string>? StateChanged;
    public event Action<DiagnosticEvent>? RawFrameReceived;
    public event Action<DiagnosticEvent, RobotSnapshot?, BmsSnapshot?, StationTemperatureSnapshot?,
        NodeTelemetrySnapshot?>? PacketReceived;
    /// <summary>Unmodified read-only PDT_INFO responses; retains string fields, versions and raw state codes.</summary>
    public event Action<PdtInfoSnapshot>? PdtInfoReceived;
    public event Action<PdtInfoObservation>? PdtInfoObserved;
    /// <summary>
    /// Active wheelSet verification. PASS requires measured motion feedback from
    /// every LF/RF/LB/RB channel; PDT_INFO 4 state codes are never used as presence.
    /// </summary>
    public event Action<WheelMotorValidationSnapshot>? WheelMotorValidationReceived;
    public event Action<RobotErrorHistorySnapshot>? ErrorHistoryReceived;
    public event Action<string>? FactoryKeysLiveReceived;
    public event Action<RobotErrorHistorySnapshot>? ActiveErrorsChanged;
    public event Action<RobotProfile>? ProfileChanged;
    public event Action<bool, string>? ConnectionChanged;
    public event Action<RobotNotification>? RobotNotificationReceived;
    public event Action<RobotTaskControlAck>? NavigationReturnAckReceived;
    public event Action<BlePerformanceSnapshot>? PerformanceStatsChanged;
    public event Action<BleTxProfile>? TxProfiled;

    public void SetReadOnlyFieldMode(bool enabled)
    {
        _readOnlyFieldMode = enabled;
        StateChanged?.Invoke(enabled
            ? "Полевое наблюдение · только чтение · PDT и управление заблокированы"
            : "Сервисное управление разрешено; PDT будет включён только при необходимости");
    }

    public void StartScan()
    {
        AppLogger.Info("ble_scan_started", new { existingDevices = _devices.Count });
        StopScan();
        _devices.Clear();
        _watcher = new BluetoothLEAdvertisementWatcher
        {
            ScanningMode = BluetoothLEScanningMode.Active
        };
        _watcher.Received += WatcherOnReceived;
        _watcher.Stopped += WatcherOnStopped;
        _watcher.Start();
        StateChanged?.Invoke("Поиск BLE-устройств…");
    }

    public void StopScan()
    {
        AppLogger.Info("ble_scan_stop_requested", new { watcher = _watcher is not null });
        if (_watcher is null) return;
        _watcher.Received -= WatcherOnReceived;
        _watcher.Stopped -= WatcherOnStopped;
        if (_watcher.Status is BluetoothLEAdvertisementWatcherStatus.Started or
            BluetoothLEAdvertisementWatcherStatus.Created)
            _watcher.Stop();
        _watcher = null;
    }

    public async Task ConnectAsync(BleDeviceItem item)
    {
        AppLogger.Info("ble_connect_requested", new { item.Name, item.Address, item.DeviceId });
        StopScan();
        await DisconnectAsync();
        _lastDeviceItem = item;
        Exception? lastError = null;
        for (var outerAttempt = 1; outerAttempt <= 2; outerAttempt++)
        {
            try
            {
                if (outerAttempt > 1) item.DeviceId = null;
                StateChanged?.Invoke($"Подключение к {item.Name} · попытка {outerAttempt}/2…");
                AppLogger.Info("ble_connect_attempt", new { outerAttempt, item.Name, item.Address, item.DeviceId });
                _device = await OpenDeviceAsync(item);
                if (_device is null)
                    throw new InvalidOperationException("Windows не смог открыть BLE-устройство.");
                _device.ConnectionStatusChanged += DeviceOnConnectionStatusChanged;

                _gattSession = await GattSession.FromDeviceIdAsync(_device.BluetoothDeviceId);
                if (_gattSession is not null)
                    _gattSession.MaintainConnection = true;

                // The first targeted GATT read establishes the physical link on many Windows
                // adapters. Waiting ten seconds for ConnectionStatus before that read made the
                // first connection needlessly slow.
                await WaitForConnectionAsync(_device, TimeSpan.FromMilliseconds(250));
                (_service, _writeCharacteristic, _notifyCharacteristic) =
                    await DiscoverTransportAsync(_device);
                await SubscribeToNotificationsAsync(_notifyCharacteristic);
                Volatile.Write(ref _transportFaulted, 0);

                _outerSequence = 0;
                Interlocked.Exchange(ref _protobufSequence, 1);
                _pdtModeActive = false;
                _cuttingTestActive = false;
                _wheelTestActive = false;
                _autoMapRunActive = false;
                _autoMapRunVariant = null;
                _serviceUndockCommandAt = DateTimeOffset.MinValue;
                _detailedBmsTransportUnavailable = false;
                Volatile.Write(ref _detailedBmsExpectedSessionId, null);
                Interlocked.Exchange(ref _detailedBmsWaiter, null)?.TrySetCanceled();
                StateChanged?.Invoke($"Подключено: {_device.Name} · FF02 активен");
                Interlocked.Increment(ref _connectionGeneration);
                ConnectionChanged?.Invoke(true, $"Подключено: {_device.Name}");
                AppLogger.Info("ble_connect_succeeded", new { item.Name, address = item.Address, generation = ConnectionGeneration, service = _service?.Uuid, write = _writeCharacteristic?.Uuid, notify = _notifyCharacteristic?.Uuid });
                return;
            }
            catch (Exception error)
            {
                lastError = error;
                AppLogger.Error("ble_connect_failed", error, new { outerAttempt, item.Name, item.Address, connectionStatus = _device?.ConnectionStatus.ToString() });
                StateChanged?.Invoke($"BLE {outerAttempt}/2: {error.Message}");
                await CleanupTransportAsync();
                if (outerAttempt < 2)
                {
                    StateChanged?.Invoke(outerAttempt == 1
                        ? "Windows сбрасывает кэш и перестраивает GATT-сеанс…"
                        : "Повторно открываю робота по Bluetooth-адресу…");
                    // A running mower often keeps advertising while Windows still owns a stale
                    // service table from the previous phone/PC connection.  Releasing the device
                    // and waiting for one supervision interval lets the next uncached request
                    // materialise FFFF without asking the user to stop the mowing task.
                    await Task.Delay(650);
                }
            }
        }

        throw new InvalidOperationException(
            $"Не удалось подключиться к транспортному сервису робота после двух быстрых попыток. {lastError?.Message}",
            lastError);
    }

    private static async Task<BluetoothLEDevice?> OpenDeviceAsync(BleDeviceItem item)
    {
        if (!string.IsNullOrWhiteSpace(item.DeviceId))
        {
            var bySavedId = await BluetoothLEDevice.FromIdAsync(item.DeviceId);
            if (bySavedId is not null) return bySavedId;
        }

        // The advertisement already gives us the Bluetooth address. Opening it directly avoids
        // a full Windows device enumeration, which was the dominant delay on the very first
        // connection. Retain the resulting device path so reconnects can still use FromIdAsync.
        var byAddress = await BluetoothLEDevice.FromBluetoothAddressAsync(item.Address);
        if (byAddress is not null)
        {
            item.DeviceId = byAddress.DeviceId;
            return byAddress;
        }

        // Fallback for adapters/drivers that expose the mower only through the complete Windows
        // device path (notably while the mower is already executing a task).
        var selector = BluetoothLEDevice.GetDeviceSelectorFromBluetoothAddress(item.Address);
        var matches = await DeviceInformation.FindAllAsync(selector);
        var information = matches.FirstOrDefault();
        if (information is not null)
        {
            item.DeviceId = information.Id;
            var byId = await BluetoothLEDevice.FromIdAsync(information.Id);
            if (byId is not null) return byId;
        }

        return null;
    }

    private static async Task WaitForConnectionAsync(BluetoothLEDevice device, TimeSpan timeout)
    {
        var started = DateTimeOffset.UtcNow;
        while (device.ConnectionStatus != BluetoothConnectionStatus.Connected &&
               DateTimeOffset.UtcNow - started < timeout)
            await Task.Delay(250);
        // A number of Windows Bluetooth drivers do not change ConnectionStatus until the
        // first GATT operation.  Do not fail here; the targeted service request below is the
        // authoritative connection attempt and still has its own retry budget.
    }

    private async Task SubscribeToNotificationsAsync(GattCharacteristic characteristic)
    {
        characteristic.ValueChanged += NotifyCharacteristicOnValueChanged;
        await Task.Delay(300);
        var descriptor = (characteristic.CharacteristicProperties & GattCharacteristicProperties.Notify) != 0
            ? GattClientCharacteristicConfigurationDescriptorValue.Notify
            : GattClientCharacteristicConfigurationDescriptorValue.Indicate;
        var diagnostics = new List<string>();
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            try
            {
                var status = await characteristic
                    .WriteClientCharacteristicConfigurationDescriptorAsync(descriptor);
                diagnostics.Add($"{attempt}:{status}");
                if (status == GattCommunicationStatus.Success)
                {
                    StateChanged?.Invoke($"GATT: FF02 {descriptor} включён");
                    return;
                }
            }
            catch (Exception error)
            {
                diagnostics.Add($"{attempt}:{error.HResult:X8}:{error.Message}");
            }
            if (attempt < 2) await Task.Delay(500);
        }
        characteristic.ValueChanged -= NotifyCharacteristicOnValueChanged;
        throw new InvalidOperationException($"Не удалось включить FF02: {string.Join("; ", diagnostics)}.");
    }

    /// <summary>
    /// A single low-priority idle transport operation. Null means no operation was
    /// admitted. No actuator command, no PDT transition, no CCCD disable/re-enable cycle.
    /// </summary>
    public async Task<BleTxProfile?> TryIdleLinkMaintenanceAsync(bool rearmFf02,
        Func<bool> admission, CancellationToken token)
    {
        var generation = ConnectionGeneration;
        bool Allowed() => !token.IsCancellationRequested && generation == ConnectionGeneration &&
            IsConnected && !_readOnlyFieldMode && !_wheelTestActive && !_cuttingTestActive &&
            !_autoMapRunActive && !_parkingNavigationActive && !IsErrorHistoryReadActive && admission();
        if (!Allowed() || !await _operationGate.WaitAsync(0, token)) return null;
        try
        {
            if (!Allowed() || _txScheduler.QueuedCount != 0) return null;
            if (!rearmFf02)
                return await SendPayloadAsync(LubaProtocol.CreateRegularBatteryRequest(NextSequence()),
                    "BLE KEEP-ALIVE · 130/46", priority: BleTxPriority.Background,
                    deduplicationKey: "idle:ble:heartbeat", cancellationToken: token);

            // Keep the installed ValueChanged handler; rewrite the CCCD to the same
            // Notify/Indicate state. Never write None (would deliberately lose RX).
            var notify = _notifyCharacteristic;
            if (notify is null) return null;
            return await _txScheduler.ScheduleAsync("BLE FF02 · CCCD re-arm", BleTxPriority.Background,
                async schedulerToken =>
                {
                    if (!Allowed() || !ReferenceEquals(notify, _notifyCharacteristic))
                        throw new OperationCanceledException("Idle FF02 repair no longer admitted.", schedulerToken);
                    var descriptor = (notify.CharacteristicProperties & GattCharacteristicProperties.Notify) != 0
                        ? GattClientCharacteristicConfigurationDescriptorValue.Notify
                        : GattClientCharacteristicConfigurationDescriptorValue.Indicate;
                    using var limit = CancellationTokenSource.CreateLinkedTokenSource(schedulerToken, token);
                    limit.CancelAfter(TimeSpan.FromSeconds(3));
                    var status = await notify.WriteClientCharacteristicConfigurationDescriptorAsync(descriptor)
                        .AsTask(limit.Token);
                    if (status != GattCommunicationStatus.Success)
                        throw new InvalidOperationException($"FF02 CCCD re-arm: {status}");
                }, deduplicationKey: "idle:ble:ff02", maxQueueAge: TimeSpan.FromSeconds(1),
                maxRetries: 0, cancellationToken: token);
        }
        finally { _operationGate.Release(); }
    }

    public async Task ReconnectAsync()
    {
        if (_lastDeviceItem is null)
            throw new InvalidOperationException("Нет сохранённого BLE-устройства для переподключения.");
        await ConnectAsync(_lastDeviceItem);
    }

    public async Task ForceReconnectAsync(CancellationToken cancellationToken = default)
    {
        if (_lastDeviceItem is null)
            throw new InvalidOperationException("Нет сохранённого BLE-устройства для переподключения.");
        StateChanged?.Invoke("Телеметрия остановилась · принудительный сброс зависшего GATT-сеанса");
        await CleanupTransportAsync();
        _lastDeviceItem.DeviceId = null;
        await Task.Delay(450, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        await ConnectAsync(_lastDeviceItem);
    }

    private async Task<(GattDeviceService Service, GattCharacteristic Write, GattCharacteristic Notify)>
        DiscoverTransportAsync(BluetoothLEDevice device)
    {
        var diagnostics = new List<string>();
        var targetedModes = new[]
        {
            BluetoothCacheMode.Cached,
            BluetoothCacheMode.Uncached,
            BluetoothCacheMode.Cached
        };
        for (var index = 0; index < targetedModes.Length; index++)
        {
            var attempt = index + 1;
            var cacheMode = targetedModes[index];
            StateChanged?.Invoke($"GATT: быстрый поиск FFFF {attempt}/3 · {cacheMode}");
            var result = await device.GetGattServicesForUuidAsync(LubaProtocol.ServiceUuid, cacheMode);
            var protocolError = result.ProtocolError is null ? "--" : result.ProtocolError.Value.ToString("X2");
            diagnostics.Add($"{attempt}:{cacheMode}:{result.Status}:0x{protocolError}");
            if (result.Status == GattCommunicationStatus.Success)
            {
                var ordered = result.Services.ToArray();
                StateChanged?.Invoke($"GATT {attempt}/3: FFFF сервисов {ordered.Length}");
                foreach (var service in ordered)
                {
                    var writeResult = await service.GetCharacteristicsForUuidAsync(
                        LubaProtocol.WriteUuid, cacheMode);
                    var notifyResult = await service.GetCharacteristicsForUuidAsync(
                        LubaProtocol.NotifyUuid, cacheMode);
                    var write = writeResult.Status == GattCommunicationStatus.Success
                        ? writeResult.Characteristics.FirstOrDefault() : null;
                    var notify = notifyResult.Status == GattCommunicationStatus.Success
                        ? notifyResult.Characteristics.FirstOrDefault() : null;
                    if (write is not null && notify is not null)
                    {
                        StateChanged?.Invoke("GATT: найден штатный FFFF / FF01 / FF02");
                        foreach (var unused in ordered.Where(candidate => !ReferenceEquals(candidate, service)))
                            unused.Dispose();
                        return (service, write, notify);
                    }
                }
                foreach (var service in ordered) service.Dispose();
            }
            if (attempt < targetedModes.Length) await Task.Delay(220);
        }

        // Compatibility pass for early firmware that exposes FF01/FF02 below a transport
        // service whose UUID is not reported as FFFF.  The normal path above remains the
        // targeted and faster one used by current robots.
        StateChanged?.Invoke("GATT: совместимый поиск FF01 / FF02 во всех сервисах");
        foreach (var cacheMode in new[] { BluetoothCacheMode.Uncached })
        {
            var fallback = await device.GetGattServicesAsync(cacheMode);
            diagnostics.Add($"all:{cacheMode}:{fallback.Status}:{fallback.Services.Count}");
            if (fallback.Status != GattCommunicationStatus.Success)
            {
                await Task.Delay(350);
                continue;
            }
            var services = fallback.Services.ToArray();
            foreach (var service in services)
            {
                var characteristics = await service.GetCharacteristicsAsync(cacheMode);
                if (characteristics.Status != GattCommunicationStatus.Success) continue;
                var write = characteristics.Characteristics.FirstOrDefault(characteristic =>
                    characteristic.Uuid == LubaProtocol.WriteUuid);
                var notify = characteristics.Characteristics.FirstOrDefault(characteristic =>
                    characteristic.Uuid == LubaProtocol.NotifyUuid);
                if (write is null || notify is null) continue;
                foreach (var unused in services.Where(candidate => !ReferenceEquals(candidate, service)))
                    unused.Dispose();
                StateChanged?.Invoke($"GATT: совместимый FF01 / FF02 найден в {service.Uuid:D} · {cacheMode}");
                return (service, write, notify);
            }
            foreach (var service in services) service.Dispose();
            await Task.Delay(350);
        }

        var status = device.ConnectionStatus == BluetoothConnectionStatus.Connected
            ? "Windows сообщает Connected, но транспорт FF01/FF02 не найден"
            : "BLE-устройство отключено или недоступно";
        throw new InvalidOperationException($"{status}. GATT: {string.Join("; ", diagnostics)}. " +
            "Робот может продолжать работу; проверьте радиус Bluetooth и повторите подключение.");
    }

    public async Task DisconnectAsync()
    {
        Interlocked.Increment(ref _connectionGeneration);
        Interlocked.Exchange(ref _lastRawFrameUtcTicks, 0);
        Interlocked.Exchange(ref _lastSuccessfulWriteUtcTicks, 0);
        if (IsConnected)
        {
            try
            {
                if (_wheelTestActive)
                    await SendCriticalPayloadAsync(LubaProtocol.CreateWheelMotorTestRequest(0, NextSequence()),
                        "Аварийная остановка колёсных моторов перед отключением");
                if (_cuttingTestActive)
                    await SendCriticalPayloadAsync(LubaProtocol.CreateCuttingMotorTestRequest(false, NextSequence()),
                        "Аварийная остановка режущих моторов перед отключением");
                if (_autoMapRunActive && _autoMapRunVariant is { } variant)
                    await SendCriticalPayloadAsync(LubaProtocol.CreateAutoMapRunRequest(variant, false,
                            NextSequence(), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()),
                        "Auto Map Run · аварийное завершение перед отключением");
                if (_pdtModeActive)
                    await SendPayloadAsync(LubaProtocol.CreatePdtModeRequest(false, NextSequence()),
                        "Выход из сервисного режима PDT перед отключением");
                await Task.Delay(120);
            }
            catch (Exception error)
            {
                StateChanged?.Invoke($"Не удалось завершить сервисный режим перед отключением: {error.Message}");
            }
        }
        _txScheduler.DropPendingBackground("BLE disconnect");
        _cuttingTestActive = false;
        _wheelTestActive = false;
        _autoMapRunActive = false;
        _autoMapRunVariant = null;
        _pdtModeActive = false;
        _agcTransportMode = 0;
        _nextAgcProbeAt = DateTimeOffset.MinValue;
        _nextLoraReadAt = DateTimeOffset.MinValue;
        Interlocked.Exchange(ref _loraNumberWaiter, null)?.TrySetCanceled();
        foreach (var waiter in _agcWaiters.Values) waiter.TrySetCanceled();
        _agcWaiters.Clear();
        foreach (var waiter in _pdtInfoWaiters.Values) waiter.TrySetCanceled();
        _pdtInfoWaiters.Clear();
        Interlocked.Exchange(ref _detailedBmsWaiter, null)?.TrySetCanceled();
        Volatile.Write(ref _detailedBmsExpectedSessionId, null);
        _detailedBmsTransportUnavailable = false;
        foreach (var waiter in _messageBusWaiters.Values)
            waiter.TrySetCanceled();
        _messageBusWaiters.Clear();
        _mamoSuiteResponseCollectors.Clear();
        lock (_errorHistoryLock)
        {
            _errorHistoryWaiter?.TrySetCanceled();
            _errorHistoryWaiter = null;
            _reportErrorHistoryFallback = null;
            _errorHistoryRequestActive = false;
        }
        if (_notifyCharacteristic is not null)
        {
            _notifyCharacteristic.ValueChanged -= NotifyCharacteristicOnValueChanged;
            try
            {
                await _notifyCharacteristic.WriteClientCharacteristicConfigurationDescriptorAsync(
                    GattClientCharacteristicConfigurationDescriptorValue.None);
            }
            catch
            {
                // Connection may already be gone.
            }
        }
        if (_device is not null)
            _device.ConnectionStatusChanged -= DeviceOnConnectionStatusChanged;
        _notifyCharacteristic = null;
        _writeCharacteristic = null;
        _service?.Dispose();
        _service = null;
        if (_gattSession is not null)
        {
            _gattSession.MaintainConnection = false;
            _gattSession.Dispose();
            _gattSession = null;
        }
        _device?.Dispose();
        _device = null;
        StateChanged?.Invoke("Отключено");
    }

    private async Task CleanupTransportAsync()
    {
        Interlocked.Increment(ref _connectionGeneration);
        Interlocked.Exchange(ref _lastRawFrameUtcTicks, 0);
        Interlocked.Exchange(ref _lastSuccessfulWriteUtcTicks, 0);
        _txScheduler.DropPendingBackground("GATT transport cleanup");
        if (_notifyCharacteristic is not null)
        {
            _notifyCharacteristic.ValueChanged -= NotifyCharacteristicOnValueChanged;
            try
            {
                await _notifyCharacteristic.WriteClientCharacteristicConfigurationDescriptorAsync(
                    GattClientCharacteristicConfigurationDescriptorValue.None);
            }
            catch
            {
                // The failed Windows GATT session may already be gone.
            }
        }
        if (_device is not null)
            _device.ConnectionStatusChanged -= DeviceOnConnectionStatusChanged;
        _notifyCharacteristic = null;
        _writeCharacteristic = null;
        _service?.Dispose();
        _service = null;
        if (_gattSession is not null)
        {
            _gattSession.MaintainConnection = false;
            _gattSession.Dispose();
            _gattSession = null;
        }
        _device?.Dispose();
        _device = null;
    }

    public Task SendSyncAsync() => RunSerializedAsync(() => SendPayloadAsync(
        LubaProtocol.CreateBleSync(NextSequence()), "Синхронизация BLE"));

    public Task LeaveDockAsync() => RunSerializedAsync(async () =>
    {
        if (_readOnlyFieldMode)
            throw new InvalidOperationException("Выезд со станции запрещён при выполнении рабочего задания.");
        if (!IsConnected) throw new InvalidOperationException("Робот не подключён.");
        if (_wheelTestActive || _cuttingTestActive || _autoMapRunActive)
            throw new InvalidOperationException("Завершите другие моторные испытания.");
        await SendPayloadAsync(
            LubaProtocol.CreateOneTouchLeaveDockRequest(NextSequence(), _profile.IsLuba3),
            "MctlNav one-touch leave dock · OEM field 26 / 1");
        // A short-lived, one-shot permit for RETURN TO DOCK *only*. Never unlock
        // field motor tests or other actuator commands when READ ONLY is set.
        _serviceUndockCommandAt = DateTimeOffset.UtcNow;
    });

    public Task ReturnToDockAsync() => RunSerializedAsync(async () =>
    {
        if (_readOnlyFieldMode)
            throw new InvalidOperationException("Автоматическая парковка недоступна в режиме только чтения.");
        if (!IsConnected)
            throw new InvalidOperationException("Робот не подключён.");
        await SendPayloadAsync(
            LubaProtocol.CreateReturnToDockRequest(NextSequence(), directNavigationReceiver: true),
            "Автоматическая команда возврата на зарядную станцию");
    });

    /// <summary>
    /// For the supervised multi-cycle dock test only, after this BLE session
    /// itself performed a bounded service wheel exit. A READ ONLY latch may be triggered
    /// transiently by autonomous undock motion; do not globally clear it.
    /// This exception sends only the OEM NavTaskCtrl recharge-test action=10.
    /// </summary>
    public Task ReturnToDockAfterServiceUndockAsync() => RunSerializedAsync(async () =>
    {
        if (!IsConnected) throw new InvalidOperationException("Робот не подключён.");
        if (_wheelTestActive || _cuttingTestActive || _autoMapRunActive)
            throw new InvalidOperationException("PARK запрещён при активных сервисных испытаниях.");
        if (_pdtModeActive)
            throw new InvalidOperationException("PARK не отправлен: сервисный режим PDT остаётся активным.");
        var now = DateTimeOffset.UtcNow;
        if (_serviceUndockCommandAt == DateTimeOffset.MinValue ||
            now < _serviceUndockCommandAt ||
            now - _serviceUndockCommandAt > TimeSpan.FromMinutes(3))
            throw new InvalidOperationException(
                "Нет подтверждённого недавнего сервисного выезда в этой BLE-сессии. PARK не отправлен.");
        // Consume before TX: a missing reply must not cause automatic duplicate
        // navigation commands; the technician must inspect the robot first.
        _serviceUndockCommandAt = DateTimeOffset.MinValue;
        await SendPayloadAsync(LubaProtocol.CreateReturnToDockServiceTestRequest(NextSequence(), directNavigationReceiver: true),
            "Комплексная парковка · OEM recharge test NavTaskCtrl type=1/action=10");
    });

    public async Task<RobotWifiNetworkInfo?> GetRobotNetworkInfoAsync(CancellationToken cancellationToken = default)
    {
        await _operationGate.WaitAsync(cancellationToken);
        try
        {
            if (!IsConnected) return null;
            var id = Interlocked.Increment(ref _wifiRequestId) & 0x7FFFFFFF;
            if (id == 0) id = Interlocked.Increment(ref _wifiRequestId);
            var waiter = new TaskCompletionSource<RobotWifiNetworkInfo>(TaskCreationOptions.RunContinuationsAsynchronously);
            Interlocked.Exchange(ref _wifiInfoWaiter, waiter)?.TrySetCanceled();
            try
            {
                await SendPayloadAsync(LubaProtocol.CreateRobotNetworkInfoRequest(NextSequence(), id),
                    "Wi-Fi: читаю SSID текущего соединения робота");
                var result = await waiter.Task.WaitAsync(TimeSpan.FromSeconds(4), cancellationToken);
                return result.RequestId == id ? result : null;
            }
            catch (TimeoutException) { return null; }
            finally { Interlocked.CompareExchange(ref _wifiInfoWaiter, null, waiter); }
        }
        finally { _operationGate.Release(); }
    }

    public async Task<IReadOnlyList<RobotWifiNetwork>> ScanRobotWifiAsync(
        CancellationToken cancellationToken = default)
    {
        await _operationGate.WaitAsync(cancellationToken);
        try
        {
            if (!IsConnected) throw new InvalidOperationException("Сначала подключитесь по BLE.");
            var id = Interlocked.Increment(ref _wifiRequestId) & 0x7FFFFFFF;
            if (id == 0) id = Interlocked.Increment(ref _wifiRequestId);
            var waiter = new TaskCompletionSource<RobotWifiScanResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            Interlocked.Exchange(ref _wifiScanWaiter, waiter)?.TrySetCanceled();
            await SendPayloadAsync(LubaProtocol.CreateRobotWifiScanRequest(NextSequence(), id),
                "Wi-Fi: запрошен список сетей у радиомодуля робота");
            try
            {
                var answer = await waiter.Task.WaitAsync(TimeSpan.FromSeconds(16), cancellationToken);
                if (answer.RequestId != id)
                    throw new InvalidDataException("Wi-Fi ответ не соответствует запросу сканирования.");
                return answer.Networks;
            }
            catch (TimeoutException)
            {
                throw new TimeoutException("Робот не ответил на BLE Wi-Fi scan. Список сетей компьютера не подменяется.");
            }
            finally { Interlocked.CompareExchange(ref _wifiScanWaiter, null, waiter); }
        }
        finally { _operationGate.Release(); }
    }

    public async Task<RobotWifiConnectResult> ConnectRobotWifiAsync(
        string ssid, string password, bool hasPassword, CancellationToken cancellationToken = default,
        bool allowReadOnlyWhenDocked = false)
    {
        await _operationGate.WaitAsync(cancellationToken);
        try
        {
            if (!IsConnected) throw new InvalidOperationException("Сначала подключитесь по BLE.");
            if (_readOnlyFieldMode && !allowReadOnlyWhenDocked)
                throw new InvalidOperationException("Подключение к Wi-Fi запрещено в режиме только чтения.");
            var id = Interlocked.Increment(ref _wifiRequestId) & 0x7FFFFFFF;
            if (id == 0) id = Interlocked.Increment(ref _wifiRequestId);
            var waiter = new TaskCompletionSource<RobotWifiConnectResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            Interlocked.Exchange(ref _wifiConnectWaiter, waiter)?.TrySetCanceled();
            var frame = LubaProtocol.CreateRobotWifiConnectRequest(NextSequence(), id, ssid, password, hasPassword);
            // NEVER write frame bytes to capture. The serialized protobuf contains password.
            await SendPayloadAsync(frame, $"Wi-Fi: подключение робота к SSID «{ssid}» (пароль скрыт)",
                containsSecrets: true);
            try
            {
                var answer = await waiter.Task.WaitAsync(TimeSpan.FromSeconds(35), cancellationToken);
                if (answer.RequestId != id)
                    throw new InvalidDataException("Wi-Fi connect response does not match request.");
                return answer;
            }
            catch (TimeoutException)
            {
                throw new TimeoutException("Робот не вернул результат Wi-Fi подключения за 35 секунд.");
            }
            finally { Interlocked.CompareExchange(ref _wifiConnectWaiter, null, waiter); }
        }
        finally { _operationGate.Release(); }
    }

    // Legacy API. The TESTING page uses BeginEndTaskTestingAsync so status polls
    // start immediately after TX, independently of the optional ACK.
    public async Task<RobotTaskControlAck?> EndCurrentTaskAsync(
        CancellationToken cancellationToken = default, bool allowReadOnlyForTaskEnd = false)
    {
        var ackTask = await BeginEndTaskTestingAsync(
            _profile.IsLuba3, cancellationToken, allowReadOnlyForTaskEnd);
        return await ackTask;
    }

    public async Task<Task<RobotTaskControlAck?>> BeginEndTaskTestingAsync(
        bool directNavigationReceiver, CancellationToken cancellationToken = default,
        bool allowReadOnlyForTaskEnd = false)
    {
        await _operationGate.WaitAsync(cancellationToken);
        try
        {
            if (!IsConnected) throw new InvalidOperationException("Робот не подключён.");
            if (_readOnlyFieldMode && !allowReadOnlyForTaskEnd)
                throw new InvalidOperationException("END TASK запрещён в режиме только чтения.");
            if (_wheelTestActive || _cuttingTestActive || _autoMapRunActive)
                throw new InvalidOperationException("Завершите активные сервисные испытания приводов / Auto Map.");
            var waiter = new TaskCompletionSource<RobotTaskControlAck>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            Interlocked.Exchange(ref _endTaskWaiter, waiter)?.TrySetCanceled();
            try
            {
                var sequence = NextSequence();
                await SendCriticalPayloadAsync(LubaProtocol.CreateEndTaskRequest(
                    sequence, directNavigationReceiver),
                    $"TESTING END TASK · NavTaskCtrl 1/4 · receiver={(directNavigationReceiver ? 17 : 1)} · sequence={sequence}");
            }
            catch
            {
                Interlocked.CompareExchange(ref _endTaskWaiter, null, waiter);
                throw;
            }
            return ObserveTaskControlAckAsync(waiter, cancellationToken);
        }
        finally { _operationGate.Release(); }
    }

    private async Task<RobotTaskControlAck?> ObserveTaskControlAckAsync(
        TaskCompletionSource<RobotTaskControlAck> waiter, CancellationToken cancellationToken)
    {
        try { return await waiter.Task.WaitAsync(TimeSpan.FromSeconds(9), cancellationToken); }
        catch (TimeoutException) { return null; }
        finally { Interlocked.CompareExchange(ref _endTaskWaiter, null, waiter); }
    }

    /// <summary>Pure read-only state poll, without auxiliary LoRa requests.</summary>
    public Task RequestTaskStateOnlyAsync(CancellationToken cancellationToken = default) =>
        RunSerializedAsync(async () =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsConnected) throw new InvalidOperationException("BLE потеряно.");
            await SendPayloadAsync(LubaProtocol.CreateSystemSnapshotRequest(NextSequence()),
                "END TASK · read-only проверка DeviceWorkState");
        });

    public Task RequestSystemSnapshotAsync() => RunSerializedAsync(async () =>
    {
        await SendPayloadAsync(LubaProtocol.CreateSystemSnapshotRequest(NextSequence()), "Запрос общего состояния");
        if (DateTimeOffset.UtcNow < _nextLoraReadAt) return;
        _nextLoraReadAt = DateTimeOffset.UtcNow.AddSeconds(30);
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            await SendPayloadAsync(LubaProtocol.CreateLoraNumberReadRequest(NextSequence()),
                $"Чтение номера LoRa · MctlSys 33/op=1 · попытка {attempt}/3");
            if (attempt < 3) await Task.Delay(120);
        }
        await SendPayloadAsync(LubaProtocol.CreateMammotionKitLoraRegisterReadRequest(NextSequence()),
            "Чтение номера LoRa · Mammotion Kit MessageBus 38/27");
    });

    public Task RequestLoraNumberAsync() => RunSerializedAsync(async () =>
    {
        await SendPayloadAsync(LubaProtocol.CreateLoraNumberReadRequest(NextSequence()),
            "Чтение номера LoRa · MctlSys 33/op=1");
        await Task.Delay(100);
        await SendPayloadAsync(LubaProtocol.CreateMammotionKitLoraRegisterReadRequest(NextSequence()),
            "Чтение номера LoRa · Mammotion Kit MessageBus 38/27");
    });

    public async Task<string> ReadLoraNumberAsync(CancellationToken cancellationToken = default)
    {
        await _operationGate.WaitAsync(cancellationToken);
        try
        {
            var waiter = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            Interlocked.Exchange(ref _loraNumberWaiter, waiter)?.TrySetCanceled();
            for (var attempt = 1; attempt <= 5 && !waiter.Task.IsCompleted; attempt++)
            {
                await SendPayloadAsync(LubaProtocol.CreateLoraNumberReadRequest(NextSequence()),
                    $"Чтение номера LoRa · MctlSys · попытка {attempt}/5");
                var completed = await Task.WhenAny(waiter.Task, Task.Delay(140, cancellationToken));
                if (completed == waiter.Task) return await waiter.Task;

                await SendPayloadAsync(LubaProtocol.CreateMammotionKitLoraRegisterReadRequest(NextSequence()),
                    $"Чтение номера LoRa · Mammotion Kit 38/27 · попытка {attempt}/5");
                completed = await Task.WhenAny(waiter.Task, Task.Delay(250, cancellationToken));
                if (completed == waiter.Task) return await waiter.Task;
            }
            throw new InvalidOperationException("Робот не вернул номер LoRa после пяти запросов.");
        }
        finally
        {
            Interlocked.Exchange(ref _loraNumberWaiter, null);
            _operationGate.Release();
        }
    }

    public Task SetLoraNumberAsync(string number) => RunSerializedAsync(async () =>
    {
        if (!IsConnected) throw new InvalidOperationException("Робот не подключён.");
        await SendPayloadAsync(LubaProtocol.CreateLoraNumberWriteRequest(number, NextSequence()),
            $"Запись номера LoRa · MctlSys 33/op=2 · {number}");
        await Task.Delay(700);
        var waiter = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _loraNumberWaiter, waiter)?.TrySetCanceled();
        try
        {
            await SendPayloadAsync(LubaProtocol.CreateLoraNumberReadRequest(NextSequence()),
                "Контрольное чтение номера LoRa после записи · MctlSys");
            await Task.Delay(120);
            if (!waiter.Task.IsCompleted)
                await SendPayloadAsync(LubaProtocol.CreateMammotionKitLoraRegisterReadRequest(NextSequence()),
                    "Контрольное чтение номера LoRa после записи · Mammotion Kit 38/27");
            var confirmed = await waiter.Task.WaitAsync(TimeSpan.FromSeconds(3));
            if (!string.Equals(confirmed, number.Trim(), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"LoRa не подтверждён: ожидался {number}, робот вернул {confirmed}.");
        }
        finally { Interlocked.CompareExchange(ref _loraNumberWaiter, null, waiter); }
    });

    public async Task<RobotErrorHistorySnapshot> RequestErrorHistoryAsync(
        CancellationToken cancellationToken = default)
    {
        lock (_errorHistoryLock)
        {
            if (_errorHistoryRequestActive)
                throw new InvalidOperationException("Запрос истории ошибок уже выполняется.");
            _errorHistoryRequestActive = true;
            _reportErrorHistoryFallback = null;
        }

        var requestStarted = DateTimeOffset.UtcNow;
        var requestId = Guid.NewGuid().ToString("N")[..8];
        var entries = new Dictionary<(int Code, long? Timestamp), RobotErrorOccurrence>();
        var rawValues = new List<long>();
        int? declaredCount = null;
        int? formatVersion = null;
        int? totalEventCounter = null;
        int? bufferLength = null;
        var noGrowth = 0;
        var confirmedEmptyHistory = false;
        string? pdtWarning = null;

        void Merge(RobotErrorHistorySnapshot snapshot)
        {
            var before = entries.Count;
            foreach (var item in snapshot.Entries)
                entries.TryAdd((item.Code, item.RawTimestamp ?? item.Time?.ToUnixTimeSeconds()), item);
            rawValues.AddRange(snapshot.RawValues);
            declaredCount ??= snapshot.DeclaredCount;
            formatVersion ??= snapshot.FormatVersion;
            if (snapshot.TotalEventCounter is { } counter)
                totalEventCounter = totalEventCounter is null ? counter : Math.Max(totalEventCounter.Value, counter);
            bufferLength ??= snapshot.BufferLength;
            if (snapshot.DeclaredCount == 0 && snapshot.FormatVersion is not null && snapshot.RawValues.Count >= 2)
                confirmedEmptyHistory = true;
            noGrowth = entries.Count == before ? noGrowth + 1 : 0;
        }

        try
        {
            // Mammotion Kit establishes PDT before get_errorcode. Several robots return
            // only a short capability bitmap before PDT and the full persistent list after it.
            try
            {
                await EnterServiceModeAsync();
            }
            catch (InvalidOperationException error)
            {
                // Retain compatibility with generations that expose get_errorcode outside
                // PDT, but include the failed PDT negotiation in the final diagnostic.
                pdtWarning = error.Message;
                StateChanged?.Invoke($"История ошибок: PDT не подтверждён, пробую совместимый запрос · {error.Message}");
            }

            await RunSerializedAsync(() => SendPayloadAsync(
                LubaProtocol.CreateSystemSnapshotRequest(NextSequence()),
                "Чтение карты ошибок из системного отчёта"));
            await Task.Delay(250, cancellationToken);

            // Some generations advance an internal window after another get_errorcode
            // request. The gate is held only for the BLE write, never for the reply wait,
            // so live telemetry and motor commands remain responsive.
            const int maximumWindows = 12;
            for (var request = 1; request <= maximumWindows; request++)
            {
                var pageReceived = false;
                for (var retry = 1; retry <= 2 && !pageReceived; retry++)
                {
                    var waiter = new TaskCompletionSource<RobotErrorHistorySnapshot>(
                        TaskCreationOptions.RunContinuationsAsynchronously);
                    lock (_errorHistoryLock) _errorHistoryWaiter = waiter;
                    StateChanged?.Invoke($"ERROR HISTORY request sent · id {requestId} · page {request}/{maximumWindows} · try {retry}/2");
                    await RunSerializedAsync(() => SendPayloadAsync(
                        LubaProtocol.CreateErrorHistoryRequest(NextSequence()),
                        $"Чтение истории ошибок {request}/{maximumWindows} · попытка {retry}/2"));
                    try
                    {
                        var page = await waiter.Task.WaitAsync(TimeSpan.FromSeconds(3), cancellationToken);
                        Merge(page);
                        pageReceived = true;
                        StateChanged?.Invoke($"ERROR HISTORY response received · id {requestId} · page {request}/{maximumWindows} · raw values {page.RawValues.Count} · records decoded {page.Entries.Count} · total {entries.Count}");
                    }
                    catch (TimeoutException)
                    {
                        StateChanged?.Invoke($"ERROR HISTORY timeout · id {requestId} · page {request}/{maximumWindows} · retry {retry}/2");
                    }
                    finally
                    {
                        lock (_errorHistoryLock)
                            if (ReferenceEquals(_errorHistoryWaiter, waiter)) _errorHistoryWaiter = null;
                    }
                }
                if (!pageReceived) noGrowth++;
                // declaredCount is a device-reported buffer hint, not a proof that no
                // further windows exist. Some firmware reports only the currently visible
                // window while subsequent get_errorcode requests expose older records.
                // Never stop merely because the hint was reached: continue until two
                // unanswered/unchanged windows so no historical events are discarded.
                if (noGrowth >= 2) break;
                await Task.Delay(160, cancellationToken);
            }

            // Live/category-7 errors are deliberately not merged into persistent history.
            // If get_errorcode did not return a valid memory payload, fail explicitly instead
            // of presenting the current live error map as historical data.
            if (entries.Count > 0 || confirmedEmptyHistory)
            {
                StateChanged?.Invoke($"ERROR HISTORY completed · id {requestId} · records {entries.Count} · declared {declaredCount?.ToString() ?? "?"}");
                return new RobotErrorHistorySnapshot(entries.Values
                    .OrderByDescending(item => item.Time ?? DateTimeOffset.MinValue).ToArray(),
                    declaredCount, formatVersion, rawValues,
                    TotalEventCounter: totalEventCounter, BufferLength: bufferLength);
            }
            var pdtDetails = string.IsNullOrWhiteSpace(pdtWarning) ? string.Empty : $" PDT: {pdtWarning}";
            var ackOnly = _lastErrorHistoryAckAt >= requestStarted;
            throw new InvalidOperationException(ackOnly
                ? $"GET_ERRORCODE ACK ONLY · Команда подтверждена, но память ошибок type=2 не получена.{pdtDetails} RAW BLE сохранён."
                : $"GET_ERRORCODE NO HISTORY RESPONSE · Робот не вернул полную историю.{pdtDetails} RAW BLE сохранён.");
        }
        finally
        {
            lock (_errorHistoryLock)
            {
                _errorHistoryRequestActive = false;
                _errorHistoryWaiter = null;
                _reportErrorHistoryFallback = null;
            }
        }
    }

    public Task EnterServiceModeAsync() => RunSerializedAsync(async () =>
    {
        await EnsurePdtModeCoreAsync(CancellationToken.None);
        StateChanged?.Invoke("Сервисный режим PDT активен");
    });

    public async Task StartAutoMapRunAsync(AutoMapRunVariant variant,
        CancellationToken cancellationToken = default)
    {
        await _operationGate.WaitAsync(cancellationToken);
        try
        {
            if (!IsConnected) throw new InvalidOperationException("Сначала подключите робот по BLE.");
            if (_readOnlyFieldMode)
                throw new InvalidOperationException("Auto Map Run недоступен в режиме «Только чтение».");
            if (_cuttingTestActive || _wheelTestActive)
                throw new InvalidOperationException("Сначала остановите активные тесты приводов.");
            await EnsurePdtModeCoreAsync(cancellationToken);
            await Task.Delay(500, cancellationToken);
            await SendPayloadAsync(LubaProtocol.CreateAutoMapRunRequest(variant, true,
                    NextSequence(), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()),
                $"Auto Map Run · штатный PDT-запуск · {variant}");
            StateChanged?.Invoke($"Auto Map Run · команда {variant} отправлена; проверяю фактический старт");
            var deadline = DateTimeOffset.UtcNow.AddSeconds(12);
            while (DateTimeOffset.UtcNow < deadline)
            {
                await Task.Delay(450, cancellationToken);
                await SendDiagnosticCoreAsync(SafeDiagnosticCommand.WheelMotors);
                await Task.Delay(100, cancellationToken);
                lock (_wheelTelemetryLock)
                {
                    if (Math.Abs(_lastWheelSpeed) < 0.02) continue;
                }
                _autoMapRunVariant = variant;
                _autoMapRunActive = true;
                StateChanged?.Invoke($"Auto Map Run · {variant} запущен и подтверждён движением");
                return;
            }
            await SendCriticalPayloadAsync(LubaProtocol.CreateAutoMapRunRequest(variant, false,
                    NextSequence(), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()),
                "Auto Map Run · защитная остановка после неподтверждённого запуска");
            throw new InvalidOperationException(
                "Робот не подтвердил запуск Auto Map Run за 12 секунд. Проверьте: остаточное задание/Пауза, зарядную станцию, RTK FIX и площадку 2×2 м.");
        }
        finally
        {
            _operationGate.Release();
        }
    }

    public async Task StopAutoMapRunAsync(CancellationToken cancellationToken = default)
    {
        await _operationGate.WaitAsync(cancellationToken);
        try
        {
            if (!IsConnected || !_autoMapRunActive || _autoMapRunVariant is not { } variant) return;
            await SendCriticalPayloadAsync(LubaProtocol.CreateAutoMapRunRequest(variant, false,
                    NextSequence(), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()),
                $"Auto Map Run · штатное завершение · {variant}");
            await Task.Delay(300, cancellationToken);
            _autoMapRunActive = false;
            _autoMapRunVariant = null;
            StateChanged?.Invoke("Auto Map Run · команда завершения отправлена");
        }
        finally
        {
            _operationGate.Release();
        }
    }

    public async Task ResetAutoMapRunAsync(AutoMapRunVariant variant,
        CancellationToken cancellationToken = default)
    {
        await _operationGate.WaitAsync(cancellationToken);
        try
        {
            if (!IsConnected) throw new InvalidOperationException("Робот не подключён.");
            // Reset must remain usable for its OWN Auto Map test; block only
            // unrelated physical motor validation paths.
            if (_wheelTestActive || _cuttingTestActive)
                throw new InvalidOperationException(
                    "MamoSuite Reset заблокирован, пока запущены сервисные моторные тесты.");
            await EnsurePdtModeCoreAsync(cancellationToken, allowFieldObservation: true, forceVerify: true);
            await SendCriticalPayloadAsync(LubaProtocol.CreateAutoMapRunRequest(variant, false,
                    NextSequence(), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()),
                $"Auto Map Run · сброс остаточного состояния · {variant}");
            _autoMapRunActive = false;
            _autoMapRunVariant = null;
            await Task.Delay(500, cancellationToken);
        }
        finally { _operationGate.Release(); }
    }

    public async Task RequestDiagnosticAsync(SafeDiagnosticCommand command)
    {
        await _operationGate.WaitAsync();
        try
        {
            await RequestDiagnosticCoreAsync(command, CancellationToken.None);
        }
        finally
        {
            _operationGate.Release();
        }
    }

    public async Task<GuidedDiagnosticResult> RunGuidedDiagnosticAsync(GuidedDiagnosticKind kind,
        CancellationToken cancellationToken = default)
    {
        // AGC is an asynchronous PDT response and has its own non-queuing gate. It must not
        // wait behind the much longer Communication/IMU sequence.
        if (kind == GuidedDiagnosticKind.GnssAgc)
            return await RunGnssAgcDiagnosticCoreAsync(cancellationToken);
        await _operationGate.WaitAsync(cancellationToken);
        try
        {
            return kind switch
            {
                GuidedDiagnosticKind.Communication => await RunCommunicationDiagnosticCoreAsync(cancellationToken),
                GuidedDiagnosticKind.Imu => await RunImuDiagnosticCoreAsync(cancellationToken),
                GuidedDiagnosticKind.GnssAgc => await RunGnssAgcDiagnosticCoreAsync(cancellationToken),
                _ => throw new InvalidOperationException("Неизвестный сервисный тест.")
            };
        }
        finally
        {
            _operationGate.Release();
        }
    }

    private async Task<GuidedDiagnosticResult> RunCommunicationDiagnosticCoreAsync(
        CancellationToken cancellationToken)
    {
        var values = new Dictionary<string, string>();
        var raw = new List<string>();
        var expected = new[]
        {
            "mcu-log:PING_PONG_TEST OK",
            "mcu-data:PING_PONG_TEST OK",
            "3ffff"
        };
        var labels = new[] { "MCU Log", "MCU Data", "SoC Self-Check" };
        var passed = true;
        for (var step = 0; step < 3; step++)
        {
            var response = await SendMessageBusAndWaitAsync(
                LubaProtocol.CreateGuidedDiagnosticRequest(GuidedDiagnosticKind.Communication, step,
                    NextSequence()), $"Guided Diagnosis · {labels[step]}", 130, 5 + step,
                cancellationToken, TimeSpan.FromSeconds(3));
            var clean = CleanResponse(response);
            raw.Add(clean);
            var ok = clean.Contains(expected[step], StringComparison.OrdinalIgnoreCase);
            passed &= ok;
            values[labels[step]] = ok ? "PASS" : $"FAIL · {clean}";
        }

        var temperatureResponse = await SendMessageBusAndWaitAsync(
            LubaProtocol.CreateGuidedDiagnosticRequest(GuidedDiagnosticKind.Communication, 3, NextSequence()),
            "Guided Diagnosis · X3 Core Temperature", 130, 10, cancellationToken,
            TimeSpan.FromSeconds(3));
        var temperatureText = CleanResponse(temperatureResponse);
        raw.Add(temperatureText);
        var temperatureOk = double.TryParse(FirstNumber(temperatureText), NumberStyles.Float,
            CultureInfo.InvariantCulture, out var temperature) && temperature <= 80;
        passed &= temperatureOk;
        values["X3 Core"] = temperatureOk ? $"{temperature:0.0} °C · PASS" : $"{temperatureText} · FAIL";
        return new GuidedDiagnosticResult(GuidedDiagnosticKind.Communication, passed,
            "Communication Test", passed ? "Все четыре проверки пройдены" : "Обнаружена ошибка связи или SoC",
            values, string.Join(Environment.NewLine, raw));
    }

    private async Task<GuidedDiagnosticResult> RunImuDiagnosticCoreAsync(CancellationToken cancellationToken)
    {
        var response = CleanResponse(await SendMessageBusAndWaitAsync(
            LubaProtocol.CreateGuidedDiagnosticRequest(GuidedDiagnosticKind.Imu, 0, NextSequence()),
            "Guided Diagnosis · IMU Data Check", 128, 4, cancellationToken, TimeSpan.FromSeconds(3)));
        var values = ParseKeyValueResponse(response);
        var passed = response.Contains("status:OK", StringComparison.OrdinalIgnoreCase);
        return new GuidedDiagnosticResult(GuidedDiagnosticKind.Imu, passed, "IMU Data Check",
            passed ? "Канал IMU отвечает нормально" : "IMU не вернул status:OK", values, response);
    }

    private async Task<GuidedDiagnosticResult> RunGnssAgcDiagnosticCoreAsync(CancellationToken cancellationToken)
    {
        await _agcGate.WaitAsync(cancellationToken);
        try
        {
            Exception? directError = null;
            // Re-probe on every cycle. The robot can rebuild its PDT context while changing
            // work/return/charge states, so a channel that worked once is not permanent.
            if (_agcTransportMode is not 2 || DateTimeOffset.UtcNow >= _nextAgcProbeAt)
            {
                try
                {
                    await _operationGate.WaitAsync(cancellationToken);
                    try { await EnsurePdtModeCoreAsync(cancellationToken, allowFieldObservation: true, forceVerify: true); }
                    finally { _operationGate.Release(); }
                    var direct = CleanResponse(await SendAgcBurstAndWaitAsync(cancellationToken));
                    var result = CreateAgcResult(direct);
                    _agcTransportMode = 1;
                    _nextAgcProbeAt = DateTimeOffset.UtcNow.AddMinutes(1);
                    StateChanged?.Invoke("AGCL RX · прямой канал 130/60 подтверждён");
                    return result;
                }
                catch (Exception error) when (error is not OperationCanceledException)
                {
                    directError = error;
                    _agcTransportMode = 0;
                    StateChanged?.Invoke($"AGCL · прямой канал не ответил: {error.Message}; пробую резервный PDT_INFO");
                }
            }

            string sessionId = string.Empty;
            await _operationGate.WaitAsync(cancellationToken);
            try
            {
                StateChanged?.Invoke("AGCL · краткий резервный эксклюзивный опрос");
                await EnsurePdtModeCoreAsync(cancellationToken, allowFieldObservation: true, forceVerify: true);
                await SendPayloadAsync(LubaProtocol.CreatePdtMessageBusModeRequest(true, NextSequence()),
                    "GNSS AGCL · включение специального MamoSuite PDT-канала 166/1");
                await Task.Delay(180, cancellationToken);
                var timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                var request = LubaProtocol.CreateAgcRequest(NextSequence(), timestamp, out sessionId);
                var waiter = new TaskCompletionSource<AgcSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
                if (!_agcWaiters.TryAdd(sessionId, waiter))
                    throw new InvalidOperationException("Уже выполняется запрос GNSS AGC с такой сессией.");
                StateChanged?.Invoke($"AGCL TX · PDT_INFO_REQ 181/60 · sessionId={sessionId}");
                await SendPayloadAsync(request, $"GNSS AGC · PDT_INFO_REQ 181/60 · sessionId={sessionId}");
                var agc = await waiter.Task.WaitAsync(TimeSpan.FromSeconds(4), cancellationToken);
                StateChanged?.Invoke($"AGCL RX · PDT_INFO_RSP · sessionId={agc.SessionId} · dataMsg={agc.RawText}");
                _agcTransportMode = 2;
                _nextAgcProbeAt = DateTimeOffset.UtcNow.AddMinutes(1);
                return CreateAgcResult(agc.RawText, agc.L1, agc.L2, agc.L5);
            }
            catch (Exception fallbackError) when (fallbackError is not OperationCanceledException)
            {
                _agcTransportMode = -1;
                _nextAgcProbeAt = DateTimeOffset.UtcNow.AddSeconds(10);
                throw new InvalidOperationException(
                    $"AGCL не получен ни по прямому 130/60, ни по PDT_INFO. Прямой: {directError?.Message ?? "не проверялся"}; резервный: {fallbackError.Message}",
                    fallbackError);
            }
            finally
            {
                if (!string.IsNullOrWhiteSpace(sessionId)) _agcWaiters.TryRemove(sessionId, out _);
                try
                {
                    await SendPayloadAsync(LubaProtocol.CreatePdtMessageBusModeRequest(false, NextSequence()),
                        "GNSS AGCL · выключение специального MamoSuite PDT-канала 166/3");
                }
                catch { /* best-effort cleanup; keep the original diagnostic result */ }
                _operationGate.Release();
                StateChanged?.Invoke("AGCL · резервный опрос завершён, обычная телеметрия восстановлена");
            }
        }
        finally
        {
            _agcGate.Release();
        }
    }

    private static GuidedDiagnosticResult CreateAgcResult(string rawText, double? l1 = null,
        double? l2 = null, double? l5 = null)
    {
        l1 ??= LastNamedNumber(rawText, "l1_avg", "agcl1", "l1");
        l2 ??= LastNamedNumber(rawText, "l2_avg", "agcl2", "l2");
        l5 ??= LastNamedNumber(rawText, "l5_avg", "agcl5", "l5");
        var values = new Dictionary<string, string>
        {
            ["AGCL1"] = l1?.ToString("0.##", CultureInfo.InvariantCulture) ?? "—",
            ["AGCL2"] = l2?.ToString("0.##", CultureInfo.InvariantCulture) ?? "—",
            ["AGCL5"] = l5?.ToString("0.##", CultureInfo.InvariantCulture) ?? "—"
        };
        var complete = l1 is not null && l2 is not null && l5 is not null;
        var normalCount = (l1 is >= 0 and <= 70 ? 1 : 0) + (l2 is >= 0 and <= 70 ? 1 : 0) +
                          (l5 is >= 0 and <= 70 ? 1 : 0);
        var passed = complete && normalCount >= 2;
        return new GuidedDiagnosticResult(GuidedDiagnosticKind.GnssAgc, passed,
            "GNSS Antenna · RTK AGC",
            !complete ? "Ответ получен, но отсутствуют l1_avg/l2_avg/l5_avg"
                : passed ? "Не менее двух диапазонов AGC находятся в диапазоне 0–70"
                : "Менее двух диапазонов AGC находятся в диапазоне 0–70",
            values, rawText);
    }

    private async Task<string?> SendAgcBurstAndWaitAsync(CancellationToken cancellationToken)
    {
        const int attempts = 32;
        var key = (Type: 130, SubCommand: 60);
        string? lastResponse = null;
        for (var attempt = 1; attempt <= attempts; attempt++)
        {
            var waiter = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
            if (!_messageBusWaiters.TryAdd(key, waiter))
                throw new InvalidOperationException("Уже выполняется пакетный запрос AGCL.");
            try
            {
                await SendPayloadAsync(
                    LubaProtocol.CreateGuidedDiagnosticRequest(GuidedDiagnosticKind.GnssAgc, 0, NextSequence()),
                    $"GNSS AGCL · rover_agc 130/60 · пакет {attempt}/{attempts}");
                var completed = await Task.WhenAny(waiter.Task, Task.Delay(120, cancellationToken));
                if (completed != waiter.Task) continue;
                lastResponse = await waiter.Task;
                var clean = CleanResponse(lastResponse);
                if (LastNamedNumber(clean, "l1_avg", "agcl1", "l1") is not null &&
                    LastNamedNumber(clean, "l2_avg", "agcl2", "l2") is not null &&
                    LastNamedNumber(clean, "l5_avg", "agcl5", "l5") is not null)
                    return clean;
            }
            finally
            {
                _messageBusWaiters.TryRemove(key, out _);
            }
        }
        throw new InvalidOperationException(
            $"AGCL не получен полностью после {attempts} запросов за {attempts * 0.12:0.0} с" +
            (string.IsNullOrWhiteSpace(lastResponse) ? "." : $". Последний ответ: {CleanResponse(lastResponse)}"));
    }

    private static string CleanResponse(string? response) => (response ?? string.Empty).Trim().TrimEnd('\0');

    private static string FirstNumber(string text) =>
        Regex.Match(text, @"[-+]?\d+(?:\.\d+)?", RegexOptions.CultureInvariant).Value;

    private static Dictionary<string, string> ParseKeyValueResponse(string response)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match match in Regex.Matches(response,
                     @"(?<key>[A-Za-z][A-Za-z0-9_]*):(?<value>[^,\r\n]+)", RegexOptions.CultureInvariant))
            result[match.Groups["key"].Value] = match.Groups["value"].Value.Trim();
        return result;
    }

    private static double? LastNamedNumber(string response, params string[] names)
    {
        foreach (var name in names)
        {
            var matches = Regex.Matches(response,
                $@"\b{Regex.Escape(name)}\s*:\s*(?<value>[-+]?\d+(?:\.\d+)?)",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (matches.Count > 0 && double.TryParse(matches[matches.Count - 1].Groups["value"].Value,
                    NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                return value;
        }
        return null;
    }

    public async Task RequestFastTelemetryPollAsync(CancellationToken cancellationToken,
        bool lightweight = false)
    {
        await _operationGate.WaitAsync(cancellationToken);
        try
        {
            var cycle = Interlocked.Increment(ref _fastTelemetryCycle);
            if (lightweight)
            {
                // Mini returns large multipart state frames. Rotate one node per pass so
                // the serial BLE bridge and WPF dispatcher never receive request bursts.
                var command = (cycle % 3) switch
                {
                    0 => SafeDiagnosticCommand.WheelMotors,
                    1 => SafeDiagnosticCommand.CuttingMotors,
                    _ => SafeDiagnosticCommand.LiftMechanism
                };
                await SendDiagnosticCoreAsync(command, BleTxPriority.Background,
                    $"poll:motor:{command}", cancellationToken);
            }
            else
            {
                await SendDiagnosticCoreAsync(SafeDiagnosticCommand.WheelMotors,
                    BleTxPriority.Background, "poll:motor:wheel", cancellationToken);
                await SendDiagnosticCoreAsync(SafeDiagnosticCommand.CuttingMotors,
                    BleTxPriority.Background, "poll:motor:cutting", cancellationToken);
                await SendDiagnosticCoreAsync(SafeDiagnosticCommand.LiftMechanism,
                    BleTxPriority.Background, "poll:motor:lift", cancellationToken);
            }
            // Live VS 1.30.29.26 validation (2026-09-11): MessageBus 134/4 was polled
            // repeatedly but never produced the expected extended motor report. Keep the decoder
            // for future captures, but DO NOT auto-poll an unvalidated transport: it only adds BLE
            // traffic and makes unsupported target/MOS/status fields look like they should exist.
            // LiDAR status changes much slower than motor speed. Polling it on every 120 ms
            // pass consumed the same serial bridge used by BMS and actuator commands and was
            // the main cause of long-running graphs freezing. Keep it live, but low priority.
            if (_profile.Capabilities.Lidar && cycle % 8 == 0)
            {
                await SendBackgroundPayloadAsync(LubaProtocol.CreateLidarHealthRequest(NextSequence()),
                    "Запрос состояния LiDAR", "poll:lidar:health", cancellationToken);
            }
        }
        finally
        {
            _operationGate.Release();
        }
    }

    public async Task RequestAutomaticBmsPollAsync(CancellationToken cancellationToken, bool stressPriority = false)
    {
        await _operationGate.WaitAsync(cancellationToken);
        try
        {
            // The live loop needs only the lightweight standard battery report.
            // Extended PDT/BMS and LiDAR queries remain available on demand and must not
            // block motor telemetry every second.
            await SendPayloadAsync(LubaProtocol.CreateRegularBatteryRequest(NextSequence()),
                stressPriority ? "Стресс-тест · приоритетный опрос BMS" : "Быстрый запрос батареи / SOC",
                priority: stressPriority ? BleTxPriority.Service : BleTxPriority.Background,
                deduplicationKey: "poll:battery:regular", cancellationToken: cancellationToken);
        }
        finally
        {
            _operationGate.Release();
        }
    }

    public async Task RequestAutomaticDetailedBmsPollAsync(CancellationToken cancellationToken, bool allowIdleRetry = false)
    {
        if (_parkingNavigationActive) return;
        // Live VA captures contain type-53 TX but no authoritative detailed BMS RX.
        // Once that transport is unavailable, stop repeating it in the background.
        var retry = _detailedBmsTransportUnavailable && allowIdleRetry &&
            _profile.Generation >= 3 && DateTimeOffset.Now >= _nextDetailedBmsRetryAt;
        if (_detailedBmsTransportUnavailable && !retry) return;
        await _operationGate.WaitAsync(cancellationToken);
        try
        {
            if (_parkingNavigationActive) return;
            if (retry) _nextDetailedBmsRetryAt = DateTimeOffset.Now.AddMinutes(1);
            await RequestBmsDiagnosticCoreAsync(cancellationToken, forceDetailedProbe: retry,
                priority: BleTxPriority.Background);
        }
        finally
        {
            _operationGate.Release();
        }
    }

    public Task RequestChargingInfoAsync(CancellationToken cancellationToken) =>
        RunSerializedAsync(() => SendBackgroundPayloadAsync(
            LubaProtocol.CreateChargingInfoRequest(NextSequence()),
            "Запрос Charging Info · firmware PDT 130/9", "poll:charging-info", cancellationToken));

    public Task RequestStationTemperatureAsync(CancellationToken cancellationToken) =>
        RunSerializedAsync(async () =>
        {
            if (_parkingNavigationActive) return;
            // H723 firmware 1.30.29.26 confirms typeCommand 68 for station temperature.
            // Keep 69 only as a compatibility fallback for older LUBA 3 service routes.
            await SendBackgroundPayloadAsync(LubaProtocol.CreateStationTemperatureRequest(NextSequence()),
                "Запрос температуры зарядной станции · firmware PDT 68",
                "poll:station-temperature:68", cancellationToken);
            if (_profile.Generation >= 3)
            {
                await Task.Delay(120, cancellationToken);
                await SendBackgroundPayloadAsync(
                    LubaProtocol.CreateStationTemperatureRequest(NextSequence(), 69),
                    "Legacy fallback температуры станции · sub 69",
                    "poll:station-temperature:69", cancellationToken);
            }
        });

    public async Task RequestConnectivityCheckAsync(CancellationToken cancellationToken = default)
    {
        if (!await _connectivityGate.WaitAsync(0, cancellationToken))
            throw new InvalidOperationException("MamoSuite Connect Checking уже выполняется.");
        try
        {
            if (!IsConnected) throw new InvalidOperationException("Робот не подключён.");
            var remaining = _pdt54Backoff.Remaining(DateTimeOffset.UtcNow);
            if (remaining > TimeSpan.Zero)
                throw new InvalidOperationException($"PDT_INFO 54 backoff: повтор через {Math.Ceiling(remaining.TotalSeconds)} с.");

            // Automatic module loading can start immediately after BLE connection,
            // while the robot is still in LIVE mode. Ensure the service context first;
            // otherwise the PDT_INFO 54 request may be transmitted but not answered.
            await EnsurePdtModeCoreAsync(cancellationToken,
                allowFieldObservation: true,
                forceVerify: true,
                priority: BleTxPriority.Service);

            await _operationGate.WaitAsync(cancellationToken);
            try
            {

            var descriptor = PdtInfoProbeCatalog.ConnectivityCandidates.Single();
            var enqueuedAt = DateTimeOffset.UtcNow;
            var timestamp = enqueuedAt.ToUnixTimeMilliseconds();
            var payload = LubaProtocol.CreatePdtInfoProbeRequest(
                descriptor, NextSequence(), timestamp, out var sessionId);
            _pdtInfoCorrelation.Register(sessionId, descriptor.PdtType,
                Volatile.Read(ref _connectionGeneration), enqueuedAt);
            var waiter = new TaskCompletionSource<PdtInfoSnapshot>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            if (!_pdtInfoWaiters.TryAdd(sessionId, waiter))
                throw new InvalidOperationException("MamoSuite Connect Checking уже выполняется.");

            try
            {
                StateChanged?.Invoke(
                    "MamoSuite Connect Checking · PDT_INFO 54 · ожидание результата (live обычно ~5.6 с)");
                var tx = await SendPayloadAsync(payload,
                    "MamoSuite Connect Checking · read-only PDT_INFO 54 · live-confirmed",
                    priority: BleTxPriority.Service, deduplicationKey: $"pdt:54:{sessionId}",
                    cancellationToken: cancellationToken);
                _pdtInfoCorrelation.MarkTransmitted(sessionId, tx.StartedAt ?? tx.EnqueuedAt, tx.CompletedAt);

                var completed = await Task.WhenAny(
                    waiter.Task, Task.Delay(TimeSpan.FromSeconds(8), cancellationToken));
                if (completed != waiter.Task)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!_pdtInfoCorrelation.MarkTimedOut(sessionId, DateTimeOffset.UtcNow))
                        await waiter.Task;
                    else
                    {
                        var delay = _pdt54Backoff.RecordTimeout(DateTimeOffset.UtcNow);
                        StateChanged?.Invoke($"PDT_INFO 54 TIMEOUT · sessionId={sessionId} · backoff={delay.TotalSeconds:0} s");
                    throw new TimeoutException(
                        "Робот не ответил на MamoSuite Connect Checking / PDT_INFO 54 за 8 секунд.");
                    }
                }

                var response = await waiter.Task;
                _pdt54Backoff.RecordAuthoritativeSuccess();
                var hasPdtRows = response.Values.Keys.Any(key =>
                                     key.StartsWith("PDT_", StringComparison.OrdinalIgnoreCase)) ||
                                 response.RawText.Contains("PDT_", StringComparison.OrdinalIgnoreCase);
                if (!hasPdtRows)
                    throw new InvalidOperationException(
                        $"PDT_INFO 54 ответил, но строки Connect Checking не найдены: {response.RawText}");

                StateChanged?.Invoke(
                    $"MamoSuite Connect Checking · PDT_INFO 54 · {response.Values.Count(key => key.Key.StartsWith("PDT_", StringComparison.OrdinalIgnoreCase))} rows");
            }
            finally
            {
                _pdtInfoWaiters.TryRemove(sessionId, out _);
            }
            }
            finally { _operationGate.Release(); }
        }
        finally { _connectivityGate.Release(); }
    }

    public Task RequestFirmwarePdtProbeAsync(string key, CancellationToken cancellationToken = default) =>
        RunSerializedAsync(async () =>
        {
            if (key.Equals("detailed_bms", StringComparison.OrdinalIgnoreCase))
            {
                _detailedBmsTransportUnavailable = false;
                await RequestBmsDiagnosticCoreAsync(cancellationToken, forceDetailedProbe: true);
                return;
            }

            if (PdtInfoProbeCatalog.Find(key) is { } infoDescriptor)
            {
                var enqueuedAt = DateTimeOffset.UtcNow;
                var timestamp = enqueuedAt.ToUnixTimeMilliseconds();
                var payload = LubaProtocol.CreatePdtInfoProbeRequest(infoDescriptor, NextSequence(), timestamp, out var sessionId);
                _pdtInfoCorrelation.Register(sessionId, infoDescriptor.PdtType,
                    Volatile.Read(ref _connectionGeneration), enqueuedAt);
                var waiter = new TaskCompletionSource<PdtInfoSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
                if (!_pdtInfoWaiters.TryAdd(sessionId, waiter))
                    throw new InvalidOperationException($"PDT_INFO {infoDescriptor.PdtType} уже выполняется.");
                try
                {
                    var tx = await SendPayloadAsync(payload,
                        $"PDT_INFO read-only probe · type {infoDescriptor.PdtType} · {infoDescriptor.DisplayName}" +
                        (infoDescriptor.LiveConfirmed ? " · live-confirmed" : " · probe"),
                        cancellationToken: cancellationToken);
                    _pdtInfoCorrelation.MarkTransmitted(sessionId, tx.StartedAt ?? tx.EnqueuedAt, tx.CompletedAt);
                    var completed = await Task.WhenAny(waiter.Task, Task.Delay(TimeSpan.FromSeconds(4), cancellationToken));
                    if (completed != waiter.Task)
                    {
                        _pdtInfoCorrelation.MarkTimedOut(sessionId, DateTimeOffset.UtcNow);
                        throw new TimeoutException($"Робот не ответил на PDT_INFO {infoDescriptor.PdtType} за 4 секунды.");
                    }
                    var infoResponse = await waiter.Task;
                    StateChanged?.Invoke($"PDT_INFO RX {infoDescriptor.PdtType} · {infoDescriptor.DisplayName} · {infoResponse.RawText}");
                }
                finally
                {
                    _pdtInfoWaiters.TryRemove(sessionId, out _);
                }
                return;
            }

            var descriptor = PdtFirmwareRegistry.Find(key) ??
                throw new InvalidOperationException($"Неизвестный firmware PDT probe: {key}");
            if (!descriptor.FirmwareConfirmed || !descriptor.ReadOnly || descriptor.TypeCommand is null)
                throw new InvalidOperationException($"PDT {descriptor.DisplayName} не разрешён как read-only probe.");

            // A manual probe now completes only after the matching MessageBus response arrives.
            // This is important for live validation: the UI must distinguish "sent" from "robot replied".
            var response = await SendMessageBusAndWaitAsync(
                LubaProtocol.CreateFirmwarePdtProbeRequest(descriptor, NextSequence()),
                $"Firmware PDT probe · {descriptor.TypeCommand} · {descriptor.DisplayName}" +
                (descriptor.TransportReady ? " · live transport" : " · EXPERIMENTAL empty-payload"),
                130, descriptor.TypeCommand.Value, cancellationToken, TimeSpan.FromSeconds(3));
            StateChanged?.Invoke($"Firmware PDT RX {descriptor.TypeCommand} · {descriptor.DisplayName} · {CleanResponse(response)}");
        });

    public async Task<MamoSuiteServiceTestResult> RunMamoSuiteServiceTestAsync(
        string key, CancellationToken cancellationToken = default)
    {
        var test = MamoSuite210Catalog.Find(key) ??
            throw new InvalidOperationException($"Неизвестный MamoSuite 2.10 test: {key}");
        if (!test.AppliesTo(_profile))
            throw new InvalidOperationException(
                $"{test.Label} не относится к текущему профилю {_profile.DisplayName}. Scope: {test.Scope}.");

        await _operationGate.WaitAsync(cancellationToken);
        try
        {
            // The service-app factory GET route (e.g. IMU 128/4 -> target 13)
            // is a direct, read-only MessageBus request. LUBA 3 VA firmware may
            // not acknowledge legacy PDT mode 83/1-2 even while returning live
            // 130/24-25-43 telemetry. Requiring PDT here previously prevented
            // these OEM probes from even being sent.
            // VA firmware does not acknowledge the legacy PDT-mode handshake.
            // These exact non-motion OEM routes use MessageBus directly; the
            // runner still sends DONE for stateful rain/key checks in finally.
            var directVaOem = _profile.IsLuba3 &&
                ((test.Risk == MamoSuiteTestRisk.ReadOnly && test.Set is null && test.Done is null) ||
                 test.Key is "rain" or "rain_auto" or "all_key" or "safe_key" or "all_key_auto" or "safe_key_auto" ||
                 test.Key.StartsWith("ultra_", StringComparison.OrdinalIgnoreCase) &&
                 test.Risk != MamoSuiteTestRisk.MotionHazard ||
                 test.Key.StartsWith("bumper_", StringComparison.OrdinalIgnoreCase));
            if (!directVaOem)
                await EnsurePdtModeCoreAsync(cancellationToken, allowFieldObservation: true);
            else if (test.Key != "rain_auto")
                StateChanged?.Invoke($"OEM DIRECT · bypass legacy PDT handshake · " +
                    $"GET {test.Get.Command}/{test.Get.SubCommand} target={test.Get.Receiver} · " +
                    $"profile={_profile.HardwareCode}");
            var raw = new List<string>();
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                if (test.Set is not null)
                {
                    var setRx = await SendMamoSuiteControlStepAsync(test, test.Set, "SET", cancellationToken);
                    if (!string.IsNullOrWhiteSpace(setRx)) raw.Add($"SET: {setRx}");

                    // Live VA32XZEJ (2026-10-08) proved that SET->GET->DONE in the same
                    // ~100 ms window samples the actuator before it can move. Give motion
                    // commands a short physical settling interval before the first read.
                    if (test.Risk == MamoSuiteTestRisk.MotionHazard)
                        await Task.Delay(350, cancellationToken);
                }

                if (test.RepeatUntilSatisfied)
                {
                    var budgetSeconds = test.Key.StartsWith("lift_", StringComparison.OrdinalIgnoreCase)
                        ? 25
                        : test.Risk == MamoSuiteTestRisk.MotionHazard
                            ? Math.Max(8, Math.Min(14, test.Get.TimeoutSeconds * 4))
                            : Math.Max(8, test.Get.TimeoutSeconds * 6);
                    var deadline = DateTimeOffset.UtcNow.AddSeconds(budgetSeconds);
                    while (DateTimeOffset.UtcNow < deadline && !MamoSuiteRulesSatisfied(test.Rules, raw, values))
                    {
                        var getTimeout = test.Get with
                        {
                            TimeoutSeconds = Math.Min(
                                test.Risk == MamoSuiteTestRisk.ManualInteraction ? 1.2 : 0.9,
                                test.Get.TimeoutSeconds)
                        };
                        var rx = await CollectMamoSuiteGetAsync(test, getTimeout, cancellationToken);
                        if (!string.IsNullOrWhiteSpace(rx))
                        {
                            raw.Add(rx);
                            MergeMamoSuiteValues(rx, values);
                        }
                        if (!MamoSuiteRulesSatisfied(test.Rules, raw, values))
                            await Task.Delay(120, cancellationToken);
                    }
                }
                else
                {
                    // Do not complete on the first ACK. Some factory tests (IR, rain,
                    // ultrasonic, chassis angle, C/N0) deliver the useful payload later.
                    var rx = await CollectMamoSuiteGetAsync(test, test.Get, cancellationToken);
                    if (!string.IsNullOrWhiteSpace(rx))
                    {
                        raw.Add(rx);
                        MergeMamoSuiteValues(rx, values);
                    }
                }
            }
            finally
            {
                if (test.Done is not null)
                {
                    try
                    {
                        var doneRx = await SendMamoSuiteControlStepAsync(test, test.Done, "DONE",
                            CancellationToken.None);
                        if (!string.IsNullOrWhiteSpace(doneRx)) raw.Add($"DONE: {doneRx}");
                    }
                    catch (Exception cleanupError)
                    {
                        raw.Add($"DONE ERROR: {cleanupError.Message}");
                    }
                }
            }

            var joined = string.Join(Environment.NewLine, raw);
            var passed = test.Rules.Count == 0 ? (bool?)null :
                MamoSuiteRulesVerdict(test.Rules, raw, values);
            // An isolated generic "ok" is an ACK, not an IMU/LiDAR measurement.
            // Preserve "ok" as meaningful only for older OEM tests whose factory
            // rule explicitly expects it (UART etc.).
            var hasGetEvidence = MamoSuiteEvidenceParts(raw).Any(part => !IsMamoSuiteBareAck(part));
            // The 4.12.6 IMU observation has no vendor PASS rule yet. An actual
            // status:OK + accelerometer/gyro payload is RX, not INCONCLUSIVE.
            // LiDAR scalar "0" without the expected named field is NOT evidence
            // that a sensor measured zero or that the OEM criterion failed.
            var missingNamedLidarField = test.Group.Equals("LiDAR", StringComparison.OrdinalIgnoreCase) &&
                test.Rules.Any(rule => rule.Kind == MamoSuiteRuleKind.FieldEquals) &&
                test.Rules.Where(rule => rule.Kind == MamoSuiteRuleKind.FieldEquals)
                    .All(rule => MamoSuiteTextValue(joined, rule.Field) is null);
            var summary = passed switch
            {
                true => $"PASS · {test.ExpectedText}",
                false => $"FAIL · именованное OEM-поле вне заводского критерия: {test.ExpectedText}",
                null when hasGetEvidence && test.Rules.Count == 0 =>
                    "RX · OEM телеметрия получена; аппаратный PASS/FAIL не определён",
                null when hasGetEvidence && missingNamedLidarField =>
                    "UNVERIFIED RX · ответ получен, но ожидаемого именованного поля LiDAR нет; ноль может быть статусом маршрута",
                null when hasGetEvidence =>
                    $"INCONCLUSIVE · ответ получен, но полный критерий не подтверждён: {test.ExpectedText}",
                null => $"NO DATA · полезный ответ не получен · ожидалось: {test.ExpectedText}"
            };
            if (test.Key != "rain_auto")
                StateChanged?.Invoke(
                    $"MamoSuite 2.10 · {test.Label} · {summary} · target={test.Get.Receiver} · {test.Get.Command}/{test.Get.SubCommand}");
            return new MamoSuiteServiceTestResult(test.Key, test.Label, passed, DateTimeOffset.Now,
                summary, joined, values);
        }
        finally
        {
            _operationGate.Release();
        }
    }

    private async Task<string> SendMamoSuiteControlStepAsync(MamoSuiteServiceTestDescriptor test,
        MamoSuiteCommandStep step, string phase, CancellationToken cancellationToken)
    {
        var response = await SendMessageBusAndWaitAsync(
            LubaProtocol.CreateMamoSuiteServiceRequest(step, NextSequence()),
            $"MamoSuite 2.10 · {test.Key} · {phase} · {step.DisplayText}",
            step.Command, step.SubCommand, cancellationToken,
            TimeSpan.FromSeconds(step.TimeoutSeconds));
        return CleanResponse(response);
    }

    private async Task<string> CollectMamoSuiteGetAsync(MamoSuiteServiceTestDescriptor test,
        MamoSuiteCommandStep step, CancellationToken cancellationToken)
    {
        var key = (step.Command, (int)step.SubCommand, step.Receiver);
        var queue = new ConcurrentQueue<string>();
        if (!_mamoSuiteResponseCollectors.TryAdd(key, queue))
            throw new InvalidOperationException(
                $"Уже выполняется MamoSuite collector {step.Command}/{step.SubCommand} target {step.Receiver}.");

        try
        {
            await SendPayloadAsync(
                LubaProtocol.CreateMamoSuiteServiceRequest(step, NextSequence()),
                $"MamoSuite 2.10 · {test.Key} · GET · {step.DisplayText}");

            var deadline = DateTimeOffset.UtcNow.AddSeconds(step.TimeoutSeconds);
            var lastCount = 0;
            DateTimeOffset? lastUsefulDataAt = null;
            while (DateTimeOffset.UtcNow < deadline)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var count = queue.Count;
                if (count != lastCount)
                {
                    lastCount = count;
                    lastUsefulDataAt = DateTimeOffset.UtcNow;
                    var snapshot = queue.ToArray();
                    var scratchValues = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    // Rules.Count == 0 for new Kit 4.12 observation probes.
                    // "No rule" must NOT mean "first ACK completes measurement".
                    if (test.Rules.Count > 0 &&
                        MamoSuiteRulesSatisfied(test.Rules, snapshot, scratchValues))
                        break;
                }

                // Manual switch/bumper/rain/angle tests need the whole interaction window.
                // Read-only and motion telemetry can finish after the multipart response
                // has been quiet long enough to consider it complete.
                var onlyGenericAck = test.Rules.Count == 0 &&
                    !queue.Any(part => !IsMamoSuiteBareAck(part));
                if (test.Risk != MamoSuiteTestRisk.ManualInteraction &&
                    !onlyGenericAck && lastUsefulDataAt is { } last &&
                    DateTimeOffset.UtcNow - last >= TimeSpan.FromMilliseconds(
                        test.Rules.Count == 0 ? 700 : 280))
                    break;

                await Task.Delay(50, cancellationToken);
            }

            return string.Join(Environment.NewLine, queue.ToArray());
        }
        finally
        {
            _mamoSuiteResponseCollectors.TryRemove(key, out _);
        }
    }

    // Empty and transport-only acknowledgements are not diagnostic values.
    private static bool IsMamoSuiteBareAck(string? response)
    {
        var text = CleanResponse(response);
        return text.Length == 0 ||
               text.Equals("ok", StringComparison.OrdinalIgnoreCase) ||
               text.Equals("ack", StringComparison.OrdinalIgnoreCase) ||
               text.Equals("success", StringComparison.OrdinalIgnoreCase);
    }

    private static IEnumerable<string> MamoSuiteEvidenceParts(IReadOnlyList<string> rawParts) =>
        rawParts.Where(part =>
            !string.IsNullOrWhiteSpace(part) &&
            !part.StartsWith("SET:", StringComparison.OrdinalIgnoreCase) &&
            !part.StartsWith("DONE:", StringComparison.OrdinalIgnoreCase) &&
            !part.StartsWith("DONE ERROR:", StringComparison.OrdinalIgnoreCase));

    private static bool MamoSuiteRulesSatisfied(IReadOnlyList<MamoSuiteRule> rules,
        IReadOnlyList<string> rawParts, IDictionary<string, string> values) =>
        MamoSuiteRulesVerdict(rules, rawParts, values) == true;

    private static bool? MamoSuiteRulesVerdict(IReadOnlyList<MamoSuiteRule> rules,
        IReadOnlyList<string> rawParts, IDictionary<string, string> values)
    {
        if (rules.Count == 0) return true;
        var evidenceParts = MamoSuiteEvidenceParts(rawParts).ToArray();
        var raw = string.Join(Environment.NewLine, evidenceParts);
        if (raw.Contains("rain test fail", StringComparison.OrdinalIgnoreCase) ||
            raw.Contains("ULTRA_RESULT:FAIL", StringComparison.OrdinalIgnoreCase) ||
            raw.Contains("UltrasonicTest:FAIL", StringComparison.OrdinalIgnoreCase))
            return false;
        var missing = false;

        foreach (var rule in rules)
        {
            if (rule.Kind == MamoSuiteRuleKind.Contains)
            {
                if (!string.IsNullOrWhiteSpace(rule.Text) &&
                    raw.Contains(rule.Text, StringComparison.OrdinalIgnoreCase))
                    continue;
                missing = true;
                continue;
            }

            if (rule.Kind == MamoSuiteRuleKind.Exact)
            {
                if (string.IsNullOrWhiteSpace(rule.Text))
                {
                    missing = true;
                    continue;
                }
                var measuredParts = evidenceParts.Where(part => !IsMamoSuiteBareAck(part)).ToArray();
                if (measuredParts.Any(part => string.Equals(part.Trim(), rule.Text.Trim(),
                        StringComparison.OrdinalIgnoreCase)))
                    continue;
                if (measuredParts.Length == 0)
                {
                    missing = true;
                    continue;
                }
                return false;
            }

            if (rule.Kind == MamoSuiteRuleKind.FieldEquals)
            {
                var fieldValue = MamoSuiteTextValue(raw, rule.Field);
                if (fieldValue is null)
                {
                    missing = true;
                    continue;
                }
                values[rule.Field ?? "value"] = fieldValue;
                if (!string.Equals(fieldValue.Trim(), rule.Text?.Trim(),
                        StringComparison.OrdinalIgnoreCase))
                    return false;
                continue;
            }

            var numeric = MamoSuiteNumber(raw, rule.Field, allowScalarFallback: rules.Count == 1);
            if (numeric is null || !double.IsFinite(numeric.Value))
            {
                missing = true;
                continue;
            }

            values[rule.Field ?? "value"] = numeric.Value.ToString("0.###", CultureInfo.InvariantCulture);
            var ok = rule.Kind switch
            {
                MamoSuiteRuleKind.Range => rule.A is not null && rule.B is not null &&
                                           numeric.Value >= Math.Min(rule.A.Value, rule.B.Value) &&
                                           numeric.Value <= Math.Max(rule.A.Value, rule.B.Value),
                MamoSuiteRuleKind.GreaterOrEqual => rule.A is not null && numeric.Value >= rule.A.Value,
                MamoSuiteRuleKind.Greater => rule.A is not null && numeric.Value > rule.A.Value,
                MamoSuiteRuleKind.NotEqual => rule.A is not null &&
                                              Math.Abs(numeric.Value - rule.A.Value) > 0.000001,
                _ => false
            };
            if (!ok) return false;
        }

        return missing ? null : true;
    }

    private static string? MamoSuiteTextValue(string response, string? field)
    {
        if (string.IsNullOrWhiteSpace(field)) return null;
        var matches = Regex.Matches(response,
            $@"\b{Regex.Escape(field)}\s*:\s*(?<value>[^,\r\n\s]+)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return matches.Count == 0 ? null : matches[matches.Count - 1].Groups["value"].Value.Trim();
    }

    private static double? MamoSuiteNumber(string response, string? field,
        bool allowScalarFallback = true)
    {
        if (!string.IsNullOrWhiteSpace(field))
        {
            var named = LastNamedNumber(response, field);
            if (named is not null) return named;
            if (!allowScalarFallback) return null;
        }

        var matches = Regex.Matches(response, @"[-+]?\d+(?:\.\d+)?",
            RegexOptions.CultureInvariant);
        if (matches.Count == 1 &&
            double.TryParse(matches[0].Value, NumberStyles.Float, CultureInfo.InvariantCulture,
                out var single))
            return single;
        return null;
    }

    private static void MergeMamoSuiteValues(string response, IDictionary<string, string> values)
    {
        foreach (Match match in Regex.Matches(response,
                     @"(?<key>[A-Za-z][A-Za-z0-9_ ]*)\s*:\s*(?<value>[-+]?\d+(?:\.\d+)?)",
                     RegexOptions.CultureInvariant))
            values[match.Groups["key"].Value.Trim()] = match.Groups["value"].Value;
        foreach (Match match in Regex.Matches(response,
                     @"(?<key>[A-Za-z][A-Za-z0-9_ ]*)\s*:\s*(?<value>[A-Za-z][A-Za-z0-9_-]*)",
                     RegexOptions.CultureInvariant))
            values[match.Groups["key"].Value.Trim()] = match.Groups["value"].Value;
    }

    public Task RequestLidarModelAsync() => RunSerializedAsync(() => SendPayloadAsync(
        LubaProtocol.CreateLidarModelRequest(NextSequence()), "Запрос модели LiDAR"));

    public Task RequestLidarHealthAsync() => RunSerializedAsync(async () =>
    {
        // Mammotion Kit 4.7 first wakes/identifies the LiDAR bridge and only then asks
        // for its live status. HM442 may omit the first response, therefore one compatible
        // retry is sent without turning the operation into a continuous high-rate poll.
        if (_profile.IsLuba3)
        {
            await SendPayloadAsync(LubaProtocol.CreateLidarModelRequest(NextSequence()),
                "LUBA 3 · активация и запрос модели LiDAR");
            await Task.Delay(160);
        }
        await SendPayloadAsync(LubaProtocol.CreateLidarHealthRequest(NextSequence()),
            "Запрос температуры, PPS и слепой зоны LiDAR");
        if (_profile.IsLuba3)
        {
            await Task.Delay(260);
            await SendPayloadAsync(LubaProtocol.CreateLidarHealthRequest(NextSequence()),
                "LUBA 3 · повторный запрос состояния LiDAR");
        }
    });

    public Task RunLidarUartTestAsync() => RunSerializedAsync(async () =>
    {
        await EnsurePdtModeCoreAsync(CancellationToken.None);
        await SendPayloadAsync(LubaProtocol.CreateLidarUartTestRequest(NextSequence()),
            "Безопасный UART-тест LiDAR внутри PDT");
    });

    public async Task SetLiftHeightAsync(int heightMillimeters)
    {
        await _operationGate.WaitAsync();
        try
        {
            await EnsurePdtModeCoreAsync(CancellationToken.None);
            await SendPayloadAsync(LubaProtocol.CreateLiftHeightRequest(heightMillimeters, NextSequence()),
                $"Установка высоты ножей: {heightMillimeters} мм");
            await Task.Delay(700);
            await SendDiagnosticCoreAsync(SafeDiagnosticCommand.LiftMechanism);
        }
        finally
        {
            _operationGate.Release();
        }
    }

    public Task StartCuttingMotorTestAsync() => RunSerializedAsync(async () =>
    {
        await EnsurePdtModeCoreAsync(CancellationToken.None);
        ResetCuttingTelemetry();
        _cuttingTestActive = true;
        try
        {
            await SendPayloadAsync(LubaProtocol.CreateCuttingMotorTestRequest(true, NextSequence(),
                    _profile.CuttingStartCommand),
                $"Тестовый запуск режущих моторов внутри PDT · {_profile.HardwareCode} · {_profile.CuttingStartCommand}");

            // Real VS 1.30.29.26 needs a few seconds to spin up. Confirm directly from the
            // matching knifeShow response instead of racing the background telemetry snapshot.
            var deadline = DateTimeOffset.UtcNow.AddSeconds(8);
            while (DateTimeOffset.UtcNow < deadline)
            {
                await Task.Delay(350);
                if (await ConfirmCuttingMotorsRunningAsync(CancellationToken.None)) return;
            }

            throw new InvalidOperationException(
                "Робот принял команду, но за 8 секунд knifeShow не подтвердил ток или обороты режущих моторов.");
        }
        catch (Exception startError)
        {
            _cuttingTestActive = false;
            try
            {
                await SendCriticalPayloadAsync(LubaProtocol.CreateCuttingMotorTestRequest(false, NextSequence()),
                    "Защитная остановка после неподтверждённого запуска");
            }
            catch (Exception stopError)
            {
                throw new InvalidOperationException(
                    $"{startError.Message} Защитную остановку подтвердить не удалось: {stopError.Message}",
                    startError);
            }
            throw new InvalidOperationException(
                $"{startError.Message} Защитная команда остановки отправлена.", startError);
        }
    });

    public Task StartDischargeLoadAsync(DischargeLoadOptions options) => RunSerializedAsync(async () =>
    {
        if (!options.Wheels && !options.CuttingMotors)
            return;
        if (options.Wheels && Math.Abs(options.WheelSpeed) is < 0.2 or > 1.2)
            throw new ArgumentOutOfRangeException(nameof(options.WheelSpeed));

        await EnsurePdtModeCoreAsync(CancellationToken.None);
        if (options.CuttingMotors)
        {
            ResetCuttingTelemetry();
            _cuttingTestActive = true;
        }
        if (options.Wheels)
        {
            lock (_wheelTelemetryLock)
            {
                _lastWheelSpeed = 0;
                _lastWheelCurrent = 0;
            }
            _wheelTestActive = true;
        }

        try
        {
            // Start all selected loads first. Their physical spin-up then happens in parallel
            // instead of waiting up to five seconds for every actuator one after another.
            if (options.CuttingMotors)
                await SendPayloadAsync(LubaProtocol.CreateCuttingMotorTestRequest(true, NextSequence(),
                        _profile.CuttingStartCommand),
                    $"Совместный тест разрядки: запуск ножей · {_profile.CuttingStartCommand}");
            if (options.CuttingMotors && options.Wheels)
                await Task.Delay(100);
            if (options.Wheels)
                await SendPayloadAsync(LubaProtocol.CreateWheelMotorTestRequest(options.WheelSpeed, NextSequence()),
                    $"Совместный тест разрядки: запуск колёс · {options.WheelSpeed:0.0}");

            var cuttingConfirmed = !options.CuttingMotors;
            var wheelsConfirmed = !options.Wheels;
            var deadline = DateTimeOffset.UtcNow.AddSeconds(8);
            var pollIndex = 0;
            while (DateTimeOffset.UtcNow < deadline)
            {
                if (!cuttingConfirmed)
                    cuttingConfirmed = await ConfirmCuttingMotorsRunningAsync(CancellationToken.None);
                await Task.Delay(70);
                if (!wheelsConfirmed)
                    wheelsConfirmed = await ConfirmWheelMotorsRunningAsync(CancellationToken.None);

                // Keep battery telemetry alive while both physical loads spin up.
                if (pollIndex++ % 2 == 0)
                {
                    await Task.Delay(50);
                    await SendPayloadAsync(LubaProtocol.CreateRegularBatteryRequest(NextSequence()),
                        "Тест разрядки: телеметрия батареи во время запуска");
                }
                if (cuttingConfirmed && wheelsConfirmed) return;
                await Task.Delay(180);
            }

            var missing = string.Join(" и ", new[]
            {
                !cuttingConfirmed ? "режущие моторы" : null,
                !wheelsConfirmed ? "колёсные моторы" : null
            }.Where(value => value is not null));
            throw new InvalidOperationException($"Робот не подтвердил запуск: {missing}.");
        }
        catch (Exception startError)
        {
            var stopErrors = new List<string>();
            if (options.Wheels)
            {
                try
                {
                    await SendCriticalPayloadAsync(LubaProtocol.CreateWheelMotorTestRequest(0, NextSequence()),
                        "Защитная остановка колёс после сбоя запуска теста разрядки");
                }
                catch (Exception error)
                {
                    stopErrors.Add($"колёса: {error.Message}");
                }
            }
            if (options.CuttingMotors)
            {
                try
                {
                    await SendCriticalPayloadAsync(LubaProtocol.CreateCuttingMotorTestRequest(false, NextSequence()),
                        "Защитная остановка ножей после сбоя запуска теста разрядки");
                }
                catch (Exception error)
                {
                    stopErrors.Add($"ножи: {error.Message}");
                }
            }
            _wheelTestActive = false;
            _cuttingTestActive = false;
            var stopText = stopErrors.Count == 0
                ? " Защитная остановка отправлена."
                : $" Ошибка защитной остановки ({string.Join("; ", stopErrors)}).";
            throw new InvalidOperationException(startError.Message + stopText, startError);
        }
    });

    public async Task StopCuttingMotorsImmediatelyAsync()
    {
        await SendCriticalPayloadAsync(LubaProtocol.CreateCuttingMotorTestRequest(false, NextSequence()),
            "НЕМЕДЛЕННАЯ остановка режущих моторов");
        _cuttingTestActive = false;
    }

    public int PrepareActuatorCommand(string reason) =>
        _txScheduler.DropPendingNonCritical(reason);

    public Task StartWheelMotorTestAsync(double signedSpeed, CancellationToken cancellationToken = default) => RunSerializedAsync(async () =>
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Math.Abs(signedSpeed) is < 0.2 or > 1.2)
            throw new ArgumentOutOfRangeException(nameof(signedSpeed));
        await EnsurePdtModeCoreAsync(cancellationToken);
        lock (_wheelTelemetryLock)
        {
            _lastWheelSpeed = 0;
            _lastWheelCurrent = 0;
            _lastWheelValidation = null;
        }
        _wheelTestActive = true;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            await SendPayloadAsync(LubaProtocol.CreateWheelMotorTestRequest(signedSpeed, NextSequence()),
                signedSpeed > 0 ? "Запуск колёсных моторов вперёд внутри PDT" :
                "Запуск колёсных моторов назад внутри PDT", cancellationToken: cancellationToken);

            var deadline = DateTimeOffset.UtcNow.AddSeconds(8);
            while (DateTimeOffset.UtcNow < deadline)
            {
                await Task.Delay(300, cancellationToken);
                if (await ConfirmWheelMotorsRunningAsync(cancellationToken)) return;
            }
            var missing = _lastWheelValidation?.MissingText;
            throw new InvalidOperationException(
                string.IsNullOrWhiteSpace(missing)
                    ? "Робот принял команду, но за 8 секунд wheelShow не подтвердил движение всех четырёх колёс."
                    : $"Активная проверка колёс не пройдена. Нет подтверждённого движения: {missing}.");
        }
        catch (Exception startError)
        {
            _wheelTestActive = false;
            try
            {
                await SendCriticalPayloadAsync(LubaProtocol.CreateWheelMotorTestRequest(0, NextSequence()),
                    "Защитная остановка колёс после неподтверждённого запуска");
            }
            catch (Exception stopError)
            {
                throw new InvalidOperationException(
                    $"{startError.Message} Остановку подтвердить не удалось: {stopError.Message}", startError);
            }
            throw new InvalidOperationException($"{startError.Message} Команда остановки отправлена.", startError);
        }
    }, cancellationToken);

    public async Task StopWheelMotorsImmediatelyAsync()
    {
        await SendCriticalPayloadAsync(LubaProtocol.CreateWheelMotorTestRequest(0, NextSequence()),
            "НЕМЕДЛЕННАЯ остановка колёсных моторов");
        _wheelTestActive = false;
    }

    public Task DriveParkingExitWheelsAsync(double speed, double targetMeters,
        Func<DateTimeOffset, TimeSpan, bool> observeProgress,
        CancellationToken cancellationToken) => RunSerializedAsync(async () =>
    {
        if (speed is < 0.2 or > 0.5 || targetMeters is < 0.2 or > 5.0)
            throw new ArgumentOutOfRangeException(nameof(speed));
        if (!IsConnected || _readOnlyFieldMode || _wheelTestActive || _cuttingTestActive || _autoMapRunActive)
            throw new InvalidOperationException("Выезд колёсами недоступен в текущем состоянии робота.");
        await EnsurePdtModeCoreAsync(cancellationToken);
        _wheelTestActive = true;
        try
        {
            var driveStartedAt = DateTimeOffset.UtcNow;
            await SendPayloadAsync(LubaProtocol.CreateWheelMotorTestRequest(speed, NextSequence()),
                "Парковка · плавный выезд колёсами вперёд", cancellationToken: cancellationToken);
            var driveClock = System.Diagnostics.Stopwatch.StartNew();
            var maxSeconds = Math.Clamp(targetMeters / speed * 4 + 2, 4, 30);
            while (driveClock.Elapsed.TotalSeconds < maxSeconds)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!IsConnected)
                    throw new InvalidOperationException("BLE LOST при выезде колёсами.");
                await SendDiagnosticCoreAsync(SafeDiagnosticCommand.WheelMotors);
                await Task.Delay(120, cancellationToken);
                if (observeProgress(driveStartedAt, driveClock.Elapsed)) break;
            }
        }
        finally
        {
            try
            {
                await SendCriticalPayloadAsync(LubaProtocol.CreateWheelMotorTestRequest(0, NextSequence()),
                    "Парковка · обязательная остановка колёс после выезда");
            }
            finally { _wheelTestActive = false; }
        }
        _serviceUndockCommandAt = DateTimeOffset.UtcNow;
    });

    public Task ExitPdtAfterParkingExitAsync() => RunSerializedAsync(async () =>
    {
        if (_wheelTestActive || _cuttingTestActive || _autoMapRunActive)
            throw new InvalidOperationException("Нельзя выйти из PDT при активных моторах.");
        _parkingNavigationActive = true;
        if (_pdtModeActive)
        {
            await SendPayloadAsync(LubaProtocol.CreatePdtModeRequest(false, NextSequence()),
                "Парковка · выход из PDT перед навигационным PARK");
            _pdtModeActive = false;
        }
        string? mode = null;
        try
        {
            mode = await SendMessageBusAndWaitAsync(
                LubaProtocol.CreatePdtModeStatusRequest(NextSequence()),
                "Парковка · проверка PDT после выхода", 83, 2, CancellationToken.None);
        }
        catch (InvalidOperationException error)
        {
            StateChanged?.Invoke($"Парковка · PDT status не ответил после выхода: {error.Message}");
        }
        if (string.Equals(mode?.Trim(), "pdt", StringComparison.OrdinalIgnoreCase))
        {
            _pdtModeActive = true;
            throw new InvalidOperationException("Робот остаётся в PDT после команды выхода. PARK не отправлен.");
        }
    });

    public void FinishParkingNavigation() => _parkingNavigationActive = false;

    public Task UpdateWheelMotorTestSpeedAsync(double signedSpeed, CancellationToken cancellationToken = default) => RunSerializedAsync(async () =>
    {
        if (!_wheelTestActive)
            throw new InvalidOperationException("Колёсные моторы сейчас не запущены приложением.");
        if (Math.Abs(signedSpeed) is < 0.2 or > 1.2)
            throw new ArgumentOutOfRangeException(nameof(signedSpeed));
        await SendPayloadAsync(LubaProtocol.CreateWheelMotorTestRequest(signedSpeed, NextSequence()),
            $"Изменение скорости колёсных моторов на {signedSpeed:0.0}", cancellationToken: cancellationToken);
        await Task.Delay(150, cancellationToken);
        await SendDiagnosticCoreAsync(SafeDiagnosticCommand.WheelMotors);
    });

    private async Task RequestDiagnosticCoreAsync(SafeDiagnosticCommand command,
        CancellationToken cancellationToken)
    {
        if (command == SafeDiagnosticCommand.Battery)
        {
            await RequestBmsDiagnosticCoreAsync(cancellationToken);
            return;
        }

        await SendDiagnosticCoreAsync(command);
    }

    private Task SendDiagnosticCoreAsync(SafeDiagnosticCommand command,
        BleTxPriority priority = BleTxPriority.Service, string? deduplicationKey = null,
        CancellationToken cancellationToken = default) =>
        SendPayloadAsync(LubaProtocol.CreateSafeDiagnosticRequest(command, NextSequence()), command switch
        {
            SafeDiagnosticCommand.WheelMotors => "Запрос колёсных моторов",
            SafeDiagnosticCommand.CuttingMotors => "Запрос режущих моторов",
            SafeDiagnosticCommand.LiftMechanism => "Запрос механизма подъёма",
            _ => "Безопасный диагностический запрос"
        }, priority: priority, deduplicationKey: deduplicationKey,
            cancellationToken: cancellationToken);

    public async Task RunBmsDiscoveryAsync(int channel, int seconds, BmsDiscoveryCapture capture,
        IProgress<string> progress, Func<string?> sendBlocker, Func<string?> safetyBlocker,
        Func<bool> sameWorkspace, Func<bool> reconnecting, Action releaseIsolation, CancellationToken token)
    {
        if (channel is < 0 or > 6 || seconds is < 15 or > 900)
            throw new ArgumentOutOfRangeException(nameof(seconds));
        var generation = Volatile.Read(ref _connectionGeneration);
        var address = _lastDeviceItem?.Address;
        bool SameRobot() => address is not null && _lastDeviceItem?.Address == address && sameWorkspace();
        bool SameGeneration() => generation == Volatile.Read(ref _connectionGeneration);
        string? SafetyBlocker()
        {
            if (!SameRobot()) return "Robot / workspace changed";
            if (_wheelTestActive || _cuttingTestActive || _autoMapRunActive || _parkingNavigationActive)
                return "Actuator or parking activity";
            return safetyBlocker();
        }
        string? SendBlocker()
        {
            if (!SameRobot()) return "Robot / workspace changed";
            if (!SameGeneration()) return "BLE connection generation changed";
            if (!IsConnected) return "BLE disconnected";
            if (!SupportsBmsDiscovery) return $"Profile changed: {Profile.HardwareCode} / {Profile.ProductName}";
            if (_wheelTestActive) return "Wheel test active";
            if (_cuttingTestActive) return "Cutter test active";
            if (_autoMapRunActive) return "Auto Map Run active";
            if (_parkingNavigationActive) return "Parking navigation active";
            return sendBlocker();
        }
        void Check()
        {
            token.ThrowIfCancellationRequested();
            if (SendBlocker() is { } blocker)
                throw new InvalidOperationException("Discovery TX blocked: " + blocker);
        }
        void Note(string line) { capture.Note(line); progress.Report(line); }
        void Raw(DiagnosticEvent frame)
        {
            if (SameRobot()) capture.Record(frame, generation: Volatile.Read(ref _connectionGeneration));
        }
        void Packet(DiagnosticEvent frame, RobotSnapshot? robot, BmsSnapshot? bms,
            StationTemperatureSnapshot? station, NodeTelemetrySnapshot? telemetry)
        {
            if (SameRobot()) capture.Record(frame, robot, bms, telemetry,
                Volatile.Read(ref _connectionGeneration));
        }
        RawFrameReceived += Raw;
        PacketReceived += Packet;
        try
        {
            var isolationReleased = false;
            try
            {
                Check();
                capture.Note("Robot=" + ConnectedName + "; hardware=" + Profile.HardwareCode +
                    "; connectionGeneration=" + generation + "; windowSeconds=" + seconds);
                _txScheduler.DropPendingBackground("HM442 BMS discovery");
                async Task Send(string label, Func<byte[]> build)
                {
                    Check();
                    await _operationGate.WaitAsync(token);
                    try
                    {
                        Check();
                        var sent = await SendPayloadAsync(build(), "BMS DISCOVERY · " + label,
                            cancellationToken: token);
                        Note(label + " · TX outcome=" + sent.Outcome);
                    }
                    finally { _operationGate.Release(); }
                    await Task.Delay(1500, token);
                }

                bool Selected(int id) => channel == 0 || channel == id;
                if (Selected(1)) await Send("130/46", () => LubaProtocol.CreateRegularBatteryRequest(NextSequence()));
                if (Selected(2)) await Send("130/9", () => LubaProtocol.CreateChargingInfoRequest(NextSequence()));
                if (Selected(3)) await Send("244/39 Maintenance", () => LubaProtocol.CreateSystemSnapshotRequest(NextSequence()));
                // Experimental request is manual-only, not part of automatic sweep.
                if (channel == 4)
                    await Send("244/78 RAW health/cycles read", () => LubaProtocol.CreateBmsControlDiscoveryRequest(
                        NextSequence(), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
                if (Selected(5) || Selected(6))
                {
                    string? status = null;
                    await _operationGate.WaitAsync(token);
                    try
                    {
                        Check();
                        status = await SendMessageBusAndWaitAsync(LubaProtocol.CreatePdtModeStatusRequest(NextSequence()),
                            "BMS DISCOVERY · PDT status only", 83, 2, token, TimeSpan.FromSeconds(5));
                    }
                    catch (InvalidOperationException error) { Note("PDT readiness not verified: " + error.Message); }
                    finally { _operationGate.Release(); }
                    if (!string.Equals(status?.Trim(), "pdt", StringComparison.OrdinalIgnoreCase))
                        Note("PDT GET skipped · enable service mode separately and repeat.");
                    else
                    {
                        Note("PDT status confirmed · quiet settling period");
                        await Task.Delay(5000, token);
                        if (Selected(5))
                        {
                            var stamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                            var session = $"bat_req_{stamp}";
                            capture.Register(session, 53, generation);
                            await Send("PDT53 Kit seq=1 session=" + session,
                                () => LubaProtocol.CreateBmsRequest(1, stamp));
                        }
                        if (Selected(6))
                        {
                            var descriptor = PdtInfoProbeCatalog.Find("pdtinfo:2")
                                ?? throw new InvalidOperationException("PDT2 descriptor missing.");
                            var stamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                            var payload = LubaProtocol.CreatePdtInfoProbeRequest(descriptor, NextSequence(), stamp, out var session);
                            capture.Register(session, 2, generation);
                            await Send("PDT2 session=" + session, () => payload);
                        }
                    }
                }
            }
            catch (InvalidOperationException error)
            {
                // A transport interruption does not authorize background traffic.
                // Never retry a registered experimental request after a reconnect.
                Note("DISCOVERY TX STOPPED · " + error.Message + " · no experimental retries");
            }
            var window = Stopwatch.StartNew();
            var lastTick = TimeSpan.Zero;
            var connectedTime = TimeSpan.Zero;
            var rxFreshTime = TimeSpan.Zero;
            var lastConnected = IsConnected;
            long lastGeneration = generation;
            string? previousState = null;
            Volatile.Write(ref _discoveryRxWindowActive, 1);
            Note("RX + shared BLE supervisor · 130/46 idle heartbeat; FF02 recovery enabled; no PDT retries");
            while (window.Elapsed < TimeSpan.FromSeconds(seconds))
            {
                token.ThrowIfCancellationRequested();
                if (!SameRobot())
                {
                    Note("RX STOP · robot/workspace changed; no foreign robot capture");
                    break;
                }
                var elapsed = window.Elapsed;
                var currentGeneration = Volatile.Read(ref _connectionGeneration);
                var connected = IsConnected && !reconnecting();
                if (lastConnected && connected && currentGeneration == lastGeneration)
                {
                    connectedTime += elapsed - lastTick;
                    if (LastRawFrameAt is { } lastRaw && DateTimeOffset.UtcNow - lastRaw <= TimeSpan.FromSeconds(10))
                        rxFreshTime += elapsed - lastTick;
                }
                lastTick = elapsed;
                lastConnected = connected;
                if (currentGeneration != lastGeneration)
                {
                    Note($"BLE GENERATION · {lastGeneration} → {currentGeneration} · same robot; capture continued");
                    lastGeneration = currentGeneration;
                }
                var unsafeReason = SafetyBlocker();
                if (unsafeReason is not null && !isolationReleased)
                {
                    isolationReleased = true;
                    releaseIsolation();
                    Note("ISOLATION RELEASED · " + unsafeReason + " · normal polling restored; keep-alive disabled");
                }
                // The workspace-level idle supervisor owns all heartbeat and FF02
                // repair traffic, including Discovery. No duplicated probe loop here.
                var state = !connected
                    ? "BLE interrupted / reconnecting · isolation retained unless safety requires release"
                    : isolationReleased ? "Passive RX (normal polling)"
                    : "Isolated RX + BLE supervisor";
                if (state != previousState)
                {
                    Note("RX STATE · " + state);
                    previousState = state;
                }
                Note($"{state} · generation={currentGeneration} · {Math.Max(0, seconds - window.Elapsed.TotalSeconds):0}s remaining · connected estimate={connectedTime.TotalSeconds:0}s · fresh RAW estimate={rxFreshTime.TotalSeconds:0}s · {capture.Summary}");
                await Task.Delay(1000, token);
            }
            Note($"RX window end · connected estimate={connectedTime.TotalSeconds:0}s · fresh RAW estimate={rxFreshTime.TotalSeconds:0}s · {capture.Summary}");
        }
        finally
        {
            Volatile.Write(ref _discoveryRxWindowActive, 0);
            RawFrameReceived -= Raw;
            PacketReceived -= Packet;
            capture.Note("Listener detached; no charge settings or actuator commands sent.");
        }
    }

    private async Task RequestBmsDiagnosticCoreAsync(
        CancellationToken cancellationToken, bool forceDetailedProbe = false,
        BleTxPriority priority = BleTxPriority.Service)
    {
        await SendPayloadAsync(LubaProtocol.CreateRegularBatteryRequest(NextSequence()),
            "Запрос стандартной телеметрии батареи", priority: priority,
            deduplicationKey: priority == BleTxPriority.Background ? "poll:battery:regular" : null,
            cancellationToken: cancellationToken);
        await Task.Delay(180, cancellationToken);

        if (_detailedBmsTransportUnavailable && !forceDetailedProbe)
            return;

        if (!_readOnlyFieldMode)
        {
            try
            {
                await EnsurePdtModeCoreAsync(cancellationToken, priority: priority);
            }
            catch (InvalidOperationException error)
            {
                StateChanged?.Invoke(
                    $"Расширенный BMS недоступен; используется стандартная телеметрия 130/46: {error.Message}");
                return;
            }
        }

        var waiter = new TaskCompletionSource<BmsSnapshot>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _detailedBmsWaiter, waiter)?.TrySetCanceled();

        try
        {
            var requestedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            Volatile.Write(ref _detailedBmsExpectedSessionId, $"bat_req_{requestedAt}");
            await SendPayloadAsync(
                LubaProtocol.CreateBmsRequest(NextSequence(), requestedAt),
                _readOnlyFieldMode
                    ? "Полевое чтение подробного BMS без включения PDT"
                    : "Запрос батареи / BMS внутри PDT",
                priority: priority,
                deduplicationKey: priority == BleTxPriority.Background ? "poll:battery:detailed" : null,
                cancellationToken: cancellationToken);

            var completed = await Task.WhenAny(
                waiter.Task, Task.Delay(TimeSpan.FromSeconds(1.6), cancellationToken));
            if (completed == waiter.Task)
            {
                var detailed = await waiter.Task;
                _detailedBmsTransportUnavailable = false;
                StateChanged?.Invoke(
                    $"Подробный BMS LIVE · {detailed.Values.Count} полей · {detailed.SessionId}");
                return;
            }

            // Manual refresh only: compare against the installed Mammotion Kit
            // request, which fixes outer LubaMsg.seqs to 1. Keep the unique
            // sessionId and accept only the response for this exact retry.
            if (forceDetailedProbe && _profile.Generation >= 3)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var kitTimestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                Volatile.Write(ref _detailedBmsExpectedSessionId, $"bat_req_{kitTimestamp}");
                await SendPayloadAsync(LubaProtocol.CreateBmsRequest(1, kitTimestamp),
                    "LUBA 3 · ручной read-only BMS probe · Kit seqs=1 · PDT type 53",
                    priority: BleTxPriority.Service, cancellationToken: cancellationToken);
                var kitCompleted = await Task.WhenAny(waiter.Task,
                    Task.Delay(TimeSpan.FromSeconds(2.5), cancellationToken));
                if (kitCompleted == waiter.Task)
                {
                    var detailed = await waiter.Task;
                    _detailedBmsTransportUnavailable = false;
                    StateChanged?.Invoke($"LUBA 3 BMS LIVE · Kit seqs=1 · " +
                        $"{detailed.Values.Count} полей · {detailed.SessionId}");
                    return;
                }
            }
            cancellationToken.ThrowIfCancellationRequested();
            Volatile.Write(ref _detailedBmsExpectedSessionId, null);

            // LUBA 3 VA captures show no authoritative type-53 detailed BMS RX.
            // Try the legacy enum spelling Battrey/type 2 once:
            // it is the only other read-only battery PDT_INFO id present in MamoSuite.
            if (_profile.Generation >= 3)
            {
                var legacy = await TryLegacyBatteryPdtInfoAsync(cancellationToken, priority);
                if (legacy is not null)
                {
                    _detailedBmsTransportUnavailable = false;
                    StateChanged?.Invoke(
                        $"LUBA 3 BMS fallback LIVE · PDT_INFO 2 · {legacy.Values.Count} полей");
                    return;
                }

                _detailedBmsTransportUnavailable = true;
                _nextDetailedBmsRetryAt = DateTimeOffset.Now.AddMinutes(1);
                StateChanged?.Invoke(
                    "LUBA 3: PDT_INFO 53 отправлен, но подробный RX не получен; " +
                    (forceDetailedProbe ? "ручной повтор с Kit seqs=1 также без ответа; " : "") +
                    "PDT_INFO 2 также не дал подробных полей. Фоновый detailed-BMS отключён для этой BLE-сессии; " +
                    "используются реальные 130/46 + Charging Info 130/9.");
                return;
            }

            StateChanged?.Invoke(
                "Подробный BMS не ответил данными; стандартная телеметрия 130/46 остаётся активной.");
        }
        finally
        {
            Volatile.Write(ref _detailedBmsExpectedSessionId, null);
            Interlocked.CompareExchange(ref _detailedBmsWaiter, null, waiter);
        }

        if (_profile.Capabilities.Lidar)
        {
            await SendPayloadAsync(LubaProtocol.CreateLidarHealthRequest(NextSequence()),
                "Запрос LiDAR: температура, PPS и слепая зона", priority: priority,
                deduplicationKey: priority == BleTxPriority.Background ? "poll:lidar:health" : null,
                cancellationToken: cancellationToken);
        }
    }

    private async Task<BmsSnapshot?> TryLegacyBatteryPdtInfoAsync(CancellationToken cancellationToken,
        BleTxPriority priority = BleTxPriority.Service)
    {
        var descriptor = PdtInfoProbeCatalog.Find("pdtinfo:2");
        if (descriptor is null) return null;

        var enqueuedAt = DateTimeOffset.UtcNow;
        var timestamp = enqueuedAt.ToUnixTimeMilliseconds();
        var payload = LubaProtocol.CreatePdtInfoProbeRequest(
            descriptor, NextSequence(), timestamp, out var sessionId);
        _pdtInfoCorrelation.Register(sessionId, descriptor.PdtType,
            Volatile.Read(ref _connectionGeneration), enqueuedAt);
        var waiter = new TaskCompletionSource<PdtInfoSnapshot>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_pdtInfoWaiters.TryAdd(sessionId, waiter)) return null;
        try
        {
            var tx = await SendPayloadAsync(payload,
                "LUBA 3 detailed-BMS fallback · PDT_INFO 2 · read-only discovery",
                priority: priority,
                deduplicationKey: priority == BleTxPriority.Background ? "poll:battery:pdt-info-2" : null,
                cancellationToken: cancellationToken);
            _pdtInfoCorrelation.MarkTransmitted(sessionId, tx.StartedAt ?? tx.EnqueuedAt, tx.CompletedAt);
            var completed = await Task.WhenAny(
                waiter.Task, Task.Delay(TimeSpan.FromSeconds(2.5), cancellationToken));
            if (completed != waiter.Task)
            {
                _pdtInfoCorrelation.MarkTimedOut(sessionId, DateTimeOffset.UtcNow);
                return null;
            }

            var info = await waiter.Task;
            var normalized = NormalizePdtInfoBattery(info);
            if (normalized is null) return null;

            var item = new DiagnosticEvent(DateTimeOffset.Now, "RX",
                "LUBA 3 detailed BMS fallback · PDT_INFO 2", string.Empty, info.RawText);
            PacketReceived?.Invoke(item, null, normalized, null, null);
            return normalized;
        }
        finally
        {
            _pdtInfoWaiters.TryRemove(sessionId, out _);
        }
    }

    private static BmsSnapshot? NormalizePdtInfoBattery(PdtInfoSnapshot info)
    {
        var values = new Dictionary<string, string>(info.Values, StringComparer.OrdinalIgnoreCase);
        void Alias(string canonical, params string[] aliases)
        {
            if (values.ContainsKey(canonical)) return;
            foreach (var alias in aliases)
                if (values.TryGetValue(alias, out var value) && !string.IsNullOrWhiteSpace(value))
                {
                    values[canonical] = value;
                    return;
                }
        }

        Alias("level", "bat_level", "soc", "battery_level", "battery_percent");
        Alias("voltage", "bat_voltage", "pack_voltage", "PackVol", "battery_voltage");
        Alias("current", "bat_current", "pack_current", "battery_current");
        Alias("temperature", "bat_temperature", "battery_temperature", "bms_temperature", "Temp", "temp");
        Alias("bq_temperature", "bq_temperature", "BQTemp", "bq_temp");
        Alias("mos_temperature", "mos_temperature", "MOSTemp", "mos_temp");
        Alias("cycle_times", "cycle_times", "Cycle", "cycle_count");
        Alias("soh", "soh", "SOH", "state_of_health");
        Alias("design_cap", "design_cap", "DesignCap", "design_capacity");
        Alias("firmware_identify", "bat_fw_identfy", "bat_fw_identify", "battery_fw_identify");

        var useful = values.Keys.Any(key =>
            key.Contains("bat", StringComparison.OrdinalIgnoreCase) ||
            key.Contains("cell", StringComparison.OrdinalIgnoreCase) ||
            key.Contains("vol", StringComparison.OrdinalIgnoreCase) ||
            key.Contains("current", StringComparison.OrdinalIgnoreCase) ||
            key.Contains("temp", StringComparison.OrdinalIgnoreCase) ||
            key.Contains("capacity", StringComparison.OrdinalIgnoreCase) ||
            key.Contains("cycle", StringComparison.OrdinalIgnoreCase) ||
            key.Equals("soh", StringComparison.OrdinalIgnoreCase));
        return useful ? new BmsSnapshot($"pdt_info_{info.PdtType}_{info.SessionId}", values) : null;
    }

    private async Task EnsurePdtModeCoreAsync(CancellationToken cancellationToken,
        bool allowFieldObservation = false, bool forceVerify = false,
        BleTxPriority priority = BleTxPriority.Service)
    {
        if (_readOnlyFieldMode && !allowFieldObservation)
            throw new InvalidOperationException(
                "Робот находится в режиме полевого наблюдения «Только чтение». Остановите рабочее задание перед сервисным управлением.");
        if (_pdtModeActive && !forceVerify) return;

        string? current = null;
        try
        {
            current = await SendMessageBusAndWaitAsync(
                LubaProtocol.CreatePdtModeStatusRequest(NextSequence()), "Проверка сервисного режима PDT",
                83, 2, cancellationToken, priority: priority);
        }
        catch (InvalidOperationException)
        {
            // HM442 and some newer firmwares do not answer the first status query
            // until the enable command has established the service context.
        }
        if (string.Equals(current?.Trim(), "pdt", StringComparison.OrdinalIgnoreCase))
        {
            _pdtModeActive = true;
            return;
        }

        string? acknowledgement = null;
        try
        {
            acknowledgement = await SendMessageBusAndWaitAsync(
                LubaProtocol.CreatePdtModeRequest(true, NextSequence()), "Включение сервисного режима PDT",
                83, 1, cancellationToken, priority: priority);
        }
        catch (InvalidOperationException)
        {
            // If the acknowledgement is omitted, verify the actual mode below.
        }

        if (string.Equals(acknowledgement?.Trim(), "OK", StringComparison.OrdinalIgnoreCase))
        {
            await Task.Delay(700, cancellationToken);
            _pdtModeActive = true;
            return;
        }

        try
        {
            current = await SendMessageBusAndWaitAsync(
                LubaProtocol.CreatePdtModeStatusRequest(NextSequence()), "Контрольная проверка режима PDT",
                83, 2, cancellationToken, priority: priority);
        }
        catch (InvalidOperationException)
        {
            current = null;
        }
        if (string.Equals(current?.Trim(), "pdt", StringComparison.OrdinalIgnoreCase))
        {
            _pdtModeActive = true;
            return;
        }
        throw new InvalidOperationException(
            $"Робот не подтвердил PDT (ответ: {acknowledgement ?? current ?? "нет ответа"}).");
    }

    private async Task<string?> SendMessageBusAndWaitAsync(byte[] payload, string summary, int type,
        int subCommand, CancellationToken cancellationToken, TimeSpan? timeout = null,
        BleTxPriority priority = BleTxPriority.Service)
    {
        var key = (type, subCommand);
        var waiter = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_messageBusWaiters.TryAdd(key, waiter))
            throw new InvalidOperationException($"Уже выполняется запрос MessageBus {type}/{subCommand}.");
        try
        {
            await SendPayloadAsync(payload, summary, priority: priority,
                cancellationToken: cancellationToken);
            return await waiter.Task.WaitAsync(timeout ?? TimeSpan.FromSeconds(2), cancellationToken);
        }
        catch (TimeoutException)
        {
            var seconds = (timeout ?? TimeSpan.FromSeconds(2)).TotalSeconds;
            throw new InvalidOperationException(
                $"Робот не ответил на MessageBus {type}/{subCommand} за {seconds:0} секунд.");
        }
        finally
        {
            _messageBusWaiters.TryRemove(key, out _);
        }
    }

    private async Task<bool> ConfirmCuttingMotorsRunningAsync(CancellationToken cancellationToken)
    {
        if (CuttingMotorsAreRunning()) return true;
        try
        {
            var response = CleanResponse(await SendMessageBusAndWaitAsync(
                LubaProtocol.CreateSafeDiagnosticRequest(SafeDiagnosticCommand.CuttingMotors, NextSequence()),
                "Проверка запуска ножей · knifeShow", 130,
                PdtFirmwareRegistry.Cutting.TypeCommand!.Value, cancellationToken,
                TimeSpan.FromSeconds(1.6)));
            var leftRpm = LastNamedNumber(response, "lKMSpe");
            var rightRpm = LastNamedNumber(response, "rKMSpe");
            var leftCurrent = LastNamedNumber(response, "lKMCur");
            var rightCurrent = LastNamedNumber(response, "rKMCur");
            lock (_cuttingTelemetryLock)
            {
                if (leftRpm is not null) _lastLeftCuttingRpm = leftRpm.Value;
                if (rightRpm is not null) _lastRightCuttingRpm = rightRpm.Value;
                if (leftCurrent is not null) _lastLeftCuttingCurrent = leftCurrent.Value;
                if (rightCurrent is not null) _lastRightCuttingCurrent = rightCurrent.Value;
            }
            return CuttingMotorsAreRunning();
        }
        catch (InvalidOperationException error) when (error.Message.Contains("не ответил", StringComparison.OrdinalIgnoreCase))
        {
            // A delayed asynchronous telemetry frame may still have updated the shared snapshot.
            return CuttingMotorsAreRunning();
        }
    }

    private async Task<bool> ConfirmWheelMotorsRunningAsync(CancellationToken cancellationToken)
    {
        try
        {
            var response = CleanResponse(await SendMessageBusAndWaitAsync(
                LubaProtocol.CreateSafeDiagnosticRequest(SafeDiagnosticCommand.WheelMotors, NextSequence()),
                "Проверка запуска колёс · wheelShow · LF/RF/LB/RB", 130,
                PdtFirmwareRegistry.Wheels.TypeCommand!.Value, cancellationToken,
                TimeSpan.FromSeconds(1.6)));

            const double minimumMeasuredSpeed = 0.05;
            var speeds = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            var currents = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            var moving = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (var prefix in new[] { "lf", "rf", "lb", "rb" })
            {
                var speed = LastNamedNumber(response, prefix + "WMSpe");
                var current = LastNamedNumber(response, prefix + "WMCur");
                if (speed is not null && double.IsFinite(speed.Value))
                    speeds[prefix] = speed.Value;
                if (current is not null && double.IsFinite(current.Value))
                    currents[prefix] = current.Value;

                // A status code or the mere presence of fields does not prove a motor
                // is physically connected. Require actual motion feedback during wheelSet.
                moving[prefix] = speed is not null &&
                                 double.IsFinite(speed.Value) &&
                                 Math.Abs(speed.Value) >= minimumMeasuredSpeed;
            }

            var validation = new WheelMotorValidationSnapshot(
                DateTimeOffset.Now, speeds, currents, moving);
            lock (_wheelTelemetryLock)
            {
                _lastWheelValidation = validation;
                _lastWheelSpeed = speeds.Count == 0 ? 0 : speeds.Values.Select(Math.Abs).Max();
                _lastWheelCurrent = currents.Count == 0 ? 0 : currents.Values.Select(Math.Abs).Max();
            }
            WheelMotorValidationReceived?.Invoke(validation);
            return validation.AllFourMoving;
        }
        catch (InvalidOperationException error) when (
            error.Message.Contains("не ответил", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
    }

    private void ResetCuttingTelemetry()
    {
        lock (_cuttingTelemetryLock)
        {
            _lastLeftCuttingRpm = 0;
            _lastRightCuttingRpm = 0;
            _lastLeftCuttingCurrent = 0;
            _lastRightCuttingCurrent = 0;
        }
    }

    private bool CuttingMotorsAreRunning()
    {
        lock (_cuttingTelemetryLock)
            return Math.Abs(_lastLeftCuttingRpm) >= 300 || Math.Abs(_lastRightCuttingRpm) >= 300 ||
                   Math.Abs(_lastLeftCuttingCurrent) >= 0.3 || Math.Abs(_lastRightCuttingCurrent) >= 0.3;
    }

    private bool WheelMotorsAreRunning()
    {
        lock (_wheelTelemetryLock)
            return _lastWheelSpeed >= 0.02 || _lastWheelCurrent >= 0.15;
    }

    public Task RequestLogDownloadAsync(string receiverUrl) => RunSerializedAsync(() =>
        SendPayloadAsync(LubaProtocol.CreateLogDownloadRequest(receiverUrl, NextSequence()),
            "Запрос выгрузки полного архива"));

    private Task RunSerializedAsync(Func<Task> action) =>
        RunSerializedAsync(action, CancellationToken.None);

    private async Task RunSerializedAsync(Func<Task> action, CancellationToken cancellationToken)
    {
        await _operationGate.WaitAsync(cancellationToken);
        try
        {
            await action();
        }
        finally
        {
            _operationGate.Release();
        }
    }

    private async Task<BleTxProfile> SendPayloadAsync(byte[] payload, string summary, bool containsSecrets = false,
        BleTxPriority priority = BleTxPriority.Service, string? deduplicationKey = null,
        CancellationToken cancellationToken = default)
    {
        var generation = Volatile.Read(ref _connectionGeneration);
        AppLogger.Info("ble_tx_requested", new { summary, priority = priority.ToString(), payloadLength = payload.Length, payloadHex = containsSecrets ? string.Empty : Convert.ToHexString(payload), generation, deduplicationKey });
        var profile = await _txScheduler.ScheduleAsync(summary, priority, async _ =>
        {
            if (generation != Volatile.Read(ref _connectionGeneration))
                throw new InvalidOperationException("BLE-сеанс изменился: устаревшая команда отменена.");
            var writeCharacteristic = _writeCharacteristic;
            if (writeCharacteristic is null || !IsConnected)
                throw new InvalidOperationException("Сначала подключитесь к роботу.");

            var frame = _frames.CreateSimpleFrame(payload, ref _outerSequence);
            using var writer = new DataWriter();
            writer.WriteBytes(frame);
            var buffer = writer.DetachBuffer();
            GattWriteResult result;
            try
            {
                var supportsWithoutResponse = (writeCharacteristic.CharacteristicProperties &
                                               GattCharacteristicProperties.WriteWithoutResponse) != 0;
                var option = supportsWithoutResponse
                    ? GattWriteOption.WriteWithoutResponse
                    : GattWriteOption.WriteWithResponse;
                result = await writeCharacteristic.WriteValueWithResultAsync(buffer, option);
            }
            catch (ObjectDisposedException error)
            {
                if (generation == Volatile.Read(ref _connectionGeneration) &&
                    Interlocked.Exchange(ref _transportFaulted, 1) == 0)
                {
                    _txScheduler.DropPendingBackground("GATT transport disposed");
                    StateChanged?.Invoke("Соединение потеряно");
                    ConnectionChanged?.Invoke(false, "Windows закрыл GATT-сеанс; остановка приводов не подтверждена.");
                }
                throw new InvalidOperationException("BLE GATT-сеанс закрыт Windows.", error);
            }
            catch (Exception error) when (IsTransientWriteException(error))
            {
                throw new BleTransientTransportException(
                    $"Временная ошибка BLE-записи: {error.Message}", error);
            }

            if (result.Status == GattCommunicationStatus.ProtocolError &&
                result.ProtocolError is 0x09 or 0x11)
                throw new BleTransientTransportException(
                    $"BLE ATT временно занят: 0x{result.ProtocolError:X2}.");
            if (result.Status != GattCommunicationStatus.Success)
                throw new InvalidOperationException($"BLE-запись не выполнена: {result.Status}" +
                    (result.ProtocolError is { } protocolError ? $" (ATT 0x{protocolError:X2})" : string.Empty) + ".");

            if (generation == Volatile.Read(ref _connectionGeneration))
                Interlocked.Exchange(ref _lastSuccessfulWriteUtcTicks, DateTimeOffset.UtcNow.UtcDateTime.Ticks);

            // The raw TX record is emitted only after a successful physical FF01 write.
            // Subscriber/UI failures are isolated so the scheduler never retries a command
            // that the robot may already have accepted.
            try
            {
                var sent = new DiagnosticEvent(DateTimeOffset.Now, "TX", summary,
                    containsSecrets ? string.Empty : Convert.ToHexString(frame), null);
                PacketReceived?.Invoke(sent, null, null, null, null);
            }
            catch (Exception eventError)
            {
                StateChanged?.Invoke($"TX отправлен, но журнал не принял событие: {eventError.Message}");
            }
        }, deduplicationKey,
            priority == BleTxPriority.Background ? TimeSpan.FromSeconds(2) : null,
            cancellationToken: cancellationToken);

        if (profile.Outcome is BleTxOutcome.DroppedQueueLimit or BleTxOutcome.DroppedStale)
            StateChanged?.Invoke($"TX фоновой телеметрии пропущен · {summary} · {profile.Detail}");
        return profile;
    }

    private Task SendCriticalPayloadAsync(byte[] payload, string summary) =>
        // Once a safety/stop command reaches the scheduler it must not inherit a
        // short-lived UI cancellation token.
        SendPayloadAsync(payload, summary, priority: BleTxPriority.Critical);

    private Task SendBackgroundPayloadAsync(byte[] payload, string summary, string deduplicationKey,
        CancellationToken cancellationToken) =>
        SendPayloadAsync(payload, summary, priority: BleTxPriority.Background,
            deduplicationKey: deduplicationKey, cancellationToken: cancellationToken);

    private static bool IsTransientWriteException(Exception error)
    {
        // ERROR_BUSY / ERROR_RETRY only.  AccessDenied and Unreachable are deliberately
        // not retried because reconnect/authorization must be resolved explicitly.
        var win32Code = error.HResult & 0xFFFF;
        return win32Code is 170 or 1237;
    }

    private void TxSchedulerOnProfiled(BleTxProfile profile)
    {
        try { TxProfiled?.Invoke(profile); }
        catch { /* Profiling consumers cannot affect transport. */ }

        AppLogger.Info("ble_tx_profile", new { profile.Id, profile.Summary, priority = profile.Priority.ToString(), outcome = profile.Outcome.ToString(), profile.Attempts, queueWaitMs = profile.QueueWait.TotalMilliseconds, txMs = profile.TxDuration.TotalMilliseconds, profile.DeduplicationKey, profile.Detail });

        var text = string.Create(CultureInfo.InvariantCulture,
            $"id={profile.Id}; priority={profile.Priority}; outcome={profile.Outcome}; " +
            $"queue_wait_ms={profile.QueueWait.TotalMilliseconds:0.###}; " +
            $"tx_ms={profile.TxDuration.TotalMilliseconds:0.###}; attempts={profile.Attempts}; " +
            $"dedupe={profile.DeduplicationKey ?? "-"}; detail={profile.Detail ?? "-"}");
        var item = new DiagnosticEvent(profile.CompletedAt.ToLocalTime(), "TX-PERF",
            $"TX PROFILE · {profile.Priority} · {profile.Outcome} · " +
            $"QUEUE WAIT {profile.QueueWait.TotalMilliseconds:0.0} ms · " +
            $"TX {profile.TxDuration.TotalMilliseconds:0.0} ms · {profile.Summary}",
            string.Empty, text);
        try { PacketReceived?.Invoke(item, null, null, null, null); }
        catch { /* The raw TX record already exists; profiling must stay best-effort. */ }
    }

    private void WatcherOnReceived(BluetoothLEAdvertisementWatcher sender,
        BluetoothLEAdvertisementReceivedEventArgs args)
    {
        var name = args.Advertisement.LocalName;
        var previousName = _devices.TryGetValue(args.BluetoothAddress, out var previous)
            ? previous.Name
            : string.Empty;
        var item = new BleDeviceItem
        {
            Address = args.BluetoothAddress,
            DeviceId = previous?.DeviceId,
            Name = string.IsNullOrWhiteSpace(name) ? previousName : name,
            Rssi = args.RawSignalStrengthInDBm,
            LastSeen = DateTimeOffset.Now
        };
        _devices[args.BluetoothAddress] = item;
        if (previous is null) AppLogger.Info("ble_device_discovered", new { item.Name, item.Address, item.Rssi });
        DeviceSeen?.Invoke(item);
    }

    private void WatcherOnStopped(BluetoothLEAdvertisementWatcher sender,
        BluetoothLEAdvertisementWatcherStoppedEventArgs args) =>
        StateChanged?.Invoke(args.Error == BluetoothError.Success ? "Поиск остановлен" : $"Ошибка поиска: {args.Error}");

    private void DeviceOnConnectionStatusChanged(BluetoothLEDevice sender, object args)
    {
        if (!ReferenceEquals(sender, _device)) return;
        bool connected;
        try
        {
            connected = sender.ConnectionStatus == BluetoothConnectionStatus.Connected &&
                        Volatile.Read(ref _transportFaulted) == 0;
        }
        catch (ObjectDisposedException)
        {
            connected = false;
        }
        var message = connected ? $"Подключено: {sender.Name}" : "Соединение потеряно";
        AppLogger.Info("ble_connection_status_changed", new { connected, sender.Name, status = sender.ConnectionStatus.ToString(), transportFaulted = Volatile.Read(ref _transportFaulted) != 0, generation = ConnectionGeneration });
        StateChanged?.Invoke(message);
        ConnectionChanged?.Invoke(connected, message);
    }

    private void NotifyCharacteristicOnValueChanged(GattCharacteristic sender,
        GattValueChangedEventArgs args)
    {
        var generation = Volatile.Read(ref _connectionGeneration);
        if (!ReferenceEquals(sender, _notifyCharacteristic)) return;
        var receivedAt = DateTimeOffset.UtcNow;
        using var reader = DataReader.FromBuffer(args.CharacteristicValue);
        var raw = new byte[(int)reader.UnconsumedBufferLength];
        reader.ReadBytes(raw);
        // FF02 arrival is transport evidence, not proof of fresh motor/BMS telemetry.
        if (raw.Length >= 4 && raw[0] == 0x4D)
            Interlocked.Exchange(ref _lastRawFrameUtcTicks, receivedAt.UtcDateTime.Ticks);

        AppLogger.Raw("ble_rx_raw", Convert.ToHexString(raw), new { length = raw.Length, generation, receivedAt, sender = sender.Uuid });

        var frameDescription = raw.Length >= 4
            ? $"FF02 кадр: magic=0x{raw[0]:X2}, control=0x{raw[1]:X2}, seq={raw[2]}, len={raw[3]}, received={raw.Length - 4}"
            : $"FF02 короткий кадр: {raw.Length} байт";
        RawFrameReceived?.Invoke(new DiagnosticEvent(DateTimeOffset.Now, "RX-RAW", frameDescription,
            Convert.ToHexString(raw)));

        if (generation != Volatile.Read(ref _connectionGeneration) ||
            !ReferenceEquals(sender, _notifyCharacteristic)) return;
        if (!_frames.TryAccept(raw, receivedAt, out var assembled) || assembled is null) return;
        Interlocked.Increment(ref _incomingQueueSize);
        if (!_incomingPayloads.Writer.TryWrite(new IncomingPayload(assembled.Payload, assembled.FirstFrameAt, assembled.CompleteFrameAt, generation)))
            Interlocked.Decrement(ref _incomingQueueSize);
    }

    private async Task ProcessIncomingPayloadsAsync(CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var payload in _incomingPayloads.Reader.ReadAllAsync(cancellationToken))
            {
                Interlocked.Decrement(ref _incomingQueueSize);
                // Never decode queued old-session data as fresh telemetry after a reconnect.
                if (payload.Generation != Volatile.Read(ref _connectionGeneration)) continue;
                var started = Stopwatch.GetTimestamp();
                try
                {
                    ProcessDecodedPayload(payload);
                }
                catch (Exception error)
                {
                    AppLogger.Error("ble_rx_decode_failed", error, new { payloadLength = payload.Payload.Length, generation = payload.Generation, queueSize = Volatile.Read(ref _incomingQueueSize) });
                    StateChanged?.Invoke($"RX decode пропущен: {error.Message}");
                }
                finally
                {
                    var elapsedTicks = Stopwatch.GetTimestamp() - started;
                    Interlocked.Increment(ref _incomingTotalPackets);
                    Interlocked.Increment(ref _incomingWindowPackets);
                    Interlocked.Add(ref _incomingWindowDecodeTicks, elapsedTicks);
                    PublishPerformanceStatsIfDue();
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Normal disposal.
        }
    }

    private void PublishPerformanceStatsIfDue()
    {
        var now = DateTimeOffset.UtcNow;
        var elapsed = now - _incomingWindowStartedAt;
        if (elapsed < TimeSpan.FromSeconds(1)) return;
        var packets = Interlocked.Exchange(ref _incomingWindowPackets, 0);
        var ticks = Interlocked.Exchange(ref _incomingWindowDecodeTicks, 0);
        _incomingWindowStartedAt = now;
        var pps = packets / Math.Max(0.001, elapsed.TotalSeconds);
        var avgMs = packets <= 0 ? 0 : ticks * 1000d / Stopwatch.Frequency / packets;
        PerformanceStatsChanged?.Invoke(new BlePerformanceSnapshot(pps, avgMs,
            Math.Max(0, Volatile.Read(ref _incomingQueueSize)), Interlocked.Read(ref _incomingTotalPackets)));
    }

    private void ProcessDecodedPayload(IncomingPayload incoming)
    {
        var payload = incoming.Payload;
        var decoded = ProtocolDecoder.Decode(payload);
        if (decoded.WifiNetworkInfo is { } networkInfo)
            Volatile.Read(ref _wifiInfoWaiter)?.TrySetResult(networkInfo);
        if (decoded.WifiScan is { } scan)
        {
            var waiter = Volatile.Read(ref _wifiScanWaiter);
            if (waiter is not null) waiter.TrySetResult(scan);
        }
        if (decoded.WifiConnection is { } wifiConnection)
        {
            var waiter = Volatile.Read(ref _wifiConnectWaiter);
            if (waiter is not null) waiter.TrySetResult(wifiConnection);
        }
        if (decoded.TaskControlAck is { Type: 1, Action: 4 } taskAck)
        {
            var waiter = Volatile.Read(ref _endTaskWaiter);
            if (waiter is not null) waiter.TrySetResult(taskAck);
        }
        if (decoded.TaskControlAck is { Type: 1, Action: 5 } returnAck)
            NavigationReturnAckReceived?.Invoke(returnAck);
        if (decoded.Notifications is { Count: > 0 })
            foreach (var notification in decoded.Notifications)
                RobotNotificationReceived?.Invoke(notification);
        else if (decoded.Notification is not null)
            RobotNotificationReceived?.Invoke(decoded.Notification);
        if (decoded.Agc is not null)
        {
            StateChanged?.Invoke($"AGCL PDT_INFO_RSP · sessionId={decoded.Agc.SessionId} · dataMsg={decoded.Agc.RawText}");
            if (_agcWaiters.TryRemove(decoded.Agc.SessionId, out var agcWaiter))
                agcWaiter.TrySetResult(decoded.Agc);
        }
        if (decoded.PdtInfo is not null)
        {
            var observation = _pdtInfoCorrelation.Observe(decoded.PdtInfo,
                incoming.Generation, incoming.FirstFrameAt,
                incoming.CompleteFrameAt, DateTimeOffset.UtcNow);
            var timing = observation.Timing;
            var profile = timing is null ? observation.Detail :
                $"QUEUE WAIT={timing.QueueWait?.TotalMilliseconds:0.0} ms · TX={timing.Tx?.TotalMilliseconds:0.0} ms · FIRST RX={timing.FirstRx?.TotalMilliseconds:0.0} ms · COMPLETE RX={timing.CompleteRx.TotalMilliseconds:0.0} ms · DECODE={timing.Decode.TotalMilliseconds:0.0} ms · TOTAL={timing.Total.TotalMilliseconds:0.0} ms";
            StateChanged?.Invoke($"PDT_INFO {observation.Disposition.ToString().ToUpperInvariant()} RX · type={decoded.PdtInfo.PdtType?.ToString() ?? "?"} · sessionId={decoded.PdtInfo.SessionId} · {profile}");
            PacketReceived?.Invoke(new DiagnosticEvent(DateTimeOffset.Now, "RX-PERF",
                $"PDT_INFO {decoded.PdtInfo.PdtType} {observation.Disposition.ToString().ToUpperInvariant()} RX · sessionId={decoded.PdtInfo.SessionId}", profile), null, null, null, null);
            PdtInfoObserved?.Invoke(observation);
            if (observation.IsAuthoritative)
            {
                PdtInfoReceived?.Invoke(decoded.PdtInfo);
                if (_pdtInfoWaiters.TryRemove(decoded.PdtInfo.SessionId, out var pdtInfoWaiter))
                    pdtInfoWaiter.TrySetResult(decoded.PdtInfo);
            }
        }
        if (!string.IsNullOrWhiteSpace(decoded.Snapshot?.LoraNumber))
            Volatile.Read(ref _loraNumberWaiter)?.TrySetResult(decoded.Snapshot.LoraNumber);
        if (decoded.ActiveErrors is not null)
            ActiveErrorsChanged?.Invoke(decoded.ActiveErrors);
        if (decoded.Snapshot is { HardwareProfile: { Length: > 0 } hardwareProfile })
        {
            var resolved = RobotProfileCatalog.Resolve(_profile.ProductName, hardwareProfile);
            if (!string.Equals(resolved.HardwareCode, _profile.HardwareCode, StringComparison.OrdinalIgnoreCase))
            {
                _profile = resolved;
                ProfileChanged?.Invoke(_profile);
            }
        }
        if (decoded.ErrorHistoryAck)
        {
            _lastErrorHistoryAckAt = DateTimeOffset.UtcNow;
            StateChanged?.Invoke("GET_ERRORCODE ACK ONLY · ожидаю systemUpdateBuf type 2; ACK не означает список ошибок");
        }
        if (decoded.ErrorHistory is not null)
        {
            var publishHistory = true;
            lock (_errorHistoryLock)
            {
                var fromPersistentMemory = decoded.ErrorHistory.FormatVersion is not null ||
                    decoded.ErrorHistory.Entries.Any(entry =>
                        entry.Source.StartsWith("Robot memory", StringComparison.Ordinal));
                var validPersistentPayload = fromPersistentMemory &&
                    (decoded.ErrorHistory.Entries.Count > 0 ||
                     decoded.ErrorHistory.DeclaredCount == 0 && decoded.ErrorHistory.RawValues.Count >= 2);
                if (validPersistentPayload)
                {
                    StateChanged?.Invoke($"ERROR HISTORY response decoded · payload bytes {payload.Length} · raw values {decoded.ErrorHistory.RawValues.Count} · records {decoded.ErrorHistory.Entries.Count}");
                    _errorHistoryWaiter?.TrySetResult(decoded.ErrorHistory);
                }
                else if (fromPersistentMemory)
                {
                    publishHistory = false;
                    StateChanged?.Invoke($"ERROR HISTORY decode failed/incomplete · payload bytes {payload.Length} · raw values {decoded.ErrorHistory.RawValues.Count} · declared {decoded.ErrorHistory.DeclaredCount?.ToString() ?? "?"}");
                }
                else
                {
                    _reportErrorHistoryFallback = decoded.ErrorHistory;
                    publishHistory = false;
                }
            }
            if (publishHistory) ErrorHistoryReceived?.Invoke(decoded.ErrorHistory);
        }
        if (decoded.MessageBus is { Type: int type, SubCommand: int subCommand } messageBus)
        {
            if (messageBus.Sender is int sender &&
                _mamoSuiteResponseCollectors.TryGetValue((type, subCommand, sender), out var collector))
            {
                var part = CleanResponse(messageBus.Data);
                if (!string.IsNullOrWhiteSpace(part))
                {
                    collector.Enqueue(part);
                    // Only a matching factory key-test RX drives live button animation.
                    if (type == 130 && subCommand == 80)
                        FactoryKeysLiveReceived?.Invoke(part);
                }
            }
            else if (_mamoSuiteResponseCollectors.Keys.Any(active =>
                         active.Type == type && active.SubCommand == subCommand))
            {
                // Do not silently lose an answer arriving from an unexpected gateway
                // or receiver route; do not blindly accept it for the wrong hardware.
                // Route metadata is safe to capture, without client secrets/payload.
                StateChanged?.Invoke(
                    $"OEM RX ROUTE MISMATCH · cmd={type}/{subCommand} · " +
                    $"sender={messageBus.Sender?.ToString() ?? "?"} · " +
                    $"receiver={messageBus.Receiver?.ToString() ?? "?"} · expected service target differs");
            }

            if (_messageBusWaiters.TryRemove((type, subCommand), out var waiter))
                waiter.TrySetResult(messageBus.Data);
        }
        if (decoded.Telemetry is { Node: "cutting" } cutting)
        {
            lock (_cuttingTelemetryLock)
            {
                _lastLeftCuttingRpm = cutting.Value("lKMSpe") ?? 0;
                _lastRightCuttingRpm = cutting.Value("rKMSpe") ?? 0;
                _lastLeftCuttingCurrent = cutting.Value("lKMCur") ?? 0;
                _lastRightCuttingCurrent = cutting.Value("rKMCur") ?? 0;
            }
        }
        if (decoded.Telemetry is { Node: "wheel" } wheel)
        {
            lock (_wheelTelemetryLock)
            {
                _lastWheelSpeed = new[] { "lfWMSpe", "rfWMSpe", "lbWMSpe", "rbWMSpe" }
                    .Select(key => Math.Abs(wheel.Value(key) ?? 0)).Max();
                _lastWheelCurrent = new[] { "lfWMCur", "rfWMCur", "lbWMCur", "rbWMCur" }
                    .Select(key => Math.Abs(wheel.Value(key) ?? 0)).Max();
            }
        }
        if (decoded.Bms is { } decodedBms &&
            decodedBms.SessionId.Equals(Volatile.Read(ref _detailedBmsExpectedSessionId),
                StringComparison.OrdinalIgnoreCase))
            Volatile.Read(ref _detailedBmsWaiter)?.TrySetResult(decodedBms);

        var item = new DiagnosticEvent(DateTimeOffset.Now, "RX", decoded.Summary,
            Convert.ToHexString(payload), decoded.Text);
        PacketReceived?.Invoke(item, decoded.Snapshot, decoded.Bms, decoded.StationTemperature, decoded.Telemetry);
    }

    private uint NextSequence() => unchecked((uint)(Interlocked.Increment(ref _protobufSequence) - 1));

    public async ValueTask DisposeAsync()
    {
        StopScan();
        await DisconnectAsync();
        _incomingProcessorCancellation.Cancel();
        _incomingPayloads.Writer.TryComplete();
        try { await _incomingProcessorTask.WaitAsync(TimeSpan.FromSeconds(2)); }
        catch (OperationCanceledException) { }
        catch (TimeoutException) { }
        _incomingProcessorCancellation.Dispose();
        _txScheduler.Profiled -= TxSchedulerOnProfiled;
        await _txScheduler.DisposeAsync();
        _operationGate.Dispose();
        _agcGate.Dispose();
    }
}
