# TESTING · SERVER ERROR HISTORY · Mammotion Kit

Source: user-provided MammotionKit.zip, bundled Mammotion Kit 4.11.2.0. The screenshot is Kit 4.14.2.0 (not yet verified binary-compatible).
In static analysis the Device Info → Error Code → Inquiry code path invokes `as_get_car_error_code`.
This is the explicit **read-only** after-sale request:

```
POST https://api-asp.mammotion.com/aftersale/repair-tools/report
{"deviceName":"Luba-VSQ8RAPK"}
```

The successful envelope includes top-level `code`, `msg`, `data`.
Each history row uses `code`, `createTime`, `handleList`, preferring `language=en`,
`implication` for Description and `solution` for Solution.

This dedicated query reuses MammotionServiceClient's existing authorization and request signing.
No BLE connectivity required; user provides a Device Name. No wildcard/mutation endpoints enabled.
The generic /report endpoint remains **CATALOG ONLY** to prevent mistaken arbitrary operations.
Each request clears the previous device's rows; timeout, auth failure and unfamiliar JSON
are visible errors, not an invented zero-history result. Server envelope status is read
from the root object only (row `code` is not a server status).
Returned rows are displayed read-only without storing credentials or cloud results on disk.

TESTING sections are WPF Expander panels. Existing END TASK and OEM TX comparison are preserved,
collapsed by default, alongside the new SERVER ERROR HISTORY panel.

Manual acceptance pending: a real authenticated Kit service session with a permitted
Device Name should return the four fields and match Kit Inquiry for the same robot/time range.
Do not claim compatibility with Kit 4.14.2.0 or completeness of server history without that test.
