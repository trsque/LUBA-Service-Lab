using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;
using LubaLinkInspector.Models;

namespace LubaLinkInspector.Protocol;

public sealed record ProtocolDecodeResult(string Summary, string? Text, RobotSnapshot? Snapshot,
    BmsSnapshot? Bms = null, StationTemperatureSnapshot? StationTemperature = null,
    NodeTelemetrySnapshot? Telemetry = null, MessageBusSnapshot? MessageBus = null,
    RobotErrorHistorySnapshot? ErrorHistory = null,
    RobotErrorHistorySnapshot? ActiveErrors = null,
    AgcSnapshot? Agc = null,
    PdtInfoSnapshot? PdtInfo = null,
    RobotNotification? Notification = null,
    IReadOnlyList<RobotNotification>? Notifications = null,
    RobotWifiScanResult? WifiScan = null,
    RobotWifiConnectResult? WifiConnection = null,
    RobotTaskControlAck? TaskControlAck = null,
    bool ErrorHistoryAck = false,
    RobotWifiNetworkInfo? WifiNetworkInfo = null);

public static class ProtocolDecoder
{
    public static ProtocolDecodeResult Decode(ReadOnlySpan<byte> payload)
    {
        if (MessageBusCodec.TryParse(payload, out var packet) && packet is not null)
        {
            var loraNumber = packet.Command == 38 && packet.SubCommand == 27
                ? DecodeMammotionKitLoraRegister(packet.Data)
                : null;
            var text = loraNumber is null ? PrintableText(packet.Data) : $"LoRa {loraNumber}";
            var snapshot = loraNumber is null ? null : new RobotSnapshot(LoraNumber: loraNumber, LoraSource: "Mammotion Kit · MessageBus 38/27");
            return new ProtocolDecodeResult(packet.Summary, text, snapshot,
                MessageBus: new MessageBusSnapshot(packet.Command, packet.SubCommand,
                    packet.Sender, packet.Receiver, text));
        }

        var fields = ProtoReader.ReadFields(payload);
        var type = ProtoReader.Find(fields, 1);
        var sender = ProtoReader.Find(fields, 2);
        if (type is null || sender is null || type.Value.WireType != 0)
            return new ProtocolDecodeResult($"Неизвестный пакет, {payload.Length} байт", PrintableText(payload), null);

        var receiver = ProtoReader.Find(fields, 3)?.Varint;
        var summary = $"LubaMsg type={type.Value.Varint}, {sender.Value.Varint}→{receiver?.ToString() ?? "?"}";

        // ESP DevNet: the device scans its own Wi-Fi environment. Never substitute PC scan.
        if (type.Value.Varint == 248 && ProtoReader.Find(fields, 8)?.Bytes is { } networkBytes)
        {
            var network = ProtoReader.ReadFields(networkBytes);
            // Association information: different from scan results (a scan alone does not
            // establish which access point the mower is currently using).
            if (ProtoReader.Find(network, 18)?.Bytes is { } wifiNetworkInfoBytes)
            {
                var info = ProtoReader.ReadFields(wifiNetworkInfoBytes);
                var ssid = ProtoReader.Find(info, 2)?.Utf8?.Trim('\0', ' ', '\r', '\n') ?? string.Empty;
                var requestId = Int(info, 1) ?? 0;
                return new ProtocolDecodeResult(summary + " — Wi-Fi network info",
                    $"current SSID={(ssid.Length == 0 ? "NO DATA" : ssid)}; request id={requestId}", null,
                    WifiNetworkInfo: new RobotWifiNetworkInfo(requestId, ssid, Int(info, 4) ?? 0));
            }
            if (ProtoReader.Find(network, 35)?.Bytes is { } scanBytes)
            {
                var response = ProtoReader.ReadFields(scanBytes);
                var requestId = Int(response, 1) ?? 0;
                var networks = response.Where(x => x.Number == 2 && x.Bytes is not null)
                    .Select(item => ProtoReader.ReadFields(item.Bytes!))
                    .Select(item => new RobotWifiNetwork(
                        ProtoReader.Find(item, 3)?.Utf8 ?? string.Empty,
                        Int(item, 4) ?? 0, Int(item, 2) ?? 0, (Int(item, 1) ?? 0) != 0))
                    .Where(item => !string.IsNullOrWhiteSpace(item.Ssid))
                    .GroupBy(item => item.Ssid, StringComparer.Ordinal)
                    .Select(group => group.OrderByDescending(n => n.Rssi).First())
                    .OrderByDescending(n => n.Rssi)
                    .ToArray();
                return new ProtocolDecodeResult(summary + $" — Wi-Fi scan {networks.Length} сетей",
                    $"robot scan bizid={requestId}, networks={networks.Length}", null,
                    WifiScan: new RobotWifiScanResult(requestId, networks));
            }
            if (ProtoReader.Find(network, 33)?.Bytes is { } connectionBytes)
            {
                var response = ProtoReader.ReadFields(connectionBytes);
                var requestId = Int(response, 1) ?? 0;
                var result = Int(response, 2) ?? -1;
                var decoded = new RobotWifiConnectResult(requestId, result);
                return new ProtocolDecodeResult(summary + " — Wi-Fi connect response",
                    $"{decoded.Description}; bizid={requestId}", null, WifiConnection: decoded);
            }
        }

        var pdtBytes = ProtoReader.Find(fields, 19)?.Bytes;
        if (pdtBytes is not null)
        {
            // Decode the known BMS envelope first. AGC replies on some Mini/firmware
            // variants do not echo outer type 181, so the previous outer-type guard
            // discarded valid data. BMS is still excluded explicitly before the
            // session/dataMsg based AGC decoder runs.
            if (type.Value.Varint == 252)
            {
                var bms = DecodePdtBms(pdtBytes);
                if (bms is not null)
                    return new ProtocolDecodeResult(summary + " — подробный ответ BMS", Describe(bms), null, bms);
                var pdtInfo = DecodePdtInfoProbe(pdtBytes);
                if (pdtInfo is not null)
                {
                    var numeric = ParsePdtInfoNumericValues(pdtInfo.Values);
                    var telemetry = numeric.Count == 0 || pdtInfo.PdtType is null
                        ? null
                        : new NodeTelemetrySnapshot($"pdt_info_{pdtInfo.PdtType}", numeric);
                    return new ProtocolDecodeResult(summary + $" — PDT_INFO {pdtInfo.PdtType?.ToString() ?? "?"}",
                        pdtInfo.RawText, null, Telemetry: telemetry, PdtInfo: pdtInfo);
                }
                return new ProtocolDecodeResult(summary + " — ответ PDT", PrintableText(pdtBytes), null);
            }
            var agc = DecodePdtAgc(pdtBytes);
            if (agc is not null)
                return new ProtocolDecodeResult(summary + " — ответ GNSS AGC", agc.RawText, null,
                    Agc: agc);
        }

        var navigationBytes = ProtoReader.Find(fields, 11)?.Bytes;
        if (navigationBytes is not null)
        {
            var navigation = ProtoReader.ReadFields(navigationBytes);
            if (ProtoReader.Find(navigation, 57)?.Bytes is { } ctrlAckBytes)
            {
                var ctrlAckFields = ProtoReader.ReadFields(ctrlAckBytes);
                var ack = new RobotTaskControlAck(
                    Int(ctrlAckFields, 1) ?? 0, Int(ctrlAckFields, 2) ?? 0,
                    Int(ctrlAckFields, 3) ?? -1, Int(ctrlAckFields, 4));
                // Raw field 57 alone is NOT proof of a TaskCtrl ACK.
                // Capture evidence showed nonsensical type/action on other navigation RX.
                if (ack is { Type: 1, Action: 4 or 5 } &&
                    ack.ResultCode is >= 0 and <= 255)
                    return new ProtocolDecodeResult(summary + " — TaskCtrl ACK",
                        $"type={ack.Type}; action={ack.Action}; result RAW={ack.ResultCode}; navState={ack.NavState}",
                        null, TaskControlAck: ack);
            }
            var borderBytes = ProtoReader.Find(navigation, 28)?.Bytes;
            if (borderBytes is not null)
            {
                var state = Int(ProtoReader.ReadFields(borderBytes), 1);
                var notification = new RobotNotification(DateTimeOffset.Now, "NAV_TOAPP_BSTATE",
                    "Состояние границы", state is null ? "Робот передал новое состояние границы" : $"Код состояния: {state}",
                    State: state);
                return new ProtocolDecodeResult(summary + " — событие навигации", notification.Message, null,
                    Notification: notification);
            }
        }

        var sysBytes = ProtoReader.Find(fields, 10)?.Bytes;
        if (sysBytes is null)
            return new ProtocolDecodeResult(summary, null, null);

        var sys = ProtoReader.ReadFields(sysBytes);
        var robotNotifications = DecodeRobotNotifications(sys);
        // Confirmed HM442 response: 244, sender MCU(1), receiver mobile(7),
        // MctlSys field 78. Keep independent of regular/PDT BMS telemetry.
        if (type.Value.Varint == 244 && sender.Value.Varint == 1 && receiver == 7 &&
            ProtoReader.Find(sys, 78)?.Bytes is { } controlBytes)
        {
            var control = ProtoReader.ReadFields(controlBytes);
            var names = new[] { "bat_cycle_times", "bat_health_state", "smart_charge_switch",
                "charge_soc_threshold", "peak_valley_charge_switch",
                "valley_charge_start_time", "valley_charge_end_time" };
            var values = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            for (var index = 0; index < names.Length; index++)
            {
                var value = Int(control, index + 1);
                // Missing, read sentinels and unsupported values are not measurements.
                if (value is >= 0 and not 65535) values[names[index]] = value.Value;
            }
            if (values.Count > 0)
                return new ProtocolDecodeResult(summary + " — BMS Control 244/78",
                    string.Join(" · ", values.Select(v => $"{v.Key}={v.Value} RAW")), null,
                    Telemetry: new NodeTelemetrySnapshot("bms_control_78", values),
                    Notifications: robotNotifications);
        }
        var loraResponseBytes = ProtoReader.Find(sys, 34)?.Bytes;
        if (loraResponseBytes is not null)
        {
            // LoraCfgRsp: result=1, op=2, cfg=3, facCfg=4.
            var response = ProtoReader.ReadFields(loraResponseBytes);
            var result = Int(response, 1);
            var operation = Int(response, 2);
            var number = ProtoReader.Find(response, 3)?.Utf8?.Trim('\0', ' ', '\r', '\n');
            if (string.IsNullOrWhiteSpace(number)) number = FindLoraNumber(loraResponseBytes);
            var snapshot = string.IsNullOrWhiteSpace(number) ? null : new RobotSnapshot(LoraNumber: number, LoraSource: "MamoSuite · MctlSys 33/34");
            return new ProtocolDecodeResult(summary + " — ответ LoRa",
                $"result={result?.ToString() ?? "?"}; op={operation?.ToString() ?? "?"}; LoRa={number ?? "не получен"}",
                snapshot, Notifications: robotNotifications);
        }
        var errorHistoryBytes = ProtoReader.Find(sys, 27)?.Bytes;
        if (errorHistoryBytes is not null)
        {
            var history = DecodeErrorHistory(errorHistoryBytes);
            // The device sends multiple systemUpdateBuf kinds. Type 1 is NOT an error ring.
            if (history.FormatVersion != 2)
                return new ProtocolDecodeResult(summary + " — системный буфер (не история ошибок)",
                    $"Raw systemUpdateBuf type={(history.RawValues.Count > 0 ? history.RawValues[0].ToString() : "?")}, values={history.RawValues.Count}",
                    null, Notifications: robotNotifications);
            var text = history.Entries.Count == 0
                ? $"История получена, но записи не распознаны. Значений: {history.RawValues.Count}."
                : $"Получено записей: {history.Entries.Count}" +
                  (history.DeclaredCount is null ? string.Empty : $" (буфер робота: {history.DeclaredCount} знач.)");
            return new ProtocolDecodeResult(summary + " — история ошибок", text, null,
                ErrorHistory: history, Notifications: robotNotifications);
        }

        // SysCommCmd (rw=1, id=5, context=2) can be a command ACK only.
        // Do not treat it as the memory error ring (systemUpdateBuf type 2).
        if (ProtoReader.Find(sys, 12)?.Bytes is { } errorRequestAck)
        {
            var cmd = ProtoReader.ReadFields(errorRequestAck);
            if (Int(cmd, 1) == 1 && Int(cmd, 2) == 5 && Int(cmd, 3) == 2)
                return new ProtocolDecodeResult(summary + " — get_errorcode ACK",
                    "Команда чтения истории принята; сами записи истории ещё не получены.",
                    null, ErrorHistoryAck: true);
        }

        var reportBytes = ProtoReader.Find(sys, 39)?.Bytes;
        if (reportBytes is not null)
        {
            var report = DecodeReport(reportBytes);
            var reportNotifications = robotNotifications.ToList();
            var selfCheckNotification = DecodeSelfCheckNotification(report.Snapshot.SelfCheckStatus);
            if (selfCheckNotification is not null) reportNotifications.Add(selfCheckNotification);
            return new ProtocolDecodeResult(summary +
                (report.ErrorHistory is null ? " — состояние робота" : " — состояние и история ошибок"),
                Describe(report.Snapshot), report.Snapshot, ErrorHistory: report.ErrorHistory,
                ActiveErrors: report.ActiveErrors, Notifications: reportNotifications);
        }

        var messageBusBytes = ProtoReader.Find(sys, 58)?.Bytes;
        if (messageBusBytes is not null)
        {
            var decoded = DecodeEmbeddedMessageBus(messageBusBytes);
            return new ProtocolDecodeResult(summary + " — ответ MessageBus", decoded.Text, decoded.Snapshot,
                decoded.Bms, decoded.StationTemperature, decoded.Telemetry, decoded.MessageBus,
                Notifications: robotNotifications);
        }

        var qcToolsBytes = ProtoReader.Find(sys, 37)?.Bytes;
        if (qcToolsBytes is not null)
        {
            var qcTools = ProtoReader.ReadFields(qcToolsBytes);
            var testType = Int(qcTools, 1);
            var result = Int(qcTools, 3);
            var details = ProtoReader.Find(qcTools, 4)?.Utf8 ?? string.Empty;
            if (testType == 3) // QC_APP_TEST_CHARGESTATION_TEMP
            {
                var station = new StationTemperatureSnapshot(result, details);
                return new ProtocolDecodeResult(summary + " — температура зарядной станции",
                    station.DisplayText, null, null, station, Notifications: robotNotifications);
            }

            return new ProtocolDecodeResult(summary + $" — QC-отчёт {testType?.ToString() ?? "?"}",
                details, null, Notifications: robotNotifications);
        }

        return robotNotifications.Count == 0
            ? new ProtocolDecodeResult(summary, null, null)
            : new ProtocolDecodeResult(summary + " — уведомление робота",
                string.Join(" · ", robotNotifications.Select(item => item.Message)), null,
                Notifications: robotNotifications);
    }

