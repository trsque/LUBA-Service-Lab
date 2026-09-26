# LUBA Service Lab v0.40.5

## Build hotfix
- Fixed CS0104 in `RemoteRobotWindow.xaml.cs`: the warranty-row brush now explicitly uses `System.Windows.Media.Brush`, avoiding the `System.Drawing.Brush` / `System.Windows.Media.Brush` ambiguity.


## Firmware-derived PDT registry
- Added a central PDT command registry based on reverse engineering of Luba-VS 1.30.29.26 H723 firmware.
- Firmware-confirmed IDs: 10 RTK, 24 Wheels, 25 Cutting, 46 Battery, 47 Rain, 48 Tilt, 60 Rover AGC, 62 Station IR, 67 Charger/Other Circuit, 68 Station Temperature and 92 Chassis Angle.
- Discovery confidence is separated from transport readiness. Newly discovered IDs are not transmitted until their BLE request payload is validated.
- Lift remains on the existing transport-validated sub 43 path, but is explicitly marked as not yet firmware-ID-confirmed for 1.30.29.26.
- Wheel/Cutting/Battery/AGC protocol builders now reference the central registry instead of duplicated numeric constants.

## Charging station temperature
- Firmware-confirmed sub 68 is now the canonical station-temperature request.
- LUBA 3 keeps sub 69 only as a compatibility fallback after the 68 request.

## BMS capability profiles
- Added BMS family/capability detection for legacy LubaBMS v1.28, BW 6S4P v2.21, BW 6S2P v3.20 and unknown modern BW variants.
- Native SOH/Cycle/DesignCap capabilities are no longer assumed for every battery.
- Stress Test live BMS card shows the detected BMS profile.

## Remote robot check
- Added Copy buttons next to Device Name and Device SN/Serial Number values.
- Warranty Start/End dates and warranty status are green while warranty is active and red when expired.

## Stress Test
- Added a firmware PDT evidence banner documenting the confirmed read-only modules and the actuator safety boundary.
