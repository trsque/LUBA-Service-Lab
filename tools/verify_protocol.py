#!/usr/bin/env python3
"""Static verification for protocol vectors and the restricted-control boundary."""

from __future__ import annotations

import base64
import json
import pathlib
import re
import sys
import xml.etree.ElementTree as ET

ROOT = pathlib.Path(__file__).resolve().parents[1]


def crc16(data: bytes) -> int:
    value = 0xFFFF
    for byte in data:
        value ^= byte
        for _ in range(8):
            value = ((value >> 1) ^ 0xA001) if value & 1 else value >> 1
    return value


def message_bus(sub: int, sequence: int, payload: bytes = b"") -> bytes:
    header = bytes((0xA5, 0x5A, 7, 1, 130, sub))
    body = header + len(payload).to_bytes(2, "little") + sequence.to_bytes(2, "little") + payload
    checksum = crc16(body)
    return body + bytes((checksum >> 8, checksum & 0xFF))


def varint(value: int) -> bytes:
    result = bytearray()
    while value >= 0x80:
        result.append((value & 0x7F) | 0x80)
        value >>= 7
    result.append(value)
    return bytes(result)


def proto_varint(field: int, value: int) -> bytes:
    return varint(field << 3) + varint(value)


def proto_bytes(field: int, value: bytes) -> bytes:
    return varint((field << 3) | 2) + varint(len(value)) + value


def luba_message(message_type: int, receiver: int, sequence: int, field: int, payload: bytes,
                 subtype: int = 3691, timestamp: int = 1) -> bytes:
    return b"".join((
        proto_varint(1, message_type), proto_varint(2, 7), proto_varint(3, receiver),
        proto_varint(4, 1), proto_varint(5, sequence), proto_varint(6, 1),
        proto_varint(7, subtype), proto_bytes(field, payload), proto_varint(15, timestamp),
    ))


def wrapped_message_bus(command: int, sub: int, receiver: int, text: str | None, sequence: int) -> bytes:
    packet = b"".join((
        proto_varint(1, command), proto_varint(2, sub), proto_varint(3, receiver), proto_varint(4, 7),
    ))
    if text is not None:
        data = text.encode() + b"\0"
        packet += proto_varint(5, len(data)) + proto_bytes(6, base64.b64encode(data))
    return luba_message(244, 13, sequence, 10, proto_bytes(57, packet))


def bms_request(sequence: int, timestamp: int) -> bytes:
    pdt_request = proto_bytes(1, f"bat_req_{timestamp}".encode()) + proto_varint(2, 53)
    return luba_message(252, 13, sequence, 19, proto_bytes(1, pdt_request), 19, timestamp)


def pdt_info_probe_request(pdt_type: int, sequence: int, timestamp: int) -> bytes:
    pdt_request = proto_bytes(1, f"pdt_probe_{pdt_type}_{timestamp}".encode()) + proto_varint(2, pdt_type)
    return luba_message(252, 13, sequence, 19, proto_bytes(1, pdt_request), 19, timestamp)


def return_to_dock_request(sequence: int, receiver: int, timestamp: int) -> bytes:
    task_control = proto_varint(1, 1) + proto_varint(2, 5)
    navigation = proto_bytes(37, task_control)
    return luba_message(240, receiver, sequence, 11, navigation, timestamp=timestamp)


def pdt_message_bus_mode_request(enable: bool, sequence: int) -> bytes:
    packet = b"".join((
        proto_varint(1, 166), proto_varint(2, 1 if enable else 3),
        proto_varint(3, 30), proto_varint(4, 14),
    ))
    return luba_message(57, 5, sequence, 10, proto_bytes(57, packet), 57, 1)


def agc_request(sequence: int, timestamp: int) -> bytes:
    request = proto_bytes(1, f"agc_req_{timestamp}".encode()) + proto_varint(2, 60)
    return luba_message(181, 13, sequence, 19, proto_bytes(1, request), 19, timestamp)


def lora_number_read_request(sequence: int) -> bytes:
    request = proto_varint(1, 1)
    return luba_message(244, 15, sequence, 10, proto_bytes(33, request))


def check_vectors() -> None:
    # The CRC codec remains a receive-side diagnostic helper. Safe requests sent over
    # BLE are protobuf-wrapped; direct A5 5A packets are intentionally not transmitted.
    assert message_bus(46, 0).hex().upper() == "A55A0701822E000000003443"
    assert wrapped_message_bus(130, 24, 1, "wheelShow", 7).hex().upper() == \
        "08F4011007180D20012807300138EB1C5220CA031D088201101818012007280A32106432686C5A5778546147393341413D3D7801"
    assert wrapped_message_bus(130, 25, 1, "knifeShow", 8).hex().upper() == \
        "08F4011007180D20012808300138EB1C5220CA031D088201101918012007280A3210613235705A6D56546147393341413D3D7801"
    assert wrapped_message_bus(130, 9, 1, None, 26).hex().upper() == \
        "08F4011007180D2001281A300138EB1C520CCA03090882011009180120077801"
    assert wrapped_message_bus(130, 43, 1, "liftMotorShowEnable", 9).hex().upper() == \
        "08F4011007180D20012809300138EB1C522CCA0329088201102B180120072814321C62476C6D6445317664473979553268766430567559574A735A51413D7801"
    assert wrapped_message_bus(130, 43, 1, "liftMotorSet 45", 14).hex().upper() == \
        "08F4011007180D2001280E300138EB1C5228CA0325088201102B180120072810321862476C6D6445317664473979553256304944513141413D3D7801"
    assert wrapped_message_bus(130, 25, 1, "knifeSet 1 3000", 15).hex().upper() == \
        "08F4011007180D2001280F300138EB1C5228CA032508820110191801200728103218613235705A6D56545A5851674D53417A4D44417741413D3D7801"
    assert wrapped_message_bus(130, 25, 1, "knifeSet 0", 16).hex().upper() == \
        "08F4011007180D20012810300138EB1C5220CA031D088201101918012007280B3210613235705A6D56545A5851674D41413D7801"
    assert wrapped_message_bus(130, 24, 1, "wheelSet 0.2 0", 18).hex().upper() == \
        "08F4011007180D20012812300138EB1C5224CA0321088201101818012007280F32146432686C5A5778545A5851674D433479494441417801"
    assert wrapped_message_bus(130, 24, 1, "wheelSet -0.2 0", 19).hex().upper() == \
        "08F4011007180D20012813300138EB1C5228CA0325088201101818012007281032186432686C5A5778545A5851674C5441754D69417741413D3D7801"
    assert wrapped_message_bus(130, 24, 1, "wheelSet 0 0", 20).hex().upper() == \
        "08F4011007180D20012814300138EB1C5224CA0321088201101818012007280D32146432686C5A5778545A5851674D43417741413D3D7801"
    assert wrapped_message_bus(83, 1, 15, None, 11).hex().upper() == \
        "08F4011007180D2001280B300138EB1C520BCA030808531001180F20077801"
    assert wrapped_message_bus(83, 2, 15, None, 12).hex().upper() == \
        "08F4011007180D2001280C300138EB1C520BCA030808531002180F20077801"
    assert wrapped_message_bus(83, 3, 15, None, 13).hex().upper() == \
        "08F4011007180D2001280D300138EB1C520BCA030808531003180F20077801"
    assert bms_request(10, 1785930512175).hex().upper() == \
        "08FC011007180D2001280A300138139A011B0A190A156261745F7265715F31373835393330353132313735103578AFEE838EFD33"
    assert pdt_info_probe_request(4, 27, 1785930512175).hex().upper() == \
        "08FC011007180D2001281B300138139A011F0A1D0A197064745F70726F62655F345F31373835393330353132313735100478AFEE838EFD33"
    assert return_to_dock_request(21, 1, 1234).hex().upper() == \
        "08F0011007180120012815300138EB1C5A07AA02040801100578D209"
    assert return_to_dock_request(21, 17, 1234).hex().upper() == \
        "08F0011007181120012815300138EB1C5A07AA02040801100578D209"
    assert pdt_message_bus_mode_request(True, 22).hex().upper() == \
        "0839100718052001281630013839520CCA030908A6011001181E200E7801"
    assert pdt_message_bus_mode_request(False, 23).hex().upper() == \
        "0839100718052001281730013839520CCA030908A6011003181E200E7801"
    assert agc_request(24, 1785930512175).hex().upper() == \
        "08B5011007180D20012818300138139A011B0A190A156167635F7265715F31373835393330353132313735103C78AFEE838EFD33"
    assert lora_number_read_request(25).hex().upper() == \
        "08F4011007180F20012819300138EB1C52058A020208017801"

    sync = luba_message(248, 1, 1, 8, proto_varint(1, 2))
    assert sync.hex().upper() == "08F8011007180120012801300138EB1C420208027801"

    report = b"".join((
        proto_varint(2, 3), proto_varint(3, 1000), proto_varint(4, 1000), proto_varint(5, 1),
        *(proto_varint(6, item) for item in (0, 1, 2, 3, 4, 5, 6, 7, 8, 10, 11)),
    ))
    snapshot = luba_message(244, 15, 2, 10, proto_bytes(38, report))
    assert snapshot.hex().upper() == \
        "08F4011007180F20012802300138EB1C5223B20220100318E80720E8072801300030013002300330043005300630073008300A300B7801"

    error_command = proto_varint(1, 1) + proto_varint(2, 5) + proto_varint(3, 2)
    error_history = luba_message(244, 15, 17, 10, proto_bytes(12, error_command))
    assert error_history.hex().upper() == \
        "08F4011007180F20012811300138EB1C520862060801100518027801"

    url = "http://192.168.1.10:45678/upload/"
    url_bytes = (url + "\0").encode()
    packet = b"".join((
        proto_varint(1, 131), proto_varint(2, 2), proto_varint(3, 15), proto_varint(4, 7),
        proto_varint(5, len(url_bytes)), proto_bytes(6, base64.b64encode(url_bytes)),
    ))
    log_request = luba_message(244, 13, 3, 10, proto_bytes(57, packet))
    assert len(log_request) == 84


