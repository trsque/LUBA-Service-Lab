# LUBA Service Lab v0.41.7

- Added live automatic decoder for MessageBus PDT `128/4` IMU telemetry.
- Confirmed live fields: `status`, `id`, `stamp`, `temp`, `ax`, `ay`, `az`, `gx`, `gy`, `gz`.
- Routed IMU telemetry into the existing Electronics/IMU live card and realtime chart.
- Added canonical IMU aliases for acceleration and gyro axes.
- Updated firmware registry evidence to supplied Luba-VS 1.30.31.10 where applicable.
- No actuator protocol changes.
- Phase-current fields remain unexposed until a live response containing those fields is captured; firmware strings alone are not treated as measured telemetry.
