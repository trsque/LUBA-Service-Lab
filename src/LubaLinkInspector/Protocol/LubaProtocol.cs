using System.Text;
using LubaLinkInspector.Models;

namespace LubaLinkInspector.Protocol;

public static class LubaProtocol
{
    public static readonly Guid ServiceUuid = Guid.Parse("0000ffff-0000-1000-8000-00805f9b34fb");
    public static readonly Guid WriteUuid = Guid.Parse("0000ff01-0000-1000-8000-00805f9b34fb");
    public static readonly Guid NotifyUuid = Guid.Parse("0000ff02-0000-1000-8000-00805f9b34fb");

    private const int MobileApp = 7;
    private const int MainController = 1;
    private const int SocEmbeddedSystem = 15;
    private const int NavigationController = 17;
    private const int MessageTypeNavigation = 240;
    private const int MessageTypeEmbeddedSystem = 244;
    private const int MessageTypeEsp = 248;
    private const int MessageTypePdt = 252;
    private const int MessageTypePdtInfoRequest = 181;
    private const int ServiceBridge = 13;

    public static byte[] CreateBleSync(uint sequence)
    {
        var devNet = new ProtoWriter().Varint(1, 2).ToArray();
        return CreateLubaMessage(MessageTypeEsp, MainController, sequence, 8, devNet);
    }

