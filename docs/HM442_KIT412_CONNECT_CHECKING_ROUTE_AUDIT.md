# HM442 Connect Checking — Mammotion Kit 4.12.6.0 route audit

Date: 2026-10-30.

## Provenance and access limitation

The user's latest OEM installer was `4.12.6.0.exe` (226,581,210 bytes), uploaded 2026-10-29.
The original was already statically extracted in `docs/MammotionKit_4.12.6.0_analysis.md`,
with installer SHA-256 `7e2be82b7b4e496e602c728002a763b1e2bd824c19d9d61502b26d67c7cecad7`.
The original installer could not be re-materialized for this follow-up, so this audit
cross-checks that previous extraction against the actual user-provided
`Luba-VAMNCL6A_20261030_110742.jsonl` and current Service Lab source.
Do not claim a second binary extraction or a live HM442 validation from this patch.

## Routes

The *outer* request for the confirmed OEM read-only GET is LubaMsg type 244
(`MctlSys.to_dev_msgbus`), sender 7; the inner command, subcommand,
and **receiver** together form the route identity.

| Purpose | OEM inner command | Target | User live log | Outcome |
|---|---|---|---|---|
| HM442 IMU self-report | 128/4 | 13 | 11:08:04.425 TX, 11:08:04.428 RX `status:OK` + ax/ay/az/gx/gy/gz | eligible for scoped status+axes firmware PASS on explicit GET |
| HM442 LiDAR gap-angle | 130/110 `gap_angle: %d` | 13 | 11:08:03.653 TX, RX `0` | UNVERIFIED (missing named field) |
| HM442 LiDAR PPS | 130/110 `sync_status: %d` | 13 | 11:08:04.046 TX, RX `0` | UNVERIFIED (missing named field) |
| Wheels, passive | 130/24 `wheelShow` | 1 | speeds, temperatures and currents observed | telemetry only, no actuator PASS |
| Cutters, passive | 130/25 `knifeShow` | 1 | speeds, temperatures and currents observed | telemetry only, no actuator PASS |
| Lift, passive | 130/43 `liftMotorShowEnable` | 1 | height 70 mm observed | position only, no motor PASS |
| BMS, chassis | 130/46 | 1 | battery level and voltage observed | telemetry only, no battery health PASS |
| HM432-only temperature/MOS subcommands | 130/114,93,115,112,116,95 | 1 | **not qualified for HM442** | do not poll HM442 |
| HM432 station temperature | 130/69 | 1 | `pdt_charge_station_tempture:0` in HM442 telemetry | not a validated temperature PASS |

Separately, the app's `PDT_INFO 54` request uses *another* outer LubaMsg
route, type 252, target 13, with a session-correlated PDT request.
In the supplied LUBA3 trace it was sent at 11:07:55 (and later again)
without an authoritative `PDT_*` result. The OEM Kit 4.12.6.0
HM442 self-check route documented for IMU/LiDAR is direct MessageBus;
PDT_INFO 54 is **not a prerequisite** of those explicit GET tests.
Its missing reply is NOT proof of failure of any controller.

## Root cause and software change

Before this patch, the Connect Checking button **always waited for the
unresponsive PDT_INFO54 route first**, even for HM442, before running the
confirmed per-component Kit 4.12 read-only GETs. This added repeated
8-second timeouts/backoff and misleading `PDT54 NO RESPONSE` context.

For known HM442 only, Connect Checking now runs the model-scoped direct OEM
read-only GET batch **without issuing PDT_INFO54 first**. Other robot
families retain the existing route. PASS/FAIL still requires actual
model-qualified, explicitly requested factory criteria and a fresh
correlated answer. Bare transport ACK, LiDAR scalar zero, motor telemetry,
or absent messages cannot become PASS. No actuator motion, SET, DONE or
state-changing tests were added.

## Remaining limitation

This does **not** make every factory Connect Checking row PASS.
For HM442 many items (motors, buttons, bumpers, etc.) require
interactive/motion factory procedures or a different validated OEM test
that cannot safely be inferred from passive telemetry. Such rows stay
NO DATA / unverified instead of fabricating PASS.
