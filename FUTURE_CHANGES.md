# LUBA Service Lab — Future Changes

> **Актуализировано 2026-10-19. Единое ТЗ и точка входа для следующего чата.**
> Текущая версия исходников в main: **v0.61.1** (после исправления версии сборки; актуальный статус релиза всегда сверять в GitHub Releases).
> Начать в новом чате с **NEXT_CHAT_HANDOFF.md**, затем использовать этот файл как основной backlog.
> **Обновление 2026-10-19 — только ТЗ и handoff.** Код робототехнических команд этим изменением не затрагивается.

## Версия приложения, EXE и релизы — защита от расхождения (дефект 2026-10-19)

### Подтверждённый дефект и причина
- Пользователь сообщил: после установки тестового релиза **v0.61.0-test** внутри LUBA Service Lab в шапке отображается **v0.60.2**, хотя новая функциональность RTK History, END TASK и парковки уже включена в исходники версии 0.61.0.
- Корневая причина **доказана исходным кодом**, а не предположением об устаревшем файле: в `src/LubaLinkInspector/LubaLinkInspector.csproj` были одновременно `<Version>0.61.0</Version>`, `<AssemblyVersion>0.60.2.0</AssemblyVersion>` и `<FileVersion>0.60.2.0</FileVersion>`.
- Текст в шапке устанавливался в `RobotWorkspaceControl.xaml.cs` через `typeof(RobotWorkspaceControl).Assembly.GetName().Version?.ToString(3)`; таким образом приложение правильно показывало **устаревшую AssemblyVersion**, а имя и тег GitHub Release соответствовали другой версии. Нельзя трактовать одно лишь `v0.60.2` в UI как доказательство того, что пользователь запустил старый EXE.

### Уже выполненное исправление
- **PR #48** (`fix/v0.61.1-assembly-version-display`) объединён с `main`: версия поднята до **0.61.1**, устаревшие ручные `AssemblyVersion` и `FileVersion` удалены. .NET SDK теперь выводит версии сборки и файла из одного `<Version>`.
- Windows CI сверяет XML-версию с возможными ручными переопределениями, затем после `dotnet publish` проверяет **сгенерированные assembly-атрибуты** и `FileVersion` фактически опубликованного single-file EXE. Если номера расходятся, публикация блокируется. Не искать отдельную `LubaLinkInspector.dll` после single-file publish: она может быть упакована внутрь EXE.
- Исправление версионирования не меняет управление роботом, электрические/моторные протоколы, RTK-статистику, END TASK или алгоритм парковки. Реальная аппаратная валидация последних функций остаётся обязательной.

### Постоянные требования к следующим версиям (release gate)
1. Единый источник истины — `<Version>MAJOR.MINOR.PATCH</Version>` в `src/LubaLinkInspector/LubaLinkInspector.csproj`. Не закреплять старые `AssemblyVersion`/`FileVersion` независимо от него.
2. Проверять согласованность **всех видимых идентификаторов**: версия проекта, runtime AssemblyVersion в шапке, FileVersion EXE, название выпуска и тег GitHub Release. Для тестового релиза `vX.Y.Z-test` версия внутри приложения — `vX.Y.Z` (суффикс `-test` указывает тип релиза, а не отдельную версию сборки).
3. Если хотя бы один номер расходится — CI **FAIL**, новый EXE не публиковать и не объявлять исправление завершённым. Не ограничиваться успешной компиляцией или наличием подходящего имени файла.
4. Автотест должен распознавать ошибку класса `Version=0.61.0 / AssemblyVersion=0.60.2.0`; для single-file `.exe` валидировать сам EXE и сгенерированные .NET AssemblyInfo вместо предположения о наличии отдельной DLL.
5. При повышении версии создавать различимый релиз (как `v0.61.1-test`), а не незаметно подменять старый бинарник. После загрузки нового EXE проверить версию в шапке и Windows Properties → Details; отличать неверную метку в сборке от запуска копии из старой папки.
6. Зафиксировать успешный CI и ссылку на опубликованный Release **до** сообщения пользователю, что обновлённый EXE доступен. CI и исправление метаданных не доказывают успешность команд на реальном роботе.

