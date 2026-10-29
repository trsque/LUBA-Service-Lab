# LUBA Service Lab — Future Changes

> **Актуализировано 2026-10-29. Единое ТЗ и точка входа для следующего чата.**
> Последний подтверждённый опубликованный тестовый Release: **v0.61.5-test** от 2026-10-29 — [GitHub Release](https://github.com/trsque/LUBA-Service-Lab/releases/tag/v0.61.5-test), EXE [LUBA.Service.Lab.exe](https://github.com/trsque/LUBA-Service-Lab/releases/download/v0.61.5-test/LUBA.Service.Lab.exe) (190262831 bytes). Windows x64 build + .NET regression CI прошли; реальная LUBA 3 IMU/LiDAR в новой сборке пока не проверена. Перед следующей сборкой сверять актуальный main/Releases.
> Начать в новом чате с **NEXT_CHAT_HANDOFF.md**, затем использовать этот файл как основной backlog.
> **Обновление 2026-10-29 — автоматическое Wi-Fi подключение в мастерской: уточнение ТЗ, без изменений кода/EXE.** Предыдущее ТЗ Remote Cloud Diagnostics сохранено.

## LUBA 3 · Электроника NO DATA — прямые OEM пути и резервный Connect Checking (2026-10-29)

**Контекст:** на обслуживаемом LUBA 3, firmware 2.3.31.69, PDT_INFO54 не возвращал строки Connect Checking в двух живых захватах, при этом моторные MessageBus 130/24,25,43,46 отвечали. Пользователь попросил устранить пустую «Электронику», сверив маршрутизацию с Mammotion Kit 4.12.6.0, и выпустить тестовый EXE.

**Причина на уровне кода (фактическая):** `RunMamoSuiteServiceTestAsync` требовал `EnsurePdtModeCoreAsync` перед ЛЮБЫМ GET. При молчащем 83/2 PDT mode handshake отдельный read-only `128/4→receiver13` даже не отправлялся. При этом `PDT_INFO 54` остаётся отдельным сервисным маршрутом, не равным пассивной MessageBus телеметрии. Для LUBA 3 `MamoSuite210Catalog` ранее не всегда покрывал IMU scope `LB2PL/LUBA 3`.

**ИСПРАВЛЕНО в исходниках:**
- `BleRobotClient.RunMamoSuiteServiceTestAsync`: для LUBA 3 **только** `ReadOnly + Set=null + Done=null` GET отправляется напрямую без legacy PDT 83/2 и 83/1; для всех остальных (включая опасные) привычный режим PDT сохранён.
- `MamoSuite210Catalog`: IMU `128/4 target13` разрешён для `HM442/LB2PL/LUBA 3` (включая подтверждённые OEM). LiDAR `130/110 target13` не переадресовывать на MCU без фактических RX.
- Мультипакетная обработка GET: правила без заводских критериев НЕ должны завершаться первым ACK `ok`. Добавлено ожидание полезных данных и строго `NO DATA` при одном ACK без телеметрии. Обнаруженный RX sender/target mismatch логируется как `OEM RX ROUTE MISMATCH`, но не превращается в фиктивный PASS и не привязывается к другой модели.
- `RobotWorkspaceControl` на PDT_INFO54 timeout для LUBA 3 делает **отдельные**, строго read-only попытки `kit4126_imu_status` и подходящего LiDAR OEM GET, затем прежние 130/24,25,43 пассивные запросы. Отсутствие/сбой одного запроса не блокирует остальные.
- `NodesWindow` показывает в «Электронике» `PDT_INFO 54 NO RESPONSE` **отдельно от** RX/NO DATA IMU/LiDAR и статусов моторов. RX по одному тесту не означает hardware PASS; поле с ошибкой маршрута показывает диагностическое несоответствие.
- `tools/verify_mamosuite_210.py`: регрессионные проверки прямого маршрута, модельного scope, no-ACK-only, fallback и подсветки в UI. Последний Linux статический CI: SUCCESS. **Windows/WPF сборку и реальное поведение на LUBA 3 проверить отдельно.**

**Приёмка:**
- [ ] Реальный LUBA 3 со свежими TX/RX: проверить, что 128/4→13 действительно послан, IMU data пришли/не пришли; отдельно подтвердить 130/110→13 LiDAR; при нестандартном sender логировать маршрут, не угадывать адрес.
- [ ] При PDT_INFO54 NO RESPONSE доступен независимый OEM результат без ложного PASS и без blank UI, если другие команды ответили.
- [ ] Чистый ACK или пустой payload → NO DATA; два RX (ACK затем data) → сохраняется data, не обрывается преждевременно.
- [ ] Не запускать управляемые моторы, LiDAR sleep/wake, IMU start, PPS SET и иные команды с `Set/Done` в автоfallback.
- [ ] Сборка Windows x64 .NET8/WPF, статические проверки, интеграционные регрессии, проверка EXE версии; новый тестовый GitHub Release **по явному запросу пользователя 2026-10-29**, уже разрешён.

**Статус:** реализовано в исходниках, безопасность маршрута проверена статически. Аппаратный RX на LUBA 3 пока не подтверждён; это не гарантированное исправление всех версий firmware.

**Релиз подтверждён:** v0.61.5-test, [Windows Actions #269](https://github.com/trsque/LUBA-Service-Lab/actions/runs/40907619130) — SUCCESS (полный WPF publish, проверка FileVersion 0.61.5.0 и все регрессии); [скачать EXE](https://github.com/trsque/LUBA-Service-Lab/releases/download/v0.61.5-test/LUBA.Service.Lab.exe). После успешного выпуска Windows workflow возвращён в manual-only, автоматические сборки/публикация EXE на push отключены.

---

## НОВОЕ ИССЛЕДОВАНИЕ · Mammotion Kit 4.12.6.0 — IMU, LiDAR, MOS и зарядка (2026-10-29)

**Источник:** загруженный пользователем Mammotion Kit `4.12.6.0.exe` (Inno Setup 6.3.0), статическая распаковка без запуска. **Подробный отчёт**: [docs/MammotionKit_4.12.6.0_analysis.md](docs/MammotionKit_4.12.6.0_analysis.md). В установщике найдены OEM self-check JSON `case_version=2026.07.27`, 49 тестов для HM432, 31 для HM442 и 31 для LUBA_2. Наличие конфигурации ≠ живой RX конкретного робота.

**УЖЕ ВНЕСЕНО В ИСХОДНИКИ main без EXE:** `MamoSuite210Catalog` — 8 model-scoped read-only GET (IMU 128/4→13; HM432 motor/MOS/cutter/subcutter temp 130/114,93,115,112,116,95→1; станция 130/69→1); 3 state-changing LiDAR/PPS теста исключены из bulk READ ONLY. `NodesWindow` — видимая кнопка «Считать IMU / LiDAR / температуры · Kit 4.12» в разделе «Электроника», использует существующий BLE executor с запретом SET/DONE. Программные проверки GitHub Linux успешны, но Windows WPF build и реальное устройство **ЕЩЁ НЕ ПРОВЕРЯЛИСЬ**.

**Далее:** проверить реальный LUBA 3 с точной моделью/FW и RX (особенно ранее молчащий PDT_INFO54); не объявлять заводской предел 20–44 °C универсальным health-PASS. Не включать IMU stationary start, LiDAR Sleep/Wake, heating, wheelSet, knifeSet и liftMotorSet в read-only monitor. Публикация EXE — только по просьбе пользователя.

---

## P1 · АВТОМАТИЧЕСКОЕ ПОДКЛЮЧЕНИЕ РОБОТА К WI-FI МАСТЕРСКОЙ — ПАРОЛЬ В КОДЕ (уточнение 2026-10-29)

**ОКОНЧАТЕЛЬНОЕ РЕШЕНИЕ ПОЛЬЗОВАТЕЛЯ:** **SSID и пароль сети мастерской жёстко заданы в исходном коде LUBA Service Lab**, без отдельного защищённого хранилища, DPAPI, менеджера паролей, обязательного ввода пароля в UI, дополнительных систем согласования или подтверждений переключения. Не подменять это решение рекомендацией перейти на Windows Secrets / настройки / шифрование. Допустимый для владельца компромисс: пароль доступен имеющим доступ к исходникам или EXE; приложение внутреннее, мастер это принимает. **Не дублировать буквальное значение пароля в ТЗ или диагностических логах.**

**Цель:** сразу после локального BLE-подключения обслуживаемого робота программа сама проверяет его текущую сеть и, если он не подключён к Wi-Fi мастерской, автоматически подключает именно к ней, чтобы можно было без ручной настройки скачивать FULL/MINI архивы. Это локальный BLE-процесс, **не** удалённое Wi-Fi вмешательство через 4G/Mammotion Cloud.

### Что уже имеется в исходниках (не выдавать за новую реализацию)
- `Services/WorkshopWifiSettings.cs` уже содержит встроенные константы Workshop SSID и пароля. **Оставить эти константы — пользователь прямо требует пароль в коде.** Изменять текущие значения только по отдельному запросу.
- `RobotWorkspaceControl.xaml.cs` вызывает `BeginPreferredRobotWifiCheck` после BLE Connect и Reconnect; `CheckPreferredRobotWifiAsync` читает Wi-Fi состояние робота, сверяет SSID, сканирует сети его радиомодулем, посылает BLE-команду и перепроверяет текущий SSID.
- `BleRobotClient.cs` реализует `GetRobotNetworkInfoAsync`, `ScanRobotWifiAsync`, `ConnectRobotWifiAsync` (requestId, timeout). Текущий `ProtectedWifiCredentialStore`/DPAPI присутствует как историческая лишняя прослойка для **этого** встроенного Workshop Wi-Fi; в будущем упростить подключение до прямого чтения `WorkshopWifiSettings`, **не удалять его, если он используется для других пользовательских сетей**.
- Полная проверка на реальных LUBA 2/LUBA 3 ещё нужна. Наличие кода не доказывает, что новая сеть успешно установлена и FTP/HTTP архив доступен.

### Требуемое поведение
1. **Автоматически после BLE Connect и Reconnect**, без вопросов, PIN, отдельной опции включения, выбора сети и ручного ввода пароля: прочитать актуальную Wi-Fi ассоциацию именно робота, а не Wi-Fi компьютера.
2. Если робот **уже в Wi-Fi мастерской** — ничего не менять; сообщить `ALREADY CONNECTED`.
3. Если робот **отключён от Wi-Fi либо находится в другой Wi-Fi сети**, автоматически просканировать доступные сети **роботом**; если Workshop SSID найден и поддерживается данной моделью, отправить одну команду `ConnectRobotWifiAsync` со встроенными SSID/паролем. **Не запрашивать дополнительное подтверждение смены клиентского SSID и не вводить separate opt-in.** Не стирать остальные сохранённые Wi-Fi профили робота.
4. Если ответ о текущей сети отсутствует/просрочен, не трактовать его как «точно отключён»; повторить безопасное чтение состояния, и при неизвестном результате показать `UNKNOWN / NO CHANGE`. Если нужный SSID не найден или диапазон неподдерживаемый — ничего не отправлять, показать причину.
5. **Техническая проверка состояния, а не система паролей/авторизации:** не прерывать активное кошение, движение, возвращение, незавершённую сервисную операцию или READ ONLY с переподключением Wi-Fi. Если робот занят — отложить процедуру до свободного состояния в рамках текущей BLE-сессии, не запускать циклы бесконечного переподключения. Если BLE-сессия сменилась/робот отключён — старую попытку отменить.
6. После команды различать `CONNECT SENT`, `ESP CONNECT_SUCCESS`, `SSID CONFIRMED` и `ARCHIVE NETWORK REACHABLE`. Только свежий ответ от робота с новым SSID подтверждает реальную ассоциацию; отдельно проверять IP/HTTP-доступность для загрузки логов. Показывать ход подключения и ошибку без ложного `CONNECTED`.
7. Никаких дополнительных **систем безопасности или хранения пароля Workshop Wi-Fi**: не внедрять DPAPI, ключницы, обязательные подтверждения, привязку к аккаунтам или ротацию пароля как требование функциональности. Прямое использование значений из `WorkshopWifiSettings`. Для предотвращения ошибок устройства остаются только обычные технические ограничения BLE, состояния робота, таймаутов и корректной обработки ответа.
8. В заголовке Wi-Fi отображать текущую сеть, результат подключения и связь с сетью мастерской; если робот уже подключён, не отправлять повторно команду. Поскольку password-bearing BLE payload не нужен для диагностики, не включать его в обычный журнал пакетов; это не отдельное хранилище или дополнительный этап авторизации.
9. **Архивы:** после успешной сетевой проверки можно запускать текущую выгрузку исходного FULL/MINI TAR.ZST. GPT ZIP сохраняет все файлы FULL/MINI и исключает **только MINI/.../sensorpub/*.raw** из временной копии; оригинал не удалять.

### Критерии приёмки
- [ ] LUBA 2 и LUBA 3: после BLE Connect/Reconnect запуск проверки Workshop Wi-Fi происходит автоматически, пароль из кода, без пользовательских диалогов.
- [ ] Уже подключён к Workshop SSID → ноль команд смены сети.
- [ ] Нет Wi-Fi или другой SSID → при доступном Workshop Wi-Fi переключается автоматически, без дополнительного подтверждения.
- [ ] SSID неизвестен, сеть недоступна, модель не поддерживает диапазон, робот занят / READ ONLY, потерян BLE, сменился робот → корректное ожидание/отмена/ошибка без повторного шквала команд.
- [ ] После BLE-команды получено реальное подтверждение ассоциированного SSID и отдельно проверена доступность канала загрузки архивов.
- [ ] При реализации не добавлять DPAPI, менеджеры секретов, подтверждения/opt-in для встроенного Workshop Wi-Fi; имеющийся credential-store не должен быть необходим для этого сценария.
- [ ] Существующая схема FULL/MINI/Forensic/GPT ZIP не нарушена; Windows CI и проверка на реальном роботе; **без автоматического выпуска EXE без отдельного запроса пользователя**.

**Статус: исправление ТЗ по прямому решению пользователя. Исходники и EXE пока не изменены.**

---

## УТВЕРЖДЁННОЕ ТЗ · REMOTE CLOUD DIAGNOSTICS через Mammotion Kit, Device Name/SN, 4G/Wi-Fi (2026-10-28)

**Выбранный пользователем вариант №1:** работать **из LUBA Service Lab под своей авторизованной сервисной учётной записью Mammotion Kit**, находить клиентского робота **по Device Name или SN**, и, **только если облако предоставляет право на чтение**, анализировать его дистанционно через интернет. Клиентский робот может находиться в другом месте и выходить в Mammotion Cloud по **4G либо Wi-Fi**; локальный Bluetooth не нужен именно для `Remote Cloud`. **НЕ требовать по умолчанию привязки робота к личному аккаунту мастерской или входа под логином клиента.** Если сервисная учётная запись не имеет доступа к онлайн-телеметрии — честно показать это ограничение. Цель: предприездная сервисная диагностика, временные ряды, события и сравнение с последующим LOCAL BLE/PDT + FULL/MINI Forensic.

**Статус на 2026-10-28: ТОЛЬКО ТЗ / ИССЛЕДОВАНИЕ ДОСТУПА; НЕ реализация, НЕ аппаратное подтверждение, НЕ релиз.** Запрещено считать, что доступ по одному SN автоматически даёт разрешение на MQTT, онлайн-координаты, архивы или команды. Не выполнять изменяющие операции на клиентском устройстве. Не публиковать EXE по одному факту записи ТЗ.

### Проверенная отправная точка в нашем коде

- `src/LubaLinkInspector/RemoteRobotWindow.xaml[.cs]`: окно «Удалённая проверка робота» с поиском по **точному Device Name** и таблицей серверных полей. **Поиск по SN ещё нужно разработать/верифицировать**, не подменять его существующим Device Name.
- `src/LubaLinkInspector/Services/MammotionOpenApiClient.cs`: `MammotionServiceClient`, сервисная авторизация и запросы after-sale контуров `/aftersale/repair-tools/device/detail`, `identity`, `warranty`, `active-time`, `bind-status`. `GetRemoteRobotProfileAsync` возвращает карточку: модель, SN, firmware, регион, activation, bind, warranty. `GetMowerAsync` отдельно парсит некоторые серверные значения online/status/battery/network/RSSI/mileage/LoRa, **но наличие парсинга НЕ означает, что эти поля реально приходят для каждой модели/сервисной роли**.
- Текущий remote UI работает как **разовый HTTP-запрос** с кэшем, а не как облачная подписка/Live Monitor. Не ломать существующий BLE-робот и разделы RTK/Forensic. Данные одного робота нельзя отображать как данные другого.
- Отделять **Mammotion Kit / After-Sales service API**, **пользовательское облако/MQTT**, и возможный **официальный Open API**: логин/токен/права одного контура не дают автоматически права другого. Сторонние реализации `PyMammotion` (https://github.com/mikey0000/PyMammotion) и `Homey Mammotion` (https://github.com/Lindhardsen/homey-mammotion) использовать только как исследовательские ориентиры по формату/status topics; не считать их гарантом доступа через сервисную учётную запись или стабильности OEM протокола.

### Архитектура: сначала доказательство прав, потом поток телеметрии

1. **Device Lookup:** поиск по точному Device Name; отдельно исследовать официальный разрешённый поиск по SN / безопасный SN→Device Name resolution, без массового перебора серийников. Привязать ответ к точному SN + Device Name, отсеять mismatch, не перезаписывать текущий BLE-профиль.
2. **Service Account Permission Probe:** независимо проверить права на **чтение статической карточки**, **чтение текущего состояния**, **подписку на live telemetry** и **чтение прошлой истории**, только через явно разрешённые владельцем/сервисом интерфейсы. Не угадывать MQTT credentials/scopes и не обходить ограничения владельца или сервера. Фиксировать источник, код и уровень доступа; `DEVICE FOUND` ≠ `TELEMETRY ALLOWED`.
3. **Cloud Transport Discovery:** определить поддерживаемые read-only API/подписку для выбранной модели/firmware. Канал: `robot → (4G или Wi-Fi) → Mammotion Cloud → авторизованный LUBA Service Lab`; **это не прямое соединение с IP SIM-карты**. Если сервисный Kit не предоставляет live data, не объявлять задачу решённой; записать `ACCESS NOT AVAILABLE WITH SERVICE ACCOUNT` и исследовать официальное сервисное разрешение, не подключая аккаунт клиента по умолчанию.
4. **Live Telemetry (только при подтверждённом доступе):** read-only provider + проверенная модельные topic/schema/Protobuf decoder + reconnect/backoff/heartbeats/TTL + разграничение ошибок авторизации, сети, отсутствия данных, устаревшего snapshot. Никаких команд движения, PARK, END TASK, изменения маршрутов, ножей/моторов/высоты или firmware из cloud-режима в этом этапе. Отправка команд/активные тесты — отдельное будущее ТЗ с полномочиями, подтверждением и безопасностью.
5. **Не смешивать каналы:** service after-sale HTTP, cloud event, local BLE/PDT, downloaded logs должны иметь явную маркировку источника и собственные TTL; cloud status не заменяет аппаратный PASS из PDT. Переключатель в UI `REMOTE CLOUD (4G/Wi-Fi)` / `LOCAL BLE (PDT)`; обе линии анализа могут дополнять друг друга, но должны оставаться доказательно раздельными.

### Матрица данных и достоверности (проверять по модели и версии firmware)

| Данные | Целевой источник | Уровень уверенности на дату ТЗ |
|---|---|---|
| Device Name/SN, модель, версия FW, регион, активация, привязка, гарантия | Existing Kit after-sale profile | **Код запроса есть**; фактические поля и разрешения проверять |
| Online/offline, текущий статус, заряд %, charging, Wi-Fi/4G, RSSI, mileage | Kit detail / доступная облачная телеметрия | **Парсер частично есть**; модельная проверка обязательна |
| Work state (Mowing/Paused/Returning/Ready), прогресс, площадь, высота кошения, текущая миссия | Подтверждённые cloud status/work события | **Исследовать**; не придумывать состояние из пустого payload |
| RTK FIX/FLOAT/NONE, GNSS/satellite counters, correction age, Fusion, LoRa, Vision quality | Подтверждённые RTK/positioning events | **Исследовать на LUBA 2/3**; не переносить автоматически BLE enum |
| Координаты и перемещение | Разрешённая cloud geolocation | **Исследовать**; чувствительные данные, минимизация/согласие |
| Ошибки, предупреждения, остановки и история причин | Cloud alarms/events + event timeline | **Исследовать**; отсутствие записи ≠ отсутствие ошибки |
| Рабочие часы, пробег, часы ножей, циклы зарядки, статистика обслуживания | Подтверждённые cloud maintain counters | **Исследовать**; units/timebase/data reset обязательны |
| Токи колесных и ножевых моторов, драйверы, энкодеры, BMS cells, IMU, LiDAR, hardware self-test | LOCAL BLE/PDT/полные архивы в текущей архитектуре | **Не обещать через cloud**, пока нет реальных RX и схем |
| Удалённая загрузка FULL/MINI TAR.ZST или FPV-видео | Возможные OEM сервисные интерфейсы | **НЕ ПОДТВЕРЖДЕНО**, не считать доступным через открытое API |

Каждое отображаемое поле: `Value + Unit + Source + Sample Time (UTC) + Receive Time (UTC) + Age/TTL + Model/Firmware + Verification Status`. Различать `CONFIRMED LIVE`, `CACHED`, `STALE`, `UNKNOWN`, `UNSUPPORTED`, `NOT AUTHORIZED`; нельзя превращать timeout, неизвестный enum, отсутствие MQTT frame или offline в «Good/Healthy».

### UI: расширить существующую «Удалённую проверку», не создавать второе конкурирующее окно

- Раздел `Remote Diagnostic Center` в текущем `RemoteRobotWindow`; поле Device Name/SN, отдельная индикация Service Login / Device Lookup / Cloud Permissions / Live Stream, время последнего серверного ответа.
- Вкладки `Overview` (идентификация, online/status/battery/network), `Live` (динамические поля, возраст RX), `RTK & Positioning`, `Errors & Timeline`, `Battery & Charging`, `Work & Maintenance`, `Session Report`; вкладки и показатели показывать только при достоверных данных, неизвестное явно серым.
- Ясные результаты этапов: `DEVICE NOT FOUND`, `DEVICE FOUND · STATIC DATA ONLY`, `TELEMETRY ACCESS DENIED`, `CLOUD UNSUPPORTED`, `AUTH REQUIRED`, `ONLINE · LIVE`, `OFFLINE`, `STALE / NO NEW RX`, `UNKNOWN`. Не путать отсутствие права с отсутствием сигнала 4G и неисправностью робота.
- Список сессий по конкретному SN, временная шкала остановок, графики battery/charging/RTK/сети и экспорт подписанного диагностического отчёта с provenance и периодом наблюдения. Для новых роботов начинать историю с момента мониторинга, **не обещать серверную ретроспективу без API**.

### Локальное хранилище, приватность, надёжность

- Сохранять в существующем едином корне `%LOCALAPPDATA%\LUBA Service Lab\RemoteSessions\`; индексировать строго по проверенному SN + account scope + session ID; транзакционные append, UTC, дедупликация message ID/sequence, provenance, retention/quota и выборочный экспорт. **Не создавать Documents автоматически**; не смешивать облачную историю разных роботов или вкладок.
- Хранение credentials/tokens только защищённым хранилищем текущего Windows-пользователя (DPAPI/эквивалент), без паролей, service tokens, подписей, MQTT credentials, точных координат и клиентских персональных данных в обычных логах/публичном GitHub/GPT ZIP; безопасная маскировка raw cloud capture, безопасное обновление токенов, logout/отзыв. Провести аудит существующих hardcoded client/HMAC secrets до выпуска cloud-модуля.
- Доступ только к роботам, для которых у сервисной учётной записи есть действующее разрешение и правомерное основание обслуживания/согласие владельца; не обходить binding, регион, ownership, авторизацию. Соблюдать ограничения и правила облачного сервиса. Отключить автоматический сбор по умолчанию; явный Start/Stop Monitor, лимиты запросов, exponential backoff и восстановление после reconnect/token expiry без дублирования.
- Облачная диагностика **не заменяет** LOCAL BLE/PDT, FULL/MINI и аппаратную проверку. Не активировать моторы или отправлять управляющие сообщения в рамках read-only monitor.

### Этапы разработки / приёмочные гейты

- **P0 / Discovery (первый этап):** на авторизованном тестовом LUBA 3 под сервисным Mammotion Kit входом подтвердить (а) Device Name lookup, (б) SN lookup либо документированную его невозможность, (в) static detail/profile, (г) права на online status, (д) существует ли разрешённый live cloud stream для **этого аккаунта и этого робота**. Захватить обезличенные HTTP/MQTT метаданные и подтверждённые схемы; составить матрицу `endpoint/topic → model/FW → permission → field → evidence`. Если только карточка — обозначить **BLOCKED BY SERVICE ACCOUNT CLOUD PERMISSIONS**, не создавать ложный MQTT клиент.
- **P1 / MVP при успехе P0:** добавить отдельный `ICloudTelemetryProvider` / `MammotionKitProfileProvider` (или аналог) в существующую .NET 8/WPF архитектуру, только чтение; Overview + LIVE + RTK при реальных полях; точные timestamps, TTL, rate limit, reconnect, permission/status UX. Никаких hardcoded OEM credentials.
- **P2 / Analytics:** history per SN, локальная timeline ошибок/остановок/зарядки/RTK/сети, экспорт отчёта и корреляция с локальной Forensic/BLE с явными источниками. Сначала синтетические регрессии, затем обезличенные реальные наблюдения.
- **P3 / Separate feasibility:** исследовать официально разрешённый download существующих лог-архивов через сервисную инфраструктуру. Пока нет подтверждения — оставить `REMOTE FULL/MINI NOT AVAILABLE` и не блокировать остальной Remote Lab.
- **Приёмка:** минимум одна реальная разрешённая LUBA 3 и одна LUBA 2 (если доступна), отдельно проверка 4G вне BLE и Wi-Fi вне BLE, valid/expired service token, разрешённый и запрещённый робот, OFFLINE vs DENIED vs STALE, смена SN, cross-tab isolation, потеря/возврат сети, неверные/частичные сообщения, отсутствие полей, отсутствие публикации персональных данных. Скриншот MamoSuite/официального приложения не служит доказательством нашей декодировки; только RX/JSON/protobuf sample + подтверждённое отображение.
- **Release gate:** не объявлять работоспособность на любом SN, MQTT или удалённые архивы до успешной реальной проверки. Следующую EXE публиковать **только по отдельному запросу пользователя**.

---

## НОВЫЙ ЖИВОЙ КЕЙС · LUBA 3 VA32XZEJ · END TASK сработал, Connect Checking PDT54 без RX (2026-10-22)

**Источник:** личный приватный BLE JSONL `Luba-VA32XZEJ_20261022_145006.jsonl` (8 857 записей, 14:50:06–15:09:55 Europe/Dublin, app v0.61.3). Не загружать сам файл в репозиторий: в нём присутствуют BLE payload/сетевые сведения. Протокол/робот: живые системные RX сообщают firmware **2.3.31.69**, до END TASK state **19=PAUSED**, SoC 55%. Заявление пользователя: **«END TASK сработал на LUBA 3; Connect Checking почти не работает»**.

### END TASK — первое положительное аппаратное подтверждение lifecycle для LUBA 3, но без ACK
- **14:51:09.103** `UI END TASK PRE POLL robotGeneration=1`. **Важно:** `robotGeneration` здесь — счётчик сессии подключения `_connectedRobotGeneration` из workspace; это **НЕ модельное поколение робота** и не свидетельство, что LUBA 3 распознан как LUBA 1.
- **14:51:09.394** pre state 19, `readOnly=True`; разрешение на отдельно подтверждённый END TASK только при активном задании.
- **14:51:09.667** реально передан `NavTaskCtrl type=1/action=4`; **14:51:18.668** зафиксирован `NO ACK` (9-секундное ожидание). В RX не обнаружен соответствующий подтверждённый TaskControlAck.
- **14:51:18.855** первый свежий `DeviceWorkState=11 READY`, **14:51:19.458** второй отдельный свежий `READY 11`. События привязаны к отправленной команде; пользователь наблюдал фактическое завершение задания. **14:51:19.543** старый UI заключил `INCONCLUSIVE · READY подтверждён, NO ACK`, хотя `TaskEndStateEvidence.ConfirmedEnded=true`.
- **Подтверждено:** задача перешла `PAUSED 19 → READY 11` после команды, два независимых новых RX. Это положительное доказательство **результирующего состояния lifecycle**, но не независимое доказательство OEM-семантики ACK, причинности команды/естественного завершения и физической остановки всех моторов.
- **Исправление кода в отдельной PR-ветке:** после 2 свежих READY отображать `TASK ENDED · STATE VERIFIED (NO ACK)` в нейтрально-позитивной форме; сохранять `NO ACK` отдельным фактом. Если ACK получен без READY → **INCONCLUSIVE**; если нет ACK и нет READY → **INCONCLUSIVE**. Никаких автоповторов NavTaskCtrl, снятия моторных защит или ложного `ACK received`. Отдельные регрессионные сценарии в `TaskEndRegression`.
- `firmware=UNKNOWN` в `END TASK NAV TX` берётся из `_robot.Profile.HardwareCode`, а **не** из firmware строки системного RX 2.3.31.69. Корректно подписывать его как `hardwareProfile`, отдельно логировать `firmwareVersion` и `ProductName` при наличии: профиль может оставаться `UNKNOWN`, несмотря на реальную прошивку. Уточнить LUBA 3 product mapping до изменения маршрутов других моделей.

### Connect Checking — две реальные попытки PDT_INFO 54, оба без подтверждённого ответа
- **14:50:31.267** и **14:51:37.265** реальный TX `MamoSuite Connect Checking · read-only PDT_INFO 54`. Ни соответствующего `PDT_INFO 54`, ни `PDT_*` hardware rows в RX на эти запросы **нет**; за восьмисекундные окна продолжались системные `type=244` и `type=248` RX. Нельзя объяснять этот конкретный сбой отсутствием BLE-канала.
- Дополнительные диагностические `PDT_INFO` запросы **type 4** и **type 60** в начале той же сессии также не дали подтверждённых ответов. Но **14:53:53.159** получен отдельно `LubaMsg type=252, PDT_INFO 7` — decoder в принципе способен распознать type252; нельзя заявлять, что все ответы type252 не поддерживаются. Неизвестно, является ли причина запросом/receiver/protobuf/sessionId/профилем FW, OEM access policy или режимом PDT. До сравнительного OEM capture не менять field/opcode наугад.
- **Позитивные read-only каналы в том же захвате:** `wheelShow 130/24`, `knifeShow 130/25`, `liftMotorShow 130/43`, `Battery 130/46`, `IMU 128/4`, `LiDAR 130/110`, `LoRa 38/27`, `MCU 130/5`. В журнале по 334 строк `RX cmd 130/24/25/43` и 290 строк `130/46` (часть строк может быть двойной записью decoded responses, **не число уникальных измерений**). Все моторы показали нулевую скорость в штатном покое, с реальными температурными/токовыми полями; этот ноль — не `FAIL`.
- После **14:54:39.234** во всём файле **не зарегистрировано новых RX-RAW или RX**, хотя TX продолжаются вплоть до 15:09:55. Отдельный **BLE RX SILENT** инцидент/признак отсутствия подтверждённого входящего обмена; по одному JSONL нельзя утверждать, что именно GATT disconnected, робот выключен, capture reader завис или устройство не отвечало.
- **Сильная UI-проблема:** `BleRobotClient.RequestConnectivityCheckAsync` при отсутствии PDT54 выбрасывает `TimeoutException`, из-за чего основной Connect Checking сообщает ошибку вместо организации полезной безопасной passive telemetry картины. `RobotWorkspaceControl.QuickMotorLinksRequested` раньше делал тот же PDT54 **до** `wheelShow/knifeShow` — тайм-аут прерывал даже их, несмотря на их доступность. Исправление: тайм-аут `PDT54` не должен отменять независимые read-only probes.
- **Кандидат безопасного исправления в PR:** Connect Checking после timeout `PDT54` запрашивает `WheelMotors`, `CuttingMotors`, `LiftMechanism` только через существующие read-only пути, выводит `PDT_INFO 54 NO RESPONSE · LIVE RX N узлов` и **не объявляет hardware PASS**. Quick Motor Links выполняет пассивный motor RX даже после PDT54 timeout. Это не заменяет оригинальный OEM hardware check и не разрешает `wheelSet`/`knifeSet`/активное движение подъёма.
- **Следующий этап:** более широкая fallback-матрица аппаратных модулей с ttl/freshness для LUBA 3: BMS/Wi-Fi/4G/LoRa/RTK/camera/LiDAR/IR/IMU/MCU/колёса/cutters/lift; только подтверждённые источники, серое **NOT SUPPORTED** лишь при доказанной отсутствующей аппаратной возможности. Без ответов PDT54 эти данные должны называться `TELEMETRY RX`/`NO DATA`/`STALE`, но не `PDT54 PASS`. Добавить сохранение сквозного requestId/sessionId/transport receiver для невозможных `PDT54`, `PDT4`, `PDT60` и проверки против MamoSuite LUBA 3 2.3.31.69.

### Release gates и таблица состояний
1. END TASK: `PAUSED→READY` 2 fresh RX + no ACK → `TASK ENDED STATE VERIFIED (NO ACK)`; ACK без READY → `INCONCLUSIVE`; 18×PAUSED после команды → `INCONCLUSIVE`; чужой robot/session RX → не учитывать.
2. PDT_INFO54: две успешные доставки TX, 8s без RX → `PDT54 NO RESPONSE` плюс пассивные свежие значения, без блока других диагностик; при частичном или stale RX не рисовать зелёный.
3. После BLE RX SILENT без новых кадров UI переводит показания в `STALE` и предлагает безопасный reconnect; не выдаёт доступный TX/прошлую дату за новый успешный RX.
4. Проверка на этой LUBA 3, минимум одной LUBA 2 и других прошивках; сопоставление OEM MamoSuite, Windows CI + regressions; **никакого нового моторного действия ради Connect Checking.** Изменения в PR не считаются аппаратно принятыми до физического повторного прогона.

---

## Текущая регрессия VSQSQ58W · абсолютная/неразрешимая TAR-ссылка full/current · сборка 0.61.3 (2026-10-20)

**Вторая реальная ошибка пользователя после первого symlink-fix:** GPT FULL+MINI export сообщает `Небезопасная цель TAR-ссылки: userdata/log/full/current`; исходный TAR.ZST сохранён в `Upload Archive/incoming` с timestamp 2026-10-20 15:24. Из нового сообщения нельзя определить `TarEntry.LinkName`: строгий `ResolveTarLink` выдает это сообщение при пустом, абсолютном, drive/colon, NUL целевом значении. Нельзя выбирать один вариант без чтения TAR.

**Подтверждённая причина в v0.61.2:** `ArchiveExtractionService.ExtractTarSafelyAsync` вызывает `ResolveTarLink` до копирования всех обычных файлов и при unsupported target бросает `InvalidDataException`, срывая весь GPT ZIP. Предыдущий успешный CI проверял только **синтетическую относительную** ссылку `current -> 76_20261001_152308`, не настоящую прошивку VSQSQ58W.

**Внесённое исправление для 0.61.3 (не считать готовым до зелёного CI/публикации):**
1. **Всегда сохранить обычные TAR файловые данные**, директории и весь FULL+MINI за вычетом исключительно MINI/sensorpub/*.raw в GPT-копии. Проверять byte counts/ZIP inventory, не менять оригинал.
2. **Обрабатывать ссылки исключительно как инертные metadata**. При невозможности безопасно разыменовать `LinkName` (абсолютный путь, dangling link, цикл, неизвестный format target) записывать `UNSAFE_NOT_FOLLOWED` либо `UNRESOLVED`, `reason` в `PACKAGE_MANIFEST.json`, никакого `File.Open`/создания symlink/hardlink в Windows. Не выдавать непроверенные алиасы за восстановленные FULL данные.
3. Сохранять `source_links_total`, `source_links_resolved`, `source_links_unresolved`, `link_target`, `resolved_target` и `link_strategy`; отдельная пометка `source_member_content_verified` подтверждает только физические содержательные записи, а не доступность alias.
4. В UI после подготовки ZIP **показывать предупреждение** о неразрешённых TAR-ссылках, не маскировать его зелёным PASS. Если обычные записи корректны, выдавать валидированный ZIP с явной caveat, а не снова падать в "Небезопасная цель". Ошибки traversal в **имени архивной записи**, device nodes и файловые конфликты остаются fail-closed.
5. Windows regression: в TAR.ZST `full/current` → valid internal, второй alias → абсолютный firmware-style target, третий → отсутствующий target, два взаимно циклических aliases. Все полноценные FULL+MINI regular entries проходят checksum/ZIP inventory; ни одна ссылка не материализуется; original source remains untouched. Живую проверку **именно реального** VSQSQ58W из `incoming` провести отдельно (файла нет в доступном коду репозитории).

**Релизный принцип:** новая сборка не доказывает исправность END TASK или физически безопасный запуск моторов; не менять контроллерные команды в этом патче. Публиковать `LUBA Service Lab.exe` только после успешных Windows CI gates.

---

## Реализация первого безопасного пакета ТЗ · 2026-10-20 (PR #56, preview EXE v0.61.2-test)

**Код объединён с main через PR #56, Windows x64 CI успешно прошёл.** Это checkpoint реальной реализации, не маркировать всё исходное ТЗ выполненным.

**Выполнено в коде:**
1. `Services/AppPaths.cs`: централизован `%LOCALAPPDATA%\LUBA Service Lab`. До инициализации окон запускается однонаправленная недеструктивная копия legacy `Local\LUBA Link Inspector`, `Local\LUBA Diagnostic Lab\TestSessions`, `Roaming\LUBA Link Inspector\positioning-test-settings.json` и старых Documents Diagnostics. Новый путь применяется к Captures, ChargingSessions, TestSessions, Secrets, сервисным credentials, ErrorHistory, Notifications, cache, warranty, positioning settings, diagnostics, GPT staging. Старые данные не удаляются и существующие файлы цели не перезаписываются. Копируемые файлы проверяются SHA256.
2. Визуальная общая таблица MamoSuite Connect Checking теперь без RAW/Live столбцов: №, Узел, Категория, Статус, Детали. Детали многострочные без ellipsis, row min height. RAW и live доступны в модели и составляют читаемую строку деталей; PASS не выводится лишь из пассивной телеметрии.
3. `PDT_CUTTER_MOTOR` показывает реальную read-only `knifeShow` L/R скорость и фазовый ток, различает passive RX и hardware PDT54, помечает stale по истечении интервала. `PDT_LIFT_MOTOR` получает `height` как POSITION RX (не MOTOR PASS). Для известного профиля серым маркируется подтверждённое отсутствие LiDAR, Wheel/Cutter/Lift из capability-флагов.
4. `ArchiveExtractionService` читает безопасные **внутренние** TAR symbolic/hard links без создания Windows symlink, проверяет имя, каноническую внутреннюю цель, циклы и dangling; `ChatGptMainLogsPackagingService` сохраняет такие links в `PACKAGE_MANIFEST.json` GPT ZIP. Добавлен regression TAR.ZST с `userdata/log/full/current` на каталог FULL с отложенными в потоке файлами. Оригинальный TAR.ZST не изменяется, политика исключения `MINI/sensorpub/*.raw` сохраняется.
5. `DownloadLogsAsync` сохраняет путь полученного не-пустого архива при поздней ошибке переименования/UI и не выдаёт ложное «робот не загрузил логи»; не добавляет второй upload.
6. EXE Windows publish получает user-facing имя `LUBA Service Lab.exe` при сохранённом внутреннем AssemblyName `LubaLinkInspector`; Product/Title/Description настроены на единый бренд, workflow проверяет FileVersion после renaming.

**Не считать выполненными / аппаратно подтверждёнными:**
- **P0 END TASK:** пользовательский робот VSGAUVB9 ранее показал NO ACK/18×PAUSED=19. OEM MamoSuite routing/ACK всё ещё не установлен; нынешний END TASK алгоритм аппаратно не починен.
- **ACTIVE MOTOR PULSE / ON CHARGING DOCK:** автоматические импульсы и обход READ ONLY не включены, отдельная адресация колёс/дисков и независимый аппаратный safe STOP не верифицированы.
- **Migration/branding P1:** нет полного migration dry-run UI/journal/conflict wizard, подтверждённого удаления старых копий и отдельной проверки на реальных установках; копирование сейчас conservative best-effort и может занимать время на больших legacy capture. Old data остаются сохранены.
- **Archive P0:** реальные байты VSQSQ58W TAR.ZST и `TarEntry.LinkName` ещё не проверены; тест использует синтетический внутренний link. Дополнительные unsafe alias cases/TAR.GZ/large corpus tests и строгая проверка целостности каждого переданного архива остаются.
- **FULL archive false-error:** поздние файловые/UI ошибки отделены; нет полной HTTP phase/event timeline и формальной проверки содержимого TAR.ZST/ZIP после POST, что требуется по ТЗ.
- **Connect Checking:** детальная firmware capability matrix, доказательная семантика отдельного Encoder/AS5600 vs Lift и тесты на разных поколениях ещё открыты.
- **RTK/Forensic/first PARK cycle:** аппаратные и архивные проверки, обозначенные в иных разделах, не заменены этим пакетом.
- **Выдача EXE:** PR CI компилирует проверочный EXE, но без отдельной просьбы пользователя не публиковать новый релиз и не объявлять, что установленная версия на ПК обновлена.

**Гейт:** перед сообщением «готово» убедиться, что PR слит, Windows CI на точном коммите зелёный и дальнейшие аппаратные критерии выполнены отдельно.

---

## P1 · Единое имя приложения и единое хранилище LUBA Service Lab (требование 2026-10-20)

**Запрос пользователя:** «Пересмотри, куда сохраняются дополнительные папки нашего приложения. В Local я вижу две разные папки LUBA Link Inspector и LUBA Service Lab. Хочу, чтобы приложение называлось LUBA Service Lab. Проверь, почему папка также создаётся в My Documents».

### Диагноз: проверено по текущему исходному коду main v0.61.1
Два каталога в `%LOCALAPPDATA%` — **результат несовогласованных hardcoded путей**, а не дубликаты, создаваемые Windows. Дополнительно обнаружены третье отдельное локальное хранилище **LUBA Diagnostic Lab** и старый каталог в **Roaming**. Факт существования каждого каталога именно на пользовательском ПК подтверждает пользователь лишь для первых двух; остальные — установленные **в коде потенциальные/используемые пути**.

| База Windows / каталог | Источники в коде и назначение | Причина появления |
|---|---|---|
| `%LOCALAPPDATA%\LUBA Link Inspector\Captures` | `Services/CaptureStore.cs`, `RobotWorkspaceControl.OpenCaptureFolder`: BLE JSONL | Старая константа пути; создаётся при начале capture/ручном открытии папки |
| `%LOCALAPPDATA%\LUBA Link Inspector\ChargingSessions` | `Services/ChargingSessionStore.cs`: журнал зарядок | **Конструктор создаёт каталог**, вызывается из рабочего окна |
| `%LOCALAPPDATA%\LUBA Link Inspector\Secrets` | `ProtectedWifiCredentialStore.cs`: Wi-Fi, DPAPI current user | Старая константа; запись может запускаться при создании workspace |
| `%LOCALAPPDATA%\LUBA Link Inspector` (файлы/подпапки) | `OpenApiCredentialStore.cs` (service account DPAPI), `RobotModelCacheStore.cs`, `WarrantyStore.cs`, `RobotErrorHistoryStore.cs`, `RobotNotificationStore.cs` | Непоследовательные локальные хранилища для учётных данных, кэша, гарантий, ошибок, уведомлений |
| `%LOCALAPPDATA%\LUBA Service Lab\Upload Archive\incoming` и временные подпапки | `RobotWorkspaceControl`, `NodesWindow`, `ChatGptMainLogsPackagingService`: исходный роботный TAR.ZST, staging, GPT-перепаковка | **Новое** имя приложения; сохранять исходник после неудачной GPT перепаковки |
| `%LOCALAPPDATA%\LUBA Service Lab\AI\staging` | `AiArchivePackagingService.cs` | Раздел для временной AI-обработки |
| `%LOCALAPPDATA%\LUBA Service Lab\CrashLogs`, `Forensic Errors` | `App.xaml.cs`, `NodesWindow.Forensic.cs` | Журналы аварий/Forensic |
| `%LOCALAPPDATA%\LUBA Diagnostic Lab\TestSessions` | `DiagnosticRunStore.cs` — сессии тестов; **конструктор вызывает `Directory.CreateDirectory`** | **Третий корневой каталог**, который создаётся при инициализации `NodesWindow` |
| `%APPDATA%\LUBA Link Inspector\positioning-test-settings.json` | `PositioningTestSettingsStore.cs`, `SpecialFolder.ApplicationData` (Roaming) | Четвёртое место, отличное от Local: LoRa/RTK тестовые настройки |
| `Documents\LUBA Link Inspector\Logs` | `RobotWorkspaceControl` устанавливает **только значение по умолчанию** в `LogFolderBox` и передаёт его `NodesWindow.LogFolder`; `NodesWindow.AnalyzeConnectedRobotWithAiButton_Click` явно вызывает `Directory.CreateDirectory(LogFolder)` после получения архива | Папка может появляться **при конкретной операции** анализа/экспорта; **само присвоение пути не создаёт её** |
| `Documents\LUBA Link Inspector\Diagnostics` | `NodesWindow.SaveComplexTestError` → `complex-test-errors.log`; `MammotionOpenApiClient.DiagnosticLogPath` → `mammotion-service-errors.log` | **Запись диагностической ошибки** вызывает `Directory.CreateDirectory` и создаёт legacy-папку |
| `%TEMP%\LubaForensicLab` / `LubaForensicNested` | `LocalForensicAnalyzer.cs` | Временная Forensic staging-работа; оценить очистку после сбоев/отмены |

**Что известно и что нет:** по исходникам доказано, что приложение задаёт эти пути и в указанных местах создаёт папки. Нет инвентаря компьютера пользователя, поэтому не утверждать, что каждый путь реально существует/заполнен. `Documents` через `SpecialFolder.MyDocuments` может быть перенаправлен в OneDrive или другую известную Windows папку — нельзя жёстко склеивать `C:\Users\...\Documents`.

### Утверждённый стандарт: приложение LUBA Service Lab, одна база для данных
1. **Единственное пользовательское имя продукта: `LUBA Service Lab`.** В заголовке Windows/WPF, шапке приложения, диалогах, ErrorBox, свойствах Windows EXE (`Product`/`FileDescription`), ярлыках, документации, GitHub Release, UI внутренних путей и подсказках убрать legacy display text `LUBA Link Inspector` и `LUBA Diagnostic Lab`. Технические namespace `LubaLinkInspector`/имя проекта можно сохранить внутри ради стабильности API; они не должны определять видимые папки/название продукта.
2. **Одна централизованная настройка `AppIdentity`/`AppPaths`** вместо hardcode во множестве сервисов: `ProductName = "LUBA Service Lab"`, `DataRoot = Path.Combine(Environment.GetFolderPath(SpecialFolder.LocalApplicationData), ProductName)`. Ни один сервис не составляет путь независимо из legacy-строк. Пути получать через типизированный resolver, покрыть Windows known folders/длинные пути/необычные профили, права, отсутствие диска, пустой путь, раздельные учётные записи.
3. **Целевая структура в одной базе:** `%LOCALAPPDATA%\LUBA Service Lab\` с подпапками `Captures\`, `ChargingSessions\`, `TestSessions\`, `ErrorHistory\`, `Notifications\`, `Cache\`, `Settings\` (включая positioning-test-settings), `Secrets\`, `Diagnostics\`, `CrashLogs\`, `Forensic Errors\`, `AI\staging\`, `Upload Archive\incoming\`. При необходимости выделить `Warranty\`, если текущий `warranty.json` переносится из корня. Имена подпапок должны быть устойчивыми для совместимости с текущими экспортами и ссылками UI.
4. **My Documents по умолчанию не захламлять.** В обычном запуске, BLE scan/connect, записи ошибок или тестов **не создавать** `Documents\LUBA Link Inspector` или `Documents\LUBA Service Lab` автоматически. Внутренние диагностические логи и файлы ошибок — под `%LOCALAPPDATA%\LUBA Service Lab\Diagnostics`. Для больших исходных архивов и готовых GPT/Forensic ZIP показывать пользователю **выбор конечной папки** и помнить последний подтверждённый выбор в `Settings`; открытие выбора без сохранения ничего не создаёт. Не назначать скрытый системный каталог в качестве единственного безусловного места для *важного* экспортного оригинала.
5. **Разделение постоянных данных и временных:** session history/capture/ошибки и подтверждённые архивы не удалять автоматически; staging `AI\staging`/временные `Upload Archive\{guid}`/TEMP — чистить при успешном завершении с безопасными сроками для осиротевших данных. **Исходный TAR.ZST при ошибке/отмене не удалять** (особенно случай `SymbolicLink full/current`); показывать полный путь внутри приложения и кнопку «Открыть папку». Любая очистка обязана обходить только собственные пути staging, не пользовательские экспорты.
6. В UI добавить **«Хранилище / Папки данных»** (настройки/диагностика): единый внутренний каталог, каталог выбранных экспортов, кнопки «Открыть», список фактически созданных подпапок и статус переносимых legacy-данных. Строка `LUBA Service Lab` в интерфейсе не означает автоматическое перенесение старых файлов; показывать фактический resolved path.

### Миграция существующих данных без потери информации (P0 для выпуска переименования)
1. На первом запуске новой версии **обнаружить, не удалять** существующие четыре корня: `Local\LUBA Link Inspector`, `Local\LUBA Service Lab` (цель может уже содержать новые данные), `Local\LUBA Diagnostic Lab`, `Roaming\LUBA Link Inspector`, а также оба legacy пути в `MyDocuments`. Составить план каждого существующего файла: `source → destination`, число файлов/байты/хэши; предложить пользователю просмотр и перенос Documents архивов, а не автоматически переносить гигабайтные пользовательские экспорты.
2. Переносить конфигурацию, LoRa-настройки, model cache, capture JSONL, charging sessions, TestSessions, гарантийные данные, notifications/error history и сервисные учётные данные **без подмены и потери**. Уникальные имена и ключи роботов сохранять; если в новой папке уже есть файл, не заменять его вслепую — проверка хэша, конфликт/версия/backup и безопасное объединение где схема позволяет.
3. **Secrets и Mammotion credentials (DPAPI)**: на том же Windows пользователе проверять возможность расшифровать и повторно защитить текущим пользователем, без вывода паролей в логи/отчёты. Другой Windows user/перенос с другого ПК может не расшифровать DPAPI — оставить исходный файл на месте и честно запросить повторный ввод, не перезаписывать его пустыми данными. Не включать Secrets в ZIP GPT/Forensic и не логировать private paths с токенами.
4. Идемпотентный migration journal в новом `Settings` с версией схемы, dry-run, safe-copy → verify bytes/hash → atomic rename в целевой папке → mark completed. На crash/cancel сохранять старые источники и корректно возобновлять; без перезаписи файлов другой вкладки/активной сессии. **Старые папки не удалять автоматически**. После подтверждения пользователем успешной миграции предложить отдельную кнопку удаления **только обнаруженных, уже проверенных legacy-копий**, с обзором и подтверждением.
5. Перейти на новую папку **для всех новых записей** после успешной миграции, поддержать чтение legacy на период перехода без создания там новых данных; исключить ситуации, где одна и та же зарядная сессия/RobotKey появляется из двух мест и портит итоговую историю.
6. **Выпуск/EXE:** текущий `src/LubaLinkInspector/LubaLinkInspector.csproj` задаёт `<AssemblyName>LubaLinkInspector</AssemblyName>`, а `.github/workflows/windows-build.yml` публикует `LubaLinkInspector.exe`; несколько MessageBox всё ещё используют старое название. В рамках реального ребрендинга определить официальное имя выдаваемого EXE, предпочтительно **`LUBA Service Lab.exe`**, и обновить сборку/publish path, UI, artifact verification, GitHub Release asset, документацию и прямую ссылку. При этом не ломать невидимые runtime resource names и не оставлять CI, ожидающий только старое имя. Старые ссылки на релизы остаются историческими, новую ссылку указывать для новой версии; новая версия/метаданные должны пройти уже утверждённый version gate.
7. README и `docs/BUILD-WINDOWS.md` должны отражать единое название и новые пути. Не скрывать сдвиги путей и не объявлять исправлением простое переименование строк без миграции существующих файлов.

### Приёмка / регрессии
- [ ] Чистая Windows-учётная запись: открыть приложение, несколько вкладок, подключить робота, выполнить capture/charge/forensic/complex/AI workflow; **новые данные появляются только** под `Local\LUBA Service Lab` (кроме осознанно выбранных пользователем экспортов); прежние два/три корня и Documents legacy **не создаются**.
- [ ] `MyDocuments` остаётся без новых папок до явного выбора пользователя; ошибки complex/mammotion логируются локально, пользовательские Full/GPT экспорты сохраняются именно в выбранное место. Проверка с OneDrive-redirection.
- [ ] Два разных робота: история зарядок, captures, RTK настройки, тестовые сессии и ошибки изолированы; migration idempotent, нет потери данных или смешения SN.
- [ ] Обновление **с текущих установок** с legacy folders: сохранены и доступны все пользовательские файлы, тестовые сессии, сертификаты/сервисные credentials (где DPAPI разрешает), настройки, crash logs, FULL TAR.ZST при failed GPT export. Работают rollback/resume/conflict/недостаток места/permissions/выключение питания в процессе переноса.
- [ ] `LUBA Service Lab` видно во всех user-facing названиях, файле программы, свойствах EXE, release и справке; Windows CI, bundled assets, resource lookup, директория output/release и тест версий не сломаны ребрендингом.
- [ ] Автоматический static guard сканирует новые правки к `src`: не допускать hardcoded `LUBA Link Inspector`, `LUBA Diagnostic Lab` в **активных output paths**; исключения только явные legacy-read migration helpers. Runtime integration tests проверяют resolver, миграцию и отсутствие нежелательного создания Documents.
- [ ] **Статус: OPEN / ТЗ.** Все правки этого коммита — **только документация**; исходные папки пользователя не удалять, код/EXE пока не менялся, новый build не выпускать без запроса.

---

## P0 · GPT FULL + MINI TAR.ZST: SymbolicLink `userdata/log/full/current` останавливает экспорт (репорт 2026-10-20)

### Подтверждённая ошибка пользователя
При выгрузке и подготовке GPT-копии программа пишет:

```text
Сохраняю FULL + MINI вместе; исключаю только *.raw внутри MINI/sensorpub из GPT-копии.

ОШИБКА:
Неподдерживаемый элемент TAR (SymbolicLink): userdata/log/full/current.
Архив нельзя считать полным, поэтому перепаковка остановлена.
```

Исходный скачанный `Luba-VSQSQ58W_20261020_105301.tar.zst` сохранён в локальном `Upload Archive/incoming`, то есть **ошибка возникла при распаковке/перепаковке, а не является доказательством сбоя выгрузки роботом**. Полный локальный путь пользователя не сохранять в лог/репозиторий. **Цель ссылки `current` в фактическом TAR неизвестна** до чтения `TarEntry.LinkName` исходного архива; не выдавать предположение о ссылке на последнюю сессию за подтверждённый факт.

### Подтверждённая кодовая причина
- `src/LubaLinkInspector/Services/ArchiveExtractionService.cs`, `ExtractTarSafelyAsync`: все `TarEntryType.SymbolicLink` и `HardLink` безусловно приводят к `InvalidDataException` с текстом пользователя. Это **точный источник текущей ошибки**. Запись `userdata/log/full/current` — не обычный FULL-файл, а TAR-ссылка: у неё есть `EntryType` и `LinkName`.
- `src/LubaLinkInspector/Services/ChatGptMainLogsPackagingService.cs` до создания ZIP вызывает `ExtractSourceAsync` и требует совпадения исходного inventory с файлами в staging. Сейчас inventory моделирует **только обычные файлы и директории**; безопасно проигнорировать ссылку без отдельной сущности нельзя — она будет потеряна или начнутся ложные сообщения о полноте.
- `tools/MiniArchiveRegression/Program.cs` проверяет TAR.ZST, но существующие fixtures содержат обычные файлы/директории и **не моделируют штатную символическую ссылку** `full/current`. Отсюда «зелёный CI» при реальной ошибке.
- Безопасная первоначальная остановка вместо слепого следования symlink — правильная fail-closed защита; исправление должно добавить **безопасную поддержку**, а не разрешить произвольное разыменование ссылок файловой системой Windows.

### Обязательная реализация (P0, только чтение, без потерь)
1. **TAR inventory хранит тип каждого элемента:** regular file / directory / symbolic link / hard link; для links записывать исходный `Name`, `LinkName`, размер/тип, нормализованный путь, разрешённую цель, решение `PRESERVED/RESOLVED/UNRESOLVED/BLOCKED`. Не пропускать ссылки бесследно и не выдавать `COMPLETE` без проверки всех записей.
2. **Безопасная проверка путей до создания файла:** проверять оригинальное имя TAR и `LinkName` **до** любых «исправлений»/sanitization. Запрещать абсолютные пути, UNC/Windows drive, NUL, неожиданные separators, разрешение за пределы логического корня архива, неожиданные `..`, path collision/file-vs-directory conflict, цепочки с циклом, превышение лимитов глубины и количества. Внутренние относительные `../` разрешать только после полного канонического сведения с доказательством, что они остаются **внутри архива**; не молча удалять `..` из реального имени (как нынешний extractor). Для `SymbolicLink` разрешение относительного `LinkName` идёт от директории ссылки; для TAR `HardLink` учитывать отдельные правила имени цели согласно формату. Никаких ссылок наружу, на локальные файлы или на сетевые ресурсы.
3. **Обычная штатная ссылка** `userdata/log/full/current` не должна ломать всю GPT-перепаковку, если `LinkName` указывает на **существующую безопасную цель ВНУТРИ исходного TAR**. Для ссылки на директорию сохранять запись `SYMLINK_DIRECTORY` и семантику алиаса в `PACKAGE_MANIFEST.json` (`path`, `link_target`, `resolved_target`, `kind`, `resolution`, `source_index`). В ZIP, где Windows symlink ненадёжен, **не создавать реальный Windows symbolic link**; предпочесть явный manifest-ссылочный дескриптор, оставив все физические файлы target-directory из FULL и весь MINI. Если потребитель ZIP требует доступа через путь `full/current`, опционально создать виртуальное представление/copy с строгими ограничениями, ясно пометить alias vs реальные файлы, проверить суммарный размер и отсутствие двойного подсчёта. Не размножать гигабайтные FULL данные молча.
4. **Target сначала подтверждать на инвентаре TAR, а не текущей файловой системе;** поддержать `forward reference`, цепочку link→link с пределом переходов, hardlinks к файлам внутри TAR и symlink к каталогам. Отсутствующая или небезопасная цель должна давать **конкретный `UNRESOLVED LINK` / `UNSAFE LINK`**, путь+тип+санитизированную цель и сохранение оригинального TAR.ZST без повреждения/удаления. Нельзя выдавать `ALL FULL FILES PRESENT`, если реальный целевой контент отсутствует; статус `INCOMPLETE/INCONCLUSIVE` и диагностический отчёт.
5. **Правило фильтрации НЕ МЕНЯЕТСЯ:** в **GPT-копии** исключаются **только физические файлы `*.raw` внутри MINI/.../sensorpub/** (case-insensitive; также `mini(4)`). Все прочие FULL/MINI/BlackBox/GNSS/INS/RTK/VIO/log файлы и пустые папки сохраняются. Учитывать ссылочные алиасы: нельзя обходным путём через symlink вернуть в GPT-копию исключённые MINI/sensorpub RAW, даже если у алиаса другое имя. Исходный TAR.ZST остаётся байт-в-байт нетронутым; оригинальная полнота и GPT-правило отражаются раздельно.
6. **Верификация финального ZIP:** отдельно сверять `regularFiles`, `directories`, `links`, разрешённые alias-links и список осознанно удалённых MINI/sensorpub RAW. ZIP содержит все допустимые содержательные файлы + manifest и link descriptors; число symlinks и пути реально проверяются, а не тихо выпадают из source inventory. Manifest учитывает `source_links_total`, `resolved_links`, `unresolved_links`, `link_strategy`; статус `COMPLETE CONTENT + LINK METADATA PRESERVED` возможен только при валидированной ссылочной модели и полноте содержимого. По возможности хранить оригинальные link target strings для forensic; не относить alias к новым уникальным данным.
7. **UI:** сообщать `Найдены символические ссылки TAR: N · безопасно разрешено: M`, показывать цель `full/current → <resolved internal path>` в диагностике и различать `GPT ZIP ГОТОВ` и `В ОРИГИНАЛЕ ЕСТЬ НЕРАЗРЕШЁННЫЕ ССЫЛКИ`. Если ошибка, показывать фазу `EXTRACT / RESOLVE LINK / VALIDATE INVENTORY / PACKAGE`, путь исходного сохранённого архива и возможность повторить только **локальную перепаковку** без новой загрузки с робота. Не добавлять исходные пользовательские Windows пути, приватные имена/SSIDs в публичные релизные заметки.
8. **Безопасность:** по-прежнему отклонять TAR device nodes (`BlockDevice`, `CharacterDevice`, `Fifo`), заархивированные traversal path, zip-slip, Windows NTFS special paths, symlink-to-outside, cyclic/dangling links. Не выполнять физическое создание OS symlinks/hardlinks, не допускать `Directory.EnumerateFiles` под неконтролируемыми ссылками, не открывать внешний target. Проверить лимиты распаковки от архивных бомб, file count, maximum path, nested alias/recursion.
9. **Тесты регрессии `MiniArchiveRegression` / Windows CI** (не менее):
   - `userdata/log/full/current` → относительный каталог с реальными FULL логами (нормальный случай), включая ссылку раньше цели;
   - symlink → regular file, безопасный hardlink, два alias к одному FULL;
   - symlink target относительный с `..` внутри архива, абсолютный / внешний / UNC / drive, циклический `current↔latest`, dangling и конфликтующие имена;
   - TAR с device/FIFO, дубликаты, file/directory collision, broken/truncated stream, ZIP с нестандартными external attributes;
   - фильтрация только MINI/sensorpub RAW и защита от alias обхода фильтра, все остальные MINI/FULL сохранены, zero-byte files, пустые каталоги;
   - `input.tar`, `input.tar.zst`, `input.tar.gz`, обработка >500 MB и multipart без потерь;
   - финальные ZIP и manifest инвентарь совпадают с *разрешёнными* исходными TAR-элементами, исходный compressed TAR SHA256 не изменился.

### Приёмка по реальному инциденту VSQSQ58W
- [ ] Прочитать **сам** `Luba-VSQSQ58W_20261020_105301.tar.zst` либо выборку `tar -tvf`/TAR headers; определить **реальный LinkName** для `userdata/log/full/current` и наличие target в архиве. Пока сам файл недоступен, точное назначение ссылки **не подтверждено**.
- [ ] При валидном внутреннем target функция создаёт корректный **один GPT ZIP** FULL + MINI, удаляет только разрешённые sensorpub RAW и документирует alias `current`, не выдавая исходную ошибку SymbolicLink.
- [ ] При missing/external target не создавать фиктивный полный ZIP и не следовать за ссылкой на диск; показать причину и сохранить оригинальный TAR.ZST.
- [ ] Прогнать большой реальный TAR.ZST, сравнить инвентарь, байты исходных non-RAW данных, MANIFEST и конечный размер; повторить после отмены и после Windows-сборки.
- [ ] **Текущий статус: OPEN / ТЗ.** Исправление ещё **не реализовано** и не проверено на реальном VSQSQ58W. Новый EXE не выпускать без явного запроса пользователя.

---

## CONNECT CHECKING — таблица, Encoder/Lift, Cutter Motor и поддержка модели (запрос 2026-10-20)

**Пользовательское ТЗ:** «Убрать столбы RAW и ЛАЙВ. Столбец с деталями расширить, чтобы было видно все надписи. Пересмотреть значения энкодера и лифт мотора, почему они раздельно. Также каттер мотор всегда показывается как NO DATA на всех роботах. Те параметры, которые не поддерживаются роботом, показывать серым».

**Область:** именно существующая общая таблица **MamoSuite · Connect Checking** в `src/LubaLinkInspector/NodesWindow.xaml`, `MamoSuiteConnectivityGrid`, а не позиционная RTK Connect Checking в разделе RTK/VIO/LiDAR. Не удалять отдельные моторные телеметрические графики/диагностические панели.

### UI: убрать RAW и LIVE, расширить детали
1. Убрать из **видимой таблицы** два столбца `RAW` (`HardwareRaw`) и `Live` (`LiveStatus`). Оставить компактные понятные колонки **№ / Узел / Категория / Статус / Значение и детали**. RAW и LIVE **не удалять из модели, декодера, журналов и служебной диагностики**: исходные значения, время RX и тип источника нужны для сервисных доказательств.
2. Увеличить долю ширины колонки **«Значение / детали»** (вместо текущих `1.6*` после множества узких столбцов) до основного свободного пространства. Настроить `TextWrapping=Wrap`, `TextTrimming=None`, `MinWidth` и многострочную ячейку, `RowHeight=Auto` / `MinRowHeight`, вертикальное выравнивание и разумные отступы. При малом окне допускать горизонтальный скролл/расширение окна, **не обрезать текст многоточием**. Проверить масштабирование Windows 100/125/150%.
3. В новом **«Статус»** объединить факты PDT_INFO 54 (аппаратный результат) и свежей live-телеметрии в ясный **не вводящий в заблуждение** итог. `PASS` только при явном подтверждённом hardware PASS; `RX` / `VALUE` — лишь если реально пришёл телеметрический ответ. Состояния `FAIL`, `NO DATA`, `STALE`, `NOT SUPPORTED`, `UNKNOWN SUPPORT` и `PARTIAL` не смешивать. Не превращать один лишь RX в доказательство исправного мотора, электроники или энкодера.
4. В **«Деталях»** собрать удобочитаемые проверенные поля обеих групп: `PDT_INFO 54 status/RAW`, реальные числа с единицами **только при подтверждённой калибровке**, раздельные каналы L/R либо LF/RF/LB/RB, возраст/время актуального ответа, источник, причина отсутствия данных/поддержки. Длинные подробности — многострочно, полный текст всегда доступен без обрезки; Tooltip/копирование — дополнение, не замена видимости.
5. Сохранить обновление в реальном времени, подсветку подтверждённой ошибки, сортировку/группировку, отсутствие размножения новых строк при повторном PDT54 и изоляцию отдельных вкладок/подключений роботов. UI должен работать при пустых, stale и частичных ответах.

### Encoder и Lift Motor: сверить смысл, источники и связь
**Проверено в существующем коде:**
- `CreateMamoSuiteConnectivityRows` создаёт **две разные строки**: `PDT_ENCODER` (группа «Датчики») и `PDT_LIFT_MOTOR` (группа «Приводы»). Комментарий отмечает, что Encoder приходил у предыдущих поколений, а в расширенном PDT54 VA32XZEJ от 2026-10-08 отсутствовал.
- `UpdateMamoSuiteLiveLayer` связывает `CheckAs5600Text` **только** с `PDT_ENCODER`. В ветке `case "lift"` вызов `SetConnectionCheck(CheckAs5600Dot, CheckAs5600Text, snapshot.Value("height") ...)` отмечает датчик как RX, полученный из **`liftMotorShow` (130/43, height)**. Это доказывает доступность показания положения, но **не обязательно** существование отдельного AS5600 или исправность привода.
- `PdtFirmwareRegistry.LiftLegacy` описывает 130/43 как legacy transport, **не firmware-confirmed case**. В реальном VSANNCF3 current было 0 даже при движущейся высоте: ток подъёма **не подтверждён**; не представлять 0 как реальный электрический ноль.

**Задание:**
1. Для каждой модели/поколения сопоставить `PDT_ENCODER` и `PDT_LIFT_MOTOR` с OEM/PDT54 ответами, реально доступным позиционным сенсором, `liftMotorShow height` и фактическим моторным тестом. Установить, обозначает ли Encoder **физически отдельный датчик**, диагностический alias высоты Lift или другое устройство. **Не объединять автоматически** только из-за общего значения height.
2. В UI сгруппировать логически как **«Lift Motor / Position Sensor (Encoder)»** с двумя понятными подстроками/деталями **«Мотор подъёма»** и **«Датчик положения / Encoder»**, если это действительно один механический узел с двумя независимыми критериями. Если OEM показывает самостоятельные блоки с разными отказами — сохранить отдельные строки с явной взаимосвязью/подсказкой.
3. Для **Encoder** проверять свежесть `height`, наблюдаемое изменение при безопасном подтверждённом цикле подъёма, сырые значения датчика, где они есть; статичное значение `height` лишь `POSITION RX`, не `ENCODER PASS`. Для **Lift Motor** использовать доказанный результат PDT54/привода, target/actual, движение, достигнутую высоту, ошибки и корректно валидированный ток. Не маркировать motor PASS из одного `height RX`.
4. Если `PDT_ENCODER` реально отсутствует на данной ревизии, но есть другой position sensor или общее `height`, **не объявлять весь Lift NOT SUPPORTED**. Разделять `LEGACY KEY NOT AVAILABLE`, `POSITION RX`, `MOTOR NO DATA` и `MODEL DOES NOT HAVE SENSOR`; последний статус требует доказанной capability/profile.
5. Добавить приёмку на двух реальных поколениях: где `PDT_ENCODER` действительно есть, где его нет, и при движущемся подъёме с `current=0`. Во всех случаях не должно быть ложного FAIL/PASS, дублирования измерений или смешения данных датчика и тока мотора.

### Cutter Motor всегда NO DATA: восстановить связку источников
**Кодовая находка, требующая живой проверки:** `PDT_CUTTER_MOTOR` присутствует в начальном списке Connect Checking, а `ApplyCuttingTelemetry` уже получает `knifeShow (130/25)` с `lKMSpe/rKMSpe` и `lKMCur/rKMCur`, обновляет `_lastCutterSampleAt` и графики. Однако `UpdateMamoSuiteLiveLayer` **не содержит соответствия для Cutter Motor**, и `case "cutting"` не пишет в строку `PDT_CUTTER_MOTOR`. Отсутствие `PDT_CUTTER_MOTOR` в отдельном PDT_INFO 54 тоже оставляет hardware-поле `NO DATA`. Это **сильная гипотеза причины** постоянного `NO DATA` в таблице, но не доказательство, что каждое поколение поддерживает этот PDT54 ключ.

**Обязательная реализация:**
1. Привязать `PDT_CUTTER_MOTOR` к свежей **read-only** телеметрии `knifeShow`, а также поддерживаемым extended knife motor RX. В статусе показывать `TELEMETRY RX`, `STOPPED/ROTATING` только при данных соответствующей свежести; в деталях показывать отдельно **левый/правый RPM, измеренные phase-current (с верифицированными единицами или RAW), температуру и ошибки при наличии**. Прекращение RX должно переводить статус в `STALE / NO DATA`, не оставлять старый зелёный.
2. Результат `PDT_INFO 54 · PDT_CUTTER_MOTOR`, если он реально передан роботом, хранить **отдельно** от runtime `knifeShow` и делать приоритетным для аппаратной оценки. `PDT54=NO DATA + knifeShow=RX` — показывать **«TELEMETRY RX · hardware check unavailable»**, не бесконечное общее `NO DATA` и не ложный PASS.
3. `0 RPM` при остановленных ножах — **нормальное измерение**, не неисправность. Выставлять `FAIL` только при проверенном OEM fault/active functional test, а не из-за простоя или отсутствия оборотов при idle. Не запускать ножи автоматически ради заполнения таблицы Connect Checking.
4. Прогнать реальные capture с подтверждёнными `knifeShow` на LUBA поколений 1/2/3 и других имеющихся моделях; отметить случаи, когда endpoint реально не поддерживается. Добавить mock regression на обе стороны, нулевой RPM, stale, частичные L/R и несовпадающие PDT54/hardware сведения.

### Неподдерживаемые параметры — серые, отсутствующие данные — отдельный статус
**Текущий факт:** `MamoSuiteConnectivityRow` уже имеет `UnsupportedByModel`, `RowOpacity=0.40`, `DisplayHardwareStatus="NOT SUPPORTED"`, но `ApplyElectronicsModelEligibility` заполняет это в основном для LiDAR и LiDAR Function. Фильтр `RefreshAvailableConnectivityRows` исключает unsupported из старых карточек; в основной DataGrid их нужно **оставлять видимыми серыми**.
1. Ввести строгую capability matrix `robot family / generation / hardware-code / firmware / verified OEM PDT54 keys`. `SUPPORTED`, `NOT SUPPORTED`, `UNKNOWN CAPABILITY` — независимы от `PASS/FAIL/NO DATA`. Отсутствие поля в единичном PDT54 или пустое RX **не равно** неподдерживаемому оборудованию.
2. Для подтверждённого **NOT SUPPORTED** всегда оставлять строку видимой, делать **серые название, статус, детали и фон**, без красного FAIL, зелёного PASS, пульсации или суммирования в неисправностях. В деталях кратко указывать основание: модель/профиль/OEM capability, а не выдуманные параметры. Недоступные действия действительно disabled.
3. Если поддержка **неизвестна**, показывать `UNKNOWN SUPPORT / NO DATA` в нейтральном цвете — не делать серым как заведомо отсутствующее. Для подтверждённо поддерживаемого узла с пропавшим RX — `NO DATA / STALE` (и диагностическая причина); не превращать в `NOT SUPPORTED`.
4. Учитывать связь **Encoder/Lift** и поколение-зависимые `PDT_CUTTER_MOTOR`, `4G Hub`, `LiDAR`, `IR` и пр. При смене подключённого робота/прошивки capability-state и RGB цвета обязаны сбрасываться и пересчитываться без перетекания между вкладками.
5. Regression tests: old vs new generation, unknown hardware profile, presence/absence LiDAR, encoder vs lift, cutter with live RX despite missing PDT54, unsupported grey visible, truly stale supported warning, no unsupported rows in FAIL count, no loss of debug RAW.

### Критерии приёмки и границы релиза
- [ ] В таблице физически отсутствуют столбцы `RAW` и `Live`; `RAW` и `Live` остаются в журнале/модели. Пять требуемых столбцов читаемы.
- [ ] «Значение / детали» показывает длинные надписи полностью (перенос, авто-высота строк, DPI и узкая ширина); нет обрезания `CharacterEllipsis`.
- [ ] `Encoder`/ `Lift Motor` получают корректные, не дублированные критерии и понятную структуру по реальному OEM протоколу; измерение height не выдаётся за Motor PASS.
- [ ] `Cutter Motor` перестаёт показывать общее `NO DATA` при наличии свежего `knifeShow`; не выдумываются fault/PASS и не отправляется `knifeSet`.
- [ ] Действительно неподдерживаемые моделью пункты остаются **видимыми серыми**; пропущенный или устаревший ответ поддерживаемого модуля не считается `NOT SUPPORTED`.
- [ ] Визуальные регрессии + mock RX + реальные снимки на разных моделях; Windows CI и проверка на физическом роботе обязательны до объявления функции исправленной. **Пока только ТЗ; код/EXE не изменяются.**

---

## ЖИВОЙ КЕЙС VSGAUVB9 · END TASK, выгрузка FULL архива, активные моторы (19 октября 2026)

**Источник:** два исходных BLE capture пользователя (часы Europe/Dublin, UTC+01:00), сохранённые для диагностики:
- \`Luba-VSGAUVB9_20261019_102619.jsonl\` — 10:26:19–10:34:43; **19 602** записи: RX-RAW 12 058, RX 5 023, TX 2 473, UI 47, META 1.
- \`Luba-VSGAUVB9_20261019_103500.jsonl\` — 10:35:00–10:43:57; **8 655** записей: RX-RAW 4 779, RX 2 493, TX 1 372, UI 10, META 1.
- Всего **28 257** строк JSONL; парсинг обеих файлов прошёл без битых JSON-строк.
- Captures META сообщают \`app_version=0.60.2\`, **но** этот номер может отражать старую \`AssemblyVersion\` внутри более нового EXE (см. раздел о дефекте v0.61.0-test). Запрошено отдельно фиксировать при каждом capture три номера: \`csproj Version\`, runtime \`AssemblyVersion\`, \`FileVersion\` и hash EXE; не утверждать, что использовался старый билд только по META.
- Робот передавал firmware \`1.30.29.26\`, однако UI перед END TASK отметил \`firmware=UNKNOWN\` (это значение **HardwareCode/Profile**, не отсутствие полученного FW). Профиль, поколение и receiver для управления не считать доказанными. Исходные JSONL — пользовательские конфиденциальные диагностические данные; не публиковать в публичный репозиторий без очистки Wi-Fi, URL, серийных номеров и токенов. В ТЗ фиксируются лишь доказательные выборки и агрегаты.

### P0 — END TASK повторно не сработал (реальная аппаратная регрессия)

**Прямые наблюдения из первого capture:**
1. **10:29:29.999** — \`END TASK · PRE POLL\`, robotGeneration 1. **10:29:30.294** — \`pre=19\`, \`readOnly=False\`; декодированные живые отчёты робота называют state 19 **«ПАУЗА»**.
2. **10:29:30.338** — единственный подтверждённый **TX** \`END TASK · MamoSuite NavTaskCtrl type=1/action=4\`, из \`LubaProtocol.CreateEndTaskRequest\`. Предполагаемый receiver выбирается по \`_profile.IsLuba3\`, однако HardwareCode в UI **UNKNOWN**.
3. **10:29:39.349** — ожидание \`RobotTaskControlAck\` завершилось \`NO ACK\` (~9 секунд после TX). В этой выборке ответов 10:29:30–10:29:39 видны обычные \`LubaMsg type=244 (1→7)\`, \`248 (1→7)\` и \`252 (13→7)\`, но **не найден подтверждённый валидный TaskCtrl ACK**.
4. **10:29:39.676–10:29:52.160** — 18 свежих post-command проверок, в **каждой state=19**, \`readySamples=0\`; **10:29:52.511** — \`NO ACK / NO STATE CHANGE\`. Задание НЕ подтверждено завершённым. Данный случай исключает объяснение «UI просто не успел обновиться», но **не доказывает** конкретную причину (неверный receiver / неподдерживаемый action / отвергнутая команда / иной формат ACK).
5. В актуальном коде \`RobotWorkspaceControl.EndCurrentTaskFromElectronicsAsync\` отправляет NavTaskCtrl action 4 при state 19; PDT \`Auto Map Run Reset\` (action 0) выбирается только при отдельном paused mapping state 46. Кнопка \`Stop\` или \`Park\` **не эквивалентна** отмене задания.

**Изменения в реализации — обязательный P0 backlog:**
1. Заменить «принято к отправке» на стадийную трассу: \`PRE_STATE_RX\` (с source/seq/time), \`PROFILE_RESOLVED\`, \`COMMAND_SELECTED\`, \`TX_WRITTEN\`, \`NAV_ACK_RAW\`, \`TASK_LIFECYCLE_RX\`, \`FINAL_VERDICT\`. Записывать состав \`MctlNav\` (type/action, поле, receiver, sequence, transport), без приватных полей. Значение \`UNKNOWN\` у HardwareCode/поколения явно выводить оператору как **UNVERIFIED ROUTE**.
2. Проверить **тот же робот/прошивку 1.30.29.26**: параллельный эталон MamoSuite — ручное завершение действительно существующего paused job (state 19). Сравнить **пакеты TX/RAW RX**, выбранный Main vs Navigation receiver, envelope, protobuf поле и ACK маршрут/seq. Проверить task lifecycle в официальном приложении, а не принимать \`resultCode=0\` за успех.
3. Проверить отдельно три типа задания: \`WORKING\`, \`PAUSED (19)\`, \`AUTO MAP paused (46)\`. Для неизвестного firmware-profile НЕ отправлять экспериментальные навигационные write-команды: \`UNSUPPORTED/INCONCLUSIVE\` с данными для сервиса. **Не угадывать** новый opcode, не пытаться перебором receiver/action и не подменять отмену команды STOP/PARK/PDT Reset для другой задачи.
4. Сопоставить RX не только с жёстко предполагаемым \`MctlNav.toapp_task_ctrl\` field 57, но и с настоящим подтверждённым OEM ответом. Текущий \`ProtocolDecoder\` распознаёт ACK лишь если type=1/action=4/5 и result 0..255; неизвестный подтверждённый ответ хранить как RAW evidence (не классифицировать как успех).
5. После правильного OEM подтверждения независимо проверить исчезновение текущей задачи (job ID/mission lifecycle где есть) и два **новых** terminal-state RX. State=11 READY — необходимое подтверждение для поддерживаемого профиля, но одного READY недостаточно, чтобы утверждать отмену job, если нет надёжной lifecycle семантики. Никаких слепых повторов TX по тайм-ауту.
6. Нельзя ослаблять \`READ ONLY\` для любых моторных операций ради END TASK; отдельное подтверждённое user-action исключение допускается только для валидированного job-cancel. Логи UI/transport должны отличать \`NO ACK\`, \`REJECTED\`, \`NO STATE CHANGE\`, \`BLE LOST\`, \`UNKNOWN FIRMWARE ROUTE\`, \`TASK CANCELLED\`.
7. Добавить offline regression fixture с **действительным TX** из 10:29:30, 9-секундным \`NO ACK\`, восемнадцатью повторениями state 19 и \`NO STATE CHANGE\`. Тест обязан выдавать **FAIL/INCONCLUSIVE**, а не «успешно завершено». Отдельно покрыть совпавший ACK, неверный receiver/profile, разные модели, stale RX и случай с реально подтверждённым terminal state.
8. **Release gate:** подтвердить реальную отмену job через операторскую проверку на роботе/в MamoSuite и сырой протокол. Без этого исходный дефект **ОТКРЫТ**, несмотря на зелёный CI v0.61.1.

### P1 — FULL archive: пользователь получил файл, но приложение показало ошибку

**Наблюдения второго capture:** **10:35:12.045** прочитан SSID ассоциированной сети; **10:35:12.249** отправлен **один TX** \`Запрос выгрузки полного архива\`. В дальнейшей записи продолжается BLE-телеметрия/опросы; **нет** HTTP server event timeline, exception/stack trace, статуса файла, подтверждённой длины или checksum. Пользователь сообщает, что архив **физически сохранился**, но приложение выдало ошибку. По одним JSONL **нельзя** назвать конкретное исключение, место сбоя или подтвердить целостность архива.

**Конкретные потенциальные точки ложной ошибки в коде, НЕ объявлять доказанной причиной:**
- \`LocalLogReceiver.ReceiveOneAsync\`: приём тела HTTP завершается записью в \`.incoming_...\`, затем best-effort отправляет ответ 200 (обрабатывает \`IOException\`, не все \`SocketException\`/disconnect), выделяет multipart-файл либо переносит raw body. Возможны поздняя HTTP/socket-ошибка, multipart boundary, postprocessing и cleanup при уже записанных байтах.
- \`RobotWorkspaceControl.DownloadLogsAsync\`: \`await ticket.Completion\` → \`RenameLogArchive\` → \`SetAnalysisSource\` → \`SetLogDownloadState\` → update progress. Любой последующий exception попадает в общий \`catch Exception\` и показывает **«Не удалось получить логи»**, даже если итоговый архив уже существует. При этом \`RenameLogArchive\` и интерфейс не отделены от приёма транспортного потока.
- BLE capture не содержит локальных файлов и HTTP-стека. Нельзя заявить, что робот не отправил архив лишь из-за отсутствующего RX ACK у BLE-команды.

**Решение в ТЗ:**
1. Ввести атомарную state machine: \`WAITING_FOR_POST\` → \`HTTP_BODY_RECEIVING\` (received/expected) → \`RAW_FILE_FLUSHED\` → \`HTTP_RESPONSE_SENT/PEER_CLOSED\` (отдельный outcome) → \`MULTIPART_DECODED\` → \`ARCHIVE_RENAMED\` → \`FILE_VALIDATED\` → \`UI/FORENSIC_REGISTERED\`. Каждый переход фиксировать time, phase, file bytes, sanitized basename и exception class/stack в **отдельном локальном сервисном журнале**.
2. **До** подтверждения скачивания проверить существование, размер >0, ожидаемую структуру/сигнатуру ZIP, TAR.GZ, TAR.ZST, целостность/читаемость (по возможности streaming). Часть/неполный файл держать как \`.partial\` в staging; перевод в итоговую папку только после успешной приёмки. Не удалять целый архив при последующей UI-ошибке.
3. После \`FILE_VALIDATED\` ошибка \`SetAnalysisSource\`, UI или открытия Forensic показывается как **«Архив сохранён, ошибка дальнейшей обработки»** с путём, размером и безопасным повтором **только локального** шага. Не инициировать вторую выгрузку с робота без причины; при неподтверждённой целостности — \`INCOMPLETE/UNVERIFIED\` и диагностика.
4. Небольшой переподключившийся HTTP peer/закрытие сокета **после последнего байта** не должны ложно отменять уже записанный файл; проверить HTTP response, content-length/chunked, boundary, premature EOF, cancellation, duplicate POST, firewall и перенос файла между дисками. Ответ 200/peer close — диагностический сигнал, но не проверка целостности содержимого.
5. Добавить журнал \`LOG_DOWNLOAD_RX_HTTP\` отдельно от BLE JSONL: bind IP/port без секретов, request method/path, headers whitelist без авторизационных значений, Content-Length, Transfer-Encoding, Content-Type, bytesReceived, final filename+size, final validation result, exception phase/stack. Не сохранять пароли, токены, полный личный путь или приватные запросы.
6. Regression tests: корректный Content-Length/multipart/chunked, оборванная передача, peer-close после complete body, malformed boundary, file-move permission error, два запроса подряд, отмена/повтор, archive valid + UI exception. В последнем случае статус **SAVED WITH POSTPROCESSING ERROR**, а файл сохраняется.
7. Для разбора именно этого инцидента потребуется фактический текст/скрин ошибки из UI, лог HTTP-приёмника (после внедрения) и метаданные сохранённого TAR.ZST/ZIP; пользовательское наблюдение о получении архива считать важным, но не доказательством целостности.

### P0 SAFETY / P2 FEATURE — короткий физический импульс для проверки моторов

**Реальные измерения первого capture (поколение ещё UNKNOWN, FW=1.30.29.26):**
- **10:26:56.376** — физический \`knifeSet 1 3000\` через PDT MessageBus, \`cmd 130/25\`; первые ненулевые обороты **10:27:00.823** (через ~**4.45 с**), пик левого **3 250 RPM**, правого **3 241 RPM**; \`knifeSet 0\` отправлен **10:27:22.363**, следующий доступный \`knifeShow\` показывает 0/0 RPM через ~0.21 с. Это НЕ валидация firmware watchdog, мгновенного тормоза и независимого STOP. Подтверждено **групповое** вращение двух дисков, не по одному.
- **10:32:21.583**, 10:32:27.077, 10:32:31.839 и 10:34:07.249 — \`wheelSet ±0.2 0\` через \`cmd 130/24\`; после TX ненулевые скорости **LF/RF/LB/RB** наблюдаются примерно через **0.34–0.36 с**. Макс \`|lfWMSpe|\` ~**0.204**, остальные каналы также менялись (оставлять **RAW**, не придумывать m/s).
- \`wheelSet 0 0\` отправлен **10:32:22.918**, 10:32:28.464, 10:32:33.283, 10:34:33.954; после них ближайшие независимые опросы показывают практически нулевые скорости всех 4 каналов через **0.34–2.34 с** по порогу 0.03. Это наблюдаемая реакция при нормальной BLE связи, **не гарантированный worst case** и не независимая аппаратная защита.
- Наблюдавшийся четвёртый ручной запуск колёс длился примерно **26.7 с** до команды STOP, а ножи вращались примерно 26 с до TX stop. Это **не короткие управляемые импульсы**; текущие кнопки допускают работу до ручной остановки.
- \`LubaProtocol.CreateWheelMotorTestRequest\` формирует **групповое** \`wheelSet speed 0\`; \`CreateCuttingMotorTestRequest\` — **групповое** \`knifeSet 1 3000\` / \`knifeSet 0\`. \`wheelShow\` (LF/RF/LB/RB) и \`knifeShow\` (left/right) позволяют **отдельно наблюдать**, но НЕ доказывают возможность **отдельно включать** каждый мотор. Не имитировать индивидуальные тесты групповой командой.
- **Опасное кодовое несоответствие:** \`RobotWorkspaceControl.StartWheelTestAsync\` и \`StartCuttingTestAsync\` всё ещё исключают как work/motion лишь legacy status \`3/4/5/7/8\` и могут принудительно \`SetReadOnlyFieldMode(false)\` при фактической **PAUSED state 19**. В этом capture UI до моторных запусков зафиксировал state 19; по другим источникам нельзя доказать отсутствие активной задачи. Ранее исправленные общие READ ONLY-классификаторы **не закрывают** эти ручные пути управления. **P0 безопасность: закрыть до выпуска ACTIVE QUICK PULSE.**

**Принятое архитектурное решение для следующей реализации (никаких новых моторных write-команд пока):**
1. Разделить **READ ONLY MOTOR HEALTH** (без движения) и физический **ACTIVE MOTOR PULSE**. Текущие ручные групповые тесты пометить \`CONTINUOUS / MANUAL STOP\`, не выдавать за короткий импульс. Устранить legacy state guard и любой UI обход READ ONLY при PAUSED/WORKING/RETURNING/CHARGING и неподтверждённой модели; motor start всегда fail-closed.
2. Создать отдельный **single-owner test controller** с состояниями \`DISARMED\` → \`PRECHECK\` → \`ARMED\` (явное разрешение сервисника на контролируемом стенде) → \`PULSE_TX\` → \`START_RX_VERIFIED\` → \`STOP_TX\` → \`ZERO_SPEED_RX_VERIFIED\` → \`COMPLETE\`; ошибки → \`STOP_REQUESTED\` → \`INCONCLUSIVE/UNSAFE\`. Никаких двух одновременных импульсов. Новый запуск запрещён, пока предыдущий не остановлен и не подтверждён.
3. **Группа WHEELS**: лишь после независимого подтверждения безопасной остановки на живом совместимом оборудовании допускается ограниченный групповой тест через уже известные \`wheelSet ±0.2 0\`, с отдельными измеренными LF/RF/LB/RB и токами, не маркировать каждый мотор «индивидуально запущен». Нужны firmware-specific параметры импульса, реальная задержка запуска (~0.36 с здесь), динамика остановки и максимальный ресурс теста; универсальную длительность/скорость без подтверждения не задавать.
4. **По одному мотору**: включать individual LF/RF/LB/RB и cutter L/R **только после протокольного доказательства** отдельно адресуемой OEM команды и независимых защит для каждого. Если команды нет — \`GROUP TEST ONLY\` или \`UNSUPPORTED\` и индивидуальные показатели лишь наблюдаются. Никаких неописанных \`wheelSet\`/ \`knifeSet\` параметров методом проб и ошибок.
5. **CUTTERS**: пример показывает, что пуск \`knifeSet 1 3000\` нельзя считать удавшимся или неудавшимся за 0.5–1 с; первый живой RX вращения появился через ~4.45 с. Сохранять срезанный по времени **диагностический capture**, но **запретить автоматические импульсы ножей**, пока не доказаны физический защитный кожух/стойка, независимый аппаратный STOP, watchdog/firmware-side time-limit, путь остановки при BLE loss, измеренная остановка и отсутствие незапланированного повторного старта.
6. **STOP должен быть независим от очереди долгих BLE операций**. Запланировать high-priority STOP path, аппаратную E-STOP/размыкание мощности для стенда и watchdog, независимый от UI и пользовательской сессии. Простая отправка \`wheelSet 0 0\`/ \`knifeSet 0\` по тому же BLE сокету — **не полноценная аварийная защита**. При потере BLE/телеметрии, timeout, off-spec RPM/current, unexpected motion, task state change или неуспешном STOP прекращать тест и блокировать последующие, информировать об **UNKNOWN PHYSICAL STATE**, не говорить «моторы остановлены» без нового zero-speed RX.
7. Для каждого активного измерения сохранять команду/верифицированный RX, модель/FW, нужный модуль, start latency, peak/steady RPM/current, slow/no spin-up, рассинхрон, stop TX, time-to-zero и результат \`PASS / FAIL / NO DATA / UNSAFE\`. Переход \`PASS\` только при **измеренном старте** + **подтверждённой нулевой скорости** + выполненных защите и стоп-критериях.
8. **Тесты до UI enable**: mock timeout, BLE loss в каждом state, unmatched/late ACK, зависшая команда, питание/датчик lift/tilt, active PAUSE=19, DOCK=15, RETURNING=14, UNKNOWN firmware, missed STOP, stale/zero telemetry, два запроса, одновременный другой сервисный тест, long queue; затем короткие controlled physical trials на реальных поколениях и документированное время остановки. Без независимого безопасного STOP оставлять **READ ONLY ONLY**. Никакого автоматического импульса в production до полной аппаратной приёмки.

**Статус на 2026-10-19:** TX и физическая реакция моторов доказаны; автоматический управляемый импульс и независимый safe-stop **НЕ реализованы и НЕ сертифицированы**. Все требования в этом разделе — **ТЗ / backlog**, а не заявка об исправленной кнопке или разрешение на автоматические запуски. На данном этапе менять только документацию, не выпускать новый EXE без отдельного запроса пользователя.

---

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
| **Единый бренд и пути LUBA Service Lab — P1 / миграция P0** | В коде Local `LUBA Link Inspector`, `LUBA Service Lab`, `LUBA Diagnostic Lab`; Roaming legacy; Documents/Logs и Documents/Diagnostics | Централизовать AppPaths, не создавать Documents автоматически, безопасно перенести старые captures/sessions/secrets/settings, исправить display/EXE/CI, не удалять пользовательские файлы |
| **GPT compact log archive** | v0.60.1: из GPT-копии исключаются только MINI/sensorpub/*.raw, всё остальное сохраняется | Приёмочные тесты на живых многосессионных FULL/MINI, целостность, допустимый размер и корректная маркировка частичных архивов |
| **GPT TAR.ZST symlink full/current — P0** | Реальный архив VSQSQ58W ломает GPT export на SymbolicLink `userdata/log/full/current`; `ArchiveExtractionService` отклоняет все symlinks | Ввести безопасный TAR links inventory + внутреннее разрешение и manifest alias без OS symlinks; FULL + MINI без потерь, только MINI/sensorpub RAW исключаются из GPT-копии, регрессии + проверка реального TAR |
| **FULL log download — P1** | Пользователь получил файл, но UI показал ошибку; TX archive 10:35:12 подтверждён | Добавить журнал HTTP receiver, раздельные транспортные/файловые/UI этапы, валидировать архив, не выдавать ошибку приёма при последующей UI-ошибке |
| **Первый цикл комплексного теста парковки** | Последующие циклы работают | Первое PARK отправляется/подтверждается некорректно, проверить TX/ACK/state с чистого подключения |
| **Electronics END TASK — P0** | Лог VSGAUVB9: TX 10:29:30, NO ACK 9 с, 18× state=19 без изменений | Верифицировать firmware UNKNOWN/profile, реальный OEM receiver/action и lifecycle на FW 1.30.29.26; не считать исправленным до успешного живого завершения задачи |
| **LUBA 3 VA32XZEJ live regression (2026-10-22) — P1/P0** | END TASK 19→11 двумя свежими RX, NO ACK; Connect PDT_INFO 54 2 TX/0 replies, хотя motor/BMS/IMU/LiDAR RX работают; после 14:54:39 RX silent | END TASK state-verdict without ACK, Connect read-only fallback and truthful stale/NO RESPONSE, OEM firmware probe validation and loss-of-RX watchdog |
| **Connect Checking (общая таблица) — P1 UI / P1 telemetry** | RAW и Live сейчас отдельные столбцы; Cutter Motor не получает knifeShow в строку; Encoder берёт height из liftMotorShow, support grey в основном для LiDAR | Убрать RAW/Live из таблицы; расширить/переносить детали; сверить Encoder/Lift; дать Cutter Motor реальные read-only RX; неподдерживаемые моделью строки оставлять серыми и видимыми |
| **Motor Health active pulse — P0 safety / P2 feature** | Живые групповые wheelSet/knifeSet: все колёса и оба диска вращаются, каналам есть ответ; ручной запуск не ограничен | Исправить legacy state 3/4/5/7/8 и обход READ ONLY при PAUSE=19; single-owner bounded pulse, независимый аппаратный STOP/watchdog, измеренный zero speed; отдельные моторы только по проверенной OEM-команде |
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

### Новое требование пользователя — все моторы при зарядке (2026-10-20)

**Дословная постановка:** «Разрешать запуск всех моторов даже если робот на зарядке».

**Требуемая функциональность и границы безопасной реализации:**
1. В сервисном разделе предусмотреть возможность диагностики **всех четырёх колёсных приводов и обоих режущих моторов**, в том числе для робота, у которого статус `DeviceWorkState=15 CHARGING`, BMS сообщает зарядку или он физически находится на док-станции. **Не считать программный признак CHARGING достаточным для вывода, что диагностика невозможна**; показывать причины ограничения и доступные варианты проверки.
2. Разделять `CHARGING_STATE_REPORTED`, `CHARGER_ELECTRICALLY_CONNECTED`, `PHYSICALLY_DOCKED` и `ROBOT_SUPPORTED_ON_GUARDED_SERVICE_FIXTURE`. Эти признаки независимы: после снятия робота с дока старый CHARGING может оставаться в кэше. Требовать свежие фактические данные; устаревший BMS/DeviceWorkState не должен бесконечно блокировать *безопасную* диагностику на сервисном стенде.
3. При **подтверждённой физической зарядке и нахождении на станции** разработать отдельный `DOCKED SERVICE TEST` как **запрошенную функцию, требующую валидации**, а не безусловный обход зарядной блокировки. До выпуска физических команд нужен подтверждённый производителем/реальным оборудованием безопасный режим: исключено движение робота относительно дока, колёса механически разгружены и надёжно ограничены, режущая система физически защищена, зарядные контакты и БП выдерживают режим, предусмотрены независимый аппаратный аварийный STOP/отключение и firmware watchdog. Одна галочка и обычный BLE `wheelSet 0 0`/`knifeSet 0` такой режим не доказывают.
4. **Вращение режущих дисков на обычной зарядной станции без сертифицированного ограждения/стенда и независимой остановки не разрешать.** Если безопасный docked режим не подтверждён, вместо запуска показать `DOCKED MOTOR TEST NOT YET VALIDATED` и разрешить read-only диагностику; полноценные физические тесты выполнять только после перевода в реально безопасную, подтверждённую сервисную конфигурацию. Не отключать штатные OEM safety interlocks для получения доступа.
5. Под «все моторы» понимать **полный охват проверки**, не одновременный запуск колёс и дисков. Испытывать последовательно, одну управляемую группу/мотор за раз; индивидуальное управление — только при доказанном OEM endpoint. Для `wheelSet`/`knifeSet`, которые сейчас управляют группами, честно показывать `GROUP TEST` с раздельными показаниями LF/RF/LB/RB и левого/правого диска.
6. Для соответствующих моделей показать ясные статусы: `CHARGING DETECTED`, `STALE CHARGING STATE`, `DOCKED SERVICE NOT VALIDATED`, `SAFE FIXTURE VERIFIED`, `TEST ARMED`, `START VERIFIED`, `STOP VERIFIED`, `UNSAFE/INCONCLUSIVE`. Записывать в сервисный протокол модель/FW, состояние зарядки, физическую конфигурацию, RX/TX, реальную скорость и независимое подтверждение остановки.
7. **Приёмка и release gate:** стендовый тест с роботом, действительно стоящим на зарядке; проверка электрических нагрузок/контактов и защиты от движения; реальные раздельные start/stop measurements; намеренный разрыв BLE; зависание телеметрии; ошибки firmware; одновременное нажатие кнопок; выключение зарядки; реакция независимой E-STOP. Без подтверждения всех критических условий эта функция остаётся в ТЗ как **FEATURE REQUEST / BLOCKED FOR SAFETY**, автоматические импульсы на физическом доке не включаются в production.

**Статус:** требование пользователя записано; допустимость физических тестов на подключённой станции **не доказана**. В рамках этого изменения менять **только ТЗ**, не снимать блокировку CHARGING/READ ONLY в рабочем приложении и не публиковать EXE.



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
- Require explicit technician arming and confirmation of a physically controlled service setup: nobody nearby, wheels supported/restrained appropriately, cutting assemblies guarded/clear, emergency-stop access, mower stationary and not mowing/docking/moving. **A reported CHARGING status alone must be evaluated separately from actual electrical dock connection and guarded-fixture safety.** Physical actuation while really docked/charging stays blocked until the new DOCKED SERVICE TEST hardware release gate above passes. Do not treat a checkbox as sufficient protection against physical hazards.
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

