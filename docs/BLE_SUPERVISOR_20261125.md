# v0.61.99 — shared idle BLE transport supervisor

The v0.61.98 Discovery run maintained Windows Connected but ceased receiving FF02 notifications. Successful writes are not proof of RX. Root cause of stopped notifications is still unknown.

- One default-enabled workspace supervisor for idle Live/Service and the passive Discovery window. Normal successful traffic substitutes for extra heartbeat; if TX or RAW RX is idle for ten seconds, attempt one lightweight 130/46 read. No separate Discovery heartbeat loop.
- Two no-RX probes plus at least twenty seconds without FF02 trigger one serialized, low-priority same-value Notify/Indicate CCCD rewrite (three-second cancellation budget), without removing the event handler or writing None. Verify by actual RAW RX; send a read-only probe after repair. If still silent for at least 30 seconds and at least 8 seconds after re-arm, use ordinary GATT reset (60-second cooldown).
- Do not treat dropped queue admission as a probe. Do not add idle traffic during actuator/field, archive, priority diagnostics, or history transactions; preserve original active 8-second decoded telemetry watchdog, real disconnect path and STOP. Cancellation on manual disconnect/shutdown or loss of admission.
- Discovery continues across same-robot reconnect as before, now reports separate sampled connected and fresh-RAW time (fresh <=10 s); not a claim of lossless data.
- Actual FF02 recovery needs validation on Windows and hardware; cannot guarantee zero physical RF/robot/OS dropouts. No merge to another branch or stable production release.
