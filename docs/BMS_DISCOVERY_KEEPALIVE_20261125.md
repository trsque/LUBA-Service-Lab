# v0.61.98 — same-robot Discovery recovery

Observed in VAMNCL6A 0.61.97: PDT53 sent 16:30:10.797; BLE loss 16:31:01.790; Discovery released isolation 16:31:02.324; link recovered 16:31:04.396; background MCU Log GATT disposed 16:31:04.438; reconnect 16:31:07.696. Idle timeout remains a hypothesis, not a confirmed robot firmware defect.

- Read-only regular battery request 130/46 every 10 seconds during isolated idle Discovery. Experimental PDT requests are never replayed.
- Preserve isolation on transport interruption. Stop/drain ordinary polling at admission and start paused loops; prevent initial AGC and automatic Wi-Fi check while isolated. Reconnect only uses existing BLE sync and read-only state report before paused polling restarts. Safety/active mode releases isolation and disables keep-alive. Actual physical disconnect still reconnects normally.
- Capture same workspace and saved BLE address across reconnect, per-event observed generation; exact-session cross-generation matches labeled as research, not promoted to LIVE. Stale queued decoded packets from old generations are rejected.
- Connected RX estimate is sampled on the one-second loop and not a count of actual received bytes. Wall-clock window retained. Reconnect markers forwarded to Discovery export.
- No changes to critical STOP or active watchdog. Actual Windows/robot BLE stability and cell telemetry remain unverified.
