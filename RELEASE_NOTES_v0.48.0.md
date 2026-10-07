# LUBA Service Lab v0.48.0

## UI cleanup requested from field use

This release removes technical/duplicate panels from the normal service workflow while keeping their decoding/logging paths available internally.

### Motor tests
- Wheel test: hides **Firmware Wheel PDT 24** panel.
- Cutter test: hides the separate **PDT_INFO 4 cutter group state** line; the useful knife test/RPM-current panel remains.
- Lift test: hides **Firmware Lift handler** panel.
- Charging test: hides **Firmware charging diagnostics** panel. Confirmed station temperature remains visible in the normal charging temperature card.

### Electronics
- Hides **Confirmed module responses**.
- Hides **Firmware BMS**.
- Hides **Maintenance / Usage**.
- Hides **Firmware sensors / chassis**.
- Hides **Telemetry performance**.
- Hides all Electronics charts for now.
- Adds a dedicated **Ultrasonic Sensors** card with Front Left / Front Right / Left / Right RAW values from live-confirmed PDT_INFO 4.
- Existing useful MCU/IMU/network cards remain.

### MamoSuite Connect Checking
The old technical table is replaced by compact service cards:
- node number
- node name
- direct MamoSuite hardware status
- circular indication:
  - green = PASS
  - red = FAIL
  - yellow = NONE / N/A / NO DATA / unresolved

RAW, live/function details and timestamps remain in diagnostics/logging but are no longer shown in the main Connect Checking view.
Internal generic RX labeling is normalized to **TELEMETRY RX**.

### Battery / BMS
Battery becomes the single normal UI location for useful BMS data previously duplicated in Electronics/Firmware BMS.

Visible cards now cover:
- main pack values: SOC, voltage, current, power, charge state
- cells and balance
- temperatures and protection
- battery resource: cycles, design capacity, measured/remain capacity, native SOH when available
- BMS identity: profile, FW/HW, ChemID, SocBQ, battery firmware ID
- charge/FET/limits: CFET/DFET, charge/discharge limits, charge voltage, flags, AFE V/I
- full PDT_INFO 53 RAW table remains available in the Battery section

The Battery live chart is hidden for now; parsing and logging remain intact.