### Приёмка
- [x] Исходная причина `0.61.0` против `0.60.2.0` установлена.
- [x] В `main` внесено исправление `v0.61.1` из PR #48.
- [x] Дополнены проверки версий для сборки и single-file EXE в Windows CI (проверка PR #48).
- [ ] На компьютере пользователя запущен **именно новый** `v0.61.1-test` EXE; шапка показывает **v0.61.1**, а свойства файла — **0.61.1.0**. Проверить с фактическим бинарником, не предполагать на основании GitHub CI.
- [ ] На реальном LUBA отдельно проверены RTK History, END TASK и первая парковка по соответствующим разделам ТЗ.

## Статусы и порядок дальнейшей работы (2026-10-16)

| Направление | Что уже есть | Что осталось / приоритет |
|---|---|---|
| **RTK Connect Checking (приоритет №1)** | Базовая позиционная панель v0.60.2: Fusion (оценка приложения), FIX/FLOAT, R/BL1/BL2/CL1/CL2, RAW R/B, RAW RTK Mode, свежесть поправок, LoRa ID/RAW, VIO, RAW Brightness | Проверить живые значения/enum MamoSuite, состояния Weak/Good, mode, RTK base, LoRa, Brightness; история переходов FIX/FLOAT/NONE и стабильности при выезде со станции |
| **Forensic Lab: сессии (№2)** | v0.60.0: сессии по времени, короткие пустые, рабочие интервалы, зарядки, ошибки по LF/RF/LR/RR и официальным кодам | Реальный архив VSB82NWQ, точность границ и хронологии, отдельная подтверждённая длительность работы, надёжный подсчёт зарядок/перезапусков и полнота ошибок |
| **GPT compact log archive** | v0.60.1: из GPT-копии исключаются только MINI/sensorpub/*.raw, всё остальное сохраняется | Приёмочные тесты на живых многосессионных FULL/MINI, целостность, допустимый размер и корректная маркировка частичных архивов |
| **Первый цикл комплексного теста парковки** | Последующие циклы работают | Первое PARK отправляется/подтверждается некорректно, проверить TX/ACK/state с чистого подключения |
| **Electronics END TASK** | Кнопка и существующий механизм | Подтверждённое прекращение действующей задачи, а не просто STOP/ACK; корректные interlock/READ ONLY |
| **Motor Health active pulse** | Безопасный read-only тест | Физические импульсы пока **запрещены** до подтверждения независимого STOP, watchdog, защит и проверки на реальном оборудовании |
| **Глубокий Forensic / сравнение ремонта** | Начальная индексация событий, AGLX и BlackBox topics | Декодер MINI generation-aware, нормализация времени, RPM/current корреляция, SQLite, динамика до/после, отчёт без конфиденциальных данных |

## Complex Test · Parking & charging start

### Proposed first-cycle fix · 2026-10-16 (PR, hardware validation outstanding)
- Replaced legacy `SystemStatus=6` (incorrect charging) and `8` (incorrect returning) with verified DeviceWorkState `15=CHARGING` and `14=RETURNING`. A fully charged robot can report zero current while still in charging state; zero BMS current alone cannot prove it is undocked.
- Preflight actively requests fresh system status, accepts independent fresh BMS charging indicators, and reports **INCONCLUSIVE** rather than a hardware docking FAIL if telemetry is absent. No undock command is sent without positive dock evidence.
- Undock completion requires a post-command non-charging system status, or fresh stopped-charge BMS plus newly observed wheel motion. Expired packets alone cannot satisfy the step.
- A single short-lived, one-shot **RETURN_TO_DOCK (NavTaskCtrl type=1/action=5)** is allowed only following the same BLE session's successful OEM one-touch leave-dock command, even when its autonomous motion transiently activates the service READ ONLY latch; no general unlock of motor or task controls.
- A fresh `RETURNING=14` or later confirmed dock is required after PARK TX; RX action=5 ACK is captured as supporting evidence, not treated as success by itself. No blind automatic PARK resend.
- Standard clean-up does not inject direct wheelSet/knifeSet STOP into autonomous navigation. On uncertain motion, technician observation and the robot's own independent emergency STOP remain essential.
- State freshness from partial snapshots is guarded; LoRa/RTK/BMS-only frames cannot manufacture a status update or clear READ ONLY.
- Windows CI and unit tests prove classifier behavior; **hardware acceptance is still required** from a clean BLE connect with a genuine docked LUBA, first undock, first PARK, contact, steady state, then later cycles. No EXE requested or released.


### Confirmed field issue
- On the **first cycle**, the complex test does not successfully send/execute the command that should make the robot start parking / return to the charging station.
- The technician has to initiate the **first parking manually**.
- After that first manual parking completes, the automated sequence works: the robot leaves the station and then parks again by itself, including the following charge-start flow.

### Planned investigation
1. Trace the very first parking command from UI click through the complex-test state machine, command dispatch, BLE TX log and robot acknowledgement.
2. Compare the first cycle with the second automatic cycle to identify which initialization/state/command differs.
3. Check whether the first command is:
   - never emitted;
   - blocked by a precondition/state guard;
   - emitted before PDT/service/robot state is ready;
   - sent with the wrong initial state/sequence;
   - acknowledged but ignored by the robot.
4. Add an explicit **TX confirmation + RX acknowledgement + state-transition timeout** for the initial parking step.
5. If the first command is not confirmed, retry only the parking-start command safely instead of forcing the technician to trigger it manually.
6. Preserve the already-working subsequent sequence: **exit station → park → charging starts**.
7. Record a dedicated timeline in the test result: requested parking, command TX, acknowledgement, motion start, dock detected, charge detected.
8. Validate on a real robot from a clean session/reconnect, because the bug is specific to the first cycle.

## GPT log export · one combined archive; exclude ONLY MINI/sensorpub RAW (supersedes earlier MAIN + MINI plan, 2026-10-15)

### Final user-approved behavior
- Export one consolidated GPT diagnostic ZIP containing original FULL logs plus all MINI diagnostic data EXCEPT files with extension .raw located inside a sensorpub directory under MINI.
- Workflow: download or select original archive -> extract all to temporary staging -> identify MINI/.../sensorpub/**/*.raw (case-insensitive, including mini(4) folder variants) -> delete only matching files from staging -> pack remaining data in ONE ZIP -> verify inventory and measured ZIP size.
- The original service archive is never modified or deleted by the GPT packager. Separate full original export is unchanged.
- Retain all MINI BlackBox .record, GNSS/RTK, INS, VIO, IMU, odometry and any other diagnostic files; retain .raw OUTSIDE matching MINI/sensorpub paths, including FULL.
- No separate MINI companion ZIP in normal successful output. The previously accepted MAIN + MINI rule and compressed-source 500 MB threshold rule are superseded.
- The produced ZIP must be strictly below 500,000,000 bytes. If still over limit, split losslessly into numbered PART ZIP files, each strictly below 500,000,000 bytes; no additional diagnostic data removed. UI instructs uploading every part.
- Manifest and UI report file names, counts and original byte sizes of excluded MINI/sensorpub .raw. Display actual resulting ZIP byte size.
- Detect nested archives hiding matching RAW; fail explicitly when separation is impossible rather than falsely claim a clean export.
- This filter is deliberately lossy only for encoded image RAW in the GPT COPY: camera/VIO investigations may still need these images, recoverable from the preserved original source archive.

### Acceptance tests
1. ZIP and TAR.ZST yield one combined FULL + MINI ZIP without matching MINI/sensorpub RAW.
2. Byte-identical non-image BlackBox and other RAW telemetry preserved.
3. Uppercase paths and mini(4) accepted; avoid false positives on miniature, other_sensorpub and non-.raw.
4. No-MINI input, zero excluded images, archive-size overflow and segmented output covered.
5. Original robot source never changed, including on error.
6. Windows CI build and archive regression must pass before shipping EXE.

## Motor Health Quick Check · short physical motor pulse test (confirmed user requirement 2026-10-15)

### Goal
- The existing read-only MOTOR HEALTH QUICK CHECK is **not sufficient** as the requested end state.
- Implement a separate, explicitly started **ACTIVE QUICK MOTOR PULSE** mode: a **brief, controlled physical command** to each installed motor, with immediate live telemetry verification and reliable, verified stop. The test must actually attempt to turn motors, not merely request or display their status.
- Cover individual left-front / left-rear / right-front / right-rear **drive motors** according to actual robot hardware, and individual left/right **cutting-disc motors** only where supported and independently safe. Unsupported motors are grey/disabled, not falsely marked PASS.
- Run sequentially, **one motor at a time** (no simultaneous blade/drive commands). Show each motor's requested command, TX time, ACK, measured response and stop confirmation separately.

### Short pulses, without unsafe fixed assumptions
- Offer a compact one-click guided quick test, with a clearly labelled active/physical-movement mode distinct from the existing non-moving read-only sweep.
- The user's desired behavior is a **short pulse**; choose duration, motor command strength and observation/settling windows **per generation/firmware and only after validating them on a real compatible robot**. Do not assume a sub-second cutter command makes a blade rotate or stop within a second; observed cutter spin-up can take several seconds.
- For each motor: verify safe idle/preconditions -> issue independently validated start pulse -> observe actual motor RPM/speed and current -> send independent STOP -> wait until actual telemetry confirms stopped -> record PASS/FAIL/NO DATA with reason.
- ACK / "ok" alone never counts as real motor movement or confirmed stop. Detect current/speed spikes, slow/no start, asymmetric motor responses, timeout, lost data and residual rotation.

### Mandatory hardware and software safeguards
- **Do not enable active pulses by default**. Implement and validate safe, fail-closed stopping before exposing test controls.
- Require explicit technician arming and confirmation of a physically controlled service setup: nobody nearby, wheels supported/restrained appropriately, cutting assemblies guarded/clear, emergency-stop access, mower stationary and not mowing/docking/charging/moving. Do not treat a checkbox as sufficient protection against physical hazards.
- For cutters, require a separately validated hardware/firmware-side watchdog or equivalent independent stop path, supported guarding and trustworthy measured stop; BLE STOP alone is not a sufficient safety guarantee. If these requirements cannot be demonstrated, keep cutter pulses **disabled** with a clear explanation while preserving the read-only cutter tests. Apply the same stop assurance principle to drive motor movement.
- Reject active tests on BLE disconnect, abnormal robot state, unrecognized firmware/profile, read-only field mode, active task, unsafe sensor state, missed timeout or unverified post-stop state. Abort remaining pulses; invoke supported emergency/stop behavior and indicate clearly that physical motion may remain until confirmed stopped.
- No guessed factory commands or unsupported firmware operations. Reuse only hardware-proven motor actuation and independent stop mechanisms; do not bypass robot safety systems.

### Compact UI and diagnostic evidence
- Add a compact active test panel next to MOTOR HEALTH QUICK CHECK, with distinct sections **WHEELS** and **CUTTERS**, visible individual motor statuses and a prominent **STOP ALL / ABORT** control.
- For each attempted motor show command/ACK, measured peak speed or RPM, current, latency to movement, pulse duration and **time to confirmed zero speed**. Grey = unsupported, yellow = inconclusive, green = verified start + verified stop, animated red = actual fault/failed safe stop.
- Keep a timestamped TX/RX/telemetry timeline and export it in diagnostic results and GPT logs without exposing credentials. Compare motors only under supported comparable test conditions.
- A test is not PASS until actual movement and safe stop are both confirmed. A failed/unknown stop makes the overall test INCOMPLETE/UNSAFE, blocks subsequent active tests and requires manual intervention.

### Acceptance and release gate
1. Demonstrate validated actuation **and independently reliable automatic stop** for each supported motor on representative real LUBA generations/firmware; validate both normal completion and BLE interruption/reconnection cases.
2. Verify missing telemetry, missed ACK, blocked movement and safety-state changes do not report PASS or cause a second motor to start.
3. Prove that active cutter mode remains unavailable until blade guarding, independent stop and watchdog have been verified on physical hardware. Do not substitute an arbitrary short software timeout.
4. Preserve existing read-only Motor Health Quick Check as a safe fallback.
5. Add mock/regression tests for workflow/state/timeout/UI and document real-hardware measurements separately. **Do not compile or ship a build until the user explicitly requests one.**

## END TASK / MamoSuite Reset · implementation checkpoint (2026-10-16)

> **Proposed PR, hardware verification pending; NOT a released fix.**
> The service Reset in Auto Map Run uses `PdtTestReq(action=0)` and is NOT equivalent
> to the generic `NavTaskCtrl(type=1, action=4)` job-cancellation command.
>
> The Electronics button now attempts the OEM PDT Reset **only for explicitly
> confirmed PAUSED AUTO MAPPING (DeviceWorkState 46)**, subject to independent
> motor-test interlocks and no indicated movement. Other active states
> (13/14/19/20/39/45/47) keep the existing documented NavTaskCtrl END TASK.
> Never issue the Auto Map PDT Reset to a normal mowing task as an undocumented
> fallback, and never switch into PDT while active mapping is moving.
>
> Before sending, request a **new status-bearing system report**: cached RX,
> old status, missing fields or unrelated LoRa/BMS/VIO packets cannot authorize
> cancellation. After TX, require **two distinct post-command READY (11) reports**;
> do not infer completion from TX, ACK or absence of error alone. Navigation
> ACK raw result is diagnostic evidence, and missing ACK is inconclusive.
> OEM PDT Reset has no generic NavTaskCtrl ACK and is assessed from fresh status.
> Loss of BLE, unchanging state or missing RX remain explicitly unresolved.
> READY does not independently certify wheel/cutter stopping; no emergency STOP
> or unattended retry is introduced.
>
> Confirm on hardware with per-generation captures: user starts real mowing,
> pauses mowing, starts Auto Map, pauses Auto Map, presses Electronics END TASK;
> verify actual TX receiver, action and task lifecycle outcome against MamoSuite.
> If Active Auto Map still needs PDT Reset instead of NavTaskCtrl, first verify
> the relevant firmware/hardware safety contract and live behavior. Do not claim
> full MamoSuite parity until these tests pass. No EXE is issued from this change.

## Electronics · END TASK button does not actually end the task (reported 2026-10-15)

### Field symptom / user requirement
- The "ЗАВЕРШИТЬ ЗАДАНИЕ · END TASK" button is effectively non-functional: the expected result is a real, verified end/cancellation of the **current job on the selected connected mower**, not just an ACK, physical STOP, pause or return to dock.
- Show explicit technician confirmation before discarding unfinished job progress.

### Likely code-level causes, pending live validation
- RobotWorkspaceControl.EndCurrentTaskFromElectronicsAsync blocks when _robot.ReadOnlyFieldMode is true; BleRobotClient.EndCurrentTaskAsync independently blocks READ ONLY too.
- During normal connect, the app enters READ ONLY for an active job based on system status 13/14/19/20/39/45/46/47 or actual wheel/cutter activity, so active jobs are exactly where END TASK is currently blocked.
- END TASK result verification presently expects legacy pre-status values 3/4/5/7/8 and post-status values 0/2/6, despite newer DeviceWorkState mapping (including 13=WORKING, 11=READY). This can falsely make completion appear unconfirmed. Verify generation-specific expected terminal states.
- Existing documented command is NavTaskCtrl type=1/action=4 via LubaProtocol.CreateEndTaskRequest; do not invent opcodes or assume firmware ACK means the task ended.

### Required implementation
1. Read fresh task/status information before END TASK. The technician explicitly confirms cancellation of the current job; display pre-state and warn about possible loss of job progress.
2. Allow only a specifically confirmed END TASK while an active job is running, without globally disabling READ ONLY or enabling motor commands. Retain robot identity, correct firmware/controller, active service-test interlocks and connection checks.
3. Verify correct routing/encoding for LUBA generations with genuine TX/RX captures; correlate TX time/sequence and matched NavTaskCtrl ACK (type, action, raw result and navState).
4. Poll fresh post-command state and verified task lifecycle indicators. Require independent confirmation that the job was *terminated*, not simply paused or docked. Stale telemetry, an ACK and a UI text change alone do not equal success.
5. Present explicit result states: TASK ENDED / PASS, REJECTED, NO ACK, TIMEOUT, NO STATE CHANGE, BLE LOST and INCONCLUSIVE, with error reason. Do not automatically retry a cancellation on timeout; check state first and let the operator retry manually.
6. Keep END TASK distinct from emergency STOP. Never imply moving wheels/blades are physically stopped until measured/confirmed; retain separate safety actions.
7. Disable repeat button presses during the pending command; after a confirmed result refresh task UI and recalculate field READ ONLY based on fresh status without auto-enabling physical motor tests.
8. Record a timestamped diagnostic timeline: pre-state, operator confirmation, command TX, ACK, live state transitions, final result. Include with service logs/GPT export.

### Acceptance tests / release gate
- Verify on a real mower with an active job that a deliberate END TASK click actually ends the job, and that fresh robot telemetry confirms it.
- Regression tests must cover active WORKING task, PAUSED task, no current task, READ ONLY interlocks, LUBA 2/3 controller routing, ACK with no state change, rejected ACK, stale snapshot, timeout and BLE loss.
- Mark TO IMPLEMENT / not yet validated on hardware. Do NOT compile or ship until the user explicitly requests the next build.

## LOCAL FORENSIC LAB · implementation status (2026-10-15)

### Delivered in v0.58.0 initial implementation
- Independent offline Forensic Lab tab with archive/folder input, cancellation, progress, session-aware incidents, raw occurrence counts and original source file/line evidence.
- Recognizes preliminary classified events for motors/chassis, positioning/RTK, battery/charge, networking and restart/watchdog; groups repeated same-signature entries inside 12s into incidents.
- Time-aligns textual nearby parameters within ±20s, related incidents within ±25s, and warns that coincident log messages alone cannot establish root cause.
- Counts known MINI BlackBox topic framing without inventing numeric payload meanings; reuses CRC-validated AGLX MCU telemetry to show archive-wide motor/MOS max temperatures and BMS voltage readings.
- Export JSON forensic reports locally; original service archive untouched; no GPT or motor actuation required; ZIP/TAR.ZST regression coverage.

### Mandatory later phases — do not label as completed
1. Full generation/firmware-aware MINI BlackBox schema decoding for GNSS/INS/VIO/IMU and corrected source timestamps; verify against real logs and OEM definitions.
2. Correlate individually time-aligned target speed, actual RPM, drive/knife phase current, motor temperature, MOS temperature and battery load; preserve RAW units when physical calibration unavailable. Add real trend charts.
3. Persistent indexed evidence storage (SQLite or equivalent) for gigabyte-scale archives, robust session clock normalization and case-based error suppression; rigorous incident reconciliation across different log signatures from the same physical stop.
4. Full positioning, charging, connection and electronics forensic rules, including confidence-level separation between confirmed observation and candidate cause.
5. Before-versus-after repair comparison for same robot and comparable tests; per-system improvement/regression metrics, incident deltas, reproducible report to PDF/HTML.
6. Security/privacy audit of report export; sensitive tokens/passwords in log evidence must be redacted for external sharing.
7. Large real service archive acceptance tests incl. duplicates, truncated streams, 1970 clock resets, nested containers, missing telemetry and faulty encodings. No false PASS from insufficient data.

## RTK / POSITIONING — Connect Checking по MamoSuite · утверждённое ТЗ (2026-10-16)

### Решение пользователя, границы задачи
- **Работать строго внутри существующего раздела «Тест RTK / VIO / LiDAR»**, а не создавать новый общий Connect Checking, дублировать вкладки или переносить показатели в Connections.
- Перенести структуру **исключительно позиционирования** из предоставленного пользователем скриншота MamoSuite: **Fusion Positioning Status**, **RTK Status**, **Satellites**, **Signal quality**, **RTK Mode**, **Connection to RTK Ref. Station**, **LoRa number/status**, **Vision positioning status**, **Brightness**.
- **НЕ включать Bluetooth, Wi-Fi, 4G, батарею** и прочую непозиционную телеметрию в эту панель. Радиоканал **LoRa**, используемый для RTK-поправок, входит в позиционирование и должен остаться.
- Образец на скриншоте для VSB82NWQ (это **пример UI, не реальная телеметрия приложения и не таблица enum прошивки**): Fusion Good; RTK Good; Satellites R:24, BL1:33, BL2:24, CL1:16, CL2:16; Signal quality **R: Weak, B: Good**; RTK Mode **Antenna Over Datalink**; связь с RTK-базой Good; LoRa Connected, номер 868.0.1.5481; Vision Good; Brightness Good. Конкретные цифры/номер **не захардкодить**.
- Важный диагностический сценарий: **общий Fusion/RTK Good при R:Weak, B:Good**. Не сводить разные показатели качества к единому зелёному Good, сохранять независимое предупреждение по rover.

### Фактически присутствует в main v0.60.2 (не переписывать с нуля)
- Код: src/LubaLinkInspector/Services/PositioningConnectChecking.cs; src/LubaLinkInspector/NodesWindow.PositioningConnect.cs; UI: src/LubaLinkInspector/NodesWindow.xaml, группа CONNECT CHECKING · RTK / GNSS / VISION в PositioningTestTab. Подключено к live snapshot и PDT_INFO 7.
- Текущая логика: FIX/FLOAT и VIO/INS используются для **нашей, явно не OEM Fusion** оценки; пять отдельных GNSS-счётчиков выводятся из регулярного статуса или свежего PDT_INFO 7; RTK reference correction quality основано на возрасте поправок, LoRa ID и raw link status отдельно; Vision из VIO quality; brightness RAW.
- Текущие ограничения **НЕ считать завершённой реализацией MamoSuite-эквивалента**: R/B quality и их Good/Weak пороги НЕ верифицированы, RTK mode enum и Antenna Over Datalink НЕ подтверждены, raw LoRa status НЕ означает Connected, brightness Good/Weak пороги неизвестны. Нельзя подменять это догадками.
- Действующая защита: старые данные не выдавать как текущее Good; FIX/LoRa/сигнал при отсутствии свежей телеметрии переводить в НЕТ ДАННЫХ. Сохранить эту логику при доработке.

### Обязательные следующие доработки
1. **Live-сопоставление с MamoSuite.** На одной и той же модели/прошивке (начать с Luba-VSB82NWQ) параллельно зафиксировать показания MamoSuite, service BLE/PDT/RTK response и timestamps. Для каждого UI-поля документировать источник, raw значение, проверенное соответствие enum/единиц, период обновления и признак stale. Без подтверждённой схемы оставить RAW/НЕТ ДАННЫХ.
2. **RTK Status / Fusion.** Отдельно и независимо показывать rover FIX/FLOAT/NONE, INS и VIO. Fusion Good трактовать как OEM только при подтверждённом эквиваленте; иначе «Оценка приложения». При RTK FIX, но слабом rover quality — предупреждение о возможной нестабильности без ложного «RTK LOST».
3. **Satellites.** Пять отдельных счётчиков R / BL1 / BL2 / CL1 / CL2 с пометкой источника, времени, отсутствующих значений; не смешивать rover, base и common-view. Проверить расшифровку каждого ключа PDT 7 по фактическим ответам.
4. **Signal quality R/B.** Для rover R и base B независимо проверять Good/Weak/Bad и пороги/enum. Сравнить одновременно слабый rover и сильную base, не красить по умолчанию исходные сырые числа. Показывать диагностическую пометку R: Weak при хорошем общем FIX только после доказанного mapping.
5. **RTK Mode и RTK Ref. Station.** Установить реальную карту enum для режима Antenna Over Datalink и других режимов; отдельно проверять connectivity RTK reference, freshness RTCM/correction age, физический статус базы и отсутствие подтверждения (это разные понятия).
6. **LoRa RTK.** Показывать идентификатор (включая отображение формата 868.x.x.x), состояние радиолинка Connected/Disconnected/NO DATA **только по подтверждённым данным**; тайм-ауты, ретраи, age и изменения статуса. Сам ID никогда не означает реального соединения.
7. **Vision / Brightness.** Проверить VIO состояния и коды яркости, их Good/Weak; маркировать пропадание камеры/низкий свет, где действительно подтверждено протоколом. Не считать RAW Brightness как Good без испытаний и документации.
8. **История стабильности RTK/VIO.** В разделе RTK добавить ограниченную по памяти временную ленту с timestamp и счётчиками: FIX → FLOAT → NONE → FIX; первый FIX после выезда, количество и продолжительность потерь; максимальное время без FIX; доля подтверждённого FIX; age поправок и ухудшения R/B, обрывы LoRa, события VIO. Сброс по robot/session, никаких перемешиваний между двумя подключёнными роботами. Все временные значения только при валидных метках.
9. **Связь с Forensic Lab.** Сохранять позиционные инциденты для последующего сопоставления с соответствующей сессией FULL/MINI (особенно жалоба «теряет позицию при выезде со станции»), с разграничением наблюдений (lost fix, correction delay, protection stop) и гипотез (радиопомеха, база, сенсоры).
10. **UI и UX.** Компактная таблица как на референсе, читаемые Good/Weak/Bad/NO DATA, время последнего валидного обновления и подсказки для спорных сигналов. Никаких непозиционных карточек или выдуманных чисел. Существующие RTK графики, AGCL, тесты и безопасность оставить без регрессий.

### Приёмочные тесты RTK Connect Checking
- [ ] Реальная запись VSB82NWQ: сопоставить все девять строк с MamoSuite и с проверенными TX/RX значениями той же сессии; явно пометить неподтверждённые поля.
- [ ] Режим **RTK FIX + rover Weak + base Good** должен показывать независимое предупреждение rover, не автоматическую утрату FIX.
- [ ] Проверить переходы FIX/FLOAT/NONE, давность коррекций, остановку поступления PDT/snapshot, reconnect LoRa, отсутствие VIO, низкую яркость, отсутствие базы.
- [ ] Проверить 5 GNSS счетчиков, нулевые/отсутствующие спутники, устаревшие и ошибочные raw значения; порядок и подписи R/BL1/BL2/CL1/CL2.
- [ ] Проверить, что RTK Mode и LoRa не получают Good/Connected из неподтверждённых кодов или одного ID.
- [ ] Проверить независимую работу двух вкладок двух роботов, отсутствие устаревшего зелёного статуса после отсоединения и полноту временной истории после начала/остановки теста.
- [ ] Read-only: никаких новых моторных/навигационных команд управления. Протокольные опросы только документированные и подтверждённые; не отключать защитные interlock.

## FORENSIC LAB — что перепроверить в следующих итерациях (2026-10-16)
- Сохранить утверждённый формат **сессии от новых к старым**: тип/временные границы, общая наблюдаемая длительность и отдельно доказанная работа, число перезарядок после работы, число строк ошибок и отдельные эпизоды.
- По клику в сессию показывать распределение ошибок по **LF/RF/LR/RR** и отдельным другим узлам с ясным названием проблемы, временем первого/последнего события и частотой. Не показывать пользователю сырые строки из кодов; использовать их только для доказательной атрибуции.
- Сверить v0.60.0 с **полным оригинальным** архивом VSB82NWQ, включая все FULL/MINI sessions и BlackBox. Проверить ошибки из официального ErrorCatalog, время на устройствах после 1970/reset, различные версии структуры session folder и ложное слияние сессий.
- **Короткие пустые сессии** и прямые markers reboot/watchdog считать раздельно. Пустая сессия — не доказательство перезагрузки. Ненаблюдавшаяся работа — не «0 минут работы».
- Зарядки считать по подтверждённым переходам после рабочего периода, не по повторяющимся сообщениям; отдельно показывать неизвестный/открытый цикл.
- Дальнейшие этапы из нижнего блока LOCAL FORENSIC LAB остаются обязательными: BlackBox quantitative decoding, RPM/actual/current, normalised timestamps, SQLite index, repair before/after, report privacy. **Ничего из этого не отмечать завершённым без теста и реального подтверждения.**

