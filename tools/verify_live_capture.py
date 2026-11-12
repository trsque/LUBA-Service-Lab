#!/usr/bin/env python3
"""v0.45 verified-capture regressions. Contains SANITIZED fixture data only."""
from pathlib import Path
import re

root = Path(__file__).resolve().parents[1]
reader = (root / "src/LubaLinkInspector/Protocol/ProtocolDecoder.cs").read_text("utf-8")
service = (root / "src/LubaLinkInspector/Services/BleRobotClient.cs").read_text("utf-8")
window = (root / "src/LubaLinkInspector/NodesWindow.xaml.cs").read_text("utf-8")
markup = (root / "src/LubaLinkInspector/NodesWindow.xaml").read_text("utf-8")
workspace = (root / "src/LubaLinkInspector/RobotWorkspaceControl.xaml.cs").read_text("utf-8")
build = (root / ".github/workflows/windows-build.yml").read_text("utf-8")

for label, content, token in [
    ("protocol", reader, "ParsePdtInfoNumericValues"),
    ("protocol", reader, "kv.Groups[\"value\"].Value.Trim()"),
    ("BLE", service, "PdtInfoReceived?.Invoke(decoded.PdtInfo)"),
    ("robot workspace", workspace, "ApplyPdtInfoObservation"),
    ("automatic electronics PDT4 probe", window, '"pdtinfo:4"'),
    ("automatic electronics poll", window, 'RunElectronicsFastProbeTickAsync'),
    ("RTK", window, 'case 7:'),
    ("AGC", window, 'case 60:'),
    ("battery", window, "RefreshBatteryDiagnosticCards"),
    ("battery distributed cards", markup, 'x:Name="BatteryIdentityText"'),
    ("four wheel statuses", markup, 'x:Name="WheelDriverStatusText"'),
    ("cutting group", markup, 'x:Name="CuttingDriverStatusText"'),
    ("direct EXE", build, "gh release upload"),
]:
    assert token in content, f"FAIL: {label} missing {token}"

assert 'x:Name="BatteryRawGrid"' not in markup and 'x:Name="BatteryRawStatusText"' not in markup, \
    "FAIL: obsolete visible PDT_INFO 53 raw Battery block remains"
assert 'Header="Firmware Cutter PDT 25 · полный live readout" Margin="0,0,0,10" Visibility="Collapsed"' in markup, \
    "FAIL: Firmware Cutter PDT 25 technical panel is visible"

# Mirror the source's WHOLE-VALUE-only numeric rule. Dotted versions/IP hex and
# free-form text must never become fake telemetry numeric 868, 17016 or 0.
numeric = re.compile(r"^[-+]?(?:[0-9]+(?:\.[0-9]+)?|\.[0-9]+)(?:[eE][-+]?[0-9]+)?$")
keys = re.compile(
    r"(?P<key>[A-Za-z_][A-Za-z0-9_./-]*)\s*[:=]\s*(?P<value>.*?)(?=\s+[A-Za-z_][A-Za-z0-9_./-]*\s*[:=]|$)",
    re.S,
)
fixtures = [
    ("lora_id:868.7.1.5152 lora_connection_status:0 rtk_status:1 rtk_connect_state:0 rtk_rover_stars:32",
     {"lora_id": "868.7.1.5152", "rtk_rover_stars": "32"}),
    ("cur_net:1 wifi_ssid:Workshop Guest Wifi wifi_mac:aa:bb:cc:dd:ee:ff wifi_rssi:-42 wifi_ip:0xc0a80122",
     {"wifi_ssid": "Workshop Guest Wifi", "wifi_ip": "0xc0a80122"}),
    ("net4G_model:Example-EU net4G_revision:17016.1000.00.38.02.17 net4G_sim:1 net4G_connect:0",
     {"net4G_revision": "17016.1000.00.38.02.17", "net4G_connect": "0"}),
    ("MainL1:53 MainL2:64 MainL5:63",
     {"MainL1": "53", "MainL2": "64", "MainL5": "63"}),
]
for payload, expected in fixtures:
    parsed = {m.group("key"): m.group("value").strip() for m in keys.finditer(payload)}
    for name, wanted in expected.items():
        assert parsed.get(name) == wanted, f"FAIL: {name} => {parsed.get(name)!r}, expected {wanted!r}"
    nums = {k: float(v) for k, v in parsed.items() if numeric.fullmatch(v)}
    assert all(k not in nums for k in ("lora_id", "wifi_ip", "net4G_revision", "wifi_ssid"))
    if "MainL1" in expected:
        assert (nums["MainL1"], nums["MainL2"], nums["MainL5"]) == (53, 64, 63)

# Live VS57GPQ8 2026-10-07: MamoSuite Connect Checking is exactly PDT_INFO 54
# and the response is a single PDT data container with repeated field-1 strings.
connect_rows = [
    "PDT_4G:FAIL", "PDT_4G_HUB:FAIL", "PDT_WIFI:PASS", "PDT_CAMERA:PASS",
    "PDT_MCU:PASS", "PDT_IMU:PASS", "PDT_IR:NONE", "PDT_BMS:PASS",
    "PDT_DEVICE_RTK:PASS", "PDT_LEFT_MOTOR:PASS", "PDT_RIGHT_MOTOR:PASS",
    "PDT_LORA:PASS", "PDT_ENCODER:PASS",
]
assert 'messagesInItem' in reader and 'field.Number == 1' in reader, \
    "FAIL: repeated PDT_INFO dataMsg rows can be collapsed to the first value"
assert 'PDT_INFO 54' in service and 'TimeSpan.FromSeconds(8)' in service, \
    "FAIL: live-confirmed Connect Checking type/timeout missing"
for row in connect_rows:
    key = row.split(":", 1)[0]
    assert f'"{key}"' in window or key in reader, f"FAIL: Connect Checking row {key} is not represented"

assert "actions/upload-artifact" not in build, "FAIL: exhausted Actions artifacts quota path was restored"
assert "LUBA Service Lab.exe" in build and "LubaLinkInspector.exe" in build, "FAIL: branded Windows release EXE or apphost missing"
print("PASS: v0.45 lossless PDT INFO, RTK/AGC, BMS and direct EXE guardrails")
