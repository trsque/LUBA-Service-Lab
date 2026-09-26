# LUBA Service Lab v0.41.3

## Actuator read-only latch fix

- Fixed the false read-only interlock visible on real VS8EKG4G: an unknown/not-yet-decoded system status is no longer treated as proof that a mowing task is active.
- A stale inferred ReadOnlyFieldMode is now cleared as soon as live telemetry proves the robot is stationary, even when PDT is already active.
- Manual Cutting, Wheels and Lift commands release only this false inferred latch after safety checks for charging, known work/return states, wheel motion and cutter rotation.
- Lift preset/slider and lift-cycle use the same live safety gate and emit ACTUATOR REQUEST / BLOCKED / MODE RELEASE / DISPATCH markers.
- Real active work, charging, wheel motion or cutter rotation still block actuator control.
