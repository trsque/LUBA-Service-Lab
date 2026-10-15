# LUBA Service Lab v0.56.5 — LUBA 3 LB2PL identity and UI responsiveness hotfix

## Why this build
Analysis of genuine Luba-VAG25P2T BLE capture from v0.56.3, FW **2.3.31.69**, showed:
- BLE connection and real responses worked: state, firmware, wheel/cutter telemetry, BMS, IMU and PDT_INFO.
- The installed module inventory contains **LB2PLX5MidWare, LB2PLX5Bsp, LB2PLMCuH5, LB2PLWheelG4 and LB2PLFCutterG4**, but not an explicit `HM442` name in captured frame strings. v0.56.4 favored literal HM442; with LB2PL-only responses it could therefore leave the profile UNKNOWN or retain an incorrect cached LUBA 2 identity.
- One instrumented UI telemetry update took **1037 ms**, of which **1027 ms** was `robot_state`. This is direct evidence of a slow update, not proof that every freeze has the same cause.
- On one early lift request, a factory `ok` returned but the next sample still showed 70 mm. Later in the capture, **25 mm, 45 mm and intervening heights were independently observed**; the lift is capable of moving. A single ACK is not proof that a movement command has completed at the requested position.
- At 17:37 on that same capture, the cutter command `knifeSet 1` was accepted and left/right measured RPM rose to roughly 2700/-2700 **several seconds later**. Under-one-second blade impulses would neither establish successful spin-up nor ensure physical stop. Do not enable unsafe unverified automated cutter pulse testing.

## Fixes in this version
- Recognize LUBA 3 **LB2PL** hardware when genuine firmware report contains independently observed X5-platform **and** LB2PL H5-MCU/motor-driver module families; keep HM442 preference when explicitly reported. Avoid interpreting a single shared LB2P-like name as complete hardware proof.
- The model/profile catalog now resolves the more specific `LB2PL` *before* `LB2P`. Generation 3 enables the actual verified LUBA 3 feature family. Stale LUBA 2 product names from older local/server caches are ignored when the live LUBA 3 module signature is confirmed; persist corrected family label.
- Compare LUBA 3 firmware inventory with the known VA 2.3.31.69 package when verified by the LB2PL X5/MCU signature, not only by a literal HM442 module.
- Preserve live firmware-confirmed hardware profile if an unrelated legacy Mammotion Kit model lookup returns an absent/stale model.
- Avoid duplicate parent workspace header re-layout on each normal system snapshot (1Hz connection health tick already performs it).
- Defer allocating and assigning LUBA 3 firmware-module DataGrid items while the separate diagnostic window is hidden; rebuild when visible and a genuine snapshot arrives.

## Validation boundaries
- This version does **not** change lift motor control. The log records actual lift movement and multiple height setpoints later in the session; early ACK-only responses can precede physical position changes. Confirm actual final height and movement timing on hardware before declaring success or failure.
- Do not treat firmware ACK alone as proof of motor motion.
- UI responsiveness improvements require checking on the user's Windows machine with the same LUBA 3 and long capture; automated CI only validates compile/regression structure, not physical robot behavior.
- Quick physical wheel+cutter pulse mode remains **disabled** pending proof of reliable independent stop, blade guarding and firmware watchdog.

## Source test
New v0.56.5 regressions require verified LB2PL family signature, precedence over LB2P, protection from stale LUBA2 labels and hidden-grid deferral.
