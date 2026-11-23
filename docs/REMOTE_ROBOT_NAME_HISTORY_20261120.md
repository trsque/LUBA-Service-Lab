# Remote Device Name history (2026-11-20)

## Requested behavior

- The **Удалённая проверка робота** Device Name input retains lookup names between
  application restarts in `%LOCALAPPDATA%/LUBA Service Lab/Settings/remote-robot-names.json`.
- Only actual submitted valid lookup values are persisted (not every keystroke).
  Persist on submission even if remote service login/API later fails.
- Stored names are case-insensitively de-duplicated and sorted by recent searches.
- Keyboard focus or click in an empty field opens the complete history below
  the input; typing narrows matches without sending any server query.
- The currently **connected** BLE robot is inserted as the top green highlighted
  option (even if never searched), with a visible “ПОДКЛЮЧЁННЫЙ” label. It is
  not permanently stored just by connecting.
- The connected robot's label is dynamically resolved at popup opening, so
  connection changes do not accidentally show a stale disconnected unit.
- Select a suggestion by one click, or ArrowDown + Enter. The name fills the
  textbox but no server request is sent until Find/Refresh or Enter in input.
- Searches are case-insensitive for prefix/substring; prefix results rank
  before substring hits, and current connected robot ranks first when matching.
- Dark popup, scrollable if many saved robots. A missing/invalid JSON file
  does not prevent remote lookup; no credentials or server responses are stored.

## Tests and release policy

`tools/RemoteRobotNameHistoryRegression` tests JSON persistence, restart,
case-insensitive deduplication, filtering and current-robot priority.

`tools/verify_remote_name_history_ui.py` checks the event wiring, popup and
source binding, and ensures the persistence happens before API calls.

Only the isolated validation workflow builds for compilation/tests. The
Windows release workflow excludes the experimental branch. No new EXE was
published.
