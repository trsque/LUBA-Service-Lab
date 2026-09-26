# LUBA Service Lab v0.41.4

## Live telemetry ACK/coalescing fix

- Fixed the v0.41.x regression where real wheel/cutter/lift telemetry was visible in JSONL captures but disappeared from the UI.
- Real VS 1.30.29.26 sends a useful numeric MessageBus reply and then a trailing ACK (`ok` / `wheel_motor`) for the same PDT sub-command. ACK-only replies are no longer converted into core wheel/cutting/lift telemetry snapshots.
- UI coalescing now preserves a richer pending numeric sample when a later ACK-only sample for the same node arrives before the 5 Hz visual flush.
- NodesWindow defensively ignores ACK-only wheel/cutting/lift snapshots even if a future decoder exposes one again.
- Robot/BMS/station/node UI streams are applied independently so one experimental renderer cannot suppress all other live telemetry.
- Core wheel/cutter/lift state is applied before rich graph rendering; a graph/UI exception no longer makes basic live values disappear.
- Capture diagnostics now emit `TELEMETRY UI LIVE · <node>` when the first real sample reaches the UI, and throttled `TELEMETRY APPLY ERROR · <node>` markers if a UI renderer fails.
- Actuator control fixes from v0.41.3 are preserved unchanged.
