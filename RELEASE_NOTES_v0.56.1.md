# LUBA Service Lab v0.56.1-test — LUBA 2 naming, READY status and UI responsiveness

**Based on actual v0.56.0 on-robot capture at 11:37–11:47, 2026-10-13.**

## Fixes
- The Mammotion Kit factory label `HM44102` now appears as the **LUBA 2** family in the workspace, with robot BLE identifier displayed separately. This hardware factory code does **not** prove whether the unit is AWD 3000/5000/10000; the app will not invent an exact retail variant.
- Corrected work-state IDs using the manufacturer DeviceWorkState enum: `11 = MODE_READY` ("ГОТОВ"), `13 = WORKING`, `14 = RETURNING`, `15 = CHARGING`, `19 = PAUSE` and others. In v0.56.0 `RAW 11` was caused by an obsolete 0–8 mapping. Updated read-only/working-state gates to the real numeric IDs rather than inappropriate 3/4/5/7/8 values.
- Reduced redundant WPF work: the main robot header/connection panel no longer performs a *full* network/freshness/header refresh on every 200ms incoming telemetry batch; its existing 1Hz timer is authoritative. The BLE performance panel is drawn at most once per second rather than five times. WPF state updates and actual streamed motor/IMU/BMS telemetry remain at their existing cadence.
- Added rate-limited `UI PERFORMANCE` markers to the local capture when telemetry flush or 1Hz header refresh exceeds 120ms. This enables measured WPF-stutter investigation on real hardware instead of assuming the request rate is the cause.

## Log evidence
- User capture from 11:37:20–11:47:01 is from **v0.56.0** (not v0.55.0).
- 13,111 JSONL events in about 580.5 seconds (8,387 raw FF02 frames, 3,243 decoded RX, 1,467 TX, 13 UI, one META); 400 system-state RX samples all report status 11. BLE stays active during the recording.
- The app actually receives per-wheel and both cutter motor telemetry; their presence means robot motor diagnostic response exists, but a stream alone does not prove motor is mechanically sound.
- v0.56.0 already ships the batch of Electronics redesign, archive Wi-Fi preflight and folder selection, conditional MINI preservation, secure SSID password memory and read-only Motor Health check. Those are preserved in this hotfix.

## Hardware validation and known limitations
- CI compile/static tests validate source compatibility; only the customer's Windows real-time observation can confirm the 1-second freeze has been eliminated. If it recurs, upload a new capture and look for `UI PERFORMANCE` markers; a Windows ETW or WPA trace may then help distinguish layout, GC, anti-malware and disk contention.
- The recorded command acknowledgements for `get_errorcode` do not provide the full type-2 persistent error ring for LB2P; previous v0.56.0 reports this as ACK-only, not empty history. No speculative firmware requests were added.
- This version does **not** enable risky on-ground subsecond cutter/wheel pulses without a verified independent device-side stop expiry or equivalent safe stopping protection.
