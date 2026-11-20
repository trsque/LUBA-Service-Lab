# TESTING · END TASK workshop experiments

Date: 2026-11-20. Base release: v0.61.72-test. Working source version: v0.61.73 (no EXE released yet).

## UI staging policy
New section TESTING is a quarantined experimental workspace. END TASK moved out of Electronics.
Only after supervised on-robot verification should a control migrate to the production area.

## Routes / actions
- NavTaskCtrl { type=1, action=4 } wrapped in MctlNav field 37, LubaMsg type=240, sender=7.
- Explicit routes: Navigation controller receiver 17 (first comparison), historical main controller receiver 1.
- No fallback, automatic receiver cycling, speculative opcodes, or hidden retries.
- Separate MamoSuite Auto Map Run PDT reset action 0. Available only when freshly reported DeviceWorkState 46 (paused mapping); select variant Outdoor RTK (2) or Vision NoStar (16). It is NOT a generic task cancel.
- ACK observer runs without blocking post-TX DeviceWorkState polling; two fresh READY=11 reports indicate a terminal lifecycle state but do not prove disappearance of a job ID or physical motor STOP.

## Evidence and MamoSuite parity
- LUBA 2 VSGAUVB9, firmware 1.30.29.26: past TX action 4 and NO ACK, 18 status=19 RX, task unchanged; hardware profile UNKNOWN. Historical receiver may be wrong.
- LUBA 3 VA32XZEJ, firmware 2.3.31.69: TX action 4, NO ACK, two fresh READY=11 RX, task observed ended.
- Static inspection of MamoSuite 2.13.1.0 APK does not prove the exact same-robot TX sequence. TESTING offline paste/compare recognizes one OEM TX in protobuf or unfragmented BLUFI format (or JSONL line) and reports receiver/field/type/action without transmitting pasted content.
- To establish true parity: capture same robot, same firmware, same active task in OEM MamoSuite (TX+RX+task status), then compare with Service Lab TESTING trace. Capture WORKING, PAUSED 19 and paused mapping 46 separately.
- Keep notes of actual task ID disappearance / official app lifecycle. ACK is not terminal proof.

## Release gate
CI and static regression are necessary but insufficient. Preserve independently effective safety systems and READ ONLY for unrelated motion controls. Do not claim fixed until actual robot validation; do not release a production EXE.
