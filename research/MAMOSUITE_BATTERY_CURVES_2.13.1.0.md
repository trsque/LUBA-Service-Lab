# Battery discharge reference data from MamoSuite 2.13.1.0

Source: user-provided `MamoSuite_2.13.1.0.apk`. The app contains 13 files under
`assets/flutter_assets/component_module/debug_tools/assets/json_files/battery/sample/`.
Each contains exactly 100 ordered `[x, y]` integer pairs. Identical copies occur
under `packages/debug_tools/`. The extracted points and per-file SHA-256 hashes are
in `src/LubaLinkInspector/Assets/MamoSuiteBatteryCurves.json`; the source APK hash is
recorded there too. `tools/verify_battery_reference_curves.py --apk <file>` checks
every point against the original. For 12 profiles, the APK also contains a dense
file in the parent `battery/` directory, sampled every 2 X units; every one of the
100 sample points is present verbatim in that file. HM442-9.4AH has no dense file
in this APK.

## Axis interpretation and limits

- Y is very likely battery SOC in percent: all 13 series stay within 0–100 and
  decrease monotonically from 97–100 toward 1–12. This is an inference from the
  data shape and battery context, not an OEM axis label.
- X is very likely elapsed discharge time in seconds: it starts at zero; dense
  files advance in steps of two; end values 5,188–19,146 correspond to about
  1.4–5.3 hours if interpreted as seconds. The 100-point files preserve the same
  coordinates. The APK contains no axis metadata in these JSON files. This unit
  remains an inference until confirmed by MamoSuite UI or executable code.
- No file specifies load, motor duty cycle, temperature, pack age, cutoff rule,
  or test protocol. Therefore the data are reference *shapes*, not a validated
  normal range, capacity measurement, or SOH criterion. A discharge session with
  different loads cannot be failed against these points.

HM442-9.4AH (LUBA 3) has 100 points, from `[0,100]` to `[7470,9]`.
If X is seconds, this spans 2 h 04 m 30 s. The sample file is the only HM442
curve shipped in this APK. LUBA 2 battery selection needs confirmed battery
model/capacity; the robot generation alone is not enough.

The application now embeds all 13 sample curves through
`BatteryReferenceCurveCatalog`. The catalog validates point count, X order and
SOC bounds; it never issues a health verdict from this reference alone.