    private static IReadOnlyList<RobotNotification> DecodeRobotNotifications(IReadOnlyList<ProtoField> sys)
    {
        var result = new List<RobotNotification>();
        var workStateBytes = ProtoReader.Find(sys, 2)?.Bytes;
        if (workStateBytes is not null)
        {
            var workState = ProtoReader.ReadFields(workStateBytes);
            var state = Int(workState, 1);
            var chargeState = Int(workState, 2);
            var (title, message) = state switch
            {
                0 => ("Робот не активирован", "Робот передал состояние отсутствия активации"),
                1 => ("Робот онлайн", "Робот подключён к сервисам"),
                2 => ("Робот офлайн", "Робот передал состояние офлайн"),
                8 => ("Робот отключён", "Работа робота отключена; причина уточняется по self-check и кодам ошибок"),
                10 => ("Инициализация", "Робот выполняет инициализацию"),
                11 => ("Робот готов", "Робот перешёл в состояние готовности"),
                12 => ("Робот не подключён", "Робот передал состояние отсутствия подключения"),
                13 => ("Работа начата", "Робот выполняет задачу"),
                14 => ("Возврат", "Робот возвращается на зарядную станцию"),
                15 => ("Зарядка", "Робот находится на зарядной станции"),
                16 => ("Обновление", "Робот обновляет прошивку"),
                17 => ("Робот заблокирован", "Устройство передало состояние блокировки"),
                19 => ("Работа приостановлена", "Робот поставил выполняемую задачу на паузу"),
                20 => ("Ручное кошение", "Робот перешёл в режим ручного кошения"),
                22 => ("Обновление завершено", "Обновление прошивки успешно завершено"),
                23 => ("Ошибка обновления", "Обновление прошивки завершилось ошибкой"),
                31 or 32 or 34 or 35 or 36 or 38 or 43 or 44 =>
                    ("Построение маршрута", "Робот выполняет планирование или редактирование маршрута"),
                37 => ("Ошибка позиционирования", "Робот передал исключение позиционирования"),
                39 => ("Возврат приостановлен", "Робот приостановил возврат на зарядную станцию"),
                45 => ("Исследование территории", "Робот выполняет автономное исследование"),
                46 => ("Исследование приостановлено", "Робот приостановил автономное исследование"),
                47 => ("Возврат после исследования", "Робот возвращается на зарядную станцию"),
                50 => ("Обновление станции", "Робот сбрасывает состояние зарядной станции"),
                _ => ("Состояние робота", state is null ? "Получено новое состояние" : $"Код состояния: {state}")
            };
            if (chargeState is not null) message += $" · заряд: код {chargeState}";
            result.Add(new RobotNotification(DateTimeOffset.Now, "SYS_TOAPP_WORK_STATE", title, message,
                State: state));
        }

        var errorBytes = ProtoReader.Find(sys, 7)?.Bytes;
        if (errorBytes is not null)
        {
            var code = Int(ProtoReader.ReadFields(errorBytes), 1);
            var definition = code is null ? null : ErrorCatalog.Lookup(Math.Abs(code.Value));
            var title = code == 0 ? "Ошибки сброшены"
                : definition?.Name ?? $"Ошибка робота {Math.Abs(code ?? 0)}";
            var message = code == 0 ? "Робот подтвердил отсутствие текущего кода ошибки"
                : definition is null ? $"Код: {code?.ToString() ?? "—"}"
                : $"{definition.Recommendation} · код {Math.Abs(code!.Value)}";
            result.Add(new RobotNotification(DateTimeOffset.Now, "SYS_TOAPP_ERR_CODE", title, message, code));
        }

        var mowBytes = ProtoReader.Find(sys, 11)?.Bytes;
        if (mowBytes is not null)
            result.Add(new RobotNotification(DateTimeOffset.Now, "SYS_TOAPP_MOW_INFO", "Событие кошения",
                PrintableText(mowBytes) ?? "Робот передал обновление задания"));

        var planBytes = ProtoReader.Find(sys, 18)?.Bytes;
        if (planBytes is not null)
        {
            var status = Int(ProtoReader.ReadFields(planBytes), 1);
            result.Add(new RobotNotification(DateTimeOffset.Now, "SYS_TOAPP_PLAN_STATUS", "Состояние задания",
                status is null ? "Робот передал обновление плана" : $"Код плана: {status}", State: status));
        }
        return result;
    }

    private static RobotNotification? DecodeSelfCheckNotification(int? state)
    {
        if (state is null) return null;
        var (title, message) = state switch
        {
            10 => ("Отклонение снято", "Робот больше не передаёт активное self-check отклонение"),
            11 => ("Аварийный STOP", "Активировано состояние аварийной остановки"),
            12 => ("Нажата кнопка STOP", "Робот подтвердил нажатие физической кнопки STOP"),
            13 => ("Ключ безопасности", "Ключ безопасности не установлен"),
            14 => ("Робот поднят", "Робот находится в подвешенном состоянии"),
            15 => ("Наклон робота", "Обнаружен недопустимый наклон"),
            16 => ("Робот перевёрнут", "Робот опрокинут"),
            17 => ("Защитная рамка", "Защитная рамка не установлена"),
            20 => ("Дождь", "Кошение отключено из-за дождя"),
            21 => ("Низкий заряд", "Робот передал предупреждение о низком заряде"),
            23 => ("Нерабочее время", "Текущее время находится вне разрешённого периода работы"),
            24 => ("RTK-станция перемещена", "Робот обнаружил перемещение RTK-станции"),
            25 => ("Вне рабочей зоны", "Робот находится за пределами области задания"),
            26 => ("Ошибка колёсного мотора", "Робот передал неисправность привода колеса"),
            27 => ("Ошибка режущего мотора", "Робот передал неисправность режущего диска"),
            29 => ("Станция перемещена", "Робот обнаружил перемещение зарядной станции"),
            30 => ("Рабочая зона не найдена", "Робот не нашёл область задания"),
            31 => ("Ночной режим выключен", "Ночная задача недоступна без Nighttime Task"),
            32 => ("Недостаточно света", "Освещённость недостаточна для ночной работы"),
            33 => ("Слабое позиционирование", "Недостаточно света и плохой сигнал RTK"),
            40 => ("RTK не готова", "Базовая RTK-станция ещё не готова"),
            41 => ("Слабый сигнал спутников", "Робот передал предупреждение о спутниковом сигнале"),
            42 => ("Ошибка позиционирования", "Робот передал отказ системы позиционирования"),
            _ => ("Отклонение робота", $"Self-check код: {state}")
        };
        return new RobotNotification(DateTimeOffset.Now, "SYS_REPORT_SELF_CHECK_STATUS", title, message,
            Code: state, State: state);
    }

    private static RobotErrorHistorySnapshot DecodeErrorHistory(byte[] historyBytes)
    {
        var raw = ReadErrorHistoryValues(historyBytes);
        var occurrences = new Dictionary<(int Code, long Timestamp), RobotErrorOccurrence>();

        // MamoSuite / Mammotion systemUpdateBuf type 2 is the persistent error ring:
        // [0]=2 (SYSTEM_ERR_CODE_ID), [1]=buffer length, [2]=cumulative event counter,
        // then repeated [error code, Unix timestamp seconds] pairs.
        // Parse this authoritative layout first so header/counter values can never be
        // mistaken for errors.  Repeated equal codes at different timestamps are kept.
        if (raw.Length >= 3 && raw[0] == 2)
        {
            for (var index = 3; index + 1 < raw.Length; index += 2)
            {
                var signedCode = NormalizeSignedErrorCode(raw[index]);
                var rawTimestamp = raw[index + 1];
                if (signedCode is null || (signedCode.Value == 0 && rawTimestamp == 0)) continue;
                var code = Math.Abs(signedCode.Value);
                var timestamp = NormalizeErrorTimestamp(rawTimestamp);
                var definition = ErrorCatalog.Lookup(code);
                var key = (code, rawTimestamp == 0 ? -(index + 1L) : rawTimestamp);
                occurrences.TryAdd(key, new RobotErrorOccurrence(timestamp, code,
                    definition.Name, definition.Recommendation, definition.Node,
                    timestamp is null ? "Robot memory · timestamp format not recognized" : "Robot memory",
                    timestamp is null ? null : rawTimestamp));
            }

            var exactEntries = occurrences.Values
                .OrderByDescending(item => item.Time ?? DateTimeOffset.MinValue)
                .ThenBy(item => item.Code)
                .ToArray();
            var bufferLength = raw[1] is >= 0 and <= 100_000 ? (int)raw[1] : (int?)null;
            var totalEventCounter = raw[2] is >= 0 and <= int.MaxValue ? (int)raw[2] : (int?)null;
            // The counter is cumulative and can exceed the rolling buffer size, so it must
            // never be used as the expected number of rows. Zero is, however, an explicit
            // confirmation that the robot has no stored events.
            int? declaredCount = totalEventCounter == 0 ? 0 : null;
            return new RobotErrorHistorySnapshot(exactEntries, declaredCount, 2, raw,
                TotalEventCounter: totalEventCounter, BufferLength: bufferLength);
        }

        // Other systemUpdateBuf types (including type 1) are NOT error memory.
        // Never infer codes from arbitrary numbers in an unrelated buffer.
        if (raw.Length == 0 || raw[0] != 2)
            return new RobotErrorHistorySnapshot([], null, null, raw);

        // Compatibility fallback for firmware generations with pair/triplet/nested layouts.
        // Locate plausible error codes next to plausible timestamps and preserve unknown-time
        // records instead of silently dropping future layouts.
        for (var codeIndex = 0; codeIndex < raw.Length; codeIndex++)
        {
            var signedCode = NormalizeSignedErrorCode(raw[codeIndex]);
            if (signedCode is null) continue;
            var code = Math.Abs(signedCode.Value);
            if (code <= 10 || code > 99_999_999) continue;

            DateTimeOffset? timestamp = null;
            long rawTimestamp = 0;
            foreach (var offset in new[] { 1, -1, 2, -2, 3, -3 })
            {
                var timeIndex = codeIndex + offset;
                if (timeIndex < 0 || timeIndex >= raw.Length) continue;
                var candidate = NormalizeErrorTimestamp(raw[timeIndex]);
                if (candidate is null) continue;
                timestamp = candidate;
                rawTimestamp = raw[timeIndex];
                break;
            }

            // Unknown layouts can contain codes without a valid timestamp. Keep those
            // records as explicit "Unknown error" entries (except the first two values,
            // which are the format/count header in known layouts) instead of silently
            // discarding data the service application may still expose.
            if (timestamp is null && codeIndex < 2) continue;
            var definition = ErrorCatalog.Lookup(code);
            var key = (code, timestamp is null ? -(codeIndex + 1L) : rawTimestamp);
            occurrences.TryAdd(key, new RobotErrorOccurrence(timestamp, code,
                definition.Name, definition.Recommendation, definition.Node,
                timestamp is null ? "Robot memory · timestamp format not recognized" : "Robot memory",
                timestamp is null ? null : rawTimestamp));
        }

        var entries = occurrences.Values
            .OrderByDescending(item => item.Time ?? DateTimeOffset.MinValue)
            .ThenBy(item => item.Code)
            .ToArray();
        int? formatVersion = raw.Length > 0 && raw[0] is >= 0 and <= 10 ? (int)raw[0] : null;
        int? fallbackDeclaredCount = raw.Length > 1 && raw[1] is >= 0 and <= 100_000 ? (int)raw[1] : null;
        return new RobotErrorHistorySnapshot(entries, fallbackDeclaredCount, formatVersion, raw);
    }

    private static long[] ReadErrorHistoryValues(byte[] historyBytes)
    {
        var values = new List<long>();
        CollectHistoryValues(historyBytes, values, 0);
        return values.ToArray();
    }

    private static void CollectHistoryValues(byte[] bytes, ICollection<long> values, int depth)
    {
        if (depth > 7 || bytes.Length == 0) return;
        var fields = ProtoReader.ReadFields(bytes);
        foreach (var field in fields)
        {
            if (field.WireType == 0)
            {
                values.Add(unchecked((long)field.Varint));
                continue;
            }

            if (field.WireType != 2 || field.Bytes is not { Length: > 0 }) continue;
            // repeated int64 update_buf_data is normally a packed field #1. Parse it once.
            // Only non-#1 length-delimited fields are treated as possible nested messages.
            if (field.Number == 1)
            {
                var offset = 0;
                while (TryReadPackedVarint(field.Bytes, ref offset, out var value))
                    values.Add(unchecked((long)value));
                continue;
            }
            var nested = ProtoReader.ReadFields(field.Bytes);
            if (nested.Count > 0 && nested.All(item => item.Number is > 0 and < 128))
                CollectHistoryValues(field.Bytes, values, depth + 1);
        }
    }

    private static bool TryReadPackedVarint(ReadOnlySpan<byte> data, ref int offset, out ulong value)
    {
        value = 0;
        for (var shift = 0; shift < 64 && offset < data.Length; shift += 7)
        {
            var current = data[offset++];
            value |= (ulong)(current & 0x7F) << shift;
            if ((current & 0x80) == 0) return true;
        }
        return false;
    }

    private static DateTimeOffset? NormalizeErrorTimestamp(long rawTimestamp)
    {
        // Known robot generations have returned seconds, milliseconds and
        // microseconds. Normalize all of them, but never discard the error if
        // its time is from an unknown future format.
        foreach (var divisor in new long[] { 1, 1_000, 1_000_000, 1_000_000_000 })
        {
            var seconds = rawTimestamp / divisor;
            if (seconds is < 946_684_800 or > 4_102_444_800) continue;
            try
            {
                return divisor == 1
                    ? DateTimeOffset.FromUnixTimeSeconds(rawTimestamp)
                    : DateTimeOffset.FromUnixTimeMilliseconds(rawTimestamp / (divisor / 1_000));
            }
            catch (ArgumentOutOfRangeException)
            {
                return DateTimeOffset.FromUnixTimeSeconds(seconds);
            }
        }
        return null;
    }

    private static int? NormalizeSignedErrorCode(long rawCode)
    {
        long signed = rawCode;
        if (rawCode > int.MaxValue && rawCode <= uint.MaxValue)
            signed = unchecked((int)(uint)rawCode);
        if (signed is 0 or < -99_999_999 or > 99_999_999 || signed == int.MinValue)
            return null;
        return checked((int)signed);
    }

    private sealed record ReportDecodeResult(RobotSnapshot Snapshot, RobotErrorHistorySnapshot? ErrorHistory,
        RobotErrorHistorySnapshot? ActiveErrors);

