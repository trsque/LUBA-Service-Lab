"""Fail early on missing real WPF controls, damaged text and missing event declarations."""
import re
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
SRC = ROOT / "src" / "LubaLinkInspector"
X = "{http://schemas.microsoft.com/winfx/2006/xaml}"
EVENTS = {
    "Click", "Checked", "Unchecked", "SelectionChanged", "ValueChanged",
    "TextChanged", "Loaded", "Unloaded", "Closing", "Closed", "MouseDown",
    "MouseUp", "PreviewMouseDown", "PreviewMouseUp", "MouseLeftButtonDown",
    "MouseLeftButtonUp", "PreviewMouseLeftButtonDown", "PreviewMouseLeftButtonUp",
    "KeyDown", "PreviewKeyDown", "LostFocus", "SizeChanged", "MouseMove",
    "MouseEnter", "MouseLeave", "PreviewMouseWheel", "PasswordChanged",
    "ScrollChanged", "Drop", "DragOver", "DragEnter", "DragLeave",
}
REQUIRED = {
    "MainWindow.xaml": {"RobotTabStrip", "AddRobotButton", "SelectedWorkspaceHost", "DemoButton"},
    "RobotWorkspaceControl.xaml": {"NavigationColumn", "NavMonitorButton", "NavSystemsButton"},
    "NodesWindow.xaml": {"SystemMonitorTab", "ElectronicsBatteryCard", "BatterySohText",
                         "DischargePowerChart", "TestingLabTab", "ElectronicsModuleCards",
                         "UltrasonicAutoPollCheckBox", "FrontBumperAutoPollCheckBox",
                         "DashboardPowerChart", "ForensicLabTab"},
}
FORBIDDEN = {"RobotWorkspaceControl.xaml": {"NavBatteryButton"},
             "NodesWindow.xaml": {"BatteryDiagnosticsTab"}}
errors = []
for path in sorted(SRC.glob("*.xaml")):
    try:
        root = ET.parse(path).getroot()
    except ET.ParseError as exc:
        errors.append(f"{path.name}: malformed XML: {exc}")
        continue
    names = {node.get(X + "Name") or node.get("Name") for node in root.iter()}
    for missing in sorted(REQUIRED.get(path.name, set()) - names):
        errors.append(f"{path.name}: missing actual named element {missing}")
    for obsolete in sorted(FORBIDDEN.get(path.name, set()) & names):
        errors.append(f"{path.name}: obsolete named element {obsolete}")
    event_names = {value for node in root.iter() for key, value in node.attrib.items()
                   if key.rsplit(".", 1)[-1] in EVENTS and re.fullmatch(r"[A-Za-z_]\w*", value)
                   and value not in {"True", "False"}}
    partials = sorted(SRC.glob(path.stem + ".*.cs"))
    code = "\n".join(p.read_text(encoding="utf-8-sig") for p in partials)
    for event in sorted(event_names):
        if not re.search(r"\b(?:void|Task)\s+" + re.escape(event) + r"\s*\(", code):
            errors.append(f"{path.name}: no method declaration for event {event}")
for name in ("App.xaml", "MainWindow.xaml", "MainWindow.xaml.cs",
             "NodesWindow.xaml", "NodesWindow.xaml.cs",
             "RobotWorkspaceControl.xaml", "RobotWorkspaceControl.xaml.cs"):
    source = (SRC / name).read_text(encoding="utf-8-sig")
    for number, line in enumerate(source.splitlines(), 1):
        if re.search(r"\?{4,}|\ufffd", line):
            errors.append(f"{name}:{number}: possible lossy character conversion")
if errors:
    print("\n".join("FAIL: " + error for error in errors))
    sys.exit(1)
print("PASS: WPF XML, real required controls, event declarations and text integrity")
