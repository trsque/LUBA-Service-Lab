# Adaptive Workshop Stress Test v2 (bench only)

## Scope and safety

This implementation is ONLY for a stable service workshop stand, with wheels and cutting system safely isolated from people, cables and surfaces. It does not add any autonomous field navigation, ground-load simulation, unknown PDT opcodes, independent wheel-side controls, or independent cutter RPM commands.

All commands use existing verified motor test APIs. A whole wheel group and the whole cutter group can be stopped separately; control of one wheel or one knife alone is NOT verified.

Critical battery, temperature, lift/tilt, BLE, motor-driver and emergency safeguards remain in place. A cancelled test still sends safe stop commands. A successful STOP packet is not the same as proof of physical stop; real workshop verification is mandatory.

## Eight-stage adaptive stand plan

1. PREPARE — passive baseline with actuators off
2. RAMP-UP — conservative wheel acceleration and cutting motor activation
3. VARIABLE LOAD — bounded speed waves, pauses, limited reversal, ON/OFF knife cycles
4. COMBINED PEAKS — short combined load windows subject to configured limits
5. SUSTAINED LOAD — controlled heat soak with frequent observation
6. RETEST — repeat bounded allowed profiles after warm-up
7. COOLDOWN — actively stop motors, observe recovery
8. COMPLETE — final metrics and telemetry archive

The planned wheel command is bounded by the existing max-speed slider. Thermal headroom progressively derates wheel command over the final 10 C approaching existing safety limits. Cutters are inhibited at very low headroom. This does NOT bypass the preexisting hard limit or request unsupported cutting RPM.

Ordinary robot firmware messages remain timestamped warnings or informational events. After a confirmed persistent motor stall, the supported WHEEL or CUTTING actuator group is isolated; other safe groups may continue. Any inability to issue its STOP escalates to the existing fail-safe abort. Hazardous BMS, temperature, tilt/lift, control-loss or unsafe lift behavior still stop active load.

The visible LIVE LOAD number is a command-based index, not physical wheel torque or measured motor power.

## New WPF overview

The 2A layout revision makes the session, four wheel cards, two independent cutting cards, electronics temperatures, power/deck readings, and two mini-plots the primary viewport. Firmware probe detail and the duplicate stage ribbon are collapsed into one detail expander. The chart control's preferred minimum height is set to the actual compact height so its internal measure cannot silently expand each mini-plot to 380 px. The two knives sit side by side, and available temperatures form a horizontal strip.

Visual inspection of the local WPF build at 1536×816 showed all four wheels, both knives, the temperature strip, both mini-plots and latest notice without scrolling. This viewport is smaller than the requested 1649×928; that provides a conservative layout check, although hardware telemetry and DPI variants still require validation. No actuator was started for this inspection.

The owner approved the visual preview and requested a new test EXE. Version 0.61.21 is reserved for the revised 2A dashboard; physical bench validation is still pending.

Four wheel cards show speed (m/s), motor phase-current (RAW, NOT calibrated A), temperature. No wheel RPM.
Two separate cutting cards show measured RPM, phase current RAW, temperature.
Additional read-only data include deck position, battery SOC/current/voltage, temperatures CPU, IMU, eMMC, LiDAR and battery, when real confirmed telemetry exists. Missing readings are shown as a dash instead of an invented zero.

Two compact charts show real motor-phase RAW records and actual temperatures. Existing full-resolution source charts and forensics event/session collection remain available inside an expanded advanced diagnostic pane. Session anomalies have an immediately visible last-event banner. Main stress settings and safety thresholds stay available in a collapsed configuration pane.

All visuals are implemented with existing WPF/.NET 8 controls; no external UI framework and no firmware modifications.

## Modified files

- Services/BenchStressPlanner.cs — deterministic bounded 8-stage pure planner
- RobotWorkspaceControl.xaml.cs — planner integration, group isolation, derating and command-exception safety
- NodesWindow.xaml.cs — live overview binding, eMMC when available, isolation events and warning notices
- NodesWindow.xaml — profile/graphs in optional expanders, compact primary dashboard
- Controls/BenchStressOverview.cs — neon WPF motor/cards/mini charts
- tools/BenchStressPlannerRegression — portable stage and safety regression
- .github/workflows/adaptive-workshop-stress-v2.yml — actual Windows WPF build and guardrail test

## Verification and release gate

GitHub Actions run 42210555001: ALL CHECKS PASSED. This includes offline planner regression, protocol safety verifier, UI architecture verifier, live capture verifier and Windows x64 WPF build.

There is no verified on-device test, installer or published Windows EXE in this change. Do not merge or release to production until controlled stand validation with a known robot proves actual STOP, voltage/current/temperature fault handling, timing and sensor-freshness behavior. The physical scale of MotorPhaseCurrent is unresolved and never labeled A in the new dashboard. Existing source may still contain legacy current labels in advanced detail panels, which need future calibration.
