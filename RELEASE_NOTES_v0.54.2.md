# LUBA Service Lab v0.54.2 — END TASK + mower Wi-Fi picker (TEST)

## Wi-Fi network selection from the robot's header icon

- The header Wi-Fi icon opens a dropdown with **the mower's own BLE Wi-Fi scan**. The scan comes from firmware's `DevNet.toapp_wifiscan`, not Windows' Wi-Fi adapter.
- Select a discovered 2.4 GHz-capable SSID, enter its password in a masked box, and click **Подключить робот к Wi-Fi**.
- OEM protobuf commands: `DevNet.todev_wifiscan` (field 34, request id), `DevNet.todev_wificonnect` (field 32, WPA password and station mode), with `toapp_wifiscan` (35) and `toapp_wificonnect` (33) responses.
- The device's firmware reports connection codes (success, incorrect password, AP missing and so on). The app also tries to check the current robot-reported Wi-Fi status/SSID after success. **A positive BLE write alone is never reported as successful network connection**.
- **Sensitive-data safety**: the outgoing Wi-Fi connection packet containing the password is never added to the application's TX HEX capture or logs. The password is cleared from the UI after each attempt, not saved in the application.
- BLE is required for scanning/provisioning; a PC's list of access points is never misrepresented as robot-discovered networks. Some older models/firmwares may not support the documented ESP command; show timeout instead of inventing results. LUBA 2 is a 2.4 GHz Wi-Fi device.

## END TASK — isolated test button at bottom of Electronics

- Added **END TASK** at the bottom of `Электроника` **only**; the rest of the proposed Electronics redesign and removal of the MamoSuite tab are still queued and NOT included in this version.
- Uses `NavTaskCtrl(type=1, action=4)`, as found in OEM MamoSuite and corroborated by the independent PyMammotion cancellation command. `action=5` remains the separate PARK command.
- Requires an explicit operator confirmation warning about ending an in-progress mowing task. Blocks execution in read-only mode, when disconnected, or during active drive/cutter/auto-map test control.
- Separately reports the raw navigation ACK and **actual subsequent robot task/status telemetry**; if a fresh idle/docked state transition is not shown it reports INCONCLUSIVE instead of claiming END TASK succeeded.
- Nothing auto-parks, starts blades, deletes history or auto-executes this command.

## Verification scope

- Compile/build and source/protocol tests must pass on Windows CI before deployment.
- **First live hardware test still required** for target mower firmware, Wi-Fi scan/provisioning interoperability, navigation controller ACK and work-state transitions.
- The Wi-Fi command schema was cross-checked against `mikey0000/PyMammotion` `proto/dev_net.proto` and `mammotion/commands/messages/network.py`. OEM app supports Wi-Fi network selection, while precise model variants are hardware-dependent.