    public static byte[] CreateOneTouchLeaveDockRequest(uint sequence, bool directNavigationReceiver)
    {
        // Verified OEM MctlNav.todev_one_touch_leave_pile = field 26, int32 value 1.
        // This is a genuine autonomous undock operation, not wheelSet from a dock.
        var navigation = new ProtoWriter().Varint(26, 1).ToArray();
        return CreateLubaMessage(MessageTypeNavigation,
            directNavigationReceiver ? NavigationController : MainController,
            sequence, 3691, 11, navigation,
            unchecked((ulong)DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
    }

    public static byte[] CreateReturnToDockRequest(uint sequence, bool directNavigationReceiver)
    {
        // NavTaskCtrl { type=1, action=5 (RETURN_TO_DOCK), result=0 }.
        var taskControl = new ProtoWriter()
            .Varint(1, 1)
            .Varint(2, 5)
            .ToArray();
        var navigation = new ProtoWriter()
            .Bytes(37, taskControl) // MctlNav.to_dev_task_ctrl
            .ToArray();
        var receiver = directNavigationReceiver ? NavigationController : MainController;
        return CreateLubaMessage(MessageTypeNavigation, receiver, sequence, 3691, 11, navigation,
            unchecked((ulong)DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
    }

    public static byte[] CreateReturnToDockServiceTestRequest(uint sequence, bool directNavigationReceiver)
    {
        // OEM recharge-test path: NavTaskCtrl { type=1, action=10, result=0 }.
        // Distinct from action=5 used by the normal Return to Dock button.
        var taskControl = new ProtoWriter().Varint(1, 1).Varint(2, 10).ToArray();
        var navigation = new ProtoWriter().Bytes(37, taskControl).ToArray();
        return CreateLubaMessage(MessageTypeNavigation,
            directNavigationReceiver ? NavigationController : MainController,
            sequence, 3691, 11, navigation,
            unchecked((ulong)DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
    }

    public static byte[] CreateEndTaskRequest(uint sequence, bool directNavigationReceiver)
    {
        // Verified by OEM MamoSuite sendEndTask action=4 and NavTaskCtrl schema.
        // Distinct from physical STOP and action=5 RETURN_TO_DOCK.
        var taskControl = new ProtoWriter().Varint(1, 1).Varint(2, 4).ToArray();
        var navigation = new ProtoWriter().Bytes(37, taskControl).ToArray();
        return CreateLubaMessage(MessageTypeNavigation,
            directNavigationReceiver ? NavigationController : MainController,
            sequence, 3691, 11, navigation,
            unchecked((ulong)DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
    }

    public static byte[] CreateRobotNetworkInfoRequest(uint sequence, int requestId)
    {
        if (requestId <= 0) throw new ArgumentOutOfRangeException(nameof(requestId));
        // OEM DevNet.GetNetworkInfoReq field 17; response toapp_networkinfo_rsp field 18.
        var request = new ProtoWriter().Varint(1, (ulong)requestId).ToArray();
        return CreateLubaMessage(MessageTypeEsp, MainController, sequence, 8,
            new ProtoWriter().Bytes(17, request).ToArray());
    }

    public static byte[] CreateRobotWifiScanRequest(uint sequence, int requestId)
    {
        if (requestId <= 0) throw new ArgumentOutOfRangeException(nameof(requestId));
        // DevNet.to_dev_wifiscan field 34 -> DrvWifiscanReq: bizid field 2.
        var request = new ProtoWriter().Varint(2, (ulong)requestId).ToArray();
        return CreateLubaMessage(MessageTypeEsp, MainController, sequence, 8,
            new ProtoWriter().Bytes(34, request).ToArray());
    }

    public static byte[] CreateRobotWifiConnectRequest(uint sequence, int requestId,
        string ssid, string password, bool hasPassword)
    {
        if (requestId <= 0) throw new ArgumentOutOfRangeException(nameof(requestId));
        if (string.IsNullOrWhiteSpace(ssid) || Encoding.UTF8.GetByteCount(ssid) > 32)
            throw new ArgumentException("SSID должен содержать от 1 до 32 UTF-8 байт.", nameof(ssid));
        if (hasPassword && (password.Length < 8 || Encoding.UTF8.GetByteCount(password) > 63))
            throw new ArgumentException("Ожидается пароль WPA2 от 8 до 63 байт.", nameof(password));
        // DevNet.to_dev_wificonnect field 32 -> DrvWificonnectReq.
        // wifiMode=1 means station. The password is a SECRET: do not capture this TX frame.
        var request = new ProtoWriter()
            .Varint(2, (ulong)requestId)
            .Varint(3, 1)
            .String(4, ssid)
            .Varint(5, hasPassword ? 1UL : 0UL)
            .String(6, hasPassword ? password : string.Empty)
            .ToArray();
        return CreateLubaMessage(MessageTypeEsp, MainController, sequence, 8,
            new ProtoWriter().Bytes(32, request).ToArray());
    }

    public static byte[] CreateSystemSnapshotRequest(uint sequence)
    {
        var report = new ProtoWriter()
            // act=0 (START) is protobuf's default and is intentionally omitted.
            .Varint(2, 3)
            .Varint(3, 1000)
            .Varint(4, 1000)
            .Varint(5, 1);

        // CONNECT, DEVICE, RTK, LOCATION, WORK, FW, MAINTAIN, ERROR, VIO, BASE, CUTTER.
        // Category 7 carries the continuously updated error-code map used by Mammotion Kit.
        foreach (var category in new ulong[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 10, 11 })
            report.Varint(6, category);

        var mctlSys = new ProtoWriter().Bytes(38, report.ToArray()).ToArray();
        return CreateLubaMessage(MessageTypeEmbeddedSystem, SocEmbeddedSystem, sequence, 10, mctlSys);
    }

    public static byte[] CreateLoraNumberReadRequest(uint sequence)
    {
        // MamoSuite 2.5.1.0 route: MctlSys.todevLoraCfgReq (field 33)
        // with LoraCfgReq.op=1 and an omitted cfg. Keep this as the first read path
        // because it also works on firmware that exposes the protobuf LoRa config API.
        var request = new ProtoWriter().Varint(1, 1).ToArray();
        var mctlSys = new ProtoWriter().Bytes(33, request).ToArray();
        return CreateLubaMessage(MessageTypeEmbeddedSystem, SocEmbeddedSystem, sequence, 10, mctlSys);
    }

    public static byte[] CreateMammotionKitLoraRegisterReadRequest(uint sequence)
    {
        // Mammotion Kit 4.7.1.0 DeviceStateWatchService obtains `lora_no` from the
        // main controller with the read-only MessageBus request cmd=38/sub=27.
        // In the captured Kit trace the reply is logged as `get_lora_reg`.
        // Our BLE transport already routes service MessageBus reads through
        // MctlSys.to_dev_msgbus (field 57), so use the same confirmed wrapper.
        return CreateWrappedMessageBusRequest(38, 27, MainController, null, sequence);
    }

    public static byte[] CreateLoraNumberWriteRequest(string number, uint sequence)
    {
        if (string.IsNullOrWhiteSpace(number) || number.Length > 64 ||
            number.Any(ch => !char.IsDigit(ch) && ch is not '.' and not '-' and not ':'))
            throw new ArgumentException("Некорректный номер LoRa.", nameof(number));
        // MamoSuite LoraCfgReq: op=2 writes cfg; op=1 above reads it.
        var request = new ProtoWriter().Varint(1, 2).String(2, number.Trim()).ToArray();
        var mctlSys = new ProtoWriter().Bytes(33, request).ToArray();
        return CreateLubaMessage(MessageTypeEmbeddedSystem, SocEmbeddedSystem, sequence, 10, mctlSys);
    }

    public static byte[] CreateErrorHistoryRequest(uint sequence)
    {
        // Mammotion Kit PC210 get_errorcode: SysCommCmd { rw=1, id=5, context=2 }.
        // This is a read-only request. The response is MctlSys.systemUpdateBuf.
        var command = new ProtoWriter()
            .Varint(1, 1)
            .Varint(2, 5)
            .Varint(3, 2)
            .ToArray();
        var mctlSys = new ProtoWriter().Bytes(12, command).ToArray();
        return CreateLubaMessage(MessageTypeEmbeddedSystem, SocEmbeddedSystem, sequence, 10, mctlSys);
    }

    public static byte[] CreateSafeDiagnosticRequest(SafeDiagnosticCommand command, uint sequence)
    {
        if (command == SafeDiagnosticCommand.Battery)
            return CreateBmsRequest(sequence, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

        var spec = command switch
        {
            SafeDiagnosticCommand.WheelMotors => (Sub: PdtFirmwareRegistry.Wheels.TypeCommand!.Value, Text: PdtFirmwareRegistry.Wheels.CommandText!),
            SafeDiagnosticCommand.CuttingMotors => (Sub: PdtFirmwareRegistry.Cutting.TypeCommand!.Value, Text: PdtFirmwareRegistry.Cutting.CommandText!),
            SafeDiagnosticCommand.LiftMechanism => (Sub: PdtFirmwareRegistry.LiftLegacy.TypeCommand!.Value, Text: PdtFirmwareRegistry.LiftLegacy.CommandText!),
            _ => throw new InvalidOperationException("Команда не входит в белый список диагностики.")
        };

        return CreateWrappedMessageBusRequest(130, spec.Sub, MainController, spec.Text, sequence);
    }

    public static byte[] CreateRegularBatteryRequest(uint sequence) =>
        CreateWrappedMessageBusRequest(130, PdtFirmwareRegistry.BatteryTelemetry.TypeCommand!.Value, MainController, null, sequence);

    public static byte[] CreateChargingInfoRequest(uint sequence) =>
        CreateWrappedMessageBusRequest(130, PdtFirmwareRegistry.ChargingInfo.TypeCommand!.Value, MainController, null, sequence);

    public static byte[] CreateStationTemperatureRequest(uint sequence, byte? subCommand = null) =>
        CreateWrappedMessageBusRequest(130, subCommand ?? PdtFirmwareRegistry.StationTemperature.TypeCommand!.Value, MainController,
            PdtFirmwareRegistry.StationTemperature.CommandText, sequence);

    public static byte[] CreateFirmwarePdtProbeRequest(PdtCommandDescriptor descriptor, uint sequence)
    {
        if (!descriptor.FirmwareConfirmed || !descriptor.ReadOnly || descriptor.TypeCommand is null)
            throw new InvalidOperationException("Команда не разрешена для ручного read-only firmware probe.");

        // For transport-validated readouts keep the exact known command text. For newly
        // recovered firmware cases we deliberately send an empty payload: this exercises
        // the confirmed typeCommand without guessing an actuator/string subcommand.
        var text = descriptor.TransportReady ? descriptor.CommandText : null;
        return CreateWrappedMessageBusRequest(130, descriptor.TypeCommand.Value, MainController, text, sequence);
    }

    public static byte[] CreateMamoSuiteServiceRequest(MamoSuiteCommandStep step, uint sequence)
    {
        if (step.Command is < 0 or > 255)
            throw new ArgumentOutOfRangeException(nameof(step), "MamoSuite command must fit one byte.");
        return CreateWrappedMessageBusRequest(step.Command, step.SubCommand, step.Receiver, step.Data, sequence);
    }

    public static byte[] CreatePdtInfoProbeRequest(PdtInfoProbeDescriptor descriptor, uint sequence,
        long timestampMilliseconds, out string sessionId)
    {
        if (descriptor.PdtType is < 0 or > 255)
            throw new ArgumentOutOfRangeException(nameof(descriptor), "PDT info type must fit one byte.");
        sessionId = $"pdt_probe_{descriptor.PdtType}_{timestampMilliseconds}";
        var request = new ProtoWriter()
            .String(1, sessionId)
            .Varint(2, (ulong)descriptor.PdtType)
            .ToArray();
        var pdtMessage = new ProtoWriter().Bytes(1, request).ToArray();
        return CreateLubaMessage(MessageTypePdt, ServiceBridge, sequence, 19, 19, pdtMessage,
            unchecked((ulong)timestampMilliseconds));
    }

    public static byte[] CreateLidarModelRequest(uint sequence) =>
        CreateWrappedMessageBusRequest(130, 48, MainController, "getLidarModel", sequence);

    public static byte[] CreateLidarHealthRequest(uint sequence) =>
        CreateWrappedMessageBusRequest(130, 110, MainController, "getLidarStatus", sequence);

    public static byte[] CreateLidarUartTestRequest(uint sequence) =>
        CreateWrappedMessageBusRequest(130, 109, MainController, "lidarUartTest", sequence);

    public static byte[] CreatePdtModeRequest(bool enable, uint sequence) =>
        CreateWrappedMessageBusRequest(83, enable ? (byte)1 : (byte)3, SocEmbeddedSystem, null, sequence);

    public static byte[] CreatePdtModeStatusRequest(uint sequence) =>
        CreateWrappedMessageBusRequest(83, 2, SocEmbeddedSystem, null, sequence);

    public static byte[] CreatePdtMessageBusModeRequest(bool enable, uint sequence)
    {
        // MamoSuite service channel used before legacy asynchronous PDT_INFO tests:
        // type=166, typeCommand=1/3, receiver=30, sender=14.
        var packet = new ProtoWriter()
            .Varint(1, 166)
            .Varint(2, enable ? 1UL : 3UL)
            .Varint(3, 30)
            .Varint(4, 14)
            .ToArray();
        var mctlSys = new ProtoWriter().Bytes(57, packet).ToArray();
        return CreateLubaMessage(57, 5, sequence, 57, 10, mctlSys, 1);
    }

    public static byte[] CreateAgcRequest(uint sequence, long timestampMilliseconds, out string sessionId)
    {
        sessionId = $"agc_req_{timestampMilliseconds}";
        var request = new ProtoWriter()
            .String(1, sessionId)
            .Varint(2, PdtFirmwareRegistry.RoverAgc.TypeCommand!.Value) // firmware-confirmed Rover AGC
            .ToArray();
        var pdtMessage = new ProtoWriter().Bytes(1, request).ToArray();
        return CreateLubaMessage(MessageTypePdtInfoRequest, ServiceBridge, sequence, 1, 19,
            pdtMessage, unchecked((ulong)timestampMilliseconds));
    }

    public static byte[] CreateAutoMapRunRequest(AutoMapRunVariant variant, bool start,
        uint sequence, long timestampMilliseconds)
    {
        // Reconstructed from MamoSuite 2.5.1.0 AOT protobuf names:
        // MctlPdt.toDevControlPdtTestReq -> PdtTestReq(PdtTestMod, action).
        var request = new ProtoWriter()
            .Varint(1, (ulong)variant)
            .Varint(2, start ? 1UL : 0UL)
            .ToArray();
        var pdtMessage = new ProtoWriter()
            .Bytes(3, request) // toDevControlPdtTestReq; paired response is field 4.
            .ToArray();
        return CreateLubaMessage(MessageTypePdt, ServiceBridge, sequence, 19, 19,
            pdtMessage, unchecked((ulong)timestampMilliseconds));
    }

    public static byte[] CreateLiftHeightRequest(int heightMillimeters, uint sequence)
    {
        if (heightMillimeters is < 20 or > 70)
            throw new ArgumentOutOfRangeException(nameof(heightMillimeters),
                "Разрешена целая высота от 20 до 70 мм; фактический диапазон зависит от модели.");
        return CreateWrappedMessageBusRequest(130, 43, MainController,
            $"liftMotorSet {heightMillimeters}", sequence);
    }

    public static byte[] CreateCuttingMotorTestRequest(bool start, uint sequence,
        string startCommand = "knifeSet 1 3000")
    {
        if (start && startCommand is not ("knifeSet 1" or "knifeSet 1 3000"))
            throw new InvalidOperationException("Команда запуска ножей отсутствует в подтверждённом белом списке.");
        return CreateWrappedMessageBusRequest(130, PdtFirmwareRegistry.Cutting.TypeCommand!.Value, MainController,
            start ? startCommand : "knifeSet 0", sequence);
    }

    public static byte[] CreateWheelMotorTestRequest(double signedSpeed, uint sequence)
    {
        if (signedSpeed != 0 && Math.Abs(signedSpeed) is < 0.2 or > 1.2)
            throw new ArgumentOutOfRangeException(nameof(signedSpeed),
                "Сервисный протокол допускает скорость от 0.2 до 1.2.");
        var command = signedSpeed == 0
            ? "wheelSet 0 0"
            : $"wheelSet {signedSpeed.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} 0";
        return CreateWrappedMessageBusRequest(130, PdtFirmwareRegistry.Wheels.TypeCommand!.Value, MainController, command, sequence);
    }

    public static byte[] CreateExtendedMotorReportRequest(uint sequence) =>
        CreateWrappedMessageBusBinaryRequest(134, 4, MainController, [0], sequence);

    public static byte[] CreateGuidedDiagnosticRequest(GuidedDiagnosticKind kind, int step, uint sequence)
    {
        return kind switch
        {
            GuidedDiagnosticKind.Communication when step is >= 0 and <= 3 =>
                CreateWrappedMessageBusRequest(130, (byte)(step switch
                {
                    0 => 5,
                    1 => 6,
                    2 => 7,
                    _ => 10
                }), ServiceBridge, null, sequence),
            GuidedDiagnosticKind.Imu =>
                CreateWrappedMessageBusRequest(128, 4, ServiceBridge, null, sequence),
            GuidedDiagnosticKind.GnssAgc =>
                CreateWrappedMessageBusRequest(130, PdtFirmwareRegistry.RoverAgc.TypeCommand!.Value, MainController, PdtFirmwareRegistry.RoverAgc.CommandText, sequence),
            _ => throw new InvalidOperationException("Команда отсутствует в подтверждённом белом списке Guided Diagnosis.")
        };
    }

    // PyMammotion query_battery_info: signed int32 -1 in both read selectors.
    // No charging limit, schedule, or write fields are supplied.
    internal static byte[] CreateBmsControlDiscoveryRequest(uint sequence, long timestampMilliseconds)
    {
        var bms = new ProtoWriter().Varint(3, ulong.MaxValue).Varint(5, ulong.MaxValue).ToArray();
        var sys = new ProtoWriter().Bytes(78, bms).ToArray();
        return CreateLubaMessage(MessageTypeEmbeddedSystem, MainController, sequence,
            3691, 10, sys, unchecked((ulong)timestampMilliseconds));
    }

    internal static byte[] CreateBmsRequest(uint sequence, long timestampMilliseconds)
    {
        var sessionId = $"bat_req_{timestampMilliseconds}";
        var pdtInfoRequest = new ProtoWriter()
            .String(1, sessionId)
            .Varint(2, 53) // PDT_MOD_BATTERY
            .ToArray();
        var pdtMessage = new ProtoWriter()
            .Bytes(1, pdtInfoRequest) // to_dev_get_pdt_info_req
            .ToArray();

        return CreateLubaMessage(MessageTypePdt, ServiceBridge, sequence, 19, 19, pdtMessage,
            unchecked((ulong)timestampMilliseconds));
    }

    private static byte[] CreateWrappedMessageBusRequest(int command, byte subCommand, int receiver,
        string? text, uint sequence)
    {
        byte[]? data = text is null ? null : Encoding.UTF8.GetBytes(text + "\0");
        return CreateWrappedMessageBusBinaryRequest(command, subCommand, receiver, data, sequence);
    }

    private static byte[] CreateWrappedMessageBusBinaryRequest(int command, byte subCommand, int receiver,
        byte[]? data, uint sequence)
    {
        var packet = new ProtoWriter()
            .Varint(1, (ulong)command)
            .Varint(2, subCommand)
            .Varint(3, (ulong)receiver)
            .Varint(4, MobileApp);
        if (data is not null)
        {
            packet.Varint(5, (ulong)data.Length)
                .String(6, Convert.ToBase64String(data));
        }

        var mctlSys = new ProtoWriter()
            .Bytes(57, packet.ToArray()) // to_dev_msgbus
            .ToArray();

        return CreateLubaMessage(MessageTypeEmbeddedSystem, ServiceBridge, sequence, 3691, 10, mctlSys, 1);
    }

    public static byte[] CreateLogDownloadRequest(string receiverUrl, uint sequence)
    {
        if (!Uri.TryCreate(receiverUrl, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttp || !uri.AbsolutePath.EndsWith("/upload/", StringComparison.Ordinal))
            throw new ArgumentException("Ожидался локальный HTTP-адрес вида http://IP:PORT/upload/", nameof(receiverUrl));

        var urlBytes = Encoding.UTF8.GetBytes(receiverUrl + "\0");
        var base64 = Convert.ToBase64String(urlBytes);
        var packet = new ProtoWriter()
            .Varint(1, 131)
            .Varint(2, 2)
            .Varint(3, SocEmbeddedSystem)
            .Varint(4, MobileApp)
            .Varint(5, (ulong)urlBytes.Length)
            .String(6, base64)
            .ToArray();

        var mctlSys = new ProtoWriter().Bytes(57, packet).ToArray();
        return CreateLubaMessage(MessageTypeEmbeddedSystem, 13, sequence, 10, mctlSys);
    }

    private static byte[] CreateLubaMessage(int messageType, int receiver, uint sequence,
        int subMessageField, ReadOnlySpan<byte> subMessage)
        => CreateLubaMessage(messageType, receiver, sequence, 3691, subMessageField, subMessage, 1);

    private static byte[] CreateLubaMessage(int messageType, int receiver, uint sequence, int subtype,
        int subMessageField, ReadOnlySpan<byte> subMessage, ulong timestamp)
    {
        return new ProtoWriter()
            .Varint(1, (ulong)messageType)
            .Varint(2, MobileApp)
            .Varint(3, (ulong)receiver)
            .Varint(4, 1)
            .Varint(5, sequence)
            .Varint(6, 1)
            .Varint(7, (ulong)subtype)
            .Bytes(subMessageField, subMessage)
            .Varint(15, timestamp)
            .ToArray();
    }
}
