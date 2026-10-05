# LUBA Service Lab v0.45.1 — disconnected motor false-PASS fix

This release corrects a critical diagnostic assumption discovered by a real technician test: the front-left wheel motor was physically unplugged while `PDT_INFO 4 fl_wheel_motor_state` still returned `1` and passive wheel telemetry still exposed the channel. Therefore neither a state value of 1 nor the mere presence of `130/24` fields can prove that a motor is physically connected.

## Electronics
- Wheel/cutter passive telemetry no longer produces green **PASS**.
- Passive motor cards use neutral **RX**: controller/channel responded, physical motor connection not proven.
- `PDT_INFO 4` motor states remain **RAW**; code 1 is explicitly documented as NOT a motor-presence indication.
- Group/native errors and actual extended error fields still surface as warnings/errors when present.

## Active wheel validation
- `wheelSet` validation now checks **LF, RF, LB and RB separately** from the same direct `wheelShow 130/24` response.
- Each wheel must provide actual measured speed feedback >= 0.05 during the active test.
- One rotating wheel can no longer make the entire wheel test pass.
- The active result is forwarded into Electronics so each wheel is shown PASS/FAIL for a short freshness window, with measured speed and RAW phase current shown as evidence.
- If any wheel does not move, startup fails safely and the error names the missing wheel(s); the existing protective STOP path remains.

## Safety / interpretation
- A driver-board state code, telemetry field presence, zero RPM while idle, or cached/default channel value is not considered proof of a connected motor.
- This test verifies motion feedback, not connector continuity or winding resistance. If firmware itself fabricates encoder speed for a disconnected motor, an additional electrical/load criterion will be needed from a new capture.
- The same passive-health rule is applied to cutter cards: RX is not a functional PASS; cutter functional validation must happen under an active knife test.
