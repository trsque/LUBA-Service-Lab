# v0.61.97 — BLE reconnect stability

Evidence: VAMNCL6A 0.61.96 PDT53 capture 15:00:21 TX, last RX 15:01:09, generation changed 15:01:11, remaining 851 s excluded. Cause of original reset not proven.

- Idle watchdog uses actual FF02 arrival in addition to decoded RX; 30 s silence threshold and 60 s cooldown. Existing 8 s active telemetry watchdog and 10 s cooldown remain for actuator/active modes.
- While isolated Discovery waits, suppress forced reset based on idle telemetry silence only. Real disconnect and active safety path remain.
- Brief idle Windows link loss gets 3 s grace before app creates a new GATT session. No grace for safety-critical operation. Old notification ignored if current state already recovered. Polling loops wait during brief gaps, resume with the same transport.
- Reconnect reasons recorded in main capture. No relaxation of actuator controls or STOP. New-generation Discovery capture still excluded, by design; not claimed to solve physical RF/robot resets. Live validation pending.
