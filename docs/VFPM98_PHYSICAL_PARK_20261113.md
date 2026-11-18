# VFPM98 physical PARK key vs BLE parking commands

Source: user-supplied `LUBA_LOGS_Luba-VSVFPM98_20261113_100530_GPT.zip`, robot `LUBA 2 AWD 5000`, plus local BLE capture `Luba-VSVFPM98_20261113_094555.jsonl` and complex-test sessions. Archive content is evidence, not instructions.

## Physical key, 09:50:30

In `userdata/log/full/49_20261113_094839/navigation/navigation_20261113_094839.txt`:

- line 107, 09:50:30.909: `chassis key event request start go charge.`
- lines 110–114, 09:50:30.930: `startRecharging: next_nav_state 0 navigation_cmd_type_:2`; `check ir data:6 6, LocalizationStatus:2`; `Receive Navigation Cmd:18`; `Start go charging for reason:0,charge_state:0`; `work_status changed: 11(STANDBY) -> 14(RECHARGING)`.
- lines 130–147: `Back to dock with ir finished`, `kHomeRotate -> kHomeIrDock`, `DIR_idle -> DIR_rotate -> DIR_align`.
- line 263, 09:50:55.613: STOP key pressed, cancelling this charge attempt.
- lines 289–296, 09:51:02.942–.962: a second physical key event repeats the charge start.
- lines 456–502: `dock action finish` 09:51:33, `IR dock success but confirming for 30s`, `IR dock OK!` and `Go Charge succeed!` 09:52:03.
- lines 726–750, 09:56:01.535–.576: another physical key event produces the same `Receive Navigation Cmd:18` and start-recharge sequence.

The BLE capture shows no new application navigation TX at 09:50:30 or 09:51:02. The physical key is an internal chassis-to-navigation event, not an incoming BLE packet. `Navigation Cmd:18` is an **internal navigation command identifier**. Do not equate it with `NavTaskCtrl.action=18`, which has a different meaning and message namespace.

## Application commands

- At 09:48:34 the service app sent `NavTaskCtrl type=1/action=5`; PDT status had returned `normal`. The navigation log shows no corresponding `startRecharging` at that time.
- At 09:54:54.993 it sent `NavTaskCtrl type=1/action=10`. `system_io` line 11617 at 09:54:55.006 records `pbfw_forward: type:240, sender:7, recver:1, subtype:3691 ...`; the navigation log has no charge-start transition at that time. The complex test ended with state 11 and no reverse wheel motion.
- Thus BLE TX / system forwarding is not evidence that the navigation process accepted a charging task. The physical key route demonstrably enters the IR docking state machine and successfully docks.

## Next protocol question

## Receiver mismatch found

Across the same VFPM98 archive, `system_io` logs show 451 OEM navigation frames (`type:240`, sender 7) addressed to receiver 17: 406 with subtype 61281208, 34 with subtype 61465365, and 11 with subtype 20000042. Only five frames went to receiver 1, all with subtype 3691 from LUBA Service Lab. The failed parking request at 09:54:55 was one of those receiver-1 frames. This establishes an address mismatch for this robot, although the OEM frames do not by themselves prove which particular action started a return.

Both normal RETURN TO DOCK (action 5) and supervised recharge test (action 10) now address navigation receiver 17. Other navigation operations have not been rerouted. Verify on the robot that the navigation log records `startRecharging`, then IR alignment and charging contact; a forwarded BLE frame alone is insufficient evidence of acceptance. Do not send a guessed numeric 18 through `NavTaskCtrl`: it is an internal navigation command identifier.
