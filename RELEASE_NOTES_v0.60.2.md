# LUBA Service Lab v0.60.2 — Positioning Connect Checking

## Delivered
- New positioning-only **CONNECT CHECKING · RTK / GNSS / VISION** panel at the top of the existing RTK / VIO / LiDAR page, inspired by the manufacturer's MamoSuite view. No cellular, Bluetooth or Wi-Fi panels are added.
- Live derived positioning status from confirmed RTK FIX/FLOAT, VIO quality and INS sensor-fusion state, clearly labeled as the application's evaluation rather than an OEM Fusion Good equivalent.
- Five real GNSS satellite counts from regular robot reports or, when fresh, PDT_INFO 7: R / BL1 / BL2 / CL1 / CL2.
- Rover/base signal quality raw codes from rpt_rtk/PDT_INFO 7 shown without claiming a Weak/Good mapping. RTK mode raw field is shown without falsely assigning Antenna Over Datalink.
- RTK reference correction health based on FIX/FLOAT plus known correction age <= 10; distinguishes evidence of current corrections from the actual physical status of the RTK base.
- LoRa ID and received connection status shown separately; unknown RAW connection codes are never considered proof of an active radio link.
- Vision Positioning shown from live VIO quality status; Brightness shown as a raw robot value, since Good/Weak brightness thresholds are not verified.
- Refreshes both on regular positioning snapshots and newly received PDT_INFO 7, including limited support for PDT-only satellite values. Resets stale live telemetry, including all colored statuses, to NO DATA.

## Safety and fidelity
- The provided MamoSuite screenshot is a UI/field reference, not a live data source for our app.
- OEM enums/thresholds for R/B quality, mode, link and brightness remain intentionally undecoded until independently validated from protocol evidence. Never claim Good or Weak based solely on byte values.
- All checking is read-only and existing RTK controls/charts/AGC diagnostics are retained.

## Tests
- Regression covers confirmed RTK FIX+VIO+INS, five satellite counts, correction-age link, FLOAT and degraded VIO, PDT-only counts, RAW field safety and stale-data clearing.
- Windows CI and publish required before providing a direct executable.