# NEXT CHAT HANDOFF — LUBA Service Lab · 2026-10-29

## 2026-11-26 · Единая точка разработки

Начиная с этого обновления все новые изменения ведутся в `develop`.
Основа: v0.61.99 и подготовленная ветка BMS Control, объединенная с
обновлённой базой знаний и правкой оценочной мощности моторов LUBA 3.
Старые записи ниже являются историей, а не текущими инструкциями.
Перед изменениями сверить HEAD GitHub; не повышать версию и не запускать
Windows-сборку или публикацию EXE без явной команды пользователя.
Документы: `docs/LUBA3_FIRMWARE_KNOWLEDGE.md`, `research/luba3-diagnostic-evidence.json`.
Статические проверки можно выполнять без сборки, актуальность LIVE данных
и работу защит проверять отдельно.

## 2026-11-23 · Подготовка v0.61.79

GitHub Windows run 45175440327 для d624fd3 завершился с ошибкой неоднозначного `Panel` в `BenchStressOverview.cs:163`. Исправлено полным именем WPF типа; версия поднята до 0.61.79. Проверить следующий GitHub run до выдачи EXE, затем визуально сверить экран и провести стендовый тест.

## 2026-11-23 · Экран стресс теста: код готов к визуальной проверке

`BenchStressOverview.cs` перестроен под утверждённый макет: колёса 2×2, ножи с короткой шкалой подъёма, семь температур и два графика с легендами/осями. Шкалы однотонные, цвет зависит от уровня, температуры нормированы к 50 °C. `NodesWindow.xaml.cs` обновляет текущую панель по RX не чаще 100 мс и сбрасывает все текущие показания/графики после сохранения Stress Session; история/заключение остаются. Код пока без Windows сборки и без нового EXE по предпочтению пользователя. Следующий шаг: сборка/визуальная сверка 1649×928 и стендовый тест после запроса EXE.

## 2026-11-23 · Новый профиль стресс теста, без EXE

В `BenchStressPlanner` вместо пяти равных режимов сделаны короткий WARMUP, длительный MAX LOAD, SPEED VARIATION, редкий CONTROLLED REVERSE и FINISH. В основной части колёса держатся около 76–100% выбранного предела, ножи включены, подъём циклически перемещается. Реверс раз в 11 командных окон; исполнитель перед изменением знака скорости посылает немедленный STOP, ждёт 1 с и проверяет защиту. `BenchStressPlannerRegression` прошёл. До следующего EXE проверить сборку и на стенде реверс, отклик STOP, показания токов/температур и визуал. Локальные изменения пока не опубликованы на GitHub.

## 2026-11-20 · Код 0.61.72: подъём по фактической высоте

Подъём в разрядке больше не исключается через 15 с без подтверждения. Лог VSRDGN6C 2026-11-19 15:17–15:22 показал TX 25/70 мм и RX `PDT_INFO 4 lift_motor_height_mm`; прежний цикл игнорировал этот RX. Теперь он ждёт свежего положения из `lift` или `pdt_info_4`, при задержке запрашивает DriverBoard 4 и показывает фактическую высоту; обратная команда только после достижения края. Следующее: стендовая проверка хода к максимуму/минимуму, остановки и BLE нагрузки. EXE ещё не запрошен.

После прямого запроса готов локальный Windows x64 single-file EXE `artifacts/v0.61.72/LubaLinkInspector.exe`, FileVersion 0.61.72.0, SHA-256 `1AD47D7B6675C980A91A73A9F5133DA477E07889F75B251C21B3DACF78AC682F`. Publish и ChartLayout/PollingProfile regression прошли. Стендовая проверка ожидается; GitHub Release не создавался.

## 2026-11-19 · Код 0.61.71: mAh/ч вместо накопленной потери

По замечанию пользователя показатель под батареей в тесте разрядки исправлен: теперь `Средний разряд ... mAh/ч` показывает скорость по тренду BMS ёмкости, а не накопленные mAh. На стенде сверить с изменением remaining capacity за известный промежуток. EXE не запрошен.

Текст внутри значка батареи стал жирнее, 13 pt, с тёмной подложкой. Виджет общий для зарядки и разрядки, поэтому проверить читаемость в обеих карточках при следующей сборке.

## 2026-11-19 · Код 0.61.70: BMS пауза без остановки разрядки

Удалена остановка теста из-за отсутствия BMS данных более 12 с: перегруженный BLE канал может задерживать ответы. Порог SOC срабатывает только по свежему RX, при двух выбранных пределах SOC остаётся приоритетом. Нужна проверка на роботе при реальном пропуске BMS ответов; EXE не запрошен.

После отдельного запроса готов локальный Windows x64 single-file EXE `artifacts/v0.61.70/LubaLinkInspector.exe`, FileVersion 0.61.70.0, SHA-256 `67B054E1E321934318935BD2B0E2DF482C4AA973374807088ACE696621647025`. Publish и ChartLayout/PollingProfile regression прошли. На роботе ещё не проверено, GitHub Release не создавался.

## 2026-11-19 · Код 0.61.69: нагрузка разрядки и пределы

По умолчанию колёса 1,2 м/с, ножи и подъём включены; ограничения по времени/SOC выключены, поля ввода блокируются галочками. В поле минут во время теста идёт обратный отсчёт, затем исходное значение восстанавливается. При двух галочках завершающим условием является SOC; stale-BMS защита остаётся. Подъём меняет направление сразу после подтверждённого крайнего положения без фиксированных пауз; потеря подтверждения останавливает цикл подъёма. Аппаратный тест обязателен. EXE не собирался.

## 2026-11-19 · Код 0.61.68: карточка батареи разрядки

В тесте разрядки внутри пиктограммы батареи показано `design / remaining mAh`, SOC остаётся над ней. Под батареей теперь разряд `%/ч` и оценка потерянной ёмкости в `mAh` по тренду измеренного остатка; без достаточных BMS данных — прочерк. Из карточки времени строка разряда удалена. На реальном тесте проверить читаемость чисел и оценку mAh; новый EXE не выпускался.

## 2026-11-19 · Код 0.61.67: компактный BMS блок

В «Электронике» из блока аккумулятора удалены кнопки «Обновить подробный BMS» и «Быстрая батарея». Карточки стали плотнее; SOC оставлен в питании и удалён из ресурса, ячейки размещены попарно, подробные зарядные поля сохранены в RAW раскрытии. Потребуется визуальная проверка при следующей сборке. EXE не запрошен.

## 2026-11-19 · Код 0.61.66: прочерки при выключенном автоопросе

Исправлено отображение дождя и ультразвука: при выключении «Авто» показания становятся `—`, а не искусственным нулём. Нулевое значение оставлено только для настоящего RX при включённом опросе. Новый EXE не запрошен и не собран.

## 2026-11-19 · Код 0.61.65: стабильный эталон SOC

После сообщения, что эталонная линия исчезает, устранено повторное переключение справочной кривой при каждом BMS обновлении: первый валидный эталон закрепляется до следующего теста, даже если позже меняется `design_cap`. Для архива выбор независимый. На роботе проверить длительный разряд и стабильность линии. Новый EXE ещё не запрошен и не собран.

## 2026-11-19 · Код 0.61.64: дождь, сброс датчиков, график разряда

В «Электронике» автоматический дождь использует короткий `rain_auto` вместо ручного 20-секундного теста, запускается раз в 1 с, принимает `rain:0`, всегда отправляет `rainSet 0`. На выключение автоопроса дождя и ультразвука карточки сразу показывают 0, старые визуальные состояния снимаются. На графике разрядки время отсчитывается от старта, эталон SOC начинается с первого SOC теста и выводится лишь до текущего прошедшего времени. Следующий шаг: проверить эти три сценария на роботе и визуально оценить график. EXE не выпускался.

По следующему прямому запросу собран локальный Windows x64 single-file EXE `artifacts/v0.61.64/LubaLinkInspector.exe`, FileVersion 0.61.64.0, SHA-256 `CD53A5FA305909FDB41BB14B86D0E73B7CE8BB573EC0D579EB41F221DA8E5031`. `dotnet publish`, ChartLayoutRegression и PollingProfileRegression прошли. BleFlowRegression остановился на существующем утверждении `LIVE probes`, не связанном с правками дождя или шкалы; это требует отдельной проверки. На роботе не проверено. GitHub Release не создавался.

## 2026-11-18 · LUBA 3 VAU9JKUY: недостающие карточки узлов

На v0.61.36 верхний блок показывал только LiDAR/Function и IMU, хотя capture `Luba-VAU9JKUY_20261118_095548.jsonl` содержит тысячи RX 130/24,25,43 и RX BMS 130/46. PDT_INFO 54 не прислал распознанных строк. Код 0.61.39 отдельно выводит свежую LIVE RX телеметрию этих узлов в карточках, не меняя заводские PASS/FAIL; через 30 с без ответа LIVE исчезает. Camera/IR/MCU и bare LiDAR ACK остаются без подтверждения. Следующая проверка: фактический экран LUBA 3, источник и время каждого LIVE RX, отсутствие ложного PASS и при необходимости отдельные безопасные OEM запросы для молчащих узлов. EXE не выпускался.

## 2026-11-18 · LiDAR MamoSuite Function Test

По снимку MamoSuite `REX96 (LDTP2409)` добавлен в «Электронику» раскрываемый HM442/LUBA 3 блок: отдельные PPS (критерий 1) и Sleep/Wake (критерий 0), результат RX/время и счёт 0–2. Sleep/Wake только вручную с подтверждением, не входит в автоопрос. При повторе прежний PASS сбрасывается; общий ACK без значения не считается результатом. На роботе проверить точный RX `sync_status`, реакцию на Sleep/Wake и отсутствие ложного PASS. Версия исходников 0.61.38; EXE не выпускался. Проверка `verify_mamosuite_210.py` прошла.

## 2026-11-18 · PR #77 и версия 0.61.37

После локального EXE 0.61.36 внесены дополнительные правки экрана «Электроника»: обновление верхних карточек RSSI в составе главного окна, удаление нижнего дубля RSSI, отображение RAW событий бампера из MessageBus и компактный ряд четырёх датчиков. Код версии 0.61.37 отправляется в ветку PR #77. Новый EXE не запрошен и не выпущен. Проверить на роботе ультразвук PDT_INFO 4 и бампер, а также визуально подтвердить экран после следующей сборки.

## Последнее исследование PARK · 2026-11-13

В архиве VFPM98 выявлено: штатные навигационные сообщения идут receiver 17 (451), пять сообщений Service Lab шли receiver 1. Неудачный `NavTaskCtrl action=10` дошёл до `system_io` на receiver 1, но `startRecharging` не возник. Физическая кнопка PARK создаёт внутренний `Navigation Cmd:18` и успешно запускает ИК-парковку. Исправлен адресат только двух команд возврата (`action=5/10`) на receiver 17; Windows Release build прошёл. Локальный EXE версии 0.61.33: `dist/parking-v06133-win-x64/LubaLinkInspector.exe`, SHA-256 `F53B2EEEF929B6795FF124941DC60632AF8E18517958D51C86A37927C62E2E37`. Следующее действие: испытание на роботе и сверка `navigation`/BLE логов. См. `docs/VFPM98_PHYSICAL_PARK_20261113.md`.

