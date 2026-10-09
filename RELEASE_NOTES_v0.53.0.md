# LUBA Service Lab v0.53.0

## ChatGPT main-log workflow — no OpenAI API

This release changes the previous in-app OpenAI analysis concept to a manual ChatGPT upload workflow.

### Connected robot
- **Prepare robot logs for ChatGPT** asks for a destination folder, downloads the full service archive from the connected robot, unpacks it locally and creates one:
  - `CHATGPT_LOGS_<robot>_<timestamp>.zip`
- The original full service archive is also left in the selected folder.
- No OpenAI API request is made and no API tokens are consumed.

### Existing archive
- **Prepare from existing archive** accepts ZIP/ZST/TAR/GZ or a direct log file.
- The prepared ChatGPT ZIP is created beside the selected source archive.

### What goes into the ChatGPT ZIP
- This is **not a MINI/sampled dataset**.
- Main diagnostic logs are kept in full; individual log lines are not sampled or shortened.
- Original relative directory paths are retained under `logs/` for source/session/time correlation.
- The packager retains text logs, JSON/JSONL/CSV/XML/YAML/config/trace files, RAW telemetry (including mcu_nav/AGLX), supported DB/SQLite/protobuf files and diagnostic binary files with log/telemetry path evidence.
- Clear non-log payloads such as media, executables, fonts and core dumps are excluded.
- Exact byte-identical duplicate files are removed by SHA-256.

### ChatGPT forensic instructions
The ZIP includes:
- `CHATGPT_STARTER.txt`
- `README_CHATGPT.txt`
- `PACKAGE_MANIFEST.json`
- `logs/*`

The starter prompt instructs ChatGPT to:
- inventory all robot nodes;
- determine each file's time range / clock basis;
- rebuild BOOT / WORK / DOCK / CHARGE / SERVICE / RECOVERY sessions;
- correlate all nodes by exact timestamp;
- inspect event windows ±1 s / ±5 s / ±30 s / ±5 min;
- calculate baseline/min/max/median and state transitions;
- detect repeated PRECURSOR → TRIGGER → PRIMARY EVENT → SECONDARY EFFECT → RECOVERY chains;
- preserve timestamp + session + source + node + code/state/value evidence;
- use normal behavior near failures as counterevidence;
- produce PASS/WARNING/FAIL/NO DATA coverage and root-cause ranking.

### Progress
The existing staged progress panel now represents the real local workflow:
1. destination/archive selection;
2. archive download from robot;
3. main archive extraction;
4. nested log extraction;
5. main-log selection;
6. exact duplicate removal;
7. ZIP packaging;
8. ready for ChatGPT.

### ChatGPT handoff
- When packaging finishes, Service Lab:
  - highlights the generated ZIP in Windows Explorer;
  - copies the robot-specific starter prompt to the clipboard;
  - opens `chatgpt.com`;
  - enables **Open folder** and **Open new ChatGPT** buttons.
- The prompt begins with the suggested robot chat title, e.g. `VA32XZEJ · LUBA Service Analysis`.
- ChatGPT itself controls the final UI conversation title; the desktop app does not use undocumented browser automation to force account UI state.

### Full raw archive export
- **Export log archive** remains available separately and saves the original complete robot archive to a user-selected folder.

### Build/privacy
- The Windows build no longer embeds `OPENAI_API_KEY`.
- The dormant API implementation remains source-compatible for now, but the v0.53.0 desktop ChatGPT workflow does not call it.
