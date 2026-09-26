# LUBA Service Lab v0.41.5

## Live-current calibration
- Cutting UI no longer exposes raw `lKMCur/rKMCur`.
- User-facing left/right cutter current is `abs(KMCur) × 7.0` (experimental BMS-calibrated DC-current estimate).
- Cutting current graphs overlay left calculated current, right calculated current and absolute total BMS current.
- Phase current, cutter voltage, motor/MOS temperature and extended state remain explicitly `N/A / transport path unresolved`; absence is not interpreted as hardware non-support.

## Wheel drive balance
- Wheel current is `N/A` on this live transport; BMS-derived per-wheel estimates are no longer presented as measured wheel current in Wheels/Field Monitor.
- `WLine` is removed from the user-facing diagnostics.
- `WAng` is exposed as angular drift in rad/s and °/s.
- New Drive Balance card calculates left/right averages, side delta, balance %, LF↔LR and RF↔RR mismatch, and individual wheel deviation. No OK/WARN thresholds are assigned yet.

## RTK / AGC / LoRa
- PDT60 `rover_agc` L1/L2/L5 is routed directly into the existing RTK and Field Monitor progress bars.
- Separate firmware RTK probe UI is hidden; PDT10 raw scalar remains backend/capture-only until its meaning is confirmed.
- Mammotion Kit MessageBus 38/27 LoRa register is decoded as a one-byte length followed by four little-endian UInt16 values. Validated vector `08 64 03 06 00 00 00 D6 C4` -> `868.6.0.50390`.

## BMS and state integrity
- Detailed type252 BMS data is persistently merged with lightweight PDT46 so cycles, design capacity, cells, temperatures and FW/HW are not erased by a shorter fast packet.
- LoRa-only RobotSnapshot updates no longer replace full robot state. This removes the periodic false `ПОДКЛЮЧЁН` state and disappearing Wi-Fi/4G/RTK/VIO/LiDAR indicators during LoRa refresh.
- State/BMS caches are cleared only on real disconnect/workspace reset.

## Firmware debug UI cleanup
- User-facing firmware debug blocks for RTK/GNSS, sensors/chassis and charging diagnostics are hidden. The useful BMS detailed readout remains visible as an auto-updated consolidated battery-telemetry card without a manual probe button. Backend probes/capture remain available for reverse engineering.
- Station temperature PDT68 remains an automatically consumed live value. PDT47/48/62/67/92 replies remain captured but are not falsely labeled unsupported while their numeric payloads are unresolved.
