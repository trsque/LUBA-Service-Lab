"""Regression for Mammotion cloud-only history UX and remote lookup tabs.

Fail fast when a later feature reintroduces BLE error-history reads, an old
solution column in the remote Errors tab, or stale robot mixing.
"""
from pathlib import Path

root = Path(__file__).resolve().parents[1]
remote_xaml = (root / "src/LubaLinkInspector/RemoteRobotWindow.xaml").read_text(encoding="utf-8")
remote_code = (root / "src/LubaLinkInspector/RemoteRobotWindow.xaml.cs").read_text(encoding="utf-8-sig")
nodes_xaml = (root / "src/LubaLinkInspector/NodesWindow.xaml").read_text(encoding="utf-8")
nodes_code = (root / "src/LubaLinkInspector/NodesWindow.xaml.cs").read_text(encoding="utf-8")
workspace = (root / "src/LubaLinkInspector/RobotWorkspaceControl.xaml.cs").read_text(encoding="utf-8")
cloud = (root / "src/LubaLinkInspector/Services/MammotionCloudErrorHistory.cs").read_text(encoding="utf-8")
regression = (root / "tools/CloudErrorHistoryRegression/Program.cs").read_text(encoding="utf-8")

assert '<TabItem Header="Общая информация">' in remote_xaml
assert '<TabItem Header="Ошибки">' in remote_xaml
errors = remote_xaml.split('<TabItem Header="Ошибки">', 1)[1].split('</TabItem>', 1)[0]
assert 'RobotErrorGrid' in errors
assert 'Binding Code' in errors
assert 'Binding LocalTimeText' in errors
assert 'Binding Description' in errors
assert 'Solution' not in errors
assert "GetRemoteRobotProfileAsync" in remote_code
assert "GetCloudErrorHistoryAsync" in remote_code
assert "request != _requestGeneration" in remote_code

assert 'ErrorHistoryDeviceNameBox' not in nodes_xaml
assert 'ErrorHistoryDeviceNameBox' not in nodes_code
assert 'История ошибок · Mammotion Service' in nodes_xaml
assert 'Текущий BLE-робот' in nodes_xaml
assert 'RequestedHistoryDeviceName' not in nodes_code
assert 'MAMMOTION_CLOUD' in nodes_code
assert "SourceLabel" in nodes_code

assert '_nodesWindow.ErrorHistoryRequested += async () =>' in workspace
assert '_nodesWindow.ShowAndActivate(OwnerWindow, "history");' in workspace
assert 'await RefreshErrorHistoryAsync(showFailure: true);' in workspace
assert '_mammotionService.GetCloudErrorHistoryAsync' in workspace
assert 'BuildCloudErrorSnapshot' in workspace
assert 'RefreshCombinedErrorHistoryAsync(name, showFailure: false, generation)' in workspace
assert 'await RefreshCombinedErrorHistoryAsync(_connectedDevice.Name, showFailure, generation)' in workspace
assert '!_robot.IsConnected || _connectedDevice is null' in workspace
assert 'expectedConnectionGeneration != Interlocked.Read(ref _connectedRobotGeneration)' in workspace
assert 'RequestedHistoryDeviceName' not in workspace
assert '_robot.RequestErrorHistoryAsync()' in workspace
assert 'MergeErrorHistorySources' in workspace
assert 'ROBOT_MEMORY+MAMMOTION_CLOUD' in workspace
assert 'unique errors' in workspace
assert 'Source: "MAMMOTION_CLOUD"' in workspace
assert 'SourceLabel: "MAMMOTION_CLOUD"' in workspace

assert 'TimeZoneInfo.Local.GetUtcOffset' in cloud
assert 'DateTimeOffset.TryParse' in cloud
assert 'DateTimeOffset.FromUnixTimeMilliseconds' in cloud
assert 'unzoned Kit timestamp preserves its wall clock' in regression
print("Cloud history remote/errors UI and no-BLE-request regression passed.")