def check_project() -> None:
    required = [
        ROOT / "LubaLinkInspector.sln",
        ROOT / "src/LubaLinkInspector/LubaLinkInspector.csproj",
        ROOT / "src/LubaLinkInspector/GlobalUsings.cs",
        ROOT / "src/LubaLinkInspector/MainWindow.xaml",
        ROOT / "src/LubaLinkInspector/RobotWorkspaceControl.xaml",
        ROOT / "src/LubaLinkInspector/NodesWindow.xaml",
        ROOT / "src/LubaLinkInspector/ErrorsWindow.xaml",
        ROOT / "src/LubaLinkInspector/Protocol/LubaProtocol.cs",
        ROOT / "src/LubaLinkInspector/Services/BleRobotClient.cs",
        ROOT / "src/LubaLinkInspector/Services/LocalLogReceiver.cs",
        ROOT / "src/LubaLinkInspector/Services/ChargingSessionStore.cs",
        ROOT / "src/LubaLinkInspector/Models/ChargingSession.cs",
        ROOT / "src/LubaLinkInspector/Services/LogAnalysisService.cs",
        ROOT / "src/LubaLinkInspector/Services/DiagnosticRunStore.cs",
        ROOT / "src/LubaLinkInspector/Models/LogAnalysisModels.cs",
    ]
    for path in required:
        assert path.is_file(), f"Missing {path}"
    ET.parse(ROOT / "src/LubaLinkInspector/LubaLinkInspector.csproj")
    ET.parse(ROOT / "src/LubaLinkInspector/App.xaml")
    global_usings = (ROOT / "src/LubaLinkInspector/GlobalUsings.cs").read_text(encoding="utf-8")
    assert "global using System.IO;" in global_usings, "Explicit System.IO global using is missing"
    decoder = (ROOT / "src/LubaLinkInspector/Protocol/ProtocolDecoder.cs").read_text(encoding="utf-8")
    assert "hasFirmwareNumericPayload" in decoder, "real-vs-ACK telemetry distinction missing"
    assert "allowAckOnlyTelemetry" in decoder, "ACK-only probe telemetry gate missing"
    assert 'node is "charging_info" or "charge_current_check" or "rtk_pdt" or "rain" or "tilt"' in decoder, "ACK-only allowlist missing"
    # The high-rate core streams must not be included in the ACK-only allowlist.
    ack_gate = decoder[decoder.index("var allowAckOnlyTelemetry"):decoder.index("if (allowAckOnlyTelemetry)")]
    assert '"wheel"' not in ack_gate and '"cutting"' not in ack_gate and '"lift"' not in ack_gate, \
        "wheel/cutting/lift ACKs must not become synthetic telemetry"
    assert "if (sub is 68 or 69 && hasFirmwareNumericPayload)" in decoder, \
        "station-temperature ACK can overwrite a real numeric sample"
    app_code = (ROOT / "src/LubaLinkInspector/App.xaml.cs").read_text(encoding="utf-8")
    assert "class App : System.Windows.Application" in app_code and "class App : Application" not in app_code, \
        "WPF/WinForms Application ambiguity remains in App startup"
    shell_xaml_path = ROOT / "src/LubaLinkInspector/MainWindow.xaml"
    workspace_xaml_path = ROOT / "src/LubaLinkInspector/RobotWorkspaceControl.xaml"
    ET.parse(shell_xaml_path)
    main_xaml_path = workspace_xaml_path
    main_xaml = ET.parse(workspace_xaml_path)

    source = "\n".join(path.read_text(encoding="utf-8") for path in ROOT.rglob("*.cs"))
    for forbidden in ("wheelSet 2", "wheelSet -2"):
        assert forbidden not in source, f"Unsafe command found in C# source: {forbidden}"
    for required_text in ("wheelShow", "wheelSet", "knifeShow", "liftMotorShowEnable", "liftMotorSet", "knifeSet 1 3000", "knifeSet 0"):
        assert required_text in source, f"Missing safe command: {required_text}"
    protocol = (ROOT / "src/LubaLinkInspector/Protocol/LubaProtocol.cs").read_text(encoding="utf-8")
    pdt_registry = (ROOT / "src/LubaLinkInspector/Models/PdtFirmwareRegistry.cs").read_text(encoding="utf-8")
    assert '"rtk_test", 10' in pdt_registry and '"rain", 47' in pdt_registry and '"tilt", 48' in pdt_registry
    assert '"station_ir_alignment", 6' in pdt_registry and '"charge_current_check", 40' in pdt_registry
    assert '"station_ir", 62' in pdt_registry and '"charger_circuit", 67' in pdt_registry
    assert '"station_temperature", 68' in pdt_registry and '"chassis_angle", 92' in pdt_registry
    assert '"pdtinfo:54", 54, "Connectivity / Connect Checking", true' in pdt_registry \
        and "ConnectivityCandidates" in pdt_registry and "item.PdtType == 54" in pdt_registry, \
        "Live-confirmed MamoSuite PDT_INFO 54 Connect Checking is missing"
    assert "ManualReadOnlyProbes" in pdt_registry
    assert "MessageBusCodec.Create(" not in protocol, "Direct raw MessageBus transmission is still enabled"
    assert ".Bytes(57, packet.ToArray())" in protocol, "Confirmed to_dev_msgbus wrapper is missing"
    assert "PDT_MOD_BATTERY" in protocol and "MessageTypePdt" in protocol, \
        "Detailed PDT BMS request is missing"
    assert "CreatePdtModeRequest" in protocol and "CreatePdtModeStatusRequest" in protocol \
        and "enable ? (byte)1 : (byte)3" in protocol, \
        "Confirmed PDT service-session lifecycle is missing"
    assert "CreateErrorHistoryRequest" in protocol and ".Bytes(12, command)" in protocol, \
        "Read-only robot error-history request is missing"
    assert "CreateAgcRequest" in protocol and (".Varint(2, 60)" in protocol or
        "PdtFirmwareRegistry.RoverAgc.TypeCommand" in protocol) \
        and "MessageTypePdtInfoRequest" in protocol and 'sessionId = $"agc_req_' in protocol, \
        "Exact asynchronous PDT_INFO_REQ / RTK_AGC request is missing"
    assert "CreatePdtMessageBusModeRequest" in protocol and ".Varint(1, 166)" in protocol, \
        "MamoSuite PDT message-bus fallback is missing"
    assert "CreateLoraNumberReadRequest" in protocol and ".Bytes(33, request)" in protocol \
        and ".Varint(1, 1)" in protocol, "Exact MamoSuite LoRa read request is missing"
    assert "CreateMammotionKitLoraRegisterReadRequest" in protocol \
        and "CreateWrappedMessageBusRequest(38, 27, MainController" in protocol, \
        "Mammotion Kit cmd 38/sub 27 LoRa fallback is missing"
    assert "CreateReturnToDockRequest" in protocol and ".Bytes(37, taskControl)" in protocol \
        and ".Varint(2, 5)" in protocol and "MessageTypeNavigation" in protocol, \
        "Confirmed automatic return-to-dock navigation request is missing"
    assert "heightMillimeters is < 20 or > 70" in protocol and "heightMillimeters % 5 != 0" not in protocol, \
        "Restricted lift-height range is missing"

    code_behind = (ROOT / "src/LubaLinkInspector/RobotWorkspaceControl.xaml.cs").read_text(encoding="utf-8")
    assert "using MessageBox = System.Windows.MessageBox;" in code_behind, \
        "WPF MessageBox alias is missing"
    assert "using WpfButton = System.Windows.Controls.Button;" in code_behind \
        and "sender as WpfButton" in code_behind and "sender as Button" not in code_behind, \
        "WPF/WinForms Button ambiguity remains in MainWindow"
    shell_code = (ROOT / "src/LubaLinkInspector/MainWindow.xaml.cs").read_text(encoding="utf-8")
    shell_xaml_text = shell_xaml_path.read_text(encoding="utf-8")
    workspace_xaml_text = workspace_xaml_path.read_text(encoding="utf-8")
    assert "Dictionary<RobotWorkspaceControl" in shell_code and "AddWorkspace" in shell_code \
        and "RemoveWorkspaceAsync" in shell_code and "ShutdownAsync" in shell_code, \
        "Multi-robot tab workspace lifecycle is missing"
    assert 'x:Name="RobotTabStrip"' in shell_xaml_text and 'x:Name="AddRobotButton"' in shell_xaml_text, \
        "Browser-style multi-robot tab shell is missing"
    assert "private readonly BleRobotClient _robot = new();" in code_behind \
        and "private readonly NodesWindow _nodesWindow;" in code_behind, \
        "Each robot tab does not own an independent BLE/UI workspace"
    assert 'x:Name="NavigationColumn"' in workspace_xaml_text and 'x:Name="NavMonitorButton"' in workspace_xaml_text, \
        "Per-robot left navigation is missing from the workspace"
    ble_client = (ROOT / "src/LubaLinkInspector/Services/BleRobotClient.cs").read_text(encoding="utf-8")
    assert "WriteClientCharacteristicConfigurationDescriptorAsync" in ble_client, \
        "Compatible BLE CCCD method is missing"
    assert "ConfigureClientCharacteristicConfigurationDescriptorAsync" not in ble_client, \
        "Unsupported BLE CCCD method is still present"
    assert "RawFrameReceived" in ble_client and '"RX-RAW"' in ble_client, \
        "Raw FF02 capture is missing"
    assert "DiscoverTransportAsync" in ble_client and "BluetoothCacheMode.Uncached" in ble_client \
        and "characteristic.Uuid == LubaProtocol.WriteUuid" in ble_client \
        and "characteristic.Uuid == LubaProtocol.NotifyUuid" in ble_client, \
        "Robust FFFF/alternative FF01/FF02 discovery is missing"
    assert "ReadOnlyFieldMode" in ble_client and "ReconnectAsync" in ble_client \
        and "ConnectionChanged" in ble_client, \
        "Read-only field connection or reconnect lifecycle is missing"
    assert "Convert.ToHexString(payload)" in ble_client, \
        "Assembled RX payload is not preserved"
    assert "RequestBmsDiagnosticCoreAsync" in ble_client and "EnsurePdtModeCoreAsync" in ble_client \
        and "Контрольная проверка режима PDT" in ble_client, \
        "BMS and actuator diagnostics do not verify persistent PDT mode"
    assert ble_client.count("CreatePdtModeRequest(false") == 2 \
        and ble_client.index("CreatePdtModeRequest(false") < ble_client.index("public Task SendSyncAsync") \
        and "public Task ExitPdtAfterParkingExitAsync" in ble_client, \
        "PDT exit must be limited to disconnect and supervised parking"
    assert "CreateReturnToDockRequest(NextSequence(), directNavigationReceiver: true)" in ble_client \
        and "CreateReturnToDockServiceTestRequest(NextSequence(), directNavigationReceiver: true)" in ble_client, \
        "Both return-to-dock commands must target navigation receiver 17"
    assert "SemaphoreSlim _operationGate" in ble_client and "RequestFastTelemetryPollAsync" in ble_client \
        and "RequestAutomaticBmsPollAsync" in ble_client, \
        "Serialized automatic polling is missing"
    automatic_bms_match = re.search(
        r"public async Task RequestAutomaticBmsPollAsync.*?\n    }\n\n    public async Task RequestAutomaticDetailedBmsPollAsync",
        ble_client, re.DOTALL)
    assert automatic_bms_match is not None and "CreateRegularBatteryRequest" in automatic_bms_match.group(0) \
        and "RequestBmsDiagnosticCoreAsync" not in automatic_bms_match.group(0) \
        and "EnsurePdtModeCoreAsync" not in automatic_bms_match.group(0), \
        "The fast battery loop still invokes heavy PDT diagnostics"
    assert "AutomaticPollingLoopAsync" in code_behind and "AutoPollCheckBox" in workspace_xaml_path.read_text(encoding="utf-8"), \
        "Automatic polling UI is missing"
    decoder = (ROOT / "src/LubaLinkInspector/Protocol/ProtocolDecoder.cs").read_text(encoding="utf-8")
    assert "DecodePdtAgc" in decoder and "ProtoReader.Find(response, 3)" in decoder \
        and "field.Number == 1" in decoder and "dataMessages" in decoder, \
        "Exact PdtInfoRsp/PdtItem.dataMsg AGCL decoder is missing"
    assert "ProtoReader.Find(sys, 34)" in decoder and "LoraNumber: number" in decoder, \
        "Exact MamoSuite LoRa response decoder is missing"
    assert "DecodeMammotionKitLoraRegister" in decoder and "type == 38 && sub == 27" in decoder \
        and "Mammotion Kit · MessageBus 38/27" in decoder, \
        "Mammotion Kit binary LoRa register decoder is missing"
    bms_guard = decoder.find("type.Value.Varint == 252")
    agc_decode = decoder.find("var agc = DecodePdtAgc(pdtBytes)")
    assert bms_guard >= 0 and agc_decode > bms_guard \
        and 'sessionId.StartsWith("agc_req_"' in decoder, \
        "AGCL decoder can still accept an unrelated BMS/PDT response"
    assert "DecodeSelfCheckNotification" in decoder and "SelfCheckStatus = Int(dev, 12)" in decoder \
        and '12 => ("Нажата кнопка STOP"' in decoder, \
        "Immediate physical STOP/self-check notifications are missing"
    assert "ProtoReader.Find(sys, 37)" in decoder and "testType == 3" in decoder, \
        "Passive charging-station temperature decoder is missing"
    assert "ProtoReader.Find(sys, 27)" in decoder and "DecodeErrorHistory" in decoder \
        and "FromUnixTimeSeconds" in decoder, "Robot error-history decoder is missing"
    assert "raw.Length >= 3 && raw[0] == 2" in decoder and "TotalEventCounter: totalEventCounter" in decoder \
        and "for (var index = 3; index + 1 < raw.Length; index += 2)" in decoder, \
        "MamoSuite SYSTEM_ERR_CODE_ID=2 pair layout is not decoded exactly"
    diagnostic_models = (ROOT / "src/LubaLinkInspector/Models/DiagnosticEvent.cs").read_text(encoding="utf-8")
    assert "TotalEventCounter = null" in diagnostic_models and "BufferLength = null" in diagnostic_models, \
        "Robot error-buffer metadata model is missing"
    assert "ActiveErrorsList.ItemsSource = _robotNotifications" in code_behind \
        and 'Source = "ROBOT_ERROR_HISTORY"' in code_behind \
        and "_lastRobotErrorFingerprintAt" in code_behind, \
        "MamoSuite-style notification journal or repeated live-error preservation is missing"
    assert 'Alias("level", "bat_level"' in decoder and 'Pick("bat_level", "level", "soc"' in decoder \
        and "level_source" in code_behind and "ResolveSoc" in code_behind, \
        "Explicit BMS SOC normalization or source arbitration is missing"
    assert '"bat_voltage"' in decoder and '"bat_current"' in decoder \
        and '"bat_temperature"' in decoder, \
        "Standard snake_case BMS fields are not normalized for charts"
    assert "NormalizeSignedErrorCode" in decoder and "unchecked((int)(uint)rawCode)" in decoder \
        and "for (var codeIndex" in decoder and "occurrences.TryAdd" in decoder, \
        "Signed full error-history decoding and exact occurrence preservation are missing"
    assert "ReadErrorHistoryValues" in decoder and "TryReadPackedVarint" in decoder \
        and "NormalizeErrorTimestamp" in decoder and "timestamp is null" in decoder, \
        "Packed history, multi-unit timestamps or preservation of untimed errors is missing"
    assert "_reportErrorHistoryFallback" in ble_client \
        and "Live/category-7 errors are deliberately not merged into persistent history" in ble_client \
        and "publishHistory = false" in ble_client, \
        "Full persistent error history can still be replaced by the short active-error report"
    assert "RequestConnectivityCheckAsync" in ble_client and 'StartsWith("PDT_"' in ble_client \
        and "TimeSpan.FromSeconds(8)" in ble_client and "PDT_INFO 54" in ble_client, \
        "Live-confirmed MamoSuite Connect Checking request/timeout is missing"
    assert "PdtInfoItemSnapshot" in diagnostic_models and "itemSnapshots" in decoder \
        and "SelectMany(item" in decoder and "field.Number == 1" in decoder, \
        "Repeated PDT_INFO dataMsg rows are not preserved losslessly"
    chart = ROOT / "src/LubaLinkInspector/Controls/RealtimeChart.cs"
    chart_source = chart.read_text(encoding="utf-8") if chart.is_file() else ""
    assert chart.is_file() and "RealtimeSeriesDefinition" in chart_source, \
        "Realtime chart control is missing"
    assert "MaximumStoredSamplesPerSeries" in chart_source and "CompactIfNeeded" in chart_source \
        and "RenderSamples" in chart_source and "AddBucketExtrema" in chart_source, \
        "Long-running chart compaction or peak-preserving render decimation is missing"
    ambiguous_wpf_patterns = {
        r"\bnew\s+Pen\s*\(": "unqualified Pen",
        r"(?<![\w.])FlowDirection\.LeftToRight": "unqualified FlowDirection",
        r"(?<![\w.])ToolTipService\.": "unqualified ToolTipService",
        r"\bnew\s+Point\s*\(": "unqualified Point",
        r"\bMouseEventArgs\s+\w+": "unqualified MouseEventArgs",
        r"\bColor\.FromRgb": "unqualified Color",
        r"(?<!Media)(?<![\w.])Brushes\.": "unqualified Brushes",
    }
    for pattern, name in ambiguous_wpf_patterns.items():
        assert not re.search(pattern, chart_source), f"Ambiguous WPF/WinForms type remains: {name}"
    nodes_source = (ROOT / "src/LubaLinkInspector/NodesWindow.xaml.cs").read_text(encoding="utf-8")
    nodes_xaml_source = (ROOT / "src/LubaLinkInspector/NodesWindow.xaml").read_text(encoding="utf-8")
    assert 'x:Name="ElectronicsModuleCards"' in nodes_xaml_source \
        and 'Click="RunConnectCheckingButton_Click"' in nodes_xaml_source \
        and "ApplyMamoSuiteConnectivitySnapshot" in nodes_source \
        and "ConnectCheckingRequested" in nodes_source \
        and "UpdateMamoSuiteLiveLayer" in nodes_source \
        and '"PDT_4G_HUB"' in nodes_source and '"PDT_ENCODER"' in nodes_source \
        and "info.PdtType != 54" in nodes_source, \
        "Live PDT_INFO 54 hardware/live module cards are missing"
    assert 'x:Name="MamoSuiteConnectivityGrid"' not in nodes_xaml_source \
        and 'x:Name="MamoSuiteConnectivityCards"' not in nodes_xaml_source \
        and 'Text="{Binding ElectronicsCardStatus}"' in nodes_xaml_source \
        and 'ToolTip="{Binding ElectronicsCardTooltip}"' in nodes_xaml_source \
        and 'row.HardwareStatus = "NO DATA"' in nodes_source \
        and 'row.UnsupportedByModel' in nodes_source, \
        "Removed detail pane must retain model-aware module verdicts in the main cards"
    assert 'x:Name="UltrasonicFrontLeftText"' in nodes_xaml_source \
        and 'x:Name="UltrasonicFrontRightText"' in nodes_xaml_source \
        and 'x:Name="UltrasonicLeftText"' in nodes_xaml_source \
        and 'x:Name="UltrasonicRightText"' in nodes_xaml_source \
        and 'x:Name="UltrasonicAutoPollCheckBox"' in nodes_xaml_source \
        and "RunElectronicsFastProbeTickAsync" in nodes_source \
        and "UltrasonicSensorsStatusText" in nodes_source, \
        "Dedicated ultrasonic sensor service check / fast polling is missing"
    assert 'x:Name="FrontBumperRawText"' in nodes_xaml_source \
        and 'x:Name="FrontBumperAutoPollCheckBox"' in nodes_xaml_source \
        and "RunElectronicsFastProbeTickAsync" in nodes_source \
        and 'case 5:' in nodes_source, \
        "Front bumper service check / fast polling is missing"
    for hidden_ui in (
        'Header="Firmware Wheel PDT 24 · полный live readout" Margin="0,0,0,10" Visibility="Collapsed"',
        'Header="Firmware Cutter PDT 25 · полный live readout" Margin="0,0,0,10" Visibility="Collapsed"',
        'Header="Firmware Lift handler · live + extended telemetry" Margin="0,0,0,10" Visibility="Collapsed"',
        'Header="Firmware charging diagnostics · MamoSuite 2.10.1 · 6 / 9 / 40 / 62 / 67 / 68" Margin="0,0,0,10" Visibility="Collapsed"',
        'Header="Подтверждённые ответы модулей · PDT_INFO 8 / 9 / 11 / 12 / 50" Margin="0,0,0,10" Visibility="Collapsed"',
        'Header="Firmware BMS · нативные поля батареи" Margin="0,0,0,10" Visibility="Collapsed"',
        'Header="Firmware sensors / chassis · read-only probes" Margin="0,0,0,10" Visibility="Collapsed"',
        'Header="LIVE · напряжение / ток / заряд · только реальные измерения" Margin="0,0,0,10" Visibility="Collapsed"',
    ):
        assert hidden_ui in nodes_xaml_source, f"Requested UI cleanup missing: {hidden_ui}"
    assert 'x:Name="BatteryIdentityText"' in nodes_xaml_source \
        and 'x:Name="BatteryChargeStateText"' in nodes_xaml_source \
        and "BatteryIdentityText.Text" in nodes_source \
        and "BatteryChargeStateText.Text" in nodes_source, \
        "Expanded battery identity/FET cards are missing"
    for hidden_chart in (
        'Header="Температуры электроники · единая шкала °C" Margin="0,0,0,12" Visibility="Collapsed"',
        'Header="CPU, RAM и eMMC · %" Margin="0,0,0,10" Visibility="Collapsed"',
        'Header="IMU · ускорения и гироскоп" Margin="0,0,0,10" Visibility="Collapsed"',
        'Header="Связь · Bluetooth, Wi‑Fi и 4G RSSI" Visibility="Collapsed"',
    ):
        assert hidden_chart in nodes_xaml_source, f"Electronics chart still visible: {hidden_chart}"
    chatgpt_packager = (ROOT / "src/LubaLinkInspector/Services/ChatGptMainLogsPackagingService.cs").read_text(encoding="utf-8")
    workflow = (ROOT / ".github/workflows/windows-build.yml").read_text(encoding="utf-8")
    assert 'x:Name="AiDiagnosticsTab"' in nodes_xaml_source \
        and 'x:Name="AnalyzeConnectedRobotWithAiButton"' in nodes_xaml_source \
        and 'x:Name="ExportRobotArchiveButton"' in nodes_xaml_source \
        and 'x:Name="AiProgressPanel"' in nodes_xaml_source \
        and 'ПОДГОТОВИТЬ ZIP &lt;512 MB' in nodes_xaml_source \
        and 'AnalyzeArchiveWithAiButton' not in nodes_xaml_source \
        and 'ОТКРЫТЬ НОВЫЙ CHATGPT' not in nodes_xaml_source, \
        "One-click upload-archive UI is missing or obsolete chooser/launcher controls remain"
    assert "ChatGptMainLogsPackagingService" in nodes_source \
        and "PrepareUploadArchiveAsync" in nodes_source \
        and "DownloadRobotArchiveForAiRequested" in nodes_source \
        and "ExportRobotArchiveRequested" in nodes_source \
        and "OpenChatGpt" not in nodes_source \
        and "RevealFileInExplorer" not in nodes_source \
        and "RunForensicArchiveAnalysisAsync" not in nodes_source \
        and "CreateConversationAsync" not in nodes_source, \
        "Connected compact-archive workflow must stay local and must not launch external analysis"
    assert "MaximumUploadBytes = 500_000_000L" in chatgpt_packager \
        and "IsMiniPath" in chatgpt_packager \
        and "ОТБОР RAW SENSORPUB" in chatgpt_packager \
        and "IsMiniSensorpubRawPath" in chatgpt_packager \
        and "packageBytes >= MaximumUploadBytes" in chatgpt_packager \
        and "File.Delete(outputPath)" in chatgpt_packager \
        and "CHATGPT_STARTER.txt" in chatgpt_packager \
        and "PACKAGE_MANIFEST.json" in chatgpt_packager \
        and "PRECURSOR → TRIGGER → PRIMARY EVENT" in chatgpt_packager, \
        "Selective MINI/sensorpub RAW filtering or GPT archive verification is incomplete"
    assert "OPENAI_API_KEY" not in workflow, \
        "Windows build must not embed or require an OpenAI API key for manual ChatGPT workflow"
    assert 'Header="PDT_INFO 53 · все реально полученные поля и источник"' not in nodes_xaml_source \
        and 'x:Name="BatteryRawGrid"' not in nodes_xaml_source \
        and 'x:Name="BatteryRawStatusText"' not in nodes_xaml_source, \
        "Battery UI still exposes the raw PDT_INFO 53 block"
    workspace_xaml = (ROOT / "src/LubaLinkInspector/RobotWorkspaceControl.xaml").read_text(encoding="utf-8")
    workspace_source = (ROOT / "src/LubaLinkInspector/RobotWorkspaceControl.xaml.cs").read_text(encoding="utf-8")
    assert ('Tag="ai" Content="✦  ChatGPT логи"' in workspace_xaml
        or 'Tag="ai" Content="Логи робота"' in workspace_xaml) \
        and ('(NavLogsButton, "✦", "ChatGPT логи")' in workspace_source
             or '(NavLogsButton, "✦", "Логи робота")' in workspace_source), \
        "Robot logs navigation entry is missing"
    assert 'x:Name="NavForensicButton" Tag="forensic"' in workspace_xaml \
        and '(NavForensicButton, "⌕", "Forensic Lab")' in workspace_source \
        and '"forensic" => ForensicLabTab' in nodes_source, \
        "Forensic Lab tab exists but is not reachable via workspace navigation"
    assert "using MediaColor = System.Windows.Media.Color;" in nodes_source \
        and "using MediaColorConverter = System.Windows.Media.ColorConverter;" in nodes_source \
        and "using MediaBrush = System.Windows.Media.Brush;" in nodes_source, \
        "Nodes window does not qualify WPF/WinForms-ambiguous media types"
    assert "using WpfApplication = System.Windows.Application;" in nodes_source \
        and not re.search(r"(?<!Wpf)Application\.Current", nodes_source), \
        "Ambiguous WPF/WinForms Application reference remains"
    assert not re.search(r"(?<!Media)\(Color\)|(?<!Media)ColorConverter\.ConvertFromString|\(Brush\)", nodes_source), \
        "Ambiguous WPF media type remains in NodesWindow"
    assert not re.search(r"\(Brush\)", code_behind), \
        "Ambiguous WPF/WinForms Brush cast remains"
    assert "AutoStopCuttersAsync" not in code_behind and "работают до ручной остановки" in code_behind \
        and "StopCuttingMotorsImmediatelyAsync" in ble_client, \
        "Unlimited manual-stop cutting test or priority stop is missing"
    assert "ConfirmCuttingMotorsRunningAsync" in ble_client and "knifeShow" in ble_client \
        and "за 8 секунд knifeShow" in ble_client, \
        "Cutting-motor start is not confirmed from the matching live knifeShow response"
    assert "CreateWheelMotorTestRequest" in protocol and "Math.Abs(signedSpeed) is < 0.2 or > 1.2" in protocol, \
        "Confirmed Mammotion Kit wheel command or its speed boundary is missing"
    assert "CreateRegularBatteryRequest" in protocol and \
        ('"getChargeStationTempture"' in protocol or '"getChargeStationTempture"' in pdt_registry), \
        "LUBA 3 standard battery or charging-station temperature request is missing"
    profile_source = (ROOT / "src/LubaLinkInspector/Models/RobotProfile.cs").read_text(encoding="utf-8")
    assert "ConfigureProductModel" in ble_client and "RobotProfileCatalog" in ble_client and \
        "CreateRegularBatteryRequest" in ble_client and all(code in profile_source for code in
        ("HM430", "HM431", "HM432", "HM434", "HM441", "HM442", "LUBA_2", "LUBA_PLUS")), \
        "Dynamic LUBA hardware capability profiles are missing"
    assert "CuttingStartCommand" in profile_source and \
        '"knifeSet 1" or "knifeSet 1 3000"' in protocol and \
        "_profile.CuttingStartCommand" in ble_client, \
        "Profile-specific cutting-motor command selection is missing"
    assert "StartWheelMotorTestAsync" in ble_client and "StopWheelMotorsImmediatelyAsync" in ble_client \
        and "ConfirmWheelMotorsRunningAsync" in ble_client and "за 8 секунд wheelShow" in ble_client, \
        "Wheel-motor service test lifecycle/direct confirmation is missing"
    assert "WheelSafetyCheckBox" in (ROOT / "src/LubaLinkInspector/NodesWindow.xaml").read_text(encoding="utf-8") \
        and "WheelForwardRequested" in nodes_source, "Wheel test is not contained in the wheel-node tab"
    fast_poll = ble_client[ble_client.find("RequestFastTelemetryPollAsync"):ble_client.find("RequestAutomaticBmsPollAsync")]
    assert "CreateExtendedMotorReportRequest" not in fast_poll, \
        "Unvalidated MessageBus 134/4 extended motor report is still auto-polled"
    assert "ApplyEstimatedMotorCurrents" in nodes_source and "liftEstimatedCurrent" in nodes_source \
        and "WMEstCur" in nodes_source and "lKMCur" in nodes_source and "rKMCur" in nodes_source, \
        "Wheel/lift fallback or firmware-confirmed cutter phase current is missing"
    assert "RequestAutomaticDetailedBmsPollAsync" in ble_client \
        and "IsErrorHistoryReadActive" in ble_client \
        and "DetailedBmsInterval" in code_behind, \
        "Detailed temperature polling or exclusive error-history scheduling is missing"
    field_bms_start = ble_client.find("private async Task RequestBmsDiagnosticCoreAsync")
    field_bms_end = ble_client.find("private async Task<string?> SendMessageBusAndWaitAsync", field_bms_start)
    assert field_bms_start >= 0 and field_bms_end > field_bms_start, \
        "Detailed BMS method/helper block cannot be located"
    field_bms = ble_client[field_bms_start:field_bms_end]
    assert "if (!_readOnlyFieldMode)" in field_bms \
        and "CreateBmsRequest(NextSequence(), requestedAt)" in field_bms \
        and "TryLegacyBatteryPdtInfoAsync" in field_bms \
        and "_detailedBmsTransportUnavailable" in field_bms, \
        "LUBA 3 detailed-BMS fallback/suppression path is incomplete"
    assert "if (forceDetailedProbe && _profile.Generation >= 3)" in field_bms \
        and "CreateBmsRequest(1, kitTimestamp)" in field_bms \
        and "_detailedBmsExpectedSessionId" in field_bms \
        and "decodedBms.SessionId.Equals(Volatile.Read(ref _detailedBmsExpectedSessionId)" in ble_client, \
        "Manual Kit BMS retry must use seqs=1 and exact session correlation"
    assert 'Find("pdtinfo:2")' in field_bms and "NormalizePdtInfoBattery" in field_bms, \
        "Read-only LUBA 3 PDT_INFO 2 battery fallback is missing"
    assert 'key.Equals("detailed_bms"' in ble_client, \
        "Manual detailed-BMS refresh does not force the fallback discovery path"
    assert 'BmsBwCd6S5P' in pdt_registry and 'Bw6S5PLuba3' in pdt_registry, \
        "Live LUBA 3 BW 6S5P BMS identity is not recognized"
    battery_xaml = (ROOT / "src/LubaLinkInspector/NodesWindow.xaml").read_text(encoding="utf-8")
    assert 'x:Name="ElectronicsBatteryCard"' in battery_xaml \
        and 'x:Name="BatterySourceText"' in battery_xaml \
        and 'Tag="pdtinfo:53" Content="Обновить подробный BMS"' not in battery_xaml, \
        "Electronics battery card is missing or still uses the obsolete direct PDT 53 button"
    assert "65535 RAW" in nodes_source and "НЕ отображается как дистанция" in nodes_source, \
        "Ultrasonic 65535 sentinel can still be shown as a physical distance"
    assert "RequestLidarHealthAsync" in ble_client and "LUBA 3 · повторный запрос состояния LiDAR" in ble_client \
        and "lidar_health_reply" in decoder and "reply_received" in decoder, \
        "LUBA 3 LiDAR wake/retry or short-reply decoding is missing"
    charging_store = (ROOT / "src/LubaLinkInspector/Services/ChargingSessionStore.cs").read_text(encoding="utf-8")
    assert "ChargingStartCurrentAmps" in charging_store and "ChargingStartSamples" in charging_store \
        and "ChargingStartConfirmation" in charging_store and "current <= 0.05" in charging_store \
        and "CompleteActiveAsync" in charging_store and "ожидание возобновления" in charging_store \
        and "TimeSpan.FromSeconds(5)" in charging_store \
        and "CloseStaleSessionsForCurrentRobot" in charging_store \
        and "ChargingSessions" in charging_store, \
        "Stable/manual charging-session lifecycle or persistence is missing"
    nodes_xaml = (ROOT / "src/LubaLinkInspector/NodesWindow.xaml").read_text(encoding="utf-8")
    assert 'RowHeight="Auto"' not in nodes_xaml, \
        "DataGrid.RowHeight=Auto causes a startup XamlParseException"
    assert "ChargingTestTab" in nodes_xaml and "ChargingPhaseHistoryChart" in nodes_xaml, \
        "Charging-test history UI is missing"
    assert "ChargingSessionsGrid" in nodes_xaml and "ChargingHistoryExpander" in nodes_xaml and \
        'RowDefinition Height="260"' in nodes_xaml and "DischargeSessionsGrid" in nodes_xaml, \
        "Readable charging/discharge session tables are missing"
    assert all(name in nodes_xaml for name in ("ChargingElectricalHistoryChart", "ChargingTemperatureHistoryChart",
        "DischargePowerChart", "DischargeMotorCurrentChart", "DischargeTemperatureChart")), \
        "Split charging/discharge chart groups are incomplete"
    assert "DeleteChargingSessionButton" in nodes_xaml and "DeleteDischargeSessionButton" in nodes_xaml \
        and "DeleteChargingSessionRequested" in nodes_source and "DeleteAsync" in charging_store, \
        "Selected test-session deletion is incomplete"
    assert "StartMonitorRecordingButton" in nodes_xaml and "MonitorPowerChart" in nodes_xaml \
        and "MonitorNavigationChart" in nodes_xaml and "if (!_monitorRecording) return;" in nodes_source, \
        "Field monitor recording gate or grouped charts are missing"
    assert "_lastDischargeVisualUpdate" in nodes_source \
        and "time - _lastDischargeVisualUpdate < TimeSpan.FromSeconds(1)" in nodes_source, \
        "Long-running discharge UI refresh throttle is missing"
    assert "_lastPacketListUpdate" in code_behind and "TimeSpan.FromMilliseconds(250)" in code_behind \
        and "while (_packets.Count > 300)" in code_behind, \
        "Service packet table can still overload the UI during long tests"
    assert "DischargeTestTab" in nodes_xaml and "LogAnalysisTab" in nodes_xaml \
        and "MonitorActivityChart" in nodes_xaml and "LiftCycleCountBox" in nodes_xaml, \
        "Diagnostic Lab workflow UI is incomplete"
    main_xaml_text = main_xaml_path.read_text(encoding="utf-8")
    app_xaml_text = (ROOT / "src/LubaLinkInspector/App.xaml").read_text(encoding="utf-8")
    assert "NavigationColumn" in main_xaml_text and "MenuToggleButton" in main_xaml_text \
        and "WorkspaceNavigationButton_Click" in main_xaml_text, \
        "Collapsible left navigation is missing"
    assert "DownloadLogsPrimaryButton" in nodes_xaml and "Выгрузить и анализировать" in nodes_xaml, \
        "Visible connected-robot log download actions are missing"
    assert "DischargeMotorCurrentChart" in nodes_xaml and "DischargeIncludeLiftCheckBox" in nodes_xaml \
        and "StartDischargeLoadRequested" in nodes_source, \
        "Unified discharge load test is incomplete"
    assert "DischargeWheelsCheckBox" in nodes_xaml and "DischargeCuttersCheckBox" in nodes_xaml \
        and "DischargeWheelSpeedSlider" in nodes_xaml and "DischargeWheelSpeedChanged" in nodes_source, \
        "Selectable discharge loads or live wheel-speed adjustment are missing"
    assert "SetDischargeSessions" in nodes_source and "ShowDischargeSession" in nodes_source and \
        "LoadOptions = _activeDischargeOptions" in nodes_source, \
        "Persistent discharge-session history is incomplete"
    assert "SecondaryButtonStyle" in app_xaml_text and "NavigationButtonStyle" in app_xaml_text \
        and "TargetType=\"ToolTip\"" in app_xaml_text, "High-contrast application theme is incomplete"
    assert "RobotSelectorStyle" in main_xaml_text and 'Foreground="#07131F"' not in main_xaml_text, \
        "Selected robot can become unreadable on the stock ComboBox background"
    metadata_reader = (ROOT / "src/LubaLinkInspector/Services/MammotionKitMetadataReader.cs").read_text(
        encoding="utf-8")
    assert "productModelName" in metadata_reader and "warranty_info" in metadata_reader \
        and "LocalApplicationData" in metadata_reader, \
        "Product Name or local Mammotion Kit warranty metadata discovery is missing"
    catalog_asset = ROOT / "src/LubaLinkInspector/Assets/ErrorCatalog.en.jsonl"
    catalog_project = (ROOT / "src/LubaLinkInspector/LubaLinkInspector.csproj").read_text(encoding="utf-8")
    catalog_rows = [json.loads(line) for line in catalog_asset.read_text(encoding="utf-8").splitlines()
                    if '"code"' in line]
    assert catalog_asset.is_file() and len(catalog_rows) == 741 and \
        len({row["code"] for row in catalog_rows}) == 741 and \
        "ErrorCatalog.en.jsonl" in catalog_project and "<WithCulture>false</WithCulture>" in catalog_project, \
        "Official extended error catalog is missing"
    assert all(row["name"].strip() and row["recommendation"].strip() for row in catalog_rows) and \
        not any(re.search(r"[\u0400-\u04ff\u3400-\u9fff]", row["name"] + row["recommendation"])
                for row in catalog_rows), "Error database contains blank or non-English descriptions"
    assert any(row["code"] == 2000801 and row["name"] == "Bumper trigger" for row in catalog_rows), \
        "Known LUBA 3 bumper code 2000801 is missing"
    error_catalog_source = (ROOT / "src/LubaLinkInspector/Models/ErrorCatalog.cs").read_text(encoding="utf-8")
    assert "foreach (var item in ManualDefinitions)" not in error_catalog_source and \
        "OfficialEntryCount" in error_catalog_source, \
        "English official descriptions can still be overwritten or the load count is hidden"
    assert "HardwareProfile" in decoder and "LidarFirmware" in decoder and "LdMid" in decoder, \
        "HM442 or LiDAR module discovery is missing"
    assert "LidarTestTab" in nodes_xaml and "CreateLidarHealthRequest" in protocol and \
        "RequestLidarHealthAsync" in ble_client, "LUBA 3 LiDAR diagnostics are missing"
    assert "TimeTickMinutes { get; set; } = 1" in chart_source and 'ToString("HH:mm")' in chart_source \
        and 'ToString("HH:mm:ss")' in chart_source, "One-minute chart ruler or exact hover time is missing"
    analyzer = (ROOT / "src/LubaLinkInspector/Services/LogAnalysisService.cs").read_text(encoding="utf-8")
    extractor = (ROOT / "src/LubaLinkInspector/Services/ArchiveExtractionService.cs").read_text(encoding="utf-8")
    assert "AnalyzeSessions" in analyzer and "AnalyzeErrors" in analyzer \
        and "Возможные перезагрузки" in analyzer and "Повторные попытки парковки" in analyzer, \
        "Local log-analysis rules are incomplete"
    assert "HasZipSignature" in analyzer and "HasZstdSignature" in analyzer \
        and "Path.GetFileName(entry.Name)" in analyzer, \
        "Archive signature detection or safe nested extraction is missing"
    assert "DecompressionStream" in extractor and "TarReader" in extractor and "SafeSegment" in extractor \
        and "tar.exe" not in analyzer and "tar.exe" not in extractor, \
        "In-process safe TAR.ZST extraction is missing"
    frame_codec = (ROOT / "src/LubaLinkInspector/Protocol/BlufiFrameCodec.cs").read_text(encoding="utf-8")
    assert "remainingBeforeFrame" in frame_codec and "body = body.Slice(2)" in frame_codec, \
        "Per-fragment remaining-length prefix is not removed"
    receiver = (ROOT / "src/LubaLinkInspector/Services/LocalLogReceiver.cs").read_text(encoding="utf-8")
    assert "GetBuffer().AsSpan" not in receiver, "C# 13-only ref struct local remains in async method"
    # v0.56 accumulated-regression guardrails: real evidence and safe controls.
    packager = (ROOT / "src/LubaLinkInspector/Services/ChatGptMainLogsPackagingService.cs").read_text(encoding="utf-8")
    workspace = (ROOT / "src/LubaLinkInspector/RobotWorkspaceControl.xaml.cs").read_text(encoding="utf-8")
    credentials = (ROOT / "src/LubaLinkInspector/Services/ProtectedWifiCredentialStore.cs").read_text(encoding="utf-8")
    preflight = (ROOT / "src/LubaLinkInspector/Services/LogDownloadNetworkPreflight.cs").read_text(encoding="utf-8")
    assert "IsMiniSensorpubRawPath" in packager \
        and 'mini_policy = "KEEP_ALL_EXCEPT_MINI_SENSORPUB_RAW"' in packager \
        and "removeMini && files.Any(e => IsMiniSensorpubRawPath" in packager \
        and "BuildBoundedPartsAsync" in packager \
        and "BuildCompanionMiniAsync" not in packager, \
        "GPT archive must combine FULL/MINI and exclude only MINI/sensorpub/*.raw"
    assert "PickArchiveDestination" in workspace and "CheckAsync(bindIp" in workspace \
        and "GetRobotNetworkInfoAsync" in workspace and "DownloadRobotArchiveForAiAsync" in workspace, \
        "Folder picker or real robot/PC network preflight missing before log transfer"
    assert "ProtectedData.Protect" in credentials and "DataProtectionScope.CurrentUser" in credentials \
        and "ProtectedData.Unprotect" in credentials and "RobotWifiPasswordBox.Password" in workspace, \
        "WiFi password must be encrypted by Windows and auto-filled from trusted SSID vault"
    wifi_check = workspace.split("private async Task CheckPreferredRobotWifiAsync", 1)[1].split(
        "private void WorkspaceNavigationButton_Click", 1)[0]
    assert "ScanRobotWifiAsync(token)" in wifi_check \
        and "current is null && _workspaceWifiConnected != false" not in wifi_check \
        and "_workspaceWifiConnected == true))" not in wifi_check, \
        "An unknown or empty associated SSID must reach the mower's Wi-Fi scan"
    assert "NetworkInterface.GetAllNetworkInterfaces" in preflight and "SSID" in preflight, \
        "PC receiver interface selection / associated SSID checks missing"
    # 2026-10-13 LUBA2 capture: sysStatus=11 means MODE_READY, not unknown RAW.
    assert '11 => "ГОТОВ"' in workspace_source and '13 => "РАБОТАЕТ"' in workspace_source \
        and '14 => "ВОЗВРАЩАЕТСЯ"' in workspace_source \
        and '19 => "ПАУЗА"' in workspace_source, \
        "Confirmed Mammotion DeviceWorkState mappings missing"
    # Both the read-only latch and END TASK use the same verified classifier.
    # Partial packets must not clear the latch merely because they omit sysStatus.
    task_states = (ROOT / "src/LubaLinkInspector/Services/TaskEndStateVerifier.cs").read_text(encoding="utf-8")
    assert 'snapshot.SystemStatus is { } actualStatus' in workspace_source \
        and 'TaskEndStateVerifier.IsActiveJob(actualStatus)' in workspace_source \
        and '13 or 14 or 19 or 20 or 39 or 45 or 46 or 47' in task_states, \
        "Read-only field mode must track actual Mammotion working state IDs from fresh state RX"
    assert 'HM441[0-9]*$' in profile_source and 'return "LUBA 2";' in profile_source, \
        "HM44102 must display as LUBA 2 family, not raw factory ID"
    assert 'PublishUiPerformanceStatsIfDue' in workspace_source \
        and '// Connection freshness and parent tab headers are already refreshed at 1Hz.' in workspace_source, \
        "WPF performance/status refresh must not repeat at every 200-ms BLE batch"
    assert "LB2P" in decoder and "raw[0] != 2" in decoder \
        and "get_errorcode ACK" in decoder and "ErrorHistoryAck" in decoder, \
        "LB2P identity or type-1 false-history protection missing"
    assert "DriveParkingExitWheelsAsync" in workspace \
        and "ParkingExitMotionTracker" in workspace \
        and "ExitPdtAfterParkingExitAsync" in workspace, \
        "Parking complex test must measure wheel-driven dock departure and exit PDT before PARK"
    assert "QuickMotorLinkCheckButton" in nodes_xaml and "IsEnabled=\"False\" Content=\"FWD / REV + CUTTERS" in nodes_xaml, \
        "Unverified motor impulse must remain visibly disabled, read-only quick check available"
    assert all(name in nodes_xaml for name in (
        "UltrasonicBeamFrontRight", "BumperLeftValueText", "BumperCenterValueText",
        "BumperRightValueText", "RainDropBodyVisual")), \
        "Illustrated sensor zones must show actual per-sensor readings"

    # LUBA 3 HM442 OTA contains LB2PL* submodules also used in the LUBA 2
    # namespace; ensure actual chassis HM442 wins and all live modules are
    # displayed only from genuine robot firmware reports, not manifest inventory.
    firmware_catalog = (ROOT / "src/LubaLinkInspector/Models/Luba3FirmwareReferenceCatalog.cs").read_text(encoding="utf-8")
    robot_model_source = (ROOT / "src/LubaLinkInspector/Models/DiagnosticEvent.cs").read_text(encoding="utf-8")
    for token in ("LB2PLX5MidWare", "LB2PLMCuH5", "HM442MCUGPSH5",
                  "LB2PLWheelG4", "LB2PLFCutterG4", "GnssUM960E",
                  "LubaGnssUM960", "LdMid360", "LdAK1", "BmsBwCd6S5P"):
        assert token in firmware_catalog, f"Missing package-derived HM442 reference: {token}"
    # LUBA 3 capture VA 2.3.31.69 omitted explicit HM442 name but supplied
    # LB2PLX5MidWare + LB2PLMCuH5 + LB2PLWheelG4. Require two distinct
    # genuine firmware-module groups instead of guessing from one prefix.
    assert 'HasLuba3FirmwareSignature' in firmware_catalog
    assert 'linuxPlatform && chassisOrDrive' in firmware_catalog
    assert 'HasLuba3FirmwareSignature(components.Select(x => x.Name))' in decoder
    assert 'HardwareProfile = luba3FirmwareVerified ? "LB2PL" : hardware?.Name' in decoder
    assert '["LB2PL"] = Profile("LB2PL", "LUBA 3", 3' in profile_source
    assert 'Profiles.Keys.OrderByDescending(key => key.Length)' in profile_source
    assert 'code == "HM442" || code == "LB2PL"' in profile_source
    assert 'profile.HardwareCode == "LB2PL"' in workspace
    assert 'if (!IsVisible) return;' in (
        ROOT / "src/LubaLinkInspector/NodesWindow.xaml.cs").read_text(encoding="utf-8")

    assert 'component.Name?.Contains("HM442"' in decoder
    assert 'FirmwareModules = components' in decoder
    assert 'IReadOnlyList<RobotFirmwareComponent>? FirmwareModules' in robot_model_source
    assert 'Luba3FirmwareModulesGrid' in nodes_xaml
    nodes_code = (ROOT / "src/LubaLinkInspector/NodesWindow.xaml.cs").read_text(encoding="utf-8")
    assert 'ApplyFirmwareModuleSnapshot(snapshot)' in nodes_code
    assert '_lastFirmwareModuleFingerprint' in nodes_code
    assert 'incompatibleWithHm442' in profile_source
    assert 'return "LUBA 3";' in profile_source
    # The reference is not an inventory of parts installed on every mower.
    assert 'live.Where(x => !string.IsNullOrWhiteSpace(x.Name))' in firmware_catalog

    # Each firmware status snapshot can include the same hardware code.
    # Rebuilding the robot identity/catalog/history on WPF for every packet
    # caused >1s telemetry flush stalls while the technician scrolled.
    assert "var desired = RobotProfileCatalog.Resolve(_robot.Profile.ProductName, snapshot.HardwareProfile);" in workspace
    assert "desired.HardwareCode, _robot.Profile.HardwareCode" in workspace
    assert "slow segments: {_lastTelemetryFlushSlowSegments}" in workspace
    nodes_code = (ROOT / "src/LubaLinkInspector/NodesWindow.xaml.cs").read_text(encoding="utf-8")
    assert 'string.Equals(_robotIdentity.ProductName, identity.ProductName' in nodes_code
    assert 'string.Equals(_robotProfile.HardwareCode, profile.HardwareCode' in nodes_code

    event_names = {
        element.attrib[event]
        for element in main_xaml.iter()
        for event in ("Click", "SelectionChanged")
        if event in element.attrib
    }
    for event_name in event_names:
        assert re.search(rf"\b{re.escape(event_name)}\s*\(", code_behind), \
            f"Missing XAML event handler: {event_name}"

    assert 'x:Name="ForensicDownloadButton"' in nodes_xaml_source \
        and "DownloadForensicArchiveRequested" in (ROOT / "src/LubaLinkInspector/NodesWindow.Forensic.cs").read_text(encoding="utf-8") \
        and "CancelForensicDownloadRequested" in (ROOT / "src/LubaLinkInspector/RobotWorkspaceControl.xaml.cs").read_text(encoding="utf-8") \
        and "DownloadFullArchiveForForensicAsync" in (ROOT / "src/LubaLinkInspector/RobotWorkspaceControl.xaml.cs").read_text(encoding="utf-8"), \
        "Full archive download-and-analyze is not connected to Forensic Lab"
    forensic_window = (ROOT / "src/LubaLinkInspector/NodesWindow.Forensic.cs").read_text(encoding="utf-8")
    assert 'Header="Дата / сессия"' in nodes_xaml_source \
        and 'Header="Перезарядок"' in nodes_xaml_source \
        and 'Header="ОШИБКИ ВЫБРАННОЙ СЕССИИ · ПО АГРЕГАТАМ"' in nodes_xaml_source \
        and 'x:Name="ForensicShowEmptyCheckBox"' in nodes_xaml_source \
        and 'ForensicShowEmptyChanged' in forensic_window \
        and 'ForensicFindingsGrid_SelectionChanged' in forensic_window \
        and 'result.Sessions' in forensic_window and 'error.Assessment' in forensic_window \
        and 'new System.Windows.Forms.OpenFileDialog' in forensic_window \
        and 'new System.Windows.Forms.SaveFileDialog' in forensic_window \
        and 'dialog.ShowDialog(this)' not in forensic_window \
        and 'incident.Original' not in forensic_window \
        and 'item.Original' not in forensic_window, \
        "Forensic UI must show chronological session diagnostics with per-unit faults, safe dialogs and no raw excerpts"
    positioning = (ROOT / "src/LubaLinkInspector/Services/PositioningConnectChecking.cs").read_text(encoding="utf-8")
    positioning_ui = (ROOT / "src/LubaLinkInspector/NodesWindow.PositioningConnect.cs").read_text(encoding="utf-8")
    assert 'Header="CONNECT CHECKING · RTK / GNSS / VISION"' in nodes_xaml_source \
        and all(f'x:Name="{field}"' in nodes_xaml_source for field in (
            "RtkCcFusionText", "RtkCcRtkText", "RtkCcSatellitesText",
            "RtkCcQualityText", "RtkCcModeText", "RtkCcReferenceText",
            "RtkCcLoraText", "RtkCcVisionText", "RtkCcBrightnessText")) \
        and "UpdatePositioningConnectChecking(snapshot, now)" in nodes_code \
        and "PositioningConnectChecking.Evaluate" in positioning_ui \
        and "Weak/Good" in positioning \
        and "Wi-Fi" not in positioning and "Bluetooth" not in positioning, \
        "Positioning-only RTK Connect Checking controls, live model wiring or verified RAW safeguards are missing"
    forensic = (ROOT / "src/LubaLinkInspector/Services/LocalForensicAnalyzer.cs").read_text(encoding="utf-8")
    forensic_ui = (ROOT / "src/LubaLinkInspector/NodesWindow.Forensic.cs").read_text(encoding="utf-8")
    assert 'x:Name="ForensicLabTab"' in nodes_xaml and 'x:Name="ForensicIncidentsGrid"' in nodes_xaml \
        and "LocalForensicAnalyzer" in forensic_ui and "ForensicIncidentsGrid_SelectionChanged" in forensic_ui \
        and "ForensicEvidence" in forensic and "CountBlackBoxTopicsAsync" in forensic, \
        "Local forensic incident explorer / evidence parser is missing"

    for xaml_name, code_name in (("NodesWindow.xaml", "NodesWindow.xaml.cs"),
                                 ("ErrorsWindow.xaml", "ErrorsWindow.xaml.cs")):
        xaml_path = ROOT / "src/LubaLinkInspector" / xaml_name
        window = ET.parse(xaml_path)
        window_code = (ROOT / "src/LubaLinkInspector" / code_name).read_text(encoding="utf-8")
        if xaml_name == "NodesWindow.xaml":
            window_code += "\n" + (ROOT / "src/LubaLinkInspector/NodesWindow.Forensic.cs").read_text(encoding="utf-8")
            window_code += "\n" + (ROOT / "src/LubaLinkInspector/NodesWindow.SchematicInspector.cs").read_text(encoding="utf-8")
        window_events = {
            element.attrib[event]
            for element in window.iter()
            for event in ("Click", "SelectionChanged", "TextChanged", "MouseDoubleClick")
            if event in element.attrib
        }
        for event_name in window_events:
            assert re.search(rf"\b{re.escape(event_name)}\s*\(", window_code), \
                f"Missing {xaml_name} event handler: {event_name}"


if __name__ == "__main__":
    try:
        check_vectors()
        check_project()
    except AssertionError as error:
        print(f"FAIL: {error}")
        sys.exit(1)
    print("PASS: protocol vectors, XML and restricted-control boundary verified")