## Что сказать ассистенту в следующем чате

> Продолжаем работу над моим проектом LUBA Service Lab в GitHub: **trsque/LUBA-Service-Lab** (основная ветка **main**). Прочитай **FUTURE_CHANGES.md** целиком, особенно раздел **RTK / POSITIONING — Connect Checking по MamoSuite · утверждённое ТЗ (2026-10-16)**, и этот **NEXT_CHAT_HANDOFF.md**. Не начинай новую архитектуру и не повторяй уже реализованную функциональность. Сначала проверь актуальный код/версию, уточни, что осталось, затем выполняй задачи из ТЗ. Работаем на русском, с проверкой исходных логов/протоколов и реального робота. Не выпускай новый EXE без моего явного запроса.

## LUBA 3 · v0.61.6 screenshot — устаревшая LiDAR телеметрия и дублирование PPS (2026-10-29)

**Выпущен тестовый EXE v0.61.7-test:** [GitHub Release](https://github.com/trsque/LUBA-Service-Lab/releases/tag/v0.61.7-test) / [скачать EXE](https://github.com/trsque/LUBA-Service-Lab/releases/download/v0.61.7-test/LUBA.Service.Lab.exe) / [Windows CI SUCCESS](https://github.com/trsque/LUBA-Service-Lab/actions/runs/40911588176). Исправления раздельных LiDAR/PPS строк и 30-секундного TTL вошли в проверенный Windows build; реальный hardware RX ещё не проверен. Windows CI снова manual-only.


**Реальный результат от пользователя:** в v0.61.6-test на снимке панели MamoSuite Connect Checking оба ряда **LiDAR** и **LiDAR Function** одновременно показывали `UNVERIFIED RX · OEM lidar442_pps · RAW 0 · RX 16:21:02`; в то же время другие строки, включая моторы и BMS, обновились к `16:22:28`. Данные LiDAR были старше других на ~86 секунд. `PDT54: NO DATA` означает отсутствие полученных/распознанных аппаратных строк `PDT_INFO54`, а **не** 21 неисправный модуль. `IR`, `Front Bumper`, `Protect Key`, `Charge IC` в этом снимке — NO DATA; IMU 128/4/4G/BMS/колёсные и ножевые моторы имели отдельный LIVE RX, не полноценную factory hardware validation.

**Подтверждённые ошибки именно интерфейса:** `ApplyOemReadOnlyEvidence` раньше при любом `lidar*` в одном проходе записывал `PDT_LIDAR` и `PDT_LIDAR_FUNC`, поэтому последняя попытка PPS переписывала оба результата. Свойство `LiveStatus=UNVERIFIED RX` не имело срока жизни и оставалось визуально текущим без регулярного обновления.

**Уже внесены исправления в исходники main:**
- LiDAR zero-angle/temperature → `PDT_LIDAR`; PPS/UART/EEPROM → `PDT_LIDAR_FUNC`; каждое испытание имеет собственный последний RX, RAW и timestamp. Не смешивать независимый LiDAR RX и полноценный аппаратный `PDT_INFO54`.
- Для однократных OEM результатов `UNVERIFIED RX`/`OEM RAW RX` установлен **TTL 30 секунд**; затем `STALE RX` с сохранением исходного времени и RAW, отдельный счётчик `OEM STALE`. Таймер обновляет статус каждые 5 секунд даже без поступающих пакетов. События настоящих непрерывных live потоков не меняются.
- Существующая классификация `bare 0→UNVERIFIED RX`, а не sensor FAIL/PASS, сохраняется; не трогать адреса 130/110→target13 и не запускать опасные сценарии.
- `tools/verify_mamosuite_210.py` дополнен статическими регрессионными ограничениями по двум LiDAR-строкам и TTL.

**Следующая проверка на роботе:** повторить два разных OEM запроса HM442 (`gap_angle: %d` и `sync_status: %d`), проверить, что строки имеют разные ключи и свежие временные метки; без повторного опроса через 30–35 с оба должны смениться на `STALE RX`. Настоящий MamoSuite Connect Checking следует запускать отдельно и смотреть итоговый статус (`NO RESPONSE` или реальные PDT_INFO54 строки). Логи BLE TX/RX c точными sender/receiver нужны для определения значения `0`. Физическая неисправность LiDAR не доказана.

**Статус:** исправления в v0.61.7-test, Windows tests SUCCESS, аппаратные RX/TTL проверки на LUBA 3 ожидаются.

---

## НОВЫЙ РЕАЛЬНЫЙ ТЕСТ · IMU живой, LiDAR bare 0 без именованных полей (2026-10-29)

**Новый EXE УЖЕ ДОСТУПЕН:** [v0.61.6-test](https://github.com/trsque/LUBA-Service-Lab/releases/tag/v0.61.6-test) / [прямой EXE](https://github.com/trsque/LUBA-Service-Lab/releases/download/v0.61.6-test/LUBA.Service.Lab.exe) / [Windows CI SUCCESS](https://github.com/trsque/LUBA-Service-Lab/actions/runs/40909928442). Исправления LiDAR/IMU по скриншотам вошли в этот EXE; Windows workflow возвращён на ручную сборку. Не объявлять LiDAR аппаратно исправным, пока нет реальных именованных полей.



Скриншоты пользователя из v0.61.5-test: `PDT_INFO54` на снимке **ещё не запускался** (21 NO DATA native, 10/21 отдельных LIVE RX), IMU 128/4 дал `status:OK`, ax/ay/az/gx/gy/gz,temp около 30°C, что подтверждает sensor data. Два HM442 LiDAR 130/110 target13 теста (PPS и zero angle) вернули только `0`, на старом GUI ошибочно отмечены FAIL. MCU/SoC legacy 130/5 за 3 s не ответил — это лишь timeout конкретного пути. LiDAR и LiDAR Function в аппаратной таблице остались NO DATA.

**В main исправлено после v0.61.5-test:** LiDAR заводские PASS/FAIL только по именованным `gap_angle`/`sync_status`, bare 0 → `UNVERIFIED RX`; статус нового OEM IMU с данными → `RX`, не `INCONCLUSIVE`; decoder 130/110 теперь sender-sensitive (13 LiDAR, 1 может быть subcutter), синтетический UART OK/положительное состояние LiDAR по bare ACK запрещены; OEM RX выводятся отдельно в `PDT_LIDAR`, `PDT_LIDAR_FUNC` и `PDT_IMU`, а `PDT_INFO54` не подменяется; счётчик `OEM UNVERIFIED`. Добавлены regression guards. Детали — верхний раздел `FUTURE_CHANGES.md` «LIVE FEEDBACK · LUBA 3 v0.61.5-test».

**Не делать вывод, что LiDAR аппаратно сломан.** На следующем тесте обязательно нажать Connect Checking, собрать timestamped TX/RX LiDAR с receiver/sender. Новая EXE v0.61.6-test выпущена и проверена Windows CI, аппаратный RX LiDAR не подтверждён.

---

## СРОЧНЫЙ РЕЗУЛЬТАТ · LUBA 3 Electronics direct OEM and requested EXE (2026-10-29)

**Тестовый EXE УЖЕ ВЫПУЩЕН** 2026-10-29: **v0.61.5-test** · [Release](https://github.com/trsque/LUBA-Service-Lab/releases/tag/v0.61.5-test) · [EXE](https://github.com/trsque/LUBA-Service-Lab/releases/download/v0.61.5-test/LUBA.Service.Lab.exe) · [Windows CI SUCCESS](https://github.com/trsque/LUBA-Service-Lab/actions/runs/40907619130). Полный WPF compile, 4 .NET regression groups, защита протокола и FileVersion 0.61.5.0 пройдены. Реальных LUBA 3 IMU/LiDAR RX при этой сборке ещё нет. **Windows workflow возвращён на ручной запуск, последующие EXE только по новому прямому запросу**. При диагностике запросить у мастера новые capture TX/RX и firmware; отсутствие PDT_INFO54 не считать отказом модулей.



Пользователь обнаружил полностью пустую «Электронику» на LUBA 3. Доказательства в старом захвате VA32XZEJ / firmware 2.3.31.69: `PDT_INFO 54` не ответил, но 130/24/25/43/46 моторная телеметрия отвечала. Проведён аудит `BleRobotClient`, `NodesWindow`, `RobotWorkspaceControl`, протокола OEM.

**Исправления исходников:** `RunMamoSuiteServiceTestAsync` на LUBA 3 отправляет прямые read-only OEM GET без обязательного PDT 83 handshake (только risk ReadOnly и без Set/Done). IMU scope покрывает HM442, LB2PL, LUBA 3. Для новых заводских GET `Rules=[]` первый `ok` не считается измерением: ожидание настоящего RX, при одном ACK → NO DATA. Неожиданный sender фиксируется без подмены целевого приёмника. При PDT_INFO54 timeout идёт независимый IMU 128/4→13 и LiDAR read-only GET 130/110→13, затем ранее существовавшие моторные read-only запросы; в «Электронике» выводится раздельный результат, не фиктивный PASS. Для подробностей: `FUTURE_CHANGES.md` раздел «LUBA 3 · Электроника NO DATA» и `docs/MammotionKit_4.12.6.0_analysis.md`.

**Нужно проверить:** реальный RX LUBA 3, Windows WPF сборку, ACK/data timing, sender/receiver и regression CI. Пользователь **ЯВНО ЗАПРОСИЛ НОВЫЙ EXE** 2026-10-29; разрешён однократный выпуск тестового prerelease, но не выдавать за аппаратно протестированный.

---

## СВЕЖАЯ ВЕРСИЯ СЕРВИСНОГО ПРИЛОЖЕНИЯ · Kit 4.12.6.0 (2026-10-29)

Загруженный пользователем `4.12.6.0.exe` статически проанализирован: Inno Setup 6.3; извлечены factory `self_check` JSON, версия сценариев 2026.07.27. Полные результаты, модельная матрица и опасные команды: **[docs/MammotionKit_4.12.6.0_analysis.md](docs/MammotionKit_4.12.6.0_analysis.md)**.

**Реально внесены в main исходники, без EXE:** 8 новых model-scoped OEM read-only probes IMU и температур HM432; LiDAR Sleep/Wake + 232 PPS test перестали быть помечены READ ONLY, исключены из bulk read-only; в «Электроника» появилась видимая кнопка ручного чтения OEM IMU/LiDAR/температур, без SET/DONE; regression guards. Linux lightweight CI успешно; **Windows WPF и реальные LUBA 2/3 ещё не проверялись**. Не обещать полноценный LiDAR/IMU PASS без реальных RX и поддержки firmware. Не собирать EXE без просьбы.

---

## НОВОЕ РЕШЕНИЕ ПОЛЬЗОВАТЕЛЯ · Workshop Wi-Fi пароль остаётся в коде (2026-10-29)

**ИСПРАВЛЕНИЕ ПРЕДЫДУЩЕГО ТЗ:** пользователь прямо отверг требование убирать пароль Wi-Fi мастерской из исходников и отверг дополнительные системы безопасности/управления паролем. **SSID и пароль Workshop Wi-Fi должны оставаться встроенными в `WorkshopWifiSettings.cs`.** Никаких DPAPI, хранилищ секретов, обязательного ввода, отдельных опций подтверждения/opt-in или ротации пароля для этой функции. Не воспроизводить буквальное значение пароля в handoff/ТЗ. Допустимый компромисс доступа к паролю через исходники/EXE принят владельцем.

**Функция уже частично реализована:** `RobotWorkspaceControl.CheckPreferredRobotWifiAsync` вызывается после BLE Connect/Reconnect, `BleRobotClient` содержит network info / scan / connect. Не создавать с нуля. Доработать сценарий: автоматически проверить текущий SSID робота; если он не Workshop Wi-Fi (в том числе подключён к другой сети), при доступном целевом SSID **самостоятельно переключить на встроенную сеть мастерской без дополнительных вопросов**, подтвердить свежим network info и отдельно проверить HTTP-доступ к архиву. Уже нужный SSID → 0 команд. Не удалять клиентские Wi-Fi профили робота.

**Оставить только технические ограничения надёжности:** во время активной работы/движения/READ ONLY Wi-Fi не менять, неизвестное/stale состояние не принимать за disconnected, отменять действия при потере/смене BLE, без бесконечных повторов. Пароль не нужен в логах или GPT ZIP. Это LOCAL BLE, не удалённое вмешательство в Cloud. Подробная окончательная версия раздела: `FUTURE_CHANGES.md → P1 · АВТОМАТИЧЕСКОЕ ПОДКЛЮЧЕНИЕ РОБОТА К WI-FI МАСТЕРСКОЙ — ПАРОЛЬ В КОДЕ`. Предыдущие фразы о необходимости убрать hardcoded пароль и перейти на DPAPI **отменены**.

**Статус:** только обновлённое ТЗ, без изменения исходников и без новой EXE.

---

## НОВОЕ УТВЕРЖДЁННОЕ ТЗ · Remote Cloud Diagnostics (2026-10-28)

Пользователь выбрал **ВАРИАНТ №1**: удалённо анализировать клиентские LUBA через собственную авторизованную **сервисную учётную запись Mammotion Kit**, находя конкретный робот по **Device Name / SN**, если сервис разрешает доступ к данным; связь робот→облако по **4G/Wi-Fi**, без BLE у клиента и без входа в аккаунт клиента по умолчанию. Полный раздел, матрица, этапы P0–P3, безопасность, UI и приёмка находятся в **FUTURE_CHANGES.md → «УТВЕРЖДЁННОЕ ТЗ · REMOTE CLOUD DIAGNOSTICS»**. Перед реализацией обязательно прочитать раздел целиком.

- **ФАКТ:** уже есть `RemoteRobotWindow` и `MammotionServiceClient` с сервисным Device Name lookup и карточкой after-sale; поиск по SN, права на live telemetry, MQTT stream и FULL/MINI cloud download **НЕ подтверждены и НЕ реализованы**.
- **P0 discovery FIRST:** на разрешённом тестовом LUBA 3 проверить, даёт ли сервисный аккаунт кроме карточки возможность читать текущий статус и облачные события. `DEVICE FOUND` не означает `TELEMETRY ALLOWED`. Не обходить разрешения и не привязывать клиента к личному аккаунту мастерской ради обхода.
- При успехе P0 реализовать read-only remote provider, отдельные статусы `DENIED/OFFLINE/STALE/UNKNOWN`, модельно подтверждённые battery/work/RTK/network/errors, timestamps/provenance, историю по SN в едином `AppPaths` и UI в существующем RemoteRobotWindow; не смешивать с BLE/PDT/Forensic. Полный набор motor/BMS/RTK и remote archive **не обещать**, пока нет реальных доказательств.
- Сохранять приватность клиентов: DPAPI/безопасное хранение токенов, согласие и сервисные полномочия, никакие секреты и персональные геоданные в GitHub или обычные логи. Никаких cloud motion/cutting/PARK/END TASK команд.
- **Статус 2026-10-28: документация внесена; код, EXE и live robot пока не менялись.** Не выпускать релиз без отдельной просьбы.
- Последний подтверждённый опубликованный тестовый Release на момент записи: **v0.61.4-test** (2026-10-22). Проверять актуальную main и Releases до реализации, не полагаться на старые version checkpoints ниже.

---

## Контекст продукта
- Приватный Windows desktop .NET 8/WPF сервисный инструмент для роботов Mammotion LUBA (сессии сервиса, BLE/PDT, диагностика, лог-архивы).
- **Исторический checkpoint от 2026-10-20: main v0.61.2** (исправлено отображение версии приложения в шапке); подтверждён более новый опубликованный **v0.61.4-test** от 2026-10-22. Версию main/release проверять заново. Ветка v0.61.0 объединяла RTK History + END TASK + Parking. **Критический дефект v0.61.0-test:** XML Version был 0.61.0, но AssemblyVersion и FileVersion оставались 0.60.2.0; UI действительно показывал v0.60.2. Исправление через PR #48: убраны закреплённые версии, CI сверяет метаданные сборки и single-file EXE. См. новый раздел «Версия приложения, EXE и релизы» в FUTURE_CHANGES.md. Проверять фактический Release и номер в шапке на ПК перед утверждением готовности.
- Отдельные вкладки роботов: их live RTK данные/состояния и статистика не должны смешиваться.
- **Предыдущий аппаратный приоритет:** RTK Connect Checking / positioning в существующем RTK-разделе, затем Forensic live validation по архиву VSB82NWQ. **Новый независимый backlog** по Remote Cloud Diagnostics (4G/Wi-Fi) указан выше; не смешивать его с локальным RTK и не выдавать за уже реализованный.
- Источник визуального требования: скриншот MamoSuite Connect Checking от пользователя от 2026-10-16. Пример показывает Fusion Good, RTK Good, спутники R:24, BL1:33, BL2:24, CL1:16, CL2:16, R Weak/B Good, Antenna Over Datalink, RTK-base Good, LoRa Connected и Vision/Brightness Good. **Скриншот — UI-эталон, НЕ доказательство декодировки BLE-полей.**

## Что уже реализовано (не выдавать за новые задачи)
1. **v0.60.2 positioning-only RTK Connect Checking** уже добавлен в src/LubaLinkInspector/NodesWindow.xaml (PositioningTestTab); оценка в Services/PositioningConnectChecking.cs; live-binding в NodesWindow.PositioningConnect.cs. Показатели RTK FIX/FLOAT, derived Fusion, 5 GNSS counters, R/B RAW, RTK Mode RAW, поправки по correction age, LoRa ID/RAW, VIO и Brightness RAW. Неизвестные OEM enum не «Good».
2. **v0.60.0 Forensic Lab**: Services/LocalForensicAnalyzer.cs и ForensicSessionRecorder.cs, UI NodesWindow.Forensic.cs и NodesWindow.xaml. Сессии отсортированы от новой к старой, есть отдельные случаи, зарегистрированные ошибки по LF/RF/LR/RR, рабочие интервалы, зарядки после работы и счётчик пустых/коротких сессий. Полная точность на реальных логах ещё не подтверждена.
3. **v0.60.1 GPT ZIP**: Services/ChatGptMainLogsPackagingService.cs — полный оригинал сохраняется, GPT-копия исключает исключительно MINI/.../sensorpub/*.raw; остальной MINI/BlackBox/FULL сохраняется; целевой ZIP строго меньше 500 млн байт или multipart, с проверкой инвентаря.
4. Read-only Motor Health Quick Check существует. **ACTIVE PHYSICAL motor pulse** НЕ разрешать без безопасного hardware STOP/watchdog и real validation.
5. **v0.61.0 END TASK**: fresh pre-state, отдельный MamoSuite PDT Reset только при PAUSED Auto Map 46, NavTaskCtrl action=4 для других рабочих состояний, 2 свежих READY 11 для подтверждения. Изменения интегрированы в код; реальная отмена заданий на железе **ещё не подтверждена**.
6. **v0.61.0 ParkingCharge**: исправлены исходная проверка дока (Charging 15), возврат (Returning 14), partial/stale RX, однократный OEM PARK после undock, журнал ACK/TX/RX. Код и CI объединены; первый цикл после холодного BLE подключения на реальном роботе **ещё не подтверждён**.

## LUBA 3 VA32XZEJ real-world validation 2026-10-22 — END TASK YES, Connect Checking PDT54 NO RX

Пользователь загрузил приватный `Luba-VA32XZEJ_20261022_145006.jsonl` (8 857 строк, app 0.61.3; 14:50:06–15:09:55, firmware 2.3.31.69; не коммитить приватный capture). Подробнейшее ТЗ/проверки — новый верхний раздел FUTURE_CHANGES.md «НОВЫЙ ЖИВОЙ КЕЙС · LUBA 3 VA32XZEJ».

- **END TASK реально сработал на LUBA 3** по наблюдению пользователя: `14:51:09.667 NavTaskCtrl type=1/action=4`, pre `PAUSED 19`, **нет ACK** через 9с, но `14:51:18.855` и `14:51:19.458` два разных новых `READY 11`. Старый UI неправильно заключил `INCONCLUSIVE`. Изменено в новой PR-ветке: `TASK ENDED · STATE VERIFIED (NO ACK)` с отдельным незакрытым ACK; без новых команд, false PASS и motor STOP.
- **Не путать `robotGeneration=1`**: это `_connectedRobotGeneration` — счётчик BLE-сессии, а не LUBA model generation. `firmware=UNKNOWN` в TX UI — `_robot.Profile.HardwareCode`, тогда как настоящий RX FW **2.3.31.69**.
- **Connect Checking почти не работает из-за отсутствия ответа на OEM PDT54:** реальные TX в 14:50:31.267 и 14:51:37.265, **0 PDT_INFO54 replies**; type 4 и type 60 probes тоже без подтверждённых ответов. Но standalone `PDT_INFO 7` получен 14:53:53.159. В то же время сотни read-only `wheelShow 130/24`, `knifeShow 130/25`, `liftMotorShow 130/43`, `BMS 130/46`, IMU 128/4, LiDAR 130/110 отвечают: 54 timeout нельзя выдавать за поломку модулей или за подтверждённое NOT SUPPORTED.
- **Исправление в PR:** при 8s timeout PDT54 Connect Checking делает read-only fallback wheel/cutting/lift и говорит `PDT54 NO RESPONSE + LIVE RX N`, Quick Motor Links больше не останавливается на 54 timeout. Не запускает моторы/ножи. OEM type54 другой generation-specific transport/rights ещё **не раскрыт** — нужна эталонная OEM MamoSuite TX/RX проверка.
- **Отдельный случай:** после `14:54:39.234` в захвате больше вообще нет RX/RX-RAW, хотя TX продолжаются до 15:09:55. Причина BLE RX SILENT не доказана. Задача — stale по TTL, явный reconnect, capture TX/RX watchdog без выдуманной причины.
- Для LUBA3 profile.UNKNOWN и сравнительного LUBA2 нужны аппаратные validation + CI прежде, чем утверждать, что OEM Connect Checking починен. Текущий кандидат исправляет статус и fallback, **не** сам протокол PDT_INFO54.

## VSQSQ58W TAR symlink regression · v0.61.3 candidate, 2026-10-20

- После v0.61.2 пользователь снова получил GPT export error: `Небезопасная цель TAR-ссылки: userdata/log/full/current`, скачанный оригинал `Luba-VSQSQ58W_20261020_152417.tar.zst` сохранился локально. Это не доказательство повреждения физического FULL/MINI. Реальный `LinkName` неизвестен (архив на Windows ПК пользователя, не в репозитории).
- `ArchiveExtractionService`: `ResolveTarLink` отклонял absolute/empty/NUL/colon targets через InvalidDataException и ронял весь GPT ZIP. Кандидат v0.61.3 сохраняет небезопасные или dangling/cyclic ссылки как инертные TAR metadata (без реального разыменования), физические файлы продолжает распаковывать с inventory.
- `ChatGptMainLogsPackagingService`: `PACKAGE_MANIFEST.json` содержит count links resolved/unresolved, ссылочный статус и reason; проверка реальных FULL/MINI файлов остаётся. При неизвестных ссылках UI честно предупреждает, что восстановлены физические файлы, а alias content не доказан. Исключаются только MINI/sensorpub/*.raw.
- `MiniArchiveRegression`: синтетические internal/absolute/dangling/cyclic TAR ссылки. `Version=0.61.3`, целевой EXE `LUBA Service Lab.exe`. Не считать код принятой работающей сборкой, пока не прошли PR CI и main Release; не объявлять выполнение END TASK или активных моторных импульсов.

## КОДОВЫЙ CHECKPOINT · PR #56 / 2026-10-20

**Пользователь: «ВНОСИ ВСЕ ТЗ».** Безопасное подмножество требований интегрировано через PR #56; версия сборки для нового EXE v0.61.2-test. Не выдавать весь backlog за выполненный. Детали — новый верхний `FUTURE_CHANGES.md` «Реализация первого безопасного пакета ТЗ».

- Реализован `Services/AppPaths.cs`: один `%LOCALAPPDATA%\LUBA Service Lab` для persistent internal data, import-legacy перед MainWindow из старого Local / LUBA Diagnostic Lab / Roaming / Documents Diagnostics; checksum, source не удаляется, destination не перезаписывается. UI-миграции/journal пока нет, копирование best-effort.
- Connect Checking: 5 колонок, убраны отдельные видимые RAW/Live, полные multiline детали; отдельный объединённый status без ложного PASS; `Cutter Motor` реально читает пассивный `knifeShow` L/R, `Lift Motor` показывает `POSITION RX`, capability gray подтверждённых элементов.
- GPT TAR: поддержка безопасных внутренних symlink/hardlink как метаданных ZIP manifest, `full/current` test fixture; не создавать Windows link. **Не было реального `LinkName` из VSQSQ58W**; аппаратная/архивная приемка всё ещё открыта.
- Скачивание: после приёма ненулевого файла local rename/UI failure не считается download failure; архив остаётся доступным.
- User-facing EXE name в workflow `LUBA Service Lab.exe` (внутренний AssemblyName по совместимости прежний), Product/Title metadata также LUBA Service Lab.
- **Остаётся без аппаратной валидации и включения:** VSGAUVB9 END TASK, DOCKED MOTOR PULSE/ножи, per-motor OEM адресация, независимый STOP. Также полная миграция с конфликтами, full HTTP trace и реальный VSQSQ58W TAR.
- До финального шага проверять Windows CI на актуальном head PR #56. **Не делать release/EXE без отдельной просьбы**, при merge docs/safe change можно пропустить повторную публикацию версии 0.61.1.

## НОВОЕ ТЗ · LUBA Service Lab — единое имя и единый каталог данных (2026-10-20)

**Пользователь видит две папки в Local** и лишнюю в My Documents. Прочитать новый **верхний раздел FUTURE_CHANGES.md «P1 · Единое имя приложения и единое хранилище LUBA Service Lab»** перед любыми правками путей/переименованием EXE.

**Подтверждённый кодовый аудит:**
- `%LOCALAPPDATA%\LUBA Link Inspector`: Captures (CaptureStore), ChargingSessions (ChargingSessionStore, создаётся конструктором), Secrets Wi-Fi DPAPI, Mammotion credentials DPAPI, ErrorHistory, Notifications, robot-model-cache.json, warranty.json.
- `%LOCALAPPDATA%\LUBA Service Lab`: Upload Archive/incoming/TAR.ZST+GPT staging, AI/staging, CrashLogs, Forensic Errors.
- **Третий** `%LOCALAPPDATA%\LUBA Diagnostic Lab\TestSessions`: DiagnosticRunStore (создаётся конструктором NodesWindow).
- `%APPDATA%\LUBA Link Inspector\positioning-test-settings.json`: LoRa/RTK roaming settings.
- `Documents\LUBA Link Inspector\Logs` задан как default в RobotWorkspaceControl, `NodesWindow` реально создаёт его при операциях с GPT архивами. **Простое задание default не создаёт папку.** `Documents\LUBA Link Inspector\Diagnostics` создают обработчики ошибок `SaveComplexTestError` и `MammotionServiceClient.WriteSafeDiagnosticAsync`; не обязательно при каждом старте. Windows Documents может быть перенаправлен в OneDrive.
- Текущее user-facing окно уже `LUBA Service Lab`, но `AssemblyName=LubaLinkInspector` и релизный файл `LubaLinkInspector.exe`, несколько MessageBox всё ещё используют `LUBA Link Inspector`.

**Цель реализации:** одно официальное имя **LUBA Service Lab**; единая `AppPaths` → `%LOCALAPPDATA%\LUBA Service Lab` для всех новых внутренних файлов (captures, sessions, secrets, logs, settings, AI staging, forensic). В **Documents не создавать никаких папок автоматически** — для FULL/GPT пользователь выбирает папку экспорта и приложение помнит выбор. Официальный EXE/file description/ярлыки/GUI/CI/release должны отображать единый бренд; не ломать внутренние ресурсы .NET при переименовании.

**Критическое требование:** безопасная **недеструктивная миграция** из всех старых Local/Roaming/Documents locations, source inventory/copy/checksum, обработка конфликтов и идемпотентное продолжение при сбоях; credentials DPAPI только для того же Windows пользователя, никаких утечек; старые папки удалять лишь после отдельного подтверждения пользователя. Сохранять JSONL, тестовые и зарядные сессии, настройки, FULL TAR.ZST при ошибке symlink. После миграции новые записи только в одну базу. Не считать завершённым ребрендинг без проверки данных/CI/EXE.

**Статус:** это **ТОЛЬКО ТЗ**, код/папки/EXE в текущем релизе не менялись, никакого автоудаления. Приоритет миграции P0 для выпуска ребрендинга.

## P0 · TAR.ZST SymbolicLink full/current прерывает GPT-перепаковку (2026-10-20)

- **Новая реальная ошибка пользователя, робот VSQSQ58W:** в workflow `FULL + MINI вместе; исключаю только *.raw внутри MINI/sensorpub` выведено `Неподдерживаемый элемент TAR (SymbolicLink): userdata/log/full/current. Архив нельзя считать полным, поэтому перепаковка остановлена.`
- Скачанный источник `Luba-VSQSQ58W_20261020_105301.tar.zst` **сохранён** в локальном `Upload Archive/incoming`, поэтому это ошибка **локального GPT extractor/packager**, не доказательство сбоя скачивания. Фактический `LinkName` из TAR **НЕ предоставлен**; не угадывать конечную папку `current`.
- **Подтверждённая причина исходным кодом:** `ArchiveExtractionService.ExtractTarSafelyAsync` намеренно `throw` для любого `TarEntryType.SymbolicLink/HardLink`. `ChatGptMainLogsPackagingService` сверяет только файловый/директорный inventory и пока не умеет ссылочную семантику. `MiniArchiveRegression` не покрывает symlink `full/current`.
- **В ТЗ уже записан точный P0 план:** source TAR inventory для regular/dir/symlink/hardlink, строгая безопасная нормализация `Name`/`LinkName`, только **внутреннее** разрешение targets из членов TAR без обращения к реальной FS, защита от traversal/absolute/UNC/cycles/dangling/alias обхода отфильтрованных RAW. Для обычного `full/current` на valid внутреннюю папку хранить alias в `PACKAGE_MANIFEST.json`, НЕ создавать Windows symlink и не дублировать гигабайты автоматически. Оставить все физические FULL/MINI, исключить только MINI/sensorpub/*.raw в GPT-копии, сохранить оригинал byte-identical. Ошибочные/внешние цели честно `UNSAFE/UNRESOLVED`, не fake COMPLETE.
- **Следующий шаг реализации:** по возможности прочитать реальный `TarEntry.LinkName` из сохранённого VSQSQ58W TAR.ZST; добавить безопасную ссылочную модель и отдельные регрессионные TAR/TAR.ZST/TAR.GZ + итоговый ZIP manifest inventory и Windows CI. Исправление **только в ТЗ**, код/EXE не менялся. Не допускать silent drop symlinks, слепое `ExtractToDirectory` или обращения к ОС по ссылке.

## Connect Checking — новое ТЗ UI/телеметрии (2026-10-20)

**Приоритет — общее MamoSuite · Connect Checking**, `MamoSuiteConnectivityGrid` в `NodesWindow.xaml`, **не** отдельная RTK/GNSS/Vision Connect Checking в RTK вкладке. Полный список задач и acceptance tests — новый верхний раздел `FUTURE_CHANGES.md` «CONNECT CHECKING — таблица, Encoder/Lift, Cutter Motor и поддержка модели».

1. Убрать из **видимой таблицы** столбцы **RAW** и **Live**, но сохранить `HardwareRaw/LiveStatus` в диагностике и логах. Сформировать №/Узел/Категория/Статус/Значение и детали. **Детали широкие, TextWrapping, авто-высота, нет CharacterEllipsis**, полный текст при обычном/увеличенном DPI.
2. **Encoder и Lift Motor**: сейчас две записи (`PDT_ENCODER`, `PDT_LIFT_MOTOR`); `CheckAs5600Text` связывается только с Encoder, хотя фактически `case "lift"` использует `liftMotorShow height`. Не смешивать `position sensor RX` и доказанную исправность мотора; выяснить OEM семантику для поколений, где Encoder нет. Связать в UI одной понятной механической группой или оставить отдельными с объяснением и раздельными критериями.
3. **Cutter Motor в общей таблице всегда NO DATA** по жалобе пользователя: в коде `knifeShow` отдаёт `lKMSpe/rKMSpe/lKMCur/rKMCur`, но `PDT_CUTTER_MOTOR` не получает live mapping; аппаратный `PDT_INFO 54` может отдельно не содержать этот ключ. Привязать свежий read-only `knifeShow` в строку Cutter, вывести L/R значения, `PDT54 NO DATA + knifeShow RX` трактовать как **телеметрия доступна / аппаратный тест не прислал статус**, не PASS и не FAIL. Не запускать ножи ради таблицы.
4. **Неподдерживаемые моделью пункты серые и видимые**. Сейчас `UnsupportedByModel` и opacity=0.40 есть, но eligibility преимущественно LiDAR. Сделать generation/model/firmware capability matrix; только доказанное отсутствие = NOT SUPPORTED и серое. Нет RX/неизвестный профиль = NO DATA/UNKNOWN SUPPORT, **не** серое как неподдерживаемое и не hardware FAIL.
5. Всё это **только добавлено в ТЗ**, никаких изменений кода, релиза EXE или активных моторов. Требуется тестирование на разных роботах и CI до принятия реализации.

## Новое требование — запуск всех моторов при зарядке (2026-10-20)

- Пользователь прямо просит: **«Разрешать запуск всех моторов даже если робот на зарядке»**. Запрос на диагностику 4 колёсных и 2 режущих приводов в состоянии CHARGING и при физическом нахождении на станции включён в основной backlog `FUTURE_CHANGES.md`, раздел `Motor Health Quick Check` → `Новое требование пользователя — все моторы при зарядке`.
- Разделять устаревший программный `CHARGING=15` или BMS-кэш и **реальное электрическое подключение к зарядке/физическое нахождение на доке**. Первое не должно бесконечно запрещать диагностику после проверки реальной сервисной конфигурации.
- Для **физически подключённого дока** это **FEATURE REQUEST / BLOCKED FOR SAFETY**, а не разрешение обходить действующие блокировки: нужна OEM/реальная проверка зарядного тракта, защищённого сервисного стенда, разгруженных колёс, защиты дисков, независимого E-STOP/watchdog, проверки STOP после BLE loss. Обычная док-станция без этих условий не считается безопасным местом для вращения ножей.
- Все моторы означает полное покрытие, **не одновременное вращение**. Существующие wheelSet/knifeSet — групповые, возможность раздельного запуска ещё не подтверждена. **Код, блокировки и EXE не менялись**, только ТЗ.
 
## НОВЫЙ P0 кейс · VSGAUVB9 реальные BLE capture от 2026-10-19

**Первым делом читать НОВЫЙ верхний раздел FUTURE_CHANGES.md** «ЖИВОЙ КЕЙС VSGAUVB9 · END TASK, выгрузка FULL архива, активные моторы». Источник — два предоставленных пользователем файла:
\`Luba-VSGAUVB9_20261019_102619.jsonl\` (19 602 строк, 10:26:19–10:34:43) и
\`Luba-VSGAUVB9_20261019_103500.jsonl\` (8 655 строк, 10:35:00–10:43:57).
Всего 28 257 строк. Не публиковать исходники захвата с private Wi-Fi/URL/ID в открытом репозитории.

- **END TASK реально не работает:** 10:29:30.338 один TX \`NavTaskCtrl type=1/action=4\`, pre state 19 = PAUSED, профиль \`HardwareCode=UNKNOWN\` при живом FW \`1.30.29.26\`. 10:29:39 NO ACK; далее **18 свежих** status=19, \`readySamples=0\`; 10:29:52 финал \`NO ACK / NO STATE CHANGE\`. Команда отправилась, завершение задачи не подтверждено. **Не придумывать новый opcode**. Нужна MamoSuite эталонная TX/RX запись того же PAUSED job и FW, receiver/route/ACK + lifecycle.
- **Архив:** второй файл содержит TX \`Запрос выгрузки полного архива\` в 10:35:12.249. Пользователь сообщает, что архив сохранился, но UI показал ошибку. BLE JSONL не содержит HTTP receiver лога или exception. Нужно фиксировать отдельные этапы HTTP POST, file flush, multipart, rename, integrity, UI; не путать post-processing error и download failure, не делать лишнюю повторную выгрузку, не терять скачанный файл.
- **Моторы:** реально вращались **все четыре колеса** от группового \`wheelSet ±0.2 0\`; RX появления скорости через ~0.34–0.36 с, подтверждённый near-zero после ряда STOP через 0.34–2.34 с. Групповой \`knifeSet 1 3000\` раскрутил **оба** диска до ~3250/3241 RPM, первый ненулевой RX через ~4.45 с, \`knifeSet 0\` TX в 10:27:22.363. Это доказательство actuation, НЕ аппаратного watchdog/аварийного STOP и НЕ индивидуальной адресации моторов.
- **КРИТИЧЕСКАЯ защита до импульсов:** ручные \`StartWheelTestAsync\` и \`StartCuttingTestAsync\` используют устаревший блокирующий набор states \`3/4/5/7/8\`, при state=19 могут делать \`SetReadOnlyFieldMode(false)\`. Сначала закрыть этот обход, сделать fail-closed guard. Потом single-owner timed motor pulse c подтверждённым START и независимым аппаратным STOP. Для одиночного мотора сначала доказать OEM per-motor endpoint: текущие wheelSet/knifeSet **групповые**. Cutter auto-pulse держать выключенным до доказанного независимого защитного контура, watchdog и стенда.
- **Ничего из кейса не исправлено кодом:** пока обновлено ТОЛЬКО ТЗ. Не сообщать о новой рабочей END TASK кнопке/исправленной выгрузке/готовых импульсах без кода+CI+реального полевого теста. Изменение документации само по себе не разрешает моторные движения и не требует нового EXE.

## Версионирование · дефект UI 0.60.2 в релизе 0.61.0 (2026-10-19)

- **Диагноз подтверждён:** `RobotWorkspaceControl` отображал runtime `Assembly.GetName().Version`, а в `LubaLinkInspector.csproj` ошибочно был зафиксирован `<AssemblyVersion>0.60.2.0</AssemblyVersion>` при `<Version>0.61.0</Version>`. Аналогично `FileVersion=0.60.2.0`.
- **Исправлено в main (PR #48, версия 0.61.1):** AssemblyVersion и FileVersion теперь генерируются из Version; CI проверяет согласованность XML, generated AssemblyInfo и версии опубликованного single-file EXE. Не путать ошибку отображения с доказательством того, что приложение было старой сборкой.
- **Оставшаяся фактическая проверка:** пользователь должен запустить вновь скачанный `v0.61.1-test` и подтвердить **v0.61.1 в шапке** и **0.61.1.0 в свойствах EXE**. Сборка на CI сама по себе не подтверждает, какой EXE открыт на его компьютере.
- **В следующих обновлениях:** поднимать `Version` при выпуске; не добавлять независимые устаревшие AssemblyVersion/FileVersion; блокировать CI/релиз при несовпадении. Полные критерии — `FUTURE_CHANGES.md`.
- Эта работа не заменяет живую проверку RTK History, END TASK и первого цикла PARK на настоящем роботе.

## Конкретная следующая задача: RTK, ONLY POSITIONING
- Проверить текущую реализацию против списка полей MamoSuite: Fusion Positioning Status; RTK Status; Satellites R/BL1/BL2/CL1/CL2; Signal quality rover R и base B отдельно; RTK Mode; Connection to RTK Ref. Station; LoRa number + реальное соединение; Vision positioning status; Brightness.
- **Отсутствующие/неподтверждённые raw enum не переводить в Good/Weak/Connected** до доказанной карты значений через живые TX/RX и показания MamoSuite. В частности, текущая v0.60.2 реализация сознательно оставляет качество R/B и RTK mode как RAW.
- Проверить симптом VSB82NWQ: «теряет позиционирование сразу после выезда со станции». Нужна синхронная временная запись RTK FIX/FLOAT/NONE, correction age, rover/base quality, LoRa connectivity, INS, VIO и рабочих переходов. Разделять потерю RTK Fix и защитную остановку от иного узла.
- История RTK FIX/FLOAT/NONE/NO DATA и статистика first FIX, FIX ratio, число/наблюдаемая длительность lost FIX **добавлены в v0.61.0**. Проверить на реальном роботе и связать подтверждённые инциденты с Forensic sessions; неизвестные единицы не угадывать.
- **Не добавлять Bluetooth, Wi-Fi, 4G, батарею** в RTK Connect Checking. Уже существующие RTK/AGCL графики оставить.
- Реальные данные из PDT_INFO 7 и regular positioning snapshots использовать раздельно с собственными TTL; старый зелёный Good должен исчезать при stale/disconnect.
- Подготовить регрессионные тесты на FIX + R Weak/B Good, stale status, mode/LoRa unknown, отсутствующий VIO, раздельность двух роботов, частоту и журнал потерь; для незнакомых прошивок показывать NO DATA/RAW.
- **Не изменять реально работающие моторные команды, emergency stop или задачи ради RTK-панели.**

## Другие утверждённые, ещё открытые работы (не терять)
- **Forensic**: проверить на настоящем FULL/MINI VSB82NWQ; надёжно детектировать длительную рабочую сессию, реальное время кошения, количество повторных зарядок, ошибки по конкретным колёсным и режущим приводам, отдельно краткие пустые сессии и подтверждённые reboot. Расширить generation-aware BlackBox decoding и сравнение результатов до/после ремонта без RAW на рабочем UI.
- **Complex Test parking**: код исправлен в v0.61.0; проверить на холодном BLE подключении, исходном доке и первом цикле. Сопоставить TX/ACK/state с последующими циклами. Не считать CI доказательством парковки на железе.
- **END TASK**: свежий pre-state и post-state, READ ONLY, MamoSuite Reset для paused Auto Map, NavTaskCtrl action=4 для прочих заданий интегрированы в v0.61.0; требуется реальное подтверждение отмены задачи и OEM ACK semantics. Никаких guessed control opcodes.
- **Motor active pulse**: предусмотреть строго последовательную проверку отдельных колес и ножей, но **НЕ запускать** без проверенных безопасных условий и независимой остановки; cutter mode остаётся отключённым до подтверждения watchdog и guarding.
- **GPT export**: сохранять все остальные MINI данные, а не удалять MINI целиком; регрессии ZIP/TAR.ZST, nested, zero-byte, directories и upload limit.
- Полные детальные требования, известные причинные гипотезы и критерии: **FUTURE_CHANGES.md**. Этот handoff — краткая карта, не замена основному ТЗ.

## Как продолжать работу и принимать изменения
1. В начале прочитать актуальный FUTURE_CHANGES.md, этот handoff, последние release notes и relevant source. Не делать предположений по устаревшему README.
2. Отличать **уже внедрено / лишь описано в ТЗ / требует реального подтверждения**; проверять firmware/model applicability.
3. Для новой работы оформлять feature-ветку и PR, автоматические тесты Windows CI; не сливать непроверенный код и не обещать EXE до фактической публикации в Releases.
4. Читая логи, приводить всё к timestamp + source + session + evidence; не выдавать совпадение ошибок по времени за доказанную аппаратную первопричину.
5. Не выполнять моторные действия, STOP-bypass, скрытые factory command или навигационное управление без точных проверенных контрактов и независимой безопасной остановки.
6. **Последний запрос пользователя (2026-10-20):** расследовать два корня Local (LUBA Link Inspector и LUBA Service Lab) и My Documents, переименовать публичное приложение в LUBA Service Lab, всё добавить в ТЗ. Найден ещё третий корень Local LUBA Diagnostic Lab/TestSessions и Roaming legacy. В FUTURE_CHANGES.md добавлены фактические места в коде, централизованный AppPaths, запрет автоматического Documents, безопасная недеструктивная миграция всех JSONL/sessions/settings/secrets, обновление EXE/CI/docs и тесты. Только документация; текущие файлы не удалять.
## 2026-10-30 · BLE/UI performance implementation (v0.61.8 prerelease)

- Implemented unified priority TX scheduling, bounded/deduplicated background polling and transient backoff in `BleTxScheduler`; all BLE writes now pass through it. Safety STOP/END paths are `Critical`.
- Added adaptive `LIVE/SERVICE/ARCHIVE` polling profiles and scopes. Archive transfer suppresses slow probes; service operations receive the service profile; mode transitions are journalled.
- Added exact PDT_INFO correlation by `sessionId` plus BLE connection generation. PDT54 is single-flight with timeout-after-TX and exponential bounded backoff. Late replies are shown as `LATE RX` and journalled, but do not alter the latest authoritative PASS/FAIL.
- Added QUEUE WAIT/TX/FIRST RX/COMPLETE RX/decode/UI UPDATE timings. Multipart BLUFI assembly now preserves first/complete-frame timestamps.
- WPF updates and chart rendering are coalesced without dropping source samples; chart buffers/downsampling were optimized. JSONL persistence is lossless and separate from UI throttling.
- Verification completed locally: scheduler regression PASS; Windows Release build PASS. User explicitly approved publication of v0.61.8 as a GitHub prerelease after the self-contained win-x64 EXE was produced.
- Required robot acceptance: saturate background telemetry then measure STOP latency; verify LIVE/SERVICE/ARCHIVE cadence; repeat PDT54 timeout then accept a 9+ minute old response without PASS replacement; disconnect/reconnect during a pending probe; run a long chart/capture session and compare event counts; confirm all existing service and safety flows.
## 2026-10-30 · Service Control Dashboard EXE request

- Пользователь явно запросил новый EXE для draft PR #66 `feat/service-dashboard-approved-visual-20261030`; версия ветки поднята до `0.61.13` без слияния draft PR в `main`.
- Перед публикацией обязательны полные guardrails, Windows Release build и ручной prerelease workflow. Физическая проверка новой компоновки и RX freshness на LUBA 2/LUBA 3 остаётся обязательной.

# 11 ноября 2026 — парковка v0.61.23, продолжение

12 ноября после релиза v0.61.25 пользователь запросил максимально быстрые автоопросы. Исходники ускорены: LIVE цикл 300/600 мс, активный моторный SERVICE 200 мс, обычный SERVICE 500/750 мс, зарядка цикл 200/300 мс и BMS 700/1000 мс (обычный/Mini); галки ультразвука/бампера 500 мс, дождя 1 с, Connect Checking 15 с. Single-flight и медленный PDT53/архив сохранены. Длительный capture AS8 показывал TX p95 <60 мс, queue wait ~0.1 мс. Все целевые проверки и Windows build прошли. На роботе нужно измерить реальный RX cadence и проверить UI при всех включённых галках. EXE v0.61.25 прежний; новый не выпускался.

12 ноября пользователь прямо запросил новый EXE. Версия исходников поднята до 0.61.25; отдельный тестовый prerelease workflow `publish-workshop-v06125-test.yml` создан для Windows x64 single-file сборки, проверок и публикации после push. Проверить успешный run и asset URL перед выдачей ссылки.

12 ноября пользователь повторно и явно потребовал снять программные блокировки моторов на зарядке, при работе других моторов и диалоги подтверждения запуска. Изменено: ручные колёса/ножи/подъём допускаются при charging и одновременно с другими ручными моторами; моторные Stress Test и комплексные сценарии допускаются на зарядке; стартовые диалоги ручных моторов, разрядки, Stress Test и моторных комплексных сценариев сняты. Ограничения BLE/SOC/штатного рабочего задания, аппаратная верификация RX, критический STOP и firmware защиты не затронуты. Комплексный сценарий поверх ручного моторного теста остаётся запрещён из-за его cleanup. Аппаратный запуск на зарядке не проверен. EXE v0.61.24 этих изменений не содержит.

12 ноября добавлено управление колёсами во время теста: ползунок меняет скорость 0.2–1.2 через debounce 250 мс; «Вперёд/Назад» работают при активных колёсах с STOP перед реверсом, отменой перехода по кнопке STOP и повторным подтверждением движения всех четырёх колёс. Windows x64 build и verify_ui_architecture.py прошли. Аппаратный тест нужен. Первоначальные блокировки зарядки/параллельных моторов и диалог подтверждения были сняты после повторного прямого требования пользователя (см. запись выше). Выпущенный EXE v0.61.24 этих изменений не содержит.

12 ноября по просьбе пользователя в видимой «Электронике» убраны ручные кнопки проверки ультразвука, бампера, дождя и Connect Checking; оставлены галки автоопроса. Дождь опрашивается штатным stateful MamoSuite тестом с cleanup `rainSet 0`; на карточке показываются фактический числовой `rain` RAW и изменение от предыдущего RX. Опрос ультразвука/бампера теперь чередуется каждые 2 с без перекрытия. Windows x64 build и `verify_ui_architecture.py` прошли; живую реакцию дождевого датчика нужно проверить на роботе. Выпущенный EXE v0.61.24 этих новых изменений не содержит.

12 ноября получен большой capture AS8 `Luba-VSLHTAS8_20261111_161511.jsonl`. В 09:07:06 test precheck отказал при свежих `chargeState=2`, токе 0 А и work state 11. `ParkingDockEvidence.ConfirmedSource` теперь допускает свежую BMS-пару charging state + неотрицательный ток, исключая отрицательный ток и старые данные; регрессия добавлена. В этом же capture первая попытка 16:15:46 имела +6.51 А, отправила OEM UNDOCK, но выезда не было до 16:16:53 — отдельное расследование. Пользователь также потребовал возврат прямо по ИК без координат внутри мастерской. Подтверждённой команды IR-only docking в текущем протоколе нет; существующий `NavTaskCtrl action=5` запускает OEM навигацию. Не подменять его неустановленной командой/движением wheelSet. Нужны OEM protocol evidence и аппаратная проверка перед реализацией.

По прямому запросу пользователя готовится новый самостоятельный Windows x64 EXE версии 0.61.24 с исправлениями PR #77. Физический выезд на 58W пока не подтверждён; для диагностики требуется JSONL неудачного цикла.

Пользователь сообщил: комплексный тест **не выезжает со станции** и потребовал вернуть ввод расстояния/скорости. Работа ведётся в отдельном worktree `parking-fix-worktree`, ветка `codex/parking-controls-fix-20261111` от PR #76 (`c50c5c2`). Вернули поля как **контроль измеренного OEM-выезда**, связали их с оценкой пути по `WLine` и пиком скорости, исправили приоритет свежего положительного тока BMS при подтверждении дока и исключили старые RX из подтверждения новых этапов. Сервисный `wheelSet` для движения с зарядной станции не добавлялся: подтверждённая OEM-команда `one-touch leave dock` не имеет параметров расстояния/скорости. Regression `ParkingStateRegression`, `PollingProfileRegression`, `verify_protocol.py`, `verify_ui_architecture.py` и Windows x64 build прошли. Нужно получить JSONL именно неудачного PARK цикла: предоставленный файл 15:23–15:27 показывает зарядку 62→66%, но не содержит PARK/UNDOCK событий. Без аппаратного capture нельзя утверждать, что физический выезд исправлен.
# 2026-11-12 — parking wheel exit

13 ноября реальный capture `Luba-VSVFPM98_20261113_092807.jsonl`: 8 импульсов `wheelSet 0.3 0` с обязательным STOP привели к физическому выезду, но тест выдал ложный FAIL «Колёса не подтвердили поступательное движение». RX внутри импульсов показывает WLine до 0.1432, а наблюдение после STOP не учитывало их. Исправлено измерение внутри импульса (`ParkingExitMotionTracker.ObservePulse`), версия 0.61.27; снова проверить на роботе и особенно сход с контактов/BMS и PARK.

13 ноября по запросу пользователя добавлены фактическая длительность TX START→TX STOP и расчет Δметров за каждый импульс с журналом `PARK · PULSE METRIC` и отображением на шаге теста. Версия 0.61.28. Физическую калибровку подтвердить рулеткой; WLine и скольжение дают только оценку.

Уточнение пользователя: без рулетки, считать `дистанция / заданная скорость` и контролировать реальный WLine. До выдачи 0.61.28 заменён плавным непрерывным выездом с контролем скорости/пути и лимитом времени; версия 0.61.29. Предыдущие строки про импульсы описывают историю, актуален плавный выезд. Пользовательские `wheelSet 0.3` и RX WLine 0.10–0.14 различались; 3 секунды не гарантируют 1 м. `PARK · DRIVE METRIC` журналирует время, скорость, путь.

13 ноября VFPM98: TestSessions/Complex `20261113_093841...json` показывает 1.02 м выезда, PARK TX, RETURNING (14), затем нулевые скорости всех колёс и отсутствие дока. Capture `Luba-VSVFPM98_20261113_093824.jsonl` 0 B, поэтому PDT после PARK по TX не подтверждён. Код мог ре-включить PDT фоновым detailed BMS. В 0.61.30 добавлена блокировка фоновых PDT запросов на время PARK, контроль флага PDT перед PARK и требование движения колёс для PASS RETURNING (15 с без движения → конкретная ошибка). Проверить на роботе.

Финальная проверка PDT status 83/2 после exit добавлена: явное `pdt` блокирует PARK, отсутствие ответа помечается как непроверенное. Тестовая версия 0.61.31.

VFPM98 capture `Luba-VSVFPM98_20261113_094555.jsonl`: в 09:48:33 PDT status=`normal`, в 09:48:34 отправлен action=5, но READY/11 и WLine=0 до ~09:50:31. PDT исключён для этой попытки. В 0.61.32 комплексный тест переключён на OEM `re_charge_test` NavTaskCtrl action=10 (PyMammotion navigation.py); обычный action=5 не изменён. Если нет линейного движения 20 с, конкретный FAIL вместо долгого ожидания. Проверить action=10 на роботе и RX; IR-only семантика пока не подтверждена.

В ветке `codex/parking-controls-fix-20261111` тест парковки переведён на короткие `wheelSet` импульсы с обязательным STOP после каждого, оценкой пути по wheel RX, выходом из PDT перед PARK и проверкой BMS off-dock. Windows Release build проходит. На роботе не проверено. Не считать расстояние точным; наблюдать фактический выезд, реакцию на STOP и возможность навигационного PARK после PDT. APK MamoSuite 2.13.1.0 изучен отдельно в `docs/MAMOSUITE_2_13_1_0_MOWING_SIMULATION.md`.

13 ноября пользователь запросил локальный тестовый EXE с этим импульсным выездом. Версия поднята до 0.61.26; single-file win-x64 публикуется локально в `dist/parking-v06126-win-x64`. GitHub release не запрошен.
# v0.61.40 · Электроника: карточки датчиков

Исправлено исчезновение показаний во время повторного автоопроса: статус ожидания записывается только до первого RX. Пустые карточки теперь показывают, что автоопрос выключен; для кнопок предложена заводская проверка. В записи LUBA 3 `Luba-VAU9JKUY_20261118_095548.jsonl` не было PDT_INFO 4/5 или OEM тестов ультразвука, бампера, дождя и кнопок. На скриншоте v0.61.36 их флажки «Авто» выключены. Проверить на роботе с включённым опросом и после нажатия «Проверить кнопки». Сборка/EXE отложены до запроса пользователя.

# v0.61.41 · Исправление автоопроса LUBA 3

Пользователь подтвердил, что включение «Авто» в v0.61.36 не давало данных. Исправлен путь: VA-функциональные запросы MamoSuite дождя/кнопок/неходовых ultra/bumper не ждут неотвечающий legacy PDT-mode. На VA автоопрос ultra выполняет заводские 130/41 left/mid/right; bumper — 130/0 и слушает MessageBus события. Временные статусы показывают OEM результат, но PASS не превращается в измеренную дальность. Проверить физически на LUBA 3; сборку/EXE пока не выпускать без запроса.

# v0.61.42 · Тест парковки LUBA 3

Пользователь сообщает о паузе при выезде и PARK через ~15 с. Локальные отчёты `TestSessions/Complex/20261118_104656_Luba-VAU9JKUY_*.json` и `20261118_104858_*.json`: этап 3 длился 30,76 и 30,72 с; PARK TX через ~0,1 с после этапа. Движение назад и зарядка завершились PASS. Добавлены метки в Events: колёса остановлены, выход из PDT, проверка BMS/контактов. На следующем тесте сравнить эти метки и сократить только подтверждённо лишнее ожидание. До этого не менять безопасную остановку или off-dock критерий. EXE не выпускался.

# LUBA 3 · последний предоставленный VA firmware

Первичный статический анализ см. `research/LUBA3_VA_2.3.35.12_ANALYSIS.md`. Важное: BMS 6S5P OTA имеет одинаковый SHA-256 во всех трёх локальных пакетах VA; диагностические строки MCU (`bms_ctrl_info_data`, `pdt bat_uart_test`) существуют, но не дают точный BLE запрос. MamoSuite 2.13.1 `libapp.so` содержит модель `getBmsInfo`/`getRealTimeBmsData` и поля `cellvoltage_`, `protect_info`. Следующий шаг — связать вызов сервиса с транспортной командой и живым RX, не гадать по строкам.

Локальный архив `C:\Users\user\AppData\Roaming\MammotionKit\.cloud_pkg\Luba-VA_2_3_35_12.zip` проверен без запуска OTA: `firmwares.json` указывает `device_version=2.3.35.12`, 22 файла. Для VAU9JKUY релевантен BMS `BmsBwCd6S5P` v5.17 (по `bat_fw_identfy` в 130/46). Другие BMS в архиве — 6S4P v4.17 и 6S4P_9600 v6.3. OTA не раскрывает текстовую схему подробного BMS; искать команду в APK/протоколе и подтверждать живым RX. Код/EXE этим шагом не менялись.

# v0.61.43 · VA подробный BMS

## v0.61.44 · Проверка seqs=1 вручную

Ручное обновление подробного BMS на LUBA 3 теперь после обычного type 53 таймаута посылает один read-only type 53 с `seqs=1` по образцу Kit и новым sessionId. Приём подробного BMS коррелирует с ожидаемым sessionId; фоновые запросы не меняются. На роботе не проверено. Для проверки нажать «Обновить подробный BMS» при активном захвате FF02 JSONL и сравнить TX/RX type 252. EXE не выпускался.

Новый результат: PYZ установленной Mammotion Kit успешно разобран Python 3.10 без исполнения кода приложения. `mammotion.prod_as.AbstractBleProtoFun.get_bms_info` использует точно тот же тип PDT 53/receiver13/subtype19/session `bat_req_...`, что Service Lab; ответ допускается только с matching session и `pdt_data`. Отличие TX: Kit ставит `seqs=1`, Service Lab динамический seq (пример 95). Это гипотеза возможной причины, не доказательство. Не вводить глобально фиксированный seq без изолированного read-only теста и полного FF02 capture. Отчёт `research/LUBA3_VA_2.3.35.12_ANALYSIS.md` обновлён.

Исправлено фактическое описание: в двух локальных захватах VAU9JKUY было 4 TX type 53, 3 TX fallback type 2 и 0 RX type 252. Ранее утверждение «ACK type53 без pdt_data» было слишком сильным; generic type248 рядом не является подробным BMS RX. Код UI/StateChanged теперь пишет «нет подтверждённого подробного RX». Исследование прошивки: BMS 6S5P v5.17 побайтно неизменен между тремя пакетами; MCU имеет BMS UART/PDT строки, но не установлен BLE маршрут подробного ответа. Подробности `research/LUBA3_VA_2.3.35.12_ANALYSIS.md`. EXE не выпущен.

## v0.61.45 · LUBA 3 Electronics / BMS buttons

Захват `Luba-VAU9JKUY_20261118_122828.jsonl` (app 0.61.44): дождь RX `0`, затем `0.174829` и до `0.096680`, после размыкания 0 не пришёл; есть `rain test fail`. Бампер RX содержит только `bumper_FL`/`bumper_FR`, оба переключаются вместе; отдельного `bumper_center` нет. Ультразвуковые RX `130/41` без данных, пользователь подтвердил отсутствие ультразвука на этой LUBA 3. Ручного TX `seqs=1` не было: обработчик кнопки `detailed_bms` преждевременно возвращался, исправлено в 0.61.45. Карточка ультразвука скрыта для LUBA 3, центр бампера не подсвечивается от боковых каналов, последнее значение дождя очищается при опросе без числа. Робот и EXE не проверены.

## v0.61.46 · Communication Check 19 пунктов

Пользователь дал два снимка MamoSuite VAU9JKUY: 19/19 PASS, список 19 узлов. Верхняя отдельная строка Bluetooth/Wi-Fi/4G дублировала карточки и скрыта. В «Электронике» таблица Communication Check раскрыта, получила ручную кнопку и порядок 01–19; на LUBA 3 показываются 19 ожидаемых пунктов и дополнительные реально ответившие строки. Никакой PASS не синтезируется из RSSI или общего RX. На последнем capture PDT_INFO 54 не отвечал быстро; для полного соответствия MamoSuite требуется реальный RX 54 либо доказанный иной транспорт/команда. Код 0.61.46, EXE не выпускался.

## v0.61.47 · Wi-Fi первого подключения VSRDGN6C

Пользователь впервые подключил `Luba-VSRDGN6C`; автоподключения к CGE WIFI не было. Capture `20261119_104824` app 0.61.44: TX network info, RX type248 `current SSID=NO DATA`, но 0 TX scan/connect. Причина — guard `associated empty && _workspaceWifiConnected != false` принимал успешный ответ с пустым SSID за неизвестное состояние. В 0.61.47 успешный пустой ответ при отсутствии признака подключённого Wi-Fi допускает scan/подключение. Timeout/реальный unknown с активным Wi-Fi остаётся без изменения сети. На роботе проверить RX scan, наличие CGE WIFI 2.4 GHz, TX connect и подтверждение SSID. EXE не выпускался.

## v0.61.48 · Кнопка отключения при потере BLE

Исправлена асимметрия UI: `UpdateConnectionHealth` скрывал список при `_connectedDevice != null`, но кнопку называл «Подключить» при `IsConnected=false`. Теперь до явного освобождения вкладки кнопка «Отключить» сохраняется. Обработчик принимает отключение при назначенном роботе/цикле reconnect, отменяет и дожидается задачи переподключения, затем очищает транспорт и вкладку. После GATT reconnect токен проверяется до возобновления опросов. На реальном обрыве BLE пока не проверено. Версия исходников 0.61.48; EXE не выпускался.

## v0.61.49 · Электроника: стабильность и LiDAR

Пользователь сообщил, что карточки модулей исчезают/появляются даже при выключенном автоопросе, а опрос датчиков со временем зависает. Причина карточек в TTL 30 с и пересоздании ItemsSource каждые 5 с. Код сохраняет проверенные карточки, помечает старые LIVE RX как STALE, сохраняет время, не пересоздаёт неизменный список. Автоопрос Connect Checking удалён; только ручная кнопка. LiDAR PPS/Sleep-Wake перемещены в верхний блок «Связь и модули» без изменения критериев и без выдуманного PASS. Автоопрос датчиков: таймер 2 с, VA OEM запрос с 7-секундной отменой при выключении. Проверить реальный экран и длительный BLE сеанс; EXE не выпускался.

## v0.61.50 · Удалена отдельная таблица Connect Checking

По запросу пользователя удалена отдельная секция «Подробности проверки модулей»/`COMMUNICATION CHECK · 19 УЗЛОВ` из экрана «Электроника», вместе с тяжёлым DataGrid и скрытым ItemsControl. Кнопка ручной проверки и карточки основных модулей остаются в верхнем блоке. Верификаторы обновлены под новую компоновку. Windows x64 self-contained EXE собран и проверен: `artifacts/v0.61.50/LUBA Service Lab.exe`, FileVersion 0.61.50.0, SHA256 `02C2B8BC20A45F4790696CDB3897E8B3056B7E3C4E6F7CD3EC5344274A83B5B1`. Статические и шесть .NET регрессионных проверок прошли; живой робот ожидает теста.

## v0.61.51 · Workshop Wi-Fi: неизвестный SSID больше не останавливает автоподключение

Пользователь сообщил, что Wi-Fi по-прежнему не подключается после EXE 0.61.50. Доступен только старый capture VSRDGN6C от 0.61.44 с успешным ответом DevNet и пустым SSID; свежего захвата 0.61.50 пока нет. В коде найден оставшийся ранний выход при `current == null` или Wi-Fi ON с пустым SSID. Он удалён, чтобы перейти к сканированию роботом. Уже подтверждённый Workshop SSID и занятость/READ ONLY защищены прежними проверками. `verify_protocol.py` пройден; Windows сборку по предпочтению пользователя выполнить только перед EXE. Код ещё нужно проверить на роботе, особенно TX scan, RX scan, TX connect без секрета в capture и итоговый SSID. EXE 0.61.51 не выпускался.

## v0.61.52 · Ручной снимок «Связь и модули»

По просьбе пользователя убраны фоновое обновление карточек и `STALE RX`: удалён `_electronicsCardFreshnessTimer`, `MarkElectronicsModuleLive` пропускает RX вне `_connectCheckingBusy`/текущего окна. «Проверить модули» очищает прошлые вердикты/RX и запускает один PDT54/OEM снимок. Сводка показывает время последнего нажатия, карточки не меняются до следующего. Датчики ультразвука/бампера/дождя ниже имеют собственный автоопрос и не входят в эту смену. Прогнать статические проверки; Windows сборка по предпочтению пользователя только перед EXE. Живая проверка нужна. EXE 0.61.52 не выпускался.

## v0.61.53 · Аккумулятор внутри «Электроники»

В `NodesWindow.xaml` бывший `BatteryDiagnosticsTab` физически перенесён в конец `SystemMonitorTab` как `ElectronicsBatteryCard`; удалены отдельный TabItem и `NavBatteryButton`. Все существующие BMS TextBlock/кнопки/график сохранены, `battery`/`bms` маршруты открывают Electronics и прокручивают к BMS. Основные измерения отделены от RAW. `BatterySohText` заполняется тем же `SetBatteryWearReadout` и `ResolveStateOfHealth`, что тесты зарядки/разрядки; `cycle_estimate` маркируется как оценка. Статические проверки пройдены, Windows сборка по пожеланию пользователя только перед EXE. Важно проверить живую LUBA 2/3: показ BMS и SOH, переход по быстрой кнопке, сброс при отключении. EXE не выпускался.

## v0.61.54 · OEM battery sample curves

Пользователь попросил извлечь точки и смысл осей. Добавлен ресурс `Assets/MamoSuiteBatteryCurves.json` с 13 × 100 точками из APK MamoSuite 2.13.1.0, контрольными SHA-256, загрузчик `BatteryReferenceCurveCatalog` и верификатор `tools/verify_battery_reference_curves.py`. Для 12 профилей sample-пары точно входят в полные файлы, HM442-9.4AH в APK имеет только sample. Y вероятно SOC %, X вероятно время в секундах, но метаданных осей/нагрузки в JSON нет; см. `research/MAMOSUITE_BATTERY_CURVES_2.13.1.0.md`. Не строить автоматический вердикт по кривой без подтверждения режима нагрузки и единиц. Запустить верификатор с пользовательским APK, статические проверки; Windows сборка только перед EXE по прежнему пожеланию. EXE не выпускался.

## v0.61.55 · Реорганизация теста разрядки

В `NodesWindow.xaml` схема и отдельные графики моторов/температур скрыты, сохранён «Электропитание», добавлен `BatteryDischargeComparison`. Новый WPF control рисует две панели SOC с одинаковыми пределами X/Y, справочный профиль из `BatteryReferenceCurveCatalog` и фактические точки сеанса/архива. Профиль выбирается по `RobotProfile.HardwareCode` + ёмкости, LB2PL/LUBA3 → HM442; при отсутствии соответствия нет подмены. Фоновая запись всех `DiagnosticPowerSample` сохранена, скрытые графики больше не получают новые точки. X-единица и OEM-нагрузка остаются вероятностными, поэтому диагностика не ставит FAIL по отклонению. Проверить живой/архивный экран, разные профили, длинный сеанс и Windows сборку перед EXE. EXE не выпускался.

После прямого запроса на EXE исправлены ошибки компиляции нового control (WPF vs Drawing типы). `dotnet publish` прошёл; .NET регрессии ChartLayout, BmsRawInterpretation, PollingProfile, MiniArchive, ParkingState, TaskEnd прошли. Статические UI/Protocol/OEM battery curve проверки прошли. Готов `artifacts/v0.61.55/LUBA Service Lab.exe`, FileVersion 0.61.55.0, SHA-256 `097548C5876D6A7FC9DD0309092CF98E3860A97AA7A01EA08393C576116C2DDE`. Визуальный/аппаратный тест ещё открыт.

## v0.61.56 · Wi-Fi VSRDGN6C

Пользователь прислал экран EXE 0.61.55: `CGE WIFI` 2.4/5 GHz, пароль подставлен, «Подключить» серое; робот показывает зарядку. В capture VSRDGN6C v0.61.55 начальный DevNet network-info RX пустой, TX scan/connect в начале нет; системный RX в это время показывал PAUSE. Причина в UI/автологике — глобальный READ ONLY и статус PAUSE блокируют Wi-Fi, а отложенная автопроверка не перезапускалась. Добавлен `CanConfigureRobotWifi` с исключением только для свежего подтверждённого дока без движения/сервисных операций; `BleRobotClient.ConnectRobotWifiAsync` допускает READ ONLY только по явному флагу этого безопасного маршрута. Авто при занятости помечает deferred и возобновляется после BMS/System RX; ручная кнопка динамически активируется. Нет аппаратного RX подключения ещё, проверить на роботе TX scan, RX scan, защищённый TX connect без пароля в capture, RX connect code, подтверждённый SSID. Windows сборка только перед EXE по предпочтению пользователя.

## v0.61.57 · Электроника, моторные тесты, зарядка

- Удалены все найденные ограничения запуска/продолжения моторных тестов по низкому SOC: колёса, ножи, комплексный тест, Stress Test. Остальные защитные проверки оставлены.
- Charging battery card: `design_cap` и `full_charge_capacity` в mAh вместо нижних SOC/SOH/cycles; измеренная ёмкость использует цвет `ChargingSocGauge.DisplayColor`. Архив не получает текущие live значения.
- Быстрый автоопрос: ультразвук/бампер и дождь запускаются каждые 350 мс с single-flight; фактический RX может быть медленнее. Центральный бампер скрыт.
- Buttons/Safety Key: UI checkbox, короткие `all_key_auto`/`safe_key_auto` OEM тесты с `keySet`/`keyClr`, цвет по `FactoryKeysLiveReceived` RX. Проверить на LUBA 2/3, особенно raw формат Safety Key и частоту остальных сенсоров при одновременном автоопросе.
- Пользователь пока не просил EXE. Перед EXE нужна Windows сборка и роботная проверка датчиков.

## v0.61.58 · Справочная кривая разряда

- В `RefreshDischargeCurveComparison` точное сравнение строк заменено на ближайшую не меньшую ёмкость в той же семье. `LUBA 2 AWD 5000` с профилем `LUBA_2`/`LB2P` получает предположительную семью `HM02`; BMS ~7.0 Ah выбирает HM02-9.6Ah. В UI предположение и обе ёмкости указаны прямо. Не использовать расхождение кривых как вердикт SOH.
- После запроса пользователя EXE пока не выпускался. При следующем выпуске собрать v0.61.58 и проверить компиляцию, затем на живом VSRDGN6C увидеть обе кривые.

## v0.61.59 · Объединённый график разряда

- `BatteryDischargeComparison` заменён штатным `RealtimeChart`: обе кривые SOC в одном поле, общие время и 0–100%, синий эталон, зелёный факт. Эталонные 100 точек добавляются только при смене выбранной кривой/сеанса, фактические точки инкрементально.
- Источник APK содержит только пары X≈секунды и Y=SOC; эталонных ампер/вольт нет. Фактические A/V показываются в электропитании.
- При следующем запросе EXE собрать v0.61.59 и визуально проверить график живого сеанса, архив и отсутствие потерь точек.

## v0.61.60 · Карточка батареи разрядки

- Разрядная карточка повторяет зарядную: `Design capacity` и `Measured / remaining` в mAh, цвет второго значения равен `DischargeSocGauge.DisplayColor`.
- Единый BMS источник с «Электроникой»: `design_cap`, `capacity`. Исправлена и зарядная карточка, ранее ожидавшая отсутствующее в VSRDGN6C поле `full_charge_capacity`. `capacity` означает измеренный остаток, не SOH/FCC.
- `DiagnosticPowerSample` и `ChargingSample` получили необязательные поля ёмкости для новых архивов. Старые записи десериализуются с null и показывают прочерк.
- Следующая Windows сборка/EXE только по запросу; проверить на живом VSRDGN6C и в новом/старом архиве.

## v0.61.61 · Эталон внутри графика SOC

- По уточнению пользователя удалён отдельный `DischargeCurveComparison`. В `DischargePowerChart` добавлен `reference_soc` в дорожку `discharge-soc`; фактический `soc` уже существовал. Ось X показывает elapsed от `_dischargeStartedAt`/архивного `run.StartedAt`, шаблон задаёт полную длительность.
- В `RealtimeChart` новые `ElapsedTimeOrigin`, `ReplaceSeriesSamples` и необязательный `GapOverrideSeconds` для редких точек эталона. Остальные графики остаются с обычными часами и стандартным разрывом телеметрии.
- При новом EXE собрать v0.61.61 и визуально проверить: начало факта после запуска, горизонтальный масштаб до конца шаблона, обе линии в одной SOC дорожке, переключение архив/текущий тест, пробелы реальной телеметрии.

## v0.61.62 · Исправление отсутствующей эталонной линии

- После сообщения пользователя, что эталон не виден, подбор `HM02` для LUBA 2 AWD 5000 сделан по коммерческой модели из профиля/identity до компонентного кода. `DischargePowerChart.CursorGroup="discharge-template"` изолирует полный эталонный масштаб от синхронизации с короткими другими графиками.
- В подписи графика показывается реальное число загруженных точек `reference_soc`. На роботе проверить `HM02-9.6Ah`, 100 точек, синюю линию и интервал примерно 3:33:04. При отсутствии линии и 100 точках искать проблему в рендере; при 0 точках — в подборе/сбросе ряда.

## v0.61.63 · Исправление оси и прогноза SOC

- Пользователь отверг относительную ось и многoчасовое сжатие факта. Вернули `HH:mm`/`HH:mm:ss`; `ElapsedTimeOrigin` удалён. Эталон теперь динамически проецируется от последнего измеренного SOC и времени по оставшимся точкам OEM кривой, пересчитывается при новых отсчётах.
- `reference_soc` не задаёт диапазон X; видимый график охватывает фактическую историю плюс 15 минут прогноза. При отсутствии эталона горизонтальный диапазон обычный. Проверить на живом тесте, что факт читаем, прогноз начинается в последней фактической точке и развивается при падении SOC.

## GitHub как источник кода и EXE · 2026-11-20

Пользователь потребовал, чтобы обычный чат видел новый код и сборку на GitHub, а дальнейшие изменения и сборки выполнялись только там. Рабочая ветка PR #77: `codex/parking-controls-fix-20261111`; версия исходников 0.61.72. `.github/workflows/windows-build.yml` настроен запускаться на push в эту ветку, выполнять проверки и Windows x64 publish, затем публиковать тестовый prerelease `v0.61.72-test` с прямым EXE. Проверять реальный статус Actions и Release после push; не считать локальный `artifacts/v0.61.72` GitHub-публикацией. При дальнейшей разработке делать коммиты в GitHub и получать выдаваемые EXE только из GitHub Actions/Releases.

# v0.61.73 · Stress Test

Новый экран и план пяти режимов реализованы в `BenchStressOverview.cs` и `BenchStressPlanner.cs`; исполнитель в `RobotWorkspaceControl.xaml.cs` использует их с действующими защитами. Проверить GitHub Actions и тестовый релиз после push. На роботе нужно подтвердить переходы режимов, остановку, данные всех моторов и температур. Фазный ток моторов пока RAW, BMS ток — A.

# v0.61.77 · объединённая ветка

После обнаружения установленной у пользователя v0.61.76 выполнено объединение tag `v0.61.76-test` с веткой PR #77. Новый стресс тест и код v0.61.76 теперь в одной ветке. Проверить GitHub Actions и тестовый EXE v0.61.77; не предлагать пользователю v0.61.73 для тестирования.

# v0.61.78 · полная объединённая сборка

Ветка PR #77 содержит merge последней ветки NO WORK / PR #78 (`019d808`) поверх v0.61.77. Версия 0.61.78 включает облачную историю ошибок из фактического EXE v0.61.76, все последующие изменения поиска Device Name и новый Stress Test. Проверить GitHub Actions и prerelease `v0.61.78-test`, затем полевые проверки.

## Stress-test current-source follow-up

The calibration now probes wheels and cutters independently for five seconds, falls
back to isolated BMS measurements for missing channels, and waits for fresh stop
telemetry before switching actuator groups. Lift calibration uses one bounded
position move and records BMS fallback only with at least two fresh motion samples.
Verify stop confirmation and the lift calibration on the service bench before release.

