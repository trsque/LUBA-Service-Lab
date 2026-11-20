"""Static guardrails for remote Device Name history and connected-first popup.

UI tests do not require live BLE or a Mammotion service login.
The .NET regression verifies persistence, dedupe, case-insensitive filtering,
and connected-first ordering using a temporary history file.
"""
from pathlib import Path
root = Path(__file__).resolve().parents[1]
xaml = (root / "src/LubaLinkInspector/RemoteRobotWindow.xaml").read_text(encoding="utf-8")
code = (root / "src/LubaLinkInspector/RemoteRobotWindow.xaml.cs").read_text(encoding="utf-8-sig")
workspace = (root / "src/LubaLinkInspector/RobotWorkspaceControl.xaml.cs").read_text(encoding="utf-8-sig")
store = (root / "src/LubaLinkInspector/Services/RemoteRobotNameHistoryStore.cs").read_text(encoding="utf-8")

assert 'DeviceSuggestionsPopup' in xaml
assert 'DeviceSuggestionsList' in xaml
assert 'DeviceSuggestionsList_PreviewMouseLeftButtonUp' in xaml
assert 'DeviceNameBox_GotKeyboardFocus' in xaml
assert 'DeviceNameBox_TextChanged' in xaml
assert 'DataTrigger Binding="{Binding IsConnectedRobot}" Value="True"' in xaml
assert '"#165A50"' in xaml
assert 'MaxHeight="310"' in xaml
assert 'RefreshSuggestions(open: true)' in code
assert 'CommitSuggestion' in code
assert 'RemoteRobotNameSuggestions.Filter' in code
assert 'TryRemember(deviceName, out var saveWarning)' in code
assert code.index('TryRemember(deviceName, out var saveWarning)') < code.index('GetRemoteRobotProfileAsync(deviceName, token)')
assert '() => _robot.IsConnected ? _connectedDevice?.Name : null' in workspace
assert 'RefreshConnectedRobotHint()' in workspace
assert 'AppPaths.In("Settings", "remote-robot-names.json")' in store
assert 'File.Move(temp, _path, overwrite: true)' in store
assert 'StringComparer.OrdinalIgnoreCase' in store
assert 'IsConnectedRobot' in store
assert 'Password=' not in store
assert 'AccessToken=' not in store
print("Remote Device Name suggestion UI, connected priority and persistence guardrails passed.")
