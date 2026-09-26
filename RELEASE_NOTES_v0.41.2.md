# LUBA Service Lab v0.41.2

## Motor actuator dispatch fix based on live 0.41.1 captures

Two real captures from Luba-VS8EKG4G showed continuous read-only PDT telemetry
(`wheelShow`, `knifeShow`, `liftMotorShow`) but no actuator TX at all:
no `wheelSet`, `knifeSet` or `liftMotorSet` was emitted during the failed test session.
Therefore the failure was before BLE actuator transport, in UI/preflight dispatch.

Changes:
- removed stale BMS/wheel UI timestamp as a hard actuator-start interlock;
- wheel test now uses one safety confirmation instead of two sequential confirmations;
- after confirmation, the UI explicitly transitions to `sending wheelSet` / `sending knifeSet`;
- actuator preflight still blocks real safety conditions: disconnected BLE, confirmed charging,
  low SOC, conflicting active actuator, or known work/return state;
- added `UI` records to capture JSONL for actuator REQUEST / BLOCKED / DISPATCH for
  Cutting, Wheels and Lift, including relevant state values;
- added explicit UI error when a NodesWindow actuator event handler is unexpectedly not connected;
- lift presets/slider now expose a visible handler error instead of silently returning;
- physical start confirmation remains read from matching `knifeShow` / `wheelShow` telemetry
  after actuator TX.

This build is intended to make the next live test unambiguous:
either a `knifeSet`/`wheelSet`/`liftMotorSet` TX is visible in the capture,
or the capture contains an `ACTUATOR BLOCKED` UI marker with the exact reason.
