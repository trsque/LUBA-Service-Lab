# LUBA Service Lab v0.40.1

Hotfix for multi-robot tab service tooltip startup crash.

- Removed unsupported `ToolTip.StaysOpen = false` from the dynamically created WPF robot-tab tooltip.
- Robot tab warranty/service hover tooltip keeps standard WPF ToolTip lifetime behavior.
- No BLE/PDT or telemetry protocol behavior changed.

- Raised the main robot status/header row from 68/60/44 px to 82/74/60 px so the enlarged BLE/Wi-Fi/4G/VIO/LiDAR/RTK indicators and labels are no longer clipped.
