# LUBA Service Lab — Future Changes

## Complex Test · Parking & charging start

### Confirmed field issue
- On the **first cycle**, the complex test does not successfully send/execute the command that should make the robot start parking / return to the charging station.
- The technician has to initiate the **first parking manually**.
- After that first manual parking completes, the automated sequence works: the robot leaves the station and then parks again by itself, including the following charge-start flow.

### Planned investigation
1. Trace the very first parking command from UI click through the complex-test state machine, command dispatch, BLE TX log and robot acknowledgement.
2. Compare the first cycle with the second automatic cycle to identify which initialization/state/command differs.
3. Check whether the first command is:
   - never emitted;
   - blocked by a precondition/state guard;
   - emitted before PDT/service/robot state is ready;
   - sent with the wrong initial state/sequence;
   - acknowledged but ignored by the robot.
4. Add an explicit **TX confirmation + RX acknowledgement + state-transition timeout** for the initial parking step.
5. If the first command is not confirmed, retry only the parking-start command safely instead of forcing the technician to trigger it manually.
6. Preserve the already-working subsequent sequence: **exit station → park → charging starts**.
7. Record a dedicated timeline in the test result: requested parking, command TX, acknowledgement, motion start, dock detected, charge detected.
8. Validate on a real robot from a clean session/reconnect, because the bug is specific to the first cycle.
