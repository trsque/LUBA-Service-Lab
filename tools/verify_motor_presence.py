#!/usr/bin/env python3
"""Regression guardrails for disconnected motor false-PASS bug (v0.45.1)."""
from pathlib import Path

root = Path(__file__).resolve().parents[1]
nodes = (root / "src/LubaLinkInspector/NodesWindow.xaml.cs").read_text("utf-8")
xaml = (root / "src/LubaLinkInspector/NodesWindow.xaml").read_text("utf-8")
ble = (root / "src/LubaLinkInspector/Services/BleRobotClient.cs").read_text("utf-8")
workspace = (root / "src/LubaLinkInspector/RobotWorkspaceControl.xaml.cs").read_text("utf-8")
models = (root / "src/LubaLinkInspector/Models/DiagnosticEvent.cs").read_text("utf-8")

required = [
    (models, "WheelMotorValidationSnapshot", "per-wheel validation model"),
    (ble, "WheelMotorValidationReceived", "active wheel validation event"),
    (ble, "validation.AllFourMoving", "all-four active criterion"),
    (ble, 'new[] { "lf", "rf", "lb", "rb" }', "four wheel channels"),
    (ble, "minimumMeasuredSpeed", "measured-motion threshold"),
    (workspace, "ApplyWheelMotorValidation(validation)", "workspace event forwarding"),
    (nodes, 'SetConnectionInfo(dot, text, "RX"', "neutral passive motor state"),
    (nodes, "PDT_INFO 4 state=1 НЕ означает", "state=1 safety warning"),
    (xaml, "Код 1 НЕ подтверждает подключение мотора", "raw state UI warning"),
]
for content, token, label in required:
    assert token in content, f"FAIL: missing {label}: {token}"

for forbidden in [
    'SetConnectionCheck(dot, text, fresh && valuesAvailable ? true : null',
    'PASS = актуальные измерения, не проверка работоспособности под нагрузкой.',
]:
    assert forbidden not in nodes, f"FAIL: passive wheel telemetry can still generate PASS: {forbidden}"

# The prior group-level predicate (one motor OR any current) must not short-circuit
# direct wheelShow confirmation. Each wheel must be evaluated from the same active RX.
confirm = ble[ble.index("private async Task<bool> ConfirmWheelMotorsRunningAsync"):
              ble.index("private void ResetCuttingTelemetry")]
assert "if (WheelMotorsAreRunning()) return true;" not in confirm,     "FAIL: active wheel validation still accepts any previous moving wheel"
assert 'moving[prefix] = speed is not null' in confirm
assert "Math.Abs(speed.Value) >= minimumMeasuredSpeed" in confirm

print("PASS: disconnected wheel cannot receive passive PASS; active PASS requires LF/RF/LB/RB motion feedback")
