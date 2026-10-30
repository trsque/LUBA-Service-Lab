# Service Control Dashboard v2 — approved LUBA Service Lab UI

Status: **development branch** `feat/service-dashboard-approved-visual-20261030`, PR #66.
Never auto-build the Windows EXE or merge into `main` without the owner's explicit request.

## Design contract
- Match the owner-approved dark OEM / service-control concept as closely as practical within native WPF.
- A six-card summary row, four motor cards, large centered top-down LUBA body, two knife cards and deck lift, right-hand power/thermal/positioning cards, and a three-card action/status/event footer.
- 1410×687 fixed-proportion composition inside a `Viewbox` that can only **scale down**. The old technical scheme is preserved as a collapsed `Expander`; the visible dashboard must not force horizontal scrolling.
- A vector WPF chassis provides a high-detail offline-safe schematic with four independent wheel RX lights. A pixel-faithful photo-realistic mower is **not** yet embedded.
- Robot model / identity / firmware, battery SOC and voltage remain in the workspace header.

## Values must come from real RX, not illustrative numbers

| Visible UI | Source / timestamp | Behaviour without recent data |
| --- | --- | --- |
| Battery voltage / current / SOC | BMS `voltage`, `current`, `level`, tracked per field | `NO DATA` / `STALE` independently |
| Battery power | Product of measured voltage + current; timestamp is older of both | No computed value unless both fields known |
| Mini power chart | Only actual `voltage` in the *current* BMS packet | No synthetic repeating samples |
| Battery / BQ / MOS temps | BMS temp source and independent field timestamps | Muted `NO DATA` / `STALE` |
| Station temperature | StationTemperatureSnapshot and independent timestamp | No assumed 0 °C |
| LF/RF/LR/RR speed/current/temp | Motor RX cache and independent timestamps for `WMSpe/WMCur/WMTemp` | Each field can be `NO DATA` or `STALE`; phase current clearly `RAW` |
| Four wheel gauge animations | Only the respective fresh wheel speed RX | No fake motion on stale temperature-only packets |
| Robot wheel lights | Same source as the corresponding wheel card freshness indicator | Green = fresh RX, amber = stale, gray = no data; **never PASS** |
| L/R cutter RPM/current/temp | Motor/cutter RX cache per motor, `KMSpe/KMCur/KMTemp` with extended variants | No fabricated 0 A / 0 RPM |
| Cutter gauge animations | Direct verified recent RPM | Idle when no recent speed |
| Lift deck height | Existing confirmed height telemetry | `NO DATA` / `STALE` |
| RTK / VIO / INS / LiDAR | Existing positioning and sensor snapshots | Differentiate missing/stale; LiDAR marked N/A on unsupported models |
| Active alerts | Existing active error count | No conclusion of health solely because 0 errors |
| Recent events | Robot notification history and decoded mode transitions | Preserve robot timestamps and error codes |

## Truthfulness and safety
- `LIVE RX` is transport/telemetry evidence, **not** a motor, LiDAR, charging, RTK or safety self-test PASS.
- Explicit `N/A`, `NO DATA`, `STALE`, no sample substitution or cached value promoted to LIVE by an unrelated RX.
- No new motor commands, BLE routing, OEM test calls, or charging commands are introduced by the dashboard.
- Preserve the existing WPF backend, diagnostics and multiple robot workspace isolation.

## Validation and known remaining work
- Automated `tools/verify_ui_architecture.py` and GitHub Lightweight checks validate XAML, control names and safety guardrails.
- These checks do **not** build or render the real Windows WPF app. The actual display on 1366×768 / 1600×900 / 1920×1080 and on LUBA 2 versus LUBA 3 must be reviewed after an explicitly requested EXE.
- The detailed chassis is pure WPF vector, not the exact photorealistic render seen in the initial UI concept.
- User-requested workflow: change code only on explicit instruction; compile/publish EXE only on explicit EXE request; work remains in PR #66 until review.