    private static ReportDecodeResult DecodeReport(byte[] reportBytes)
    {
        var report = ProtoReader.ReadFields(reportBytes);
        var reportLoraNumber = FindLoraNumber(reportBytes);
        var snapshot = new RobotSnapshot(LoraNumber: reportLoraNumber,
            LoraSource: reportLoraNumber is null ? null : "Robot state report");

        var devBytes = ProtoReader.Find(report, 2)?.Bytes;
        if (devBytes is not null)
        {
            var dev = ProtoReader.ReadFields(devBytes);
            snapshot = snapshot with
            {
                SystemStatus = Int(dev, 1),
                ChargeState = Int(dev, 2),
                BatteryPercent = Int(dev, 3),
                SensorStatus = Int(dev, 4),
                // MamoSuite DeviceAbnormalBanner reads rpt_dev_status.selfCheckStatus (field 12).
                // 11/12 are the immediate emergency-stop/physical STOP states.
                SelfCheckStatus = Int(dev, 12),
                VslamStatus = Int(dev, 7)
            };
        }

        var rtkBytes = ProtoReader.Find(report, 3)?.Bytes;
        if (rtkBytes is not null)
        {
            var rtk = ProtoReader.ReadFields(rtkBytes);
            var latitudeStd = Int(rtk, 5);
            var distributionStatus = Long(rtk, 8);
            var coViewStars = Int(rtk, 10);
            snapshot = snapshot with
            {
                RtkStatus = Int(rtk, 1),
                PositionLevel = Int(rtk, 2),
                GpsStars = Int(rtk, 3),
                L2Stars = Int(rtk, 7),
                GnssR = Int(rtk, 3),
                GnssBl1 = distributionStatus is null ? null : (int)((distributionStatus.Value >> 16) & 0xff),
                GnssBl2 = distributionStatus is null ? null : (int)((distributionStatus.Value >> 24) & 0xff),
                // MamoSuite 2.8.1 reads CL1/CL2 from the packed coViewStars field.
                // latStd is a positioning deviation and must never be presented as satellites.
                GnssCl1 = coViewStars is null ? null : coViewStars.Value & 0xff,
                GnssCl2 = coViewStars is null ? null : (coViewStars.Value >> 8) & 0xff,
                // rpt_rtk.disStatus is the packed source used by MamoSuite Connect Checking.
                // BL1/BL2 are the robot receiver bands; CL1/CL2 above are the base antenna.
                RtkRobotSignal = distributionStatus is null ? null : (int)((distributionStatus.Value >> 32) & 0xff),
                RtkBaseSignal = distributionStatus is null ? null : (int)((distributionStatus.Value >> 40) & 0xff),
                RtkConnectionStatus = distributionStatus is null ? null : (int)((distributionStatus.Value >> 48) & 0xff),
                RtkMode = distributionStatus is null ? null : (int)((distributionStatus.Value >> 56) & 0xff),
                RtkAge = Int(rtk, 4),
                RtkLatitudeStdRaw = latitudeStd,
                RtkLongitudeStdRaw = Int(rtk, 6),
                RtkDistributionStatus = distributionStatus,
                RtkTop4TotalMean = Int(rtk, 9),
                RtkCoViewStars = coViewStars,
                // Current Mammotion rpt_rtk schema continues with reset, lora_info,
                // mqtt_rtk_info, score_info and rtcm_ready in fields 11..15.
                RtkReset = Int(rtk, 11),
                RtkLoraInfo = ProtoCompactSummary(ProtoReader.Find(rtk, 12)?.Bytes),
                RtkMqttInfo = ProtoCompactSummary(ProtoReader.Find(rtk, 13)?.Bytes),
                RtkScoreInfo = ProtoCompactSummary(ProtoReader.Find(rtk, 14)?.Bytes),
                RtkRtcmReady = Int(rtk, 15)
            };
        }

        // LOCATION and VIO are independent report categories. Earlier builds subscribed
        // to both but ignored their payload fields, leaving VIO/INS permanently empty.
        var vioBytes = ProtoReader.Find(report, 9)?.Bytes;
        IReadOnlyList<ProtoField> vio = vioBytes is null
            ? Array.Empty<ProtoField>() : ProtoReader.ReadFields(vioBytes);
        snapshot = snapshot with
        {
            VioStatus = Int(vio, 4),
            InsStatus = snapshot.VslamStatus,
            VioX = Double(vio, 1),
            VioY = Double(vio, 2),
            VioHeading = Double(vio, 3),
            VioBrightness = Int(vio, 5),
            VioDetectedFeatures = Int(vio, 6),
            VioTrackedFeatures = Int(vio, 7)
        };

        if (devBytes is not null)
        {
            var dev = ProtoReader.ReadFields(devBytes);
            var survivalBytes = ProtoReader.Find(dev, 9)?.Bytes;
            snapshot = snapshot with
            {
                VioSurvivalDistance = survivalBytes is null ? null : Double(ProtoReader.ReadFields(survivalBytes), 1)
            };
        }

        // MamoSuite reads radio state from report_info_data.connect (field 1), not
        // rpt_dev_status.mnetInfo (field 8).  The latter contains modem identity/configuration
        // and was the reason Wi-Fi/4G stayed permanently grey in earlier builds.
        var connectBytes = ProtoReader.Find(report, 1)?.Bytes;
        if (connectBytes is not null)
        {
            var connect = ProtoReader.ReadFields(connectBytes);
            var wifiRssi = NormalizeRssi(Int(connect, 3));
            var cellularRssi = NormalizeRssi(Int(connect, 5));
            var wifiStatus = Int(connect, 12);   // wifiConStatus
            var cellularStatus = Int(connect, 6); // mnetInet
            snapshot = snapshot with
            {
                WifiConnected = RadioConnected(wifiRssi, wifiStatus),
                WifiRssi = wifiRssi,
                CellularConnected = RadioConnected(cellularRssi, cellularStatus),
                CellularRssi = cellularRssi
            };
        }

        var workBytes = ProtoReader.Find(report, 5)?.Bytes;
        if (workBytes is not null)
        {
            var work = ProtoReader.ReadFields(workBytes);
            snapshot = snapshot with
            {
                WorkProgress = Int(work, 3),
                KnifeHeight = Int(work, 20)
            };
        }

        var firmwareBytes = ProtoReader.Find(report, 6)?.Bytes;
        if (firmwareBytes is not null)
        {
            var firmware = ProtoReader.ReadFields(firmwareBytes);
            var components = firmware.Where(field => field.Number == 3 && field.Bytes is not null)
                .Select(field => ProtoReader.ReadFields(field.Bytes!))
                .Select(fields => new
                {
                    Name = ProtoReader.Find(fields, 2)?.Utf8,
                    Version = ProtoReader.Find(fields, 3)?.Utf8
                }).ToArray();
            // HM442 is the confirmed LUBA 3 chassis family in VA 2.3.31.69.
            // Some genuine HM442 modules begin with LB2PL*, which MUST NOT take
            // precedence and make LUBA 3 appear as LUBA 2.
            var luba3FirmwareVerified =
                Luba3FirmwareReferenceCatalog.HasLuba3FirmwareSignature(components.Select(x => x.Name));
            var hardware = components.FirstOrDefault(component =>
                component.Name?.Contains("HM442", StringComparison.OrdinalIgnoreCase) == true)
                ?? (!luba3FirmwareVerified
                    ? components.FirstOrDefault(component =>
                        component.Name is not null && Regex.IsMatch(component.Name,
                            @"HM(?:430|431|432|434|441)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                    : null)
                ?? (!luba3FirmwareVerified
                    ? components.FirstOrDefault(component =>
                        component.Name is not null && Regex.IsMatch(component.Name,
                            @"^LB2P(?!L)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                    : null);
            var lidar = components.FirstOrDefault(component =>
                component.Name?.Contains("LdMid", StringComparison.OrdinalIgnoreCase) == true ||
                component.Name?.Contains("LiDAR", StringComparison.OrdinalIgnoreCase) == true);
            snapshot = snapshot with
            {
                Firmware = ProtoReader.Find(firmware, 2)?.Utf8,
                // Two independent LB2PL firmware families are a stronger LUBA 3
                // signature than a stale LB2P label from an earlier model cache.
                HardwareProfile = luba3FirmwareVerified ? "LB2PL" : hardware?.Name,
                FirmwareModules = components
                    .Where(component => !string.IsNullOrWhiteSpace(component.Name))
                    .Select(component => new RobotFirmwareComponent(
                        component.Name!.Trim(), component.Version?.Trim() ?? string.Empty))
                    .ToArray(),
                LidarFirmware = lidar is null ? null : $"{lidar.Name} {lidar.Version}".Trim()
            };
        }

        var maintainBytes = ProtoReader.Find(report, 7)?.Bytes;
        if (maintainBytes is not null)
        {
            var maintain = ProtoReader.ReadFields(maintainBytes);
            snapshot = snapshot with
            {
                TotalMileageMeters = Int(maintain, 1),
                TotalWorkSeconds = Int(maintain, 2),
                BatteryCycles = Int(maintain, 3)
            };
            var bladeBytes = ProtoReader.Find(maintain, 4)?.Bytes;
            if (bladeBytes is not null)
            {
                var blade = ProtoReader.ReadFields(bladeBytes);
                snapshot = snapshot with
                {
                    BladeUsedSeconds = Int(blade, 1),
                    BladeWarnSeconds = Int(blade, 2)
                };
            }
        }

        var cutterBytes = ProtoReader.Find(report, 12)?.Bytes;
        if (cutterBytes is not null)
        {
            var cutter = ProtoReader.ReadFields(cutterBytes);
            snapshot = snapshot with
            {
                CutterMode = Int(cutter, 1),
                CutterRpm = Int(cutter, 2)
            };
        }

        // Report category 7 maps to field 8 and contains the code→Unix-time dictionary
        // continuously watched by the official Mammotion Kit service.
        var errorStateBytes = ProtoReader.Find(report, 8)?.Bytes;
        var activeErrors = errorStateBytes is null ? null : DecodeReportErrorMap(errorStateBytes) ??
            new RobotErrorHistorySnapshot([], 0, null, []);
        return new ReportDecodeResult(snapshot, activeErrors?.Entries.Count > 0 ? activeErrors : null, activeErrors);
    }

    private static string? DecodeMammotionKitLoraRegister(byte[] bytes)
    {
        if (bytes.Length == 0) return null;

        // Live VS 1.30.29.26 / Mammotion Kit MessageBus 38/27:
        //   08 64 03 06 00 00 00 D6 C4
        // The first byte is the payload length (8), followed by four UInt16 LE values:
        //   0x0364=868, 0x0006=6, 0x0000=0, 0xC4D6=50390
        // => 868.6.0.50390.  Older captures use a different 9-byte register layout,
        // so retain the legacy decoder as a guarded fallback.
        ReadOnlySpan<byte> data = bytes;
        if (data.Length >= 9 && data[0] == 8)
        {
            data = data.Slice(1, 8);
            var a = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(0, 2));
            var b = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(2, 2));
            var c = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(4, 2));
            var d = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(6, 2));
            return $"{a}.{b}.{c}.{d}";
        }
        if (data.Length == 8)
        {
            var a = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(0, 2));
            var b = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(2, 2));
            var c = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(4, 2));
            var d = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(6, 2));
            if (a is >= 100 and <= 10000) return $"{a}.{b}.{c}.{d}";
        }

        ReadOnlySpan<byte> register = bytes;
        if (register.Length >= 10 && register[0] == register.Length - 1)
            register = register[1..];
        if (register.Length < 9) return null;
        var first = (register[0] << 8) | register[1];
        var second = register[5];
        var third = register[4];
        var fourth = register[2];
        return $"{first}.{second}.{third}.{fourth}";
    }

    private static string? FindLoraNumber(byte[] bytes)
    {
        var candidates = new List<string>();
        CollectLoraText(bytes, candidates, 0);
        foreach (var text in candidates)
        {
            var match = Regex.Match(text, @"(?<!\d)(?:433|868|915)\.\d+\.\d+\.\d+(?!\d)",
                RegexOptions.CultureInvariant);
            if (match.Success) return match.Value;
        }
        return null;
    }

    private static void CollectLoraText(byte[] bytes, ICollection<string> values, int depth)
    {
        if (depth > 7 || bytes.Length == 0) return;
        foreach (var field in ProtoReader.ReadFields(bytes))
        {
            if (field.WireType != 2 || field.Bytes is not { Length: > 0 } nested) continue;
            if (!string.IsNullOrWhiteSpace(field.Utf8)) values.Add(field.Utf8!);
            CollectLoraText(nested, values, depth + 1);
        }
    }

    private static RobotErrorHistorySnapshot? DecodeReportErrorMap(byte[]? bytes)
    {
        if (bytes is null || bytes.Length == 0) return null;
        var pairs = new HashSet<(int Code, long Timestamp)>();
        var raw = new List<long>();
        CollectErrorMapEntries(bytes, pairs, raw, 0);
        if (pairs.Count == 0) return null;

        var entries = pairs.Select(pair =>
        {
            var definition = ErrorCatalog.Lookup(pair.Code);
            return new RobotErrorOccurrence(DateTimeOffset.FromUnixTimeSeconds(pair.Timestamp), pair.Code,
                definition.Name, definition.Recommendation, definition.Node, "Robot system report");
        }).OrderByDescending(item => item.Time).ToArray();
        return new RobotErrorHistorySnapshot(entries, entries.Length, null, raw);
    }

    private static void CollectErrorMapEntries(byte[] bytes, ISet<(int Code, long Timestamp)> pairs,
        ICollection<long> raw, int depth)
    {
        if (depth > 5 || bytes.Length == 0) return;
        var fields = ProtoReader.ReadFields(bytes);
        var codeField = fields.FirstOrDefault(field => field.Number == 1 && field.WireType == 0);
        var timeField = fields.FirstOrDefault(field => field.Number == 2 && field.WireType == 0);
        if (codeField.Number == 1 && timeField.Number == 2)
        {
            var signedCode = unchecked((int)codeField.Varint);
            var timestamp = unchecked((long)timeField.Varint);
            if (signedCode != 0 && timestamp is >= 946_684_800 and <= 4_102_444_800)
            {
                var code = Math.Abs(signedCode);
                pairs.Add((code, timestamp));
                raw.Add(signedCode);
                raw.Add(timestamp);
            }
        }

        foreach (var field in fields.Where(field => field.WireType == 2 && field.Bytes is { Length: > 0 }))
            CollectErrorMapEntries(field.Bytes!, pairs, raw, depth + 1);
    }

    private sealed record EmbeddedMessageBusResult(string Text, NodeTelemetrySnapshot? Telemetry,
        MessageBusSnapshot MessageBus, RobotSnapshot? Snapshot = null, BmsSnapshot? Bms = null,
        StationTemperatureSnapshot? StationTemperature = null);

    private static EmbeddedMessageBusResult DecodeEmbeddedMessageBus(byte[] packetBytes)
    {
        var packet = ProtoReader.ReadFields(packetBytes);
        var type = Int(packet, 1);
        var sub = Int(packet, 2);
        var receiver = Int(packet, 3);
        var sender = Int(packet, 4);
        var base64 = ProtoReader.Find(packet, 6)?.Utf8;
        string? decoded = null;
        byte[]? rawData = null;
        if (!string.IsNullOrWhiteSpace(base64))
        {
            try
            {
                rawData = Convert.FromBase64String(base64);
                if (rawData.Length >= 4 && Encoding.ASCII.GetString(rawData, 0, 4) == "pdt ")
                    rawData = rawData[4..];
                decoded = PrintableText(rawData);
                if (sub == 43 && decoded is not null)
                {
                    var parts = decoded.Split(' ', 4, StringSplitOptions.RemoveEmptyEntries);
                    decoded = parts.Length == 0 ? decoded : parts[^1];
                }
            }
            catch (FormatException)
            {
                decoded = base64;
            }
        }

        var looksLikeTiltText = sub == 48 && (decoded?.Contains("tilt", StringComparison.OrdinalIgnoreCase) == true ||
                                                    decoded?.Contains("pitch", StringComparison.OrdinalIgnoreCase) == true ||
                                                    decoded?.Contains("roll", StringComparison.OrdinalIgnoreCase) == true);
        var isMcuDataPing = sub == 6 &&
            decoded?.StartsWith("mcu-data:", StringComparison.OrdinalIgnoreCase) == true;
        var name = sub switch
        {
            6 when isMcuDataPing => "MCU Data",
            6 => "Charging Station IR Alignment",
            9 => "Charging Information",
            10 => "RTK PDT Test",
            24 => "Колёсные моторы",
            25 => "Режущие моторы",
            40 => "Charging Current Check",
            43 => "Механизм подъёма",
            46 => "Батарея",
            47 => "Rain sensor PDT",
            48 when looksLikeTiltText => "Tilt PDT",
            48 => "Модель LiDAR / Tilt context",
            60 => "Rover AGC PDT",
            62 => "Charging Station IR PDT",
            67 => "Charger / Other Circuit PDT",
            68 or 69 => "Температура зарядной станции",
            92 => "Chassis Angle PDT",
            4 when type == 128 => "IMU telemetry PDT",
            109 when sender == 13 => "UART-тест LiDAR · target 13",
            110 when sender == 13 => "Данные LiDAR · target 13",
            109 or 110 => $"OEM 130/{sub} · sender {sender} (назначение по контексту)",
            27 when type == 38 => "LoRa register (Mammotion Kit)",
            4 when type == 134 => "Расширенный отчёт мотора",
            _ => $"cmd {type}/{sub}"
        };
        var values = ParseNumericValues(decoded);
        // Keep the distinction between a real telemetry payload and a trailing MessageBus ACK.
        // LUBA commonly sends the useful wheel/knife/lift values first and then a second "ok"
        // response with the same 130/sub-command.  The UI coalesces packets by node, so turning
        // that ACK into synthetic telemetry would overwrite the real sample before the 5 Hz UI
        // flush.  Capture whether the firmware actually supplied numeric data before adding any
        // synthetic probe markers below.
        var hasFirmwareNumericPayload = values.Count > 0;
        // Live VS 1.30.29.26 validation: RTK PDT 130/10 can return a bare scalar
        // (for example 43.7..44.1) without a key. Preserve it as an explicitly unknown
        // raw metric instead of silently reducing the response to reply_received=1.
        if (sub == 10 && values.Count == 0 &&
            double.TryParse(decoded?.Trim(), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var rawRtkMetric))
            values["raw_metric"] = rawRtkMetric;
        if (sub == 6 && !isMcuDataPing && !string.IsNullOrWhiteSpace(decoded))
        {
            if (Regex.IsMatch(decoded, @"\bir0_pass\s*:?\s*pass\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                values["ir0_pass"] = 1;
            if (Regex.IsMatch(decoded, @"\bir1_pass\s*:?\s*pass\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                values["ir1_pass"] = 1;
        }
        AddFirmwareAliases(sub, values);
        var looksLikeTilt = looksLikeTiltText || values.ContainsKey("tilt") || values.ContainsKey("pitch") || values.ContainsKey("roll");
        var node = sub switch
        {
            6 when isMcuDataPing => null,
            6 => "station_ir",
            9 => "charging_info",
            10 => "rtk_pdt",
            24 => "wheel",
            25 => "cutting",
            40 => "charge_current_check",
            43 => "lift",
            47 => "rain",
            48 when looksLikeTilt => "tilt",
            48 => "lidar",
            60 => "rtk_agc",
            62 => "station_ir",
            67 => "charger_circuit",
            68 or 69 => "station_temperature",
            92 => "chassis_angle",
            4 when type == 128 => "imu",
            // 130/110 is ALSO the HM432 sub-cutter command when sender=1.
            // Assign LiDAR only to its documented service-module sender=13,
            // or to an explicit LiDAR-named response from the legacy MCU path.
            109 or 110 when sender == 13 ||
                (sender == 1 && decoded is not null &&
                 Regex.IsMatch(decoded,
                     @"\b(lidar|sync_status|gap_angle|ttyS[0-9])\b",
                     RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) => "lidar",
            _ => null
        };
        // Some LUBA 3 / HM442 LiDAR firmware revisions acknowledge the command but
        // return only a short textual or even an empty payload.  The response itself
        // is still important: expose it to the UI instead of silently dropping the
        // whole packet because ParseNumericValues found no numbers.
        if (node == "lidar")
        {
            values["reply_received"] = 1;
            values[sub switch
            {
                48 => "lidar_model_reply",
                109 => "lidar_uart_reply",
                _ => "lidar_health_reply"
            }] = 1;
            // An unqualified "ok"/"0" is an ACK or route status, not proof that
            // a UART health check passed. Only named UART diagnostic data counts.
            if (sub == 109 && decoded is not null &&
                Regex.IsMatch(decoded,
                    @"\b(uart|ttyS[0-9])\b.*\b(ok|fail|error)\b",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) &&
                !values.Keys.Any(key =>
                    key.Contains("uart", StringComparison.OrdinalIgnoreCase) &&
                    !key.Contains("reply", StringComparison.OrdinalIgnoreCase)))
            {
                values["lidar_uart"] =
                    decoded.Contains("fail", StringComparison.OrdinalIgnoreCase) ||
                    decoded.Contains("error", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            }
        }
        // reply_received is useful for one-shot firmware probes that may legitimately answer
        // without numeric fields.  It must NOT be synthesized for the high-rate motor/lift
        // streams: their trailing "ok" ACK otherwise looks like a fresh empty telemetry sample.
        var allowAckOnlyTelemetry = node is "charging_info" or "charge_current_check" or "rtk_pdt" or "rain" or "tilt" or "rtk_agc" or
            "station_ir" or "charger_circuit" or "station_temperature" or "chassis_angle" or "lidar";
        if (allowAckOnlyTelemetry) values["reply_received"] = 1;

        var telemetry = type == 134 && sub == 4 && rawData is not null
            ? DecodeExtendedMotorReport(rawData, out decoded)
            : node is not null && (hasFirmwareNumericPayload || allowAckOnlyTelemetry)
            ? new NodeTelemetrySnapshot(node, values)
            : null;
        var loraNumber = type == 38 && sub == 27 && rawData is not null
            ? DecodeMammotionKitLoraRegister(rawData)
            : null;
        if (loraNumber is not null) decoded = $"LoRa {loraNumber}";
        var snapshot = loraNumber is null ? null : new RobotSnapshot(LoraNumber: loraNumber, LoraSource: "Mammotion Kit · MessageBus 38/27");
        var bms = sub == 46 ? DecodeRegularBattery(values) : null;
        StationTemperatureSnapshot? stationTemperature = null;
        if (sub is 68 or 69 && hasFirmwareNumericPayload)
        {
            // Just like wheel/knife/lift, station temperature can be followed by a bare "ok".
            // Do not let that ACK replace a real numeric temperature in the UI coalescer.
            var temperature = values.FirstOrDefault(item =>
                item.Key.Contains("temp", StringComparison.OrdinalIgnoreCase)).Value;
            if (Math.Abs(temperature) < 0.001 && values.Count > 0) temperature = values.First().Value;
            stationTemperature = new StationTemperatureSnapshot(null,
                temperature.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
        }
        var text = $"{name} · {sender}→{receiver} · cmd {type}/{sub}" +
                   (string.IsNullOrWhiteSpace(decoded) ? string.Empty : $", данные: {decoded}");
        return new EmbeddedMessageBusResult(text, telemetry,
            new MessageBusSnapshot(type, sub, sender, receiver, decoded), snapshot, bms, stationTemperature);
    }

    private static BmsSnapshot? DecodeRegularBattery(IReadOnlyDictionary<string, double> source)
    {
        if (source.Count == 0) return null;
        double? Pick(params string[] keys)
        {
            foreach (var key in keys)
                if (source.TryGetValue(key, out var value)) return value;
            return null;
        }

        // The lightweight LUBA 2/3 report uses snake_case (bat_voltage/bat_current),
        // while older firmware and the detailed PDT report use several camelCase variants.
        // Always expose the same canonical keys to cards, graphs and current estimation.
        var voltage = Pick("voltage", "bat_voltage", "pack_voltage", "battery_voltage",
            "packVoltage", "batteryVoltage", "batVoltage", "batVol", "U");
        var current = Pick("current", "bat_current", "pack_current", "battery_current",
            "packCurrent", "batteryCurrent", "batCurrent", "batCur", "I");
        var level = Pick("bat_level", "level", "soc", "batteryLevel", "batteryPercent", "percent", "ep");
        if (voltage is > 100) voltage /= 1000;
        if (current is > 100 or < -100) current /= 1000;
        if (level is > 0 and <= 1) level *= 100;
        // A few firmware revisions may answer with charge-state / firmware-identify fields
        // even when one of the primary V/I/SOC values is omitted. Preserve any numeric 130/46
        // payload instead of discarding those diagnostics.
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        void Add(string key, double? value)
        {
            if (value is not null)
                values[key] = value.Value.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture);
        }
        Add("voltage", voltage);
        Add("current", current);
        Add("level", level);
        var temperature = Pick("temperature", "bat_temperature", "battery_temperature",
            "bms_temperature", "batteryTemperature", "batTemp", "bmsTemp", "temp",
            "pack_temperature", "pack_temp", "cell_temperature", "battery_temperature_1",
            "bat_max_temp", "temperature1", "temp1", "packTemperature", "batteryTemp",
            "packTemp", "batteryPackTemperature", "celltemperature_0", "cell_temperature_0");
        var bqTemperature = Pick("bq_temperature", "bq_temp", "bat_bq_temperature",
            "bqTemperature", "bqTemp", "battery_bq_temperature", "batteryBqTemperature",
            "afe_temperature", "afe_temp", "afeTemperature", "battery_afe_temperature");
        var mosTemperature = Pick("mos_temperature", "mos_temp", "bat_mos_temperature",
            "mosTemperature", "mosTemp", "battery_mos_temperature", "batteryMosTemperature",
            "power_mos_temperature", "powerMosTemperature", "fet_temperature", "fetTemp");
        temperature = NormalizeBatteryTemperature(temperature);
        bqTemperature = NormalizeBatteryTemperature(bqTemperature);
        mosTemperature = NormalizeBatteryTemperature(mosTemperature);
        Add("temperature", temperature);
        Add("bq_temperature", bqTemperature);
        Add("mos_temperature", mosTemperature);
        Add("capacity", Pick("capacity", "remainingCapacity"));
        Add("design_cap", Pick("design_cap", "designCapacity"));
        Add("full_charge_capacity", Pick("fullCapacity", "fullChargeCapacity", "full_charge_capacity"));
        Add("soh", Pick("soh", "battery_soh", "main_battery_soh", "slave_battery_soh",
            "stateOfHealth", "batteryHealth", "health"));
        Add("cycle_times", Pick("cycle_times", "main_cycle_times", "slave_cycle_times",
            "cycleCount", "batteryCycles"));
        Add("charge_state", Pick("charge_state", "bat_charge_state", "charging_state", "battery_charge_state"));
        Add("firmware_identify", Pick("firmware_identify", "bat_fw_identfy", "bat_fw_identify", "battery_fw_identify"));
        foreach (var item in source)
            if (!values.ContainsKey(item.Key))
                values[item.Key] = item.Value.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture);
        return new BmsSnapshot("regular_battery", values);
    }

    private static double? NormalizeBatteryTemperature(double? value)
    {
        if (value is null || !double.IsFinite(value.Value)) return null;
        var normalized = value.Value;
        if (Math.Abs(normalized) > 150 && Math.Abs(normalized) <= 1500) normalized /= 10d;
        // Temperatures outside the physical range of the robot are protocol sentinels,
        // not real measurements. Keeping them would stretch every chart into nonsense.
        return normalized is < -45 or > 150 ? null : normalized;
    }

    private static NodeTelemetrySnapshot? DecodeExtendedMotorReport(byte[] data, out string? description)
    {
        description = null;
        // Mammotion Kit PC210 read-only motor report: report type + <BBiiHffffH>[+f power].
        if (data.Length < 31 || data[0] != 0) return null;
        var body = data.AsSpan(1);
        var motorId = body[0];
        var status = body[1];
        var rpm = BinaryPrimitives.ReadInt32LittleEndian(body.Slice(2, 4));
        var targetRpm = BinaryPrimitives.ReadInt32LittleEndian(body.Slice(6, 4));
        var error = BinaryPrimitives.ReadUInt16LittleEndian(body.Slice(10, 2));
        var current = ReadSingle(body.Slice(12, 4));
        var voltage = ReadSingle(body.Slice(16, 4));
        var temperature = ReadSingle(body.Slice(20, 4));
        var mosTemperature = ReadSingle(body.Slice(24, 4));
        var errorHigh = BinaryPrimitives.ReadUInt16LittleEndian(body.Slice(28, 2));
        double? power = body.Length >= 34 ? ReadSingle(body.Slice(30, 4)) : null;
        if (!float.IsFinite(current) || !float.IsFinite(voltage) ||
            !float.IsFinite(temperature) || !float.IsFinite(mosTemperature)) return null;

        var motorName = motorId switch { 0 => "wr", 1 => "wl", 2 => "cr", 3 => "cl", 4 => "bk", _ => motorId.ToString() };
        description = $"motor={motorName}, status={status}, rpm={rpm}, target={targetRpm}, " +
                      $"current={current:0.0}, voltage={voltage:0.0}, temperature={temperature:0.0}, " +
                      $"mos={mosTemperature:0.0}, error={error}/{errorHigh}" +
                      (power is null ? string.Empty : $", power={power:0.0}");

        if (motorId is 0 or 1)
        {
            // PC210 extended report exposes the left/right drive controller. Keep these
            // controller-level values separate from the four individual wheelShow channels.
            var side = motorId == 0 ? "r" : "l";
            var values = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
            {
                [$"{side}WMExtRpm"] = rpm,
                [$"{side}WMTargetRpm"] = targetRpm,
                [$"{side}WMExtCur"] = current,
                [$"{side}WMVoltage"] = voltage,
                [$"{side}WMExtTemp"] = temperature,
                [$"{side}WMMosTemp"] = mosTemperature,
                [$"{side}WMStatus"] = status,
                [$"{side}WMErr"] = error,
                [$"{side}WMErrHigh"] = errorHigh
            };
            if (power is not null) values[$"{side}WMPower"] = power.Value;
            return new NodeTelemetrySnapshot("wheel_extended", values);
        }

        if (motorId is 2 or 3)
        {
            var side = motorId == 2 ? "r" : "l";
            var values = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
            {
                [$"{side}KMExtSpe"] = rpm,
                [$"{side}KMTargetSpe"] = targetRpm,
                [$"{side}KMExtCur"] = current,
                [$"{side}KMVoltage"] = voltage,
                [$"{side}KMTemp"] = temperature,
                [$"{side}KMMosTemp"] = mosTemperature,
                [$"{side}KMStatus"] = status,
                [$"{side}KMErr"] = error,
                [$"{side}KMErrHigh"] = errorHigh
            };
            if (power is not null) values[$"{side}KMPower"] = power.Value;
            return new NodeTelemetrySnapshot("cutting_extended", values);
        }

        if (motorId == 4)
        {
            var values = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
            {
                ["liftRpm"] = rpm,
                ["liftTargetRpm"] = targetRpm,
                ["extendedCurrent"] = current,
                ["liftVoltage"] = voltage,
                ["liftTemperature"] = temperature,
                ["liftMosTemperature"] = mosTemperature,
                ["liftStatus"] = status,
                ["liftError"] = error,
                ["liftErrorHigh"] = errorHigh
            };
            if (power is not null) values["liftPower"] = power.Value;
            return new NodeTelemetrySnapshot("lift_extended", values);
        }

        return null;
    }

    private static float ReadSingle(ReadOnlySpan<byte> bytes) =>
        BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(bytes));

    // Never parse numeric prefixes from IPs, LoRa versions, modem firmware
    // revisions, MAC addresses or free-form strings.
    private static Dictionary<string, double> ParsePdtInfoNumericValues(
        IReadOnlyDictionary<string, string> raw)
    {
        var result = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in raw)
        {
            var value = item.Value.Trim();
            if (!Regex.IsMatch(value,
                @"^[-+]?(?:[0-9]+(?:\.[0-9]+)?|\.[0-9]+)(?:[eE][-+]?[0-9]+)?$",
                RegexOptions.CultureInvariant)) continue;
            if (double.TryParse(value, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var n) && double.IsFinite(n))
                result[item.Key] = n;
        }
        return result;
    }

    private static Dictionary<string, double> ParseNumericValues(string? text)
    {
        var result = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(text)) return result;
        foreach (Match match in Regex.Matches(text,
                     @"(?<key>[A-Za-z][A-Za-z0-9_]*)(?:\s*[:=]\s*)(?<value>[-+]?\d+(?:\.\d+)?)"))
        {
            if (double.TryParse(match.Groups["value"].Value,
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var value))
                result[match.Groups["key"].Value] = value;
        }

        // Some PDT handlers print human-readable labels instead of snake/camel-case keys.
        // Capture those too so real-robot probes can teach the decoder without requiring
        // another firmware pass first.
        foreach (Match match in Regex.Matches(text,
                     @"(?<key>[A-Za-z][A-Za-z0-9 _/.-]{2,48}?)\s*[:=]\s*(?<value>[-+]?\d+(?:\.\d+)?)",
                     RegexOptions.CultureInvariant))
        {
            if (!double.TryParse(match.Groups["value"].Value,
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var value)) continue;
            var key = NormalizeFirmwareKey(match.Groups["key"].Value);
            if (key.Length > 0) result.TryAdd(key, value);
        }
        return result;
    }

    private static string NormalizeFirmwareKey(string key) =>
        Regex.Replace(key.Trim().ToLowerInvariant(), @"[^a-z0-9]+", "_").Trim('_');

    private static void AddFirmwareAliases(int? sub, Dictionary<string, double> values)
    {
        if (sub is null || values.Count == 0) return;

        void Alias(string canonical, params string[] aliases)
        {
            if (values.ContainsKey(canonical)) return;
            foreach (var alias in aliases)
            {
                if (values.TryGetValue(alias, out var direct))
                {
                    values[canonical] = direct;
                    return;
                }
                var normalizedAlias = NormalizeFirmwareKey(alias);
                var found = values.FirstOrDefault(item => NormalizeFirmwareKey(item.Key) == normalizedAlias);
                if (!string.IsNullOrWhiteSpace(found.Key))
                {
                    values[canonical] = found.Value;
                    return;
                }
            }
        }

        switch (sub)
        {
            case 6:
                Alias("ir0_pass", "ir0_pass", "ir0", "left_ir_pass");
                Alias("ir1_pass", "ir1_pass", "ir1", "right_ir_pass");
                break;
            case 9:
                Alias("charger_voltage", "charger2ic_V", "charger2ic_v", "charger_to_ic_voltage");
                Alias("charger_current", "charger2ic_A", "charger2ic_a", "charger_to_ic_current");
                Alias("ic_battery_voltage", "ic2battery_V", "ic2battery_v", "ic_to_battery_voltage");
                Alias("ic_battery_current", "ic2battery_A", "ic2battery_a", "ic_to_battery_current");
                Alias("ic_temperature", "ic_T", "ic_t", "ic_temperature", "ic_temp");
                break;
            case 10:
                Alias("rtk_status", "rtk_status", "status", "rtk_state", "position_state");
                Alias("l1_satellites", "l1_satellites", "l1_sat_num", "l1_sat_count", "l1_satellite_count");
                Alias("l2_satellites", "l2_satellites", "l2_sat_num", "l2_sat_count", "l2_satellite_count");
                Alias("l5_satellites", "l5_satellites", "l5_sat_num", "l5_sat_count", "l5_satellite_count");
                Alias("l6_satellites", "l6_satellites", "l6_sat_num", "l6_sat_count", "l6_satellite_count");
                Alias("cn0", "cn0", "c_n0", "cno", "avg_cn0", "average_cn0");
                Alias("pps", "pps", "pps_count", "pps_counter");
                break;
            case 24:
                Alias("lfWMSpe", "lf_speed", "lf_wheel_speed", "left_front_speed", "left_front_wheel_speed");
                Alias("rfWMSpe", "rf_speed", "rf_wheel_speed", "right_front_speed", "right_front_wheel_speed");
                Alias("lbWMSpe", "lb_speed", "lr_speed", "left_behind_speed", "left_rear_speed", "left_behind_wheel_speed", "left_rear_wheel_speed");
                Alias("rbWMSpe", "rb_speed", "rr_speed", "right_behind_speed", "right_rear_speed", "right_behind_wheel_speed", "right_rear_wheel_speed");
                Alias("lfWMCur", "lf_current", "lf_wheel_current", "left_front_current", "left_front_wheel_current");
                Alias("rfWMCur", "rf_current", "rf_wheel_current", "right_front_current", "right_front_wheel_current");
                Alias("lbWMCur", "lb_current", "lr_current", "left_behind_current", "left_rear_current", "left_behind_wheel_current", "left_rear_wheel_current");
                Alias("rbWMCur", "rb_current", "rr_current", "right_behind_current", "right_rear_current", "right_behind_wheel_current", "right_rear_wheel_current");
                Alias("lfWMTemp", "lf_temp", "lf_temperature", "left_front_temperature", "left_front_wheel_temperature");
                Alias("rfWMTemp", "rf_temp", "rf_temperature", "right_front_temperature", "right_front_wheel_temperature");
                Alias("lbWMTemp", "lb_temp", "lr_temp", "left_behind_temperature", "left_rear_temperature", "left_behind_wheel_temperature");
                Alias("rbWMTemp", "rb_temp", "rr_temp", "right_behind_temperature", "right_rear_temperature", "right_behind_wheel_temperature");
                Alias("lfWMPhaseCur", "lfWMCur", "lf_phase_current", "left_front_phase_current", "left_front_wheel_phase_current");
                Alias("rfWMPhaseCur", "rfWMCur", "rf_phase_current", "right_front_phase_current", "right_front_wheel_phase_current");
                Alias("lbWMPhaseCur", "lbWMCur", "lb_phase_current", "left_behind_phase_current", "left_rear_phase_current");
                Alias("rbWMPhaseCur", "rbWMCur", "rb_phase_current", "right_behind_phase_current", "right_rear_phase_current");
                Alias("leftMotorMosTemp", "left_motor_mos_temp", "left_mos_temperature", "left_drive_mos_temperature");
                Alias("rightMotorMosTemp", "right_motor_mos_temp", "right_mos_temperature", "right_drive_mos_temperature");
                break;
            case 25:
                Alias("lKMPhaseCur", "lKMCur", "left_knife_motor_phase_current", "left_knife_phase_current", "left_phase_current");
                Alias("rKMPhaseCur", "rKMCur", "right_knife_motor_phase_current", "right_knife_phase_current", "right_phase_current");
                Alias("lKMSpe", "left_knife_speed", "left_knife_motor_speed", "left_rpm");
                Alias("rKMSpe", "right_knife_speed", "right_knife_motor_speed", "right_rpm");
                Alias("lKMCur", "left_knife_current", "left_knife_motor_current", "left_current");
                Alias("rKMCur", "right_knife_current", "right_knife_motor_current", "right_current");
                Alias("lKMTemp", "left_knife_temperature", "left_knife_motor_temperature", "left_motor_temperature");
                Alias("rKMTemp", "right_knife_temperature", "right_knife_motor_temperature", "right_motor_temperature");
                Alias("lKMTargetSpe", "left_knife_target_speed", "left_target_rpm");
                Alias("rKMTargetSpe", "right_knife_target_speed", "right_target_rpm");
                break;
            case 40:
                Alias("success", "success", "result", "pass");
                break;
            case 43:
                Alias("height", "height", "lift_height", "knife_height");
                Alias("current", "current", "lift_current", "lift_motor_current");
                Alias("limit_check", "limit_check", "lift_limit", "lift_motor_limit", "limit");
                break;
            case 47:
                Alias("rain_adc", "rain_adc", "rainadc", "adc");
                Alias("rain_voltage", "rain_voltage", "rain_vol", "voltage");
                break;
            case 48:
                Alias("tilt", "tilt", "tilt_angle", "inclination");
                Alias("pitch", "pitch", "pitch_angle");
                Alias("roll", "roll", "roll_angle");
                break;
            case 60:
                Alias("agcl1", "agcl1", "agc_l1", "l1_agc", "l1");
                Alias("agcl2", "agcl2", "agc_l2", "l2_agc", "l2");
                Alias("agcl5", "agcl5", "agc_l5", "l5_agc", "l5");
                Alias("l1_satellites", "l1_satellites", "l1_sat_num", "l1_sat_count");
                Alias("l2_satellites", "l2_satellites", "l2_sat_num", "l2_sat_count");
                Alias("l5_satellites", "l5_satellites", "l5_sat_num", "l5_sat_count");
                Alias("l6_satellites", "l6_satellites", "l6_sat_num", "l6_sat_count");
                Alias("cn0", "cn0", "c_n0", "cno", "avg_cn0");
                Alias("pps", "pps", "pps_count", "pps_counter");
                break;
            case 62:
                Alias("rx_ir_1", "rx_ir_1", "ir1", "station_ir_1");
                Alias("rx_ir_2", "rx_ir_2", "ir2", "station_ir_2");
                Alias("ir_rssi", "ir_rssi", "rssi");
                Alias("ir_valid", "ir_valid", "valid_count", "valid");
                Alias("ir_invalid", "ir_invalid", "invalid_count", "invalid");
                break;
            case 67:
                Alias("charger_voltage", "charger_voltage", "charge_voltage", "charger_to_ic_voltage");
                Alias("charger_current", "charger_current", "charge_current", "charger_to_ic_current");
                Alias("ic_battery_voltage", "ic_battery_voltage", "ic_to_battery_voltage");
                Alias("ic_battery_current", "ic_battery_current", "ic_to_battery_current");
                Alias("ic_temperature", "ic_temperature", "ic_temp", "temperature");
                break;
            case 68:
            case 69:
                Alias("station_temperature", "station_temperature", "charge_station_temperature", "temperature", "temp");
                break;
            case 92:
                Alias("pitch", "pitch", "chassis_pitch", "pitch_angle");
                Alias("roll", "roll", "chassis_roll", "roll_angle");
                Alias("off_check", "off_check", "offcheck", "off_ground_check");
                break;
            case 4:
                Alias("imu_id", "id", "imu_id", "sensor_id");
                Alias("imu_stamp", "stamp", "timestamp", "time");
                Alias("imu_temperature", "temp", "temperature", "imu_temp");
                Alias("accel_x", "ax", "accel_x", "acceleration_x");
                Alias("accel_y", "ay", "accel_y", "acceleration_y");
                Alias("accel_z", "az", "accel_z", "acceleration_z");
                Alias("gyro_x", "gx", "gyro_x", "gyroscope_x");
                Alias("gyro_y", "gy", "gyro_y", "gyroscope_y");
                Alias("gyro_z", "gz", "gyro_z", "gyroscope_z");
                break;
        }
    }

    private static PdtInfoSnapshot? DecodePdtInfoProbe(byte[] pdtBytes)
    {
        var pdt = ProtoReader.ReadFields(pdtBytes);
        var responseBytes = ProtoReader.Find(pdt, 2)?.Bytes;
        if (responseBytes is null) return null;
        var response = ProtoReader.ReadFields(responseBytes);
        var sessionId = ProtoReader.Find(response, 1)?.Utf8?.Trim() ?? string.Empty;
        if (!sessionId.StartsWith("pdt_probe_", StringComparison.OrdinalIgnoreCase)) return null;

        int? pdtType = null;
        var match = Regex.Match(sessionId, @"^pdt_probe_(?<type>\d+)_", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (match.Success && int.TryParse(match.Groups["type"].Value, out var parsedType)) pdtType = parsedType;

        var items = response.Where(field => field.Number == 3 && field.Bytes is { Length: > 0 })
            .Select(field => ProtoReader.ReadFields(field.Bytes!)).ToArray();
        if (items.Length == 0) return new PdtInfoSnapshot(sessionId, pdtType,
            new Dictionary<string, string>(), string.Empty, []);
        // MamoSuite groups all dataMsg strings inside one PDT data container as
        // repeated field 1 values. Keep every repeated message; using ProtoReader.Find
        // here would silently keep only the first row (for Connect Checking that was PDT_4G).
        var itemSnapshots = items.SelectMany(item =>
        {
            var stateRaw = ProtoReader.Find(item, 2)?.Varint;
            var state = stateRaw is null || stateRaw > int.MaxValue ? (int?)null : (int)stateRaw.Value;
            var messagesInItem = item
                .Where(field => field.Number == 1 && field.Bytes is { Length: > 0 })
                .Select(field => field.Utf8?.Trim() ?? string.Empty)
                .Where(message => !string.IsNullOrWhiteSpace(message))
                .ToArray();
            if (messagesInItem.Length == 0)
                return state is null
                    ? Array.Empty<PdtInfoItemSnapshot>()
                    : [new PdtInfoItemSnapshot(string.Empty, state)];
            return messagesInItem
                .Select(message => new PdtInfoItemSnapshot(message, state))
                .ToArray();
        }).ToArray();
        var messages = itemSnapshots
            .Select(item => item.DataMessage)
            .Where(text => !string.IsNullOrWhiteSpace(text))
            .ToArray();
        var raw = string.Join(" ", messages).Trim();
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // Capture until the next key (not until the first space). SSIDs and
        // firmware versions must stay complete, while nested IMU text remains RAW.
        foreach (Match kv in Regex.Matches(raw,
            @"(?<key>[A-Za-z_][A-Za-z0-9_./-]*)\s*[:=]\s*(?<value>.*?)(?=\s+[A-Za-z_][A-Za-z0-9_./-]*\s*[:=]|$)",
            RegexOptions.CultureInvariant | RegexOptions.Singleline))
            values[kv.Groups["key"].Value] = kv.Groups["value"].Value.Trim();
        var states = itemSnapshots.Where(item => item.DataState is not null)
            .Select(item => item.DataState!.Value).Distinct().ToArray();
        if (states.Length > 0) values["data_state"] = string.Join(",", states);
        return new PdtInfoSnapshot(sessionId, pdtType, values, raw, itemSnapshots);
    }

    private static string? ProtoCompactSummary(byte[]? bytes)
    {
        if (bytes is null || bytes.Length == 0) return null;
        var fields = ProtoReader.ReadFields(bytes);
        var parts = new List<string>();
        foreach (var field in fields.Take(12))
        {
            if (field.WireType == 0) parts.Add($"{field.Number}={field.Varint}");
            else if (field.WireType == 2 && field.Bytes is { Length: > 0 })
            {
                var text = field.Utf8?.Trim();
                parts.Add(!string.IsNullOrWhiteSpace(text) && text.All(ch => !char.IsControl(ch))
                    ? $"{field.Number}={text}"
                    : $"{field.Number}[{field.Bytes.Length}B]");
            }
        }
        return parts.Count == 0 ? $"{bytes.Length}B" : string.Join(" · ", parts);
    }

    private static BmsSnapshot? DecodePdtBms(byte[] pdtBytes)
    {
        var pdt = ProtoReader.ReadFields(pdtBytes);
        var responseBytes = ProtoReader.Find(pdt, 2)?.Bytes; // to_app_get_pdt_info_rsp
        if (responseBytes is null) return null;

        var response = ProtoReader.ReadFields(responseBytes);
        var sessionId = ProtoReader.Find(response, 1)?.Utf8 ?? string.Empty;
        if (!sessionId.StartsWith("bat_req_", StringComparison.Ordinal)) return null;

        var itemBytes = ProtoReader.Find(response, 3)?.Bytes; // pdt_data
        if (itemBytes is null) return null;
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in ProtoReader.ReadFields(itemBytes).Where(field => field.Number == 1 && field.Bytes is not null))
        {
            var line = field.Utf8;
            if (string.IsNullOrWhiteSpace(line)) continue;
            var separator = line.IndexOf(':');
            if (separator <= 0) continue;
            values[line[..separator].Trim()] = line[(separator + 1)..].Trim();
        }

        // The service application names these fields record_bat_power_info_data.*.
        // Keep every raw key for service diagnostics, but expose one stable schema to the UI.
        void Alias(string canonical, params string[] aliases)
        {
            if (values.ContainsKey(canonical)) return;
            foreach (var alias in aliases)
            {
                if (!values.TryGetValue(alias, out var value) || string.IsNullOrWhiteSpace(value)) continue;
                values[canonical] = value;
                return;
            }
        }

        Alias("level", "bat_level", "soc", "battery_level", "battery_percent", "ep");
        Alias("voltage", "bat_voltage", "pack_voltage", "PackVol", "packvol", "battery_voltage", "packVoltage",
            "batteryVoltage", "batVoltage", "batVol", "U");
        Alias("current", "bat_current", "pack_current", "battery_current", "packCurrent",
            "batteryCurrent", "batCurrent", "batCur", "I");
        Alias("temperature", "bat_temperature", "battery_temperature", "bms_temperature", "temp",
            "bat_temp", "pack_temperature", "pack_temp", "cell_temperature", "battery_temperature_1",
            "bat_max_temp", "temperature1", "temp1", "batteryTemperature", "batTemp", "packTemperature",
            "celltemperature_0", "cell_temperature_0");
        Alias("bq_temperature", "bq_temp", "bat_bq_temperature", "bqTemperature", "bqTemp",
            "battery_bq_temperature", "batteryBqTemperature", "afe_temperature", "afe_temp",
            "afeTemperature", "battery_afe_temperature");
        Alias("mos_temperature", "mos_temp", "bat_mos_temperature", "mosTemperature", "mosTemp",
            "battery_mos_temperature", "batteryMosTemperature", "power_mos_temperature",
            "powerMosTemperature", "fet_temperature", "fetTemp");
        Alias("charge_voltage", "bat_charge_voltage", "charging_voltage");
        Alias("charge_state", "bat_charge_state", "charging_state");
        Alias("firmware_identify", "bat_fw_identfy", "bat_fw_identify", "battery_fw_identify");
        Alias("protect_info", "bat_protect_info", "protection_info");
        Alias("capacity", "remaining_capacity", "bat_capacity");
        Alias("design_cap", "DesignCap", "designcap", "design_capacity", "rated_capacity", "main_battery_rated_capacity", "slave_battery_rated_capacity");
        Alias("full_charge_capacity", "full_capacity", "full_charge_cap", "fcc", "main_full_charge_capacity", "slave_full_charge_capacity");
        Alias("cycle_times", "Cycle", "cycle", "cycle_count", "bat_cycle_times", "main_cycle_times", "slave_cycle_times");
        Alias("soh", "state_of_health", "battery_health", "bat_soh", "battery_soh", "main_battery_soh", "slave_battery_soh");
        Alias("chem_id", "ChemID", "chemid", "chemistry_id", "battery_chem_id");
        Alias("afe_voltage", "AFE_Volt", "afe_volt", "afe_voltage", "afeVoltage");
        Alias("afe_current", "AFE_Cur", "afe_cur", "afe_current", "afeCurrent");
        Alias("cfet", "CFET", "charge_fet", "chargeFet");
        Alias("dfet", "DFET", "discharge_fet", "dischargeFet");
        Alias("soc_bq", "SocBQ", "socbq", "soc_bq");

        // BMS firmware families do not expose cell voltages with one stable spelling.
        // Normalise CellVol / CellVol1 / cell_voltage_1 style values into cellvoltage_0..N
        // while keeping every raw field above for forensic/service comparison.
        var cellCandidates = new SortedDictionary<int, double>();
        foreach (var pair in values.ToArray())
        {
            var keyMatch = Regex.Match(pair.Key, @"(?i)(?:cell(?:vol(?:tage)?)?|cell[_ -]?vol(?:tage)?)[_ -]?(\d+)$");
            if (!keyMatch.Success)
                keyMatch = Regex.Match(pair.Key, @"(?i)cell[_ -]?(\d+)[_ -]?(?:vol|voltage)$");
            if (!keyMatch.Success || !int.TryParse(keyMatch.Groups[1].Value, out var rawIndex)) continue;
            if (!double.TryParse(pair.Value.Replace(',', '.'), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var cellValue)) continue;
            if (Math.Abs(cellValue) > 100) cellValue /= 1000d;
            var index = rawIndex > 0 ? rawIndex - 1 : rawIndex;
            if (index is >= 0 and < 32) cellCandidates[index] = cellValue;
        }
        if (values.TryGetValue("CellVol", out var packedCells) || values.TryGetValue("cellvol", out packedCells))
        {
            var matches = Regex.Matches(packedCells, @"[-+]?\d+(?:\.\d+)?");
            var index = 0;
            foreach (Match match in matches)
            {
                if (index >= 32) break;
                if (!double.TryParse(match.Value, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var cellValue)) continue;
                if (Math.Abs(cellValue) > 100) cellValue /= 1000d;
                cellCandidates.TryAdd(index++, cellValue);
            }
        }
        foreach (var cell in cellCandidates)
            values[$"cellvoltage_{cell.Key}"] = cell.Value.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture);

        NormalizeTemperature(values, "temperature");
        NormalizeTemperature(values, "bq_temperature");
        NormalizeTemperature(values, "mos_temperature");

        static void Normalize(Dictionary<string, string> target, string key, Func<double, double> converter)
        {
            if (!target.TryGetValue(key, out var raw) ||
                !double.TryParse(raw.Replace(',', '.'), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var value)) return;
            target[key] = converter(value).ToString("0.######", System.Globalization.CultureInfo.InvariantCulture);
        }

        static void NormalizeTemperature(Dictionary<string, string> target, string key)
        {
            if (!target.TryGetValue(key, out var raw) ||
                !double.TryParse(raw.Replace(',', '.'), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var value)) return;
            if (Math.Abs(value) > 150 && Math.Abs(value) <= 1500) value /= 10d;
            target[key] = value.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture);
        }
        Normalize(values, "voltage", value => value > 100 ? value / 1000d : value);
        Normalize(values, "current", value => Math.Abs(value) > 100 ? value / 1000d : value);
        Normalize(values, "level", value => value is > 0 and <= 1 ? value * 100d : value);

        return values.Count == 0 ? null : new BmsSnapshot(sessionId, values);
    }

    private static AgcSnapshot? DecodePdtAgc(byte[] pdtBytes)
    {
        // Exact MamoSuite flow only.  Do not recursively scan nested protobuf numbers:
        // unrelated PDT modules contain small integers that can look like AGCL values.
        // PdtMessage.field2 -> PdtInfoRsp
        // PdtInfoRsp.field1 -> sessionId
        // PdtInfoRsp.field3 -> pdtData/PdtItem
        // PdtItem.field1 -> dataMsg
        var pdt = ProtoReader.ReadFields(pdtBytes);
        var responseBytes = ProtoReader.Find(pdt, 2)?.Bytes;
        if (responseBytes is null) return null;
        var response = ProtoReader.ReadFields(responseBytes);
        var sessionId = ProtoReader.Find(response, 1)?.Utf8?.Trim() ?? string.Empty;
        if (!sessionId.StartsWith("agc_req_", StringComparison.OrdinalIgnoreCase)) return null;

        var itemBytes = ProtoReader.Find(response, 3)?.Bytes;
        if (itemBytes is null) return null;
        var item = ProtoReader.ReadFields(itemBytes);
        var dataMessages = item
            .Where(field => field.Number == 1 && field.Bytes is { Length: > 0 })
            .Select(field => field.Utf8?.Trim())
            .Where(text => !string.IsNullOrWhiteSpace(text))
            .Cast<string>()
            .ToArray();
        if (dataMessages.Length == 0) return null;

        var raw = string.Join(" ", dataMessages).Trim();
        var tokens = raw.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length != 3) return null;
        var values = new int[3];
        for (var index = 0; index < tokens.Length; index++)
        {
            var token = tokens[index].Trim().Trim(',', ';');
            if (token.Contains(':')) token = token[(token.LastIndexOf(':') + 1)..];
            if (!int.TryParse(token, System.Globalization.NumberStyles.Integer,
                    System.Globalization.CultureInfo.InvariantCulture, out var value) || value is < 0 or > 255)
                return null;
            values[index] = value;
        }

        var dataState = ProtoReader.Find(item, 2)?.Varint is ulong state ? unchecked((int)state) : (int?)null;
        return new AgcSnapshot(sessionId, values[0], values[1], values[2], dataState, raw);
    }

    private static void CollectPrintableProtoStrings(byte[] bytes, ICollection<string> target, int depth)
    {
        if (depth > 7 || bytes.Length == 0) return;
        var text = Encoding.UTF8.GetString(bytes).Trim('\0', ' ', '\r', '\n', '\t');
        if (text.Length is > 0 and <= 1024 && text.Count(character =>
                !char.IsControl(character) || character is '\r' or '\n' or '\t') >= text.Length * 0.9)
            target.Add(text);
        foreach (var field in ProtoReader.ReadFields(bytes).Where(field => field.Bytes is { Length: > 0 }))
            CollectPrintableProtoStrings(field.Bytes!, target, depth + 1);
    }

    private static int?[] DecodeNestedSatelliteCounts(IReadOnlyList<ProtoField> fields)
    {
        foreach (var field in fields.Where(candidate => candidate.Bytes is not null))
        {
            var nested = ProtoReader.ReadFields(field.Bytes!);
            var values = Enumerable.Range(1, 5).Select(number => Int(nested, number)).ToArray();
            if (values.Count(value => value is >= 0 and <= 100) >= 4) return values;
        }
        return new int?[5];
    }

    private static int? SmallStatus(IReadOnlyList<ProtoField> fields, params int[] fieldNumbers)
    {
        foreach (var fieldNumber in fieldNumbers)
        {
            var value = Int(fields, fieldNumber);
            if (value is >= 0 and <= 15) return value;
        }
        foreach (var nestedField in fields.Where(field => field.Bytes is not null))
        {
            var nested = ProtoReader.ReadFields(nestedField.Bytes!);
            foreach (var fieldNumber in fieldNumbers)
            {
                var value = Int(nested, fieldNumber);
                if (value is >= 0 and <= 15) return value;
            }
        }
        return null;
    }

    private static int? Int(IReadOnlyList<ProtoField> fields, int number)
    {
        var field = ProtoReader.Find(fields, number);
        return field is ProtoField { WireType: 0 } value ? unchecked((int)value.Varint) : null;
    }

    private static int? NormalizeRssi(int? value)
    {
        if (value is null or 0) return null;
        if (value is >= -127 and <= -1) return value;
        // A small number of firmware branches publish RSSI as an unsigned magnitude.
        if (value is >= 1 and <= 127) return -value;
        return null;
    }

    private static bool? RadioConnected(int? rssi, int? explicitStatus)
    {
        if (rssi is not null) return true;
        return explicitStatus switch
        {
            null => null,
            0 => false,
            _ => true
        };
    }

    private static long? Long(IReadOnlyList<ProtoField> fields, int number)
    {
        var field = ProtoReader.Find(fields, number);
        return field is ProtoField { WireType: 0 } value ? unchecked((long)value.Varint) : null;
    }

    private static double? Double(IReadOnlyList<ProtoField> fields, int number)
    {
        var field = ProtoReader.Find(fields, number);
        return field is ProtoField { WireType: 1 } value
            ? BitConverter.Int64BitsToDouble(unchecked((long)value.Varint)) : null;
    }

    private static string Describe(RobotSnapshot snapshot)
    {
        var values = new List<string>
        {
            $"Статус: {snapshot.SystemText}",
            $"Заряд: {(snapshot.BatteryPercent?.ToString() ?? "—")}%",
            $"RTK: {snapshot.RtkText}"
        };
        if (snapshot.GpsStars is not null) values.Add($"спутники: {snapshot.GpsStars}");
        if (snapshot.CutterRpm is not null) values.Add($"ножи: {snapshot.CutterRpm} rpm");
        if (snapshot.BladeUsedSeconds is not null)
            values.Add($"наработка ножей: {TimeSpan.FromSeconds(snapshot.BladeUsedSeconds.Value).TotalHours:0.0} ч");
        if (!string.IsNullOrWhiteSpace(snapshot.Firmware)) values.Add($"FW: {snapshot.Firmware}");
        return string.Join(" · ", values);
    }

    private static string Describe(BmsSnapshot bms)
    {
        var lines = new List<string>
        {
            $"Напряжение пакета: {bms.Value("voltage", " V")}",
            $"Ток BMS: {bms.Value("current", " A")}",
            $"Уровень заряда: {bms.Value("level", "%")}",
            $"Остаточная / расчётная ёмкость: {bms.Value("capacity", " mAh")} / {bms.Value("design_cap", " mAh")}",
            $"Ячейки 1–6: {bms.CellsText}",
            $"Температуры: {bms.TemperaturesText}",
            $"Циклы: {bms.Value("cycle_times")}",
            $"Защита: {bms.ProtectionText}",
            $"Зарядное напряжение: {bms.Value("charge_voltage", " V")} · контакт: {bms.Value("charge_plug_flag")}",
            string.Empty,
            "Все поля ответа:"
        };
        lines.AddRange(bms.Values.OrderBy(item => item.Key).Select(item => $"{item.Key}: {item.Value}"));
        return string.Join(Environment.NewLine, lines);
    }

    private static string? PrintableText(ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty) return null;
        var text = Encoding.UTF8.GetString(bytes).Trim('\0', ' ', '\r', '\n', '\t');
        if (string.IsNullOrWhiteSpace(text)) return null;
        var printable = text.Count(character => !char.IsControl(character) || character is '\r' or '\n' or '\t');
        return printable >= text.Length * 0.75 ? text : null;
    }
}
