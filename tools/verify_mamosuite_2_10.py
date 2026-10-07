#!/usr/bin/env python3
"""Static regressions for the user-supplied MamoSuite 2.10.1 service definitions."""
from pathlib import Path
import json

root = Path(__file__).resolve().parents[1]
registry = (root / "src/LubaLinkInspector/Models/PdtFirmwareRegistry.cs").read_text("utf-8")
decoder = (root / "src/LubaLinkInspector/Protocol/ProtocolDecoder.cs").read_text("utf-8")
workspace = (root / "src/LubaLinkInspector/RobotWorkspaceControl.xaml.cs").read_text("utf-8")
nodes = (root / "src/LubaLinkInspector/NodesWindow.xaml.cs").read_text("utf-8")
xaml = (root / "src/LubaLinkInspector/NodesWindow.xaml").read_text("utf-8")
catalog = (root / "src/LubaLinkInspector/Assets/ErrorCatalog.en.jsonl").read_text("utf-8")

def require(text, token, why):
    if token not in text:
        raise SystemExit(f"FAIL: {why}: missing {token!r}")

# MamoSuite 2.10.1 function_test_config.json safe/read-only definitions.
for token in [
    '"rtk_test", 10', '"station_ir", 6', '"ir_test"',
    '"charge_current_check", 40', '"charging_info", 9',
    "cno avg must be >=43", "car satelites >=90",
]:
    require(registry, token, "service command registry")

for token in [
    '6 => "station_ir"', '40 => "charge_current_check"',
    '62 => "station_ir_legacy"', 'Alias("car_satellites"',
    'Alias("cn0"', '"ir0_pass"', '"ir1_pass"',
]:
    require(decoder, token, "MamoSuite telemetry decoder")

# Error Prompt parity: preserve repeated timestamped fault occurrences and expose ALL/ErrorCode.
require(workspace, "RepeatedRobotEventCaptureInterval", "repeated fault history")
require(workspace, "AddRobotNotification(entry, showToast: changed)", "repeat storage without toast flood")
require(nodes, "ApplyObservedRobotEvents", "observed problem stream")
require(nodes, "_showAllRobotProblems", "ALL/ErrorCode mode")
require(nodes, "IsObservedProblemEvent", "normal work-state exclusion")
require(xaml, 'x:Name="ErrorViewAllButton"', "ALL selector")
require(xaml, 'x:Name="ErrorViewCodesButton"', "ErrorCode selector")
require(xaml, 'Header="Что делать / пояснение"', "error recommendation column")
require(xaml, 'Header="Источник"', "event provenance column")

# The screenshot's two concrete ErrorCodes must exist in the embedded official catalog.
entries = {}
for line in catalog.splitlines():
    if not line.strip() or '"sentinel"' in line:
        continue
    try:
        obj = json.loads(line)
    except json.JSONDecodeError:
        continue
    if "code" in obj:
        entries[int(obj["code"])] = obj
assert 115 in entries, "FAIL: official ErrorCode 115 missing"
assert 1201 in entries, "FAIL: official ErrorCode 1201 missing"
assert "Hall sensor" in entries[115]["name"], "FAIL: 115 is not the wheel Hall-sensor definition"
assert "stuck" in entries[1201]["name"].lower(), "FAIL: 1201 is not robot-stuck"

# Never re-introduce a false current acceptance rule for the lift test.
require(nodes, "Критерия тока в официальном тесте нет", "lift-current provenance")
require(nodes, "Official service criteria: forward Line 0.8…1.2", "wheel acceptance criteria")
require(nodes, "MamoSuite profile 441", "model-aware cutter reference criteria")

print("PASS: MamoSuite 2.10.1 Error Prompt and service-test guardrails verified")
