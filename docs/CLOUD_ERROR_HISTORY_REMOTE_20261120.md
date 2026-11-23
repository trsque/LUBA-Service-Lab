# Cloud history integration in v0.61.76 (20 Nov 2026)

## Remote robot check
- Two tabs: **Общая информация** (unchanged profile data) and **Ошибки**.
- One Find/Refresh action starts both read-only cloud queries and binds the data to its original Device Name.
- Errors columns: Code, localized Date/Time, Description. **No Solution column.**
- Subsequent searches clear both tables; generation checks and request cancellation prevent previous devices' data from leaking into a newly selected robot.

## Date/time display
- Explicit ISO 8601 offset/UTC and Unix 10/13-digit timestamp values convert to Windows local time, including DST.
- Kit 4.11.2 naive timestamp format `yyyy-MM-dd HH:mm:ss` contains **no timezone field**. Keep the received wall-clock time and format as `dd.MM.yyyy HH:mm:ss`; do **not** add an unverified UTC+8 or UTC shift. Source value preserved in CreateTime for troubleshooting.
- Invalid timestamps remain visible verbatim in remote display, rather than inventing a date.

## История ошибок
- **Получить с сервера** (no manual device-name input) now calls `MammotionServiceClient.GetCloudErrorHistoryAsync` for the **currently BLE-connected robot's** exact Device Name. BLE must be connected to establish which robot is selected; the error *data* is fetched only from Mammotion Service.
- The post-connect automatic loader also reads **Mammotion Service**, not robot memory.
- Cloud events are projected into the existing graph/statistics/filter widgets and labelled MAMMOTION_CLOUD; manufacturer catalog supplies node classification, Kit description supplies error name.
- Legacy BLE packets may still populate existing local archive/notifications, but never overwrite the cloud History page or initiate its refresh.
- Failed/slow server responses show status; no pretend zero errors; request generation and Device Name binding prevent mixing devices.

## Verification
- `tools/CloudErrorHistoryRegression` tests timestamp parsing and Kit data fields.
- `tools/verify_cloud_error_history_integration.py` asserts the two tabs, absence of Solution in remote Errors, and no BLE history retrieval in workspace.
- Before declaring field success, compare live Kit and Service Lab history for the same Device Name. No credentials are embedded or logged by this feature.

## Dark control theme
Global WPF styles now own the selected and hover chrome for TabItem, ComboBox and their list items. The native Windows TabItem template was responsible for a white selected header with light text; a shared dark template fixes all windows, including remote robot tabs. Error History's local white ComboBox filter styles inherit the shared dark theme. DatePicker and context-menu backgrounds are dark for consistency. Existing RobotSelectorStyle custom template remains unchanged.
