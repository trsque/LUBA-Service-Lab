# LUBA 3 VA 2.3.35.12: первичный статический разбор

Источник: пользовательский архив `Luba-VA_2_3_35_12.zip` от 18.11.2026. Архив и OTA-файлы только читались; код прошивки не запускался и на робот не отправлялся.

## Состав и идентификация

`firmwares.json` указывает `device_version=2.3.35.12`; в ZIP 22 записи. Существенные компоненты:

| Компонент | Версия в пакете | Наблюдение |
|---|---|---|
| X5 MidWare (`LB2PLX5MidWare`) | 6.0.0.2252 | основной крупный OTA |
| MCU шасси (`LB2PLMCuH5`, `HM442MCUGPSH5`) | 5.1.2.3048 | два варианта образа, код доступен для статического просмотра |
| X5 BSP | 1.0.0.442 | отдельный крупный образ |
| BMS `BmsBwCd6S5P` | 5.17 | соответствует `bat_fw_identfy` робота VAU9JKUY в RX `130/46` |
| BMS `BmsBwCd6S4P` | 4.17 | альтернативная батарея в том же пакете |
| BMS `BmsBw6S4P_9600` | 6.3 | альтернативная батарея в том же пакете |
| Колёсные моторы G4 | 1.2.0.528 | OTA в пакете |
| LiDAR `LdMid360` | 35.01.0111 | OTA в пакете |

Наличие нескольких вариантов OTA не означает, что все они установлены на одном роботе. Для VAU9JKUY вариант батареи подтверждён живым идентификатором `BmsBwCd6S5P`.

## Сравнение с предыдущими пакетами

В локальных архивах VA 2.3.30.39, 2.3.31.69 и 2.3.35.12 файл BMS 6S5P имеет одинаковый SHA-256, начинающийся с `61b74deae29f5479`; везде указана версия 5.17. Прошивка MCU шасси менялась 5.1.2.2889 → 5.1.2.3039 → 5.1.2.3048, X5 MidWare — 6.0.0.1429 → 6.0.0.1735 → 6.0.0.2252. Следовательно, проблему отсутствующих подробных полей нельзя приписать изменению *этого* BMS OTA между тремя пакетами.

## Что видно внутри OTA

`BmsBwCd6S5P.ota` содержит 32-байтный заголовок `ATO`, затем исполняемый образ микроконтроллера с таблицей ARM-векторов (начальный указатель стека `0x20001f18`, адрес сброса `0x080024d5`). В образе есть диагностические текстовые фрагменты `CVol`, `PVol`, `Soc`, `POR Fail`, но нет текстовой таблицы полей `cellvoltage_*` или `protectInfo`. Это не доказывает отсутствия этих параметров: двоичный протокол может использовать числовые идентификаторы.

В MCU шасси видны строки/символы `bw_bms_init_task`, `bms_ctrl_info_data`, `get bms ctrl data fail`, `pdt bat_uart_test`, `pdt Bat_Soft_Ver`, `pdt Bat_Hard_Ver`, `BMS UART test`. Это подтверждает отдельный путь связи MCU↔BMS и диагностические обработчики. Из одних строк нельзя установить BLE MessageBus команду, формат запроса или безопасный режим её вызова.

Крупные OTA MidWare и модема содержат сигнатуру zstd после заголовка `ATO`, но стандартный zstd-декодер возвращает `Data corruption detected` на первом блоке. Причина пока не доказана: возможен дополнительный контейнерный слой или преобразование данных. Называть эти образы «расшифрованными» нельзя.

## Сопоставление с сервисным приложением и живым RX

В `MamoSuite_2.13.1.0.apk`, `libapp.so`, встречаются `PDT_MOD_BATTERY`, `PDT_BMS_MAIN`, `PDT_BMS_BAK`, `bmsCtrlInfoMsg`, `getBmsInfo`, `getRealTimeBmsData`, `cellvoltage_`, `protect_info`. Это подтверждает, что сервисное приложение знает подробную модель BMS, но имена в Flutter AOT-бинарнике не раскрывают однозначно конкретную команду для VA 2.3.35.12.

В захвате VAU9JKUY от 18.11.2026 есть 948 RX `130/46`; пример содержит `bat_level`, `bat_voltage`, `bat_current`, `bat_charge_state`, `bat_fw_identfy`. Подробные ячейки, температуры и защита в этих ответах не переданы. В двух просмотренных захватах VAU9JKUY зафиксированы четыре TX подробного запроса type 53 и три TX запасного PDT_INFO 2, но **ни одного RX `LubaMsg type=252`**. В записи от 18.11 запрос type 53 отправлен в 09:55:59.865, type 2 — в 09:56:01.496, через 1,63 с. Это совпадает с окном ожидания 1,6 с в коде. Generic RX type 248 рядом нельзя считать ответом с BMS-полями. Поэтому прежнее утверждение «53 подтвердил запрос, но вернул пустой pdt_data» для этих захватов заменено точным: подтверждённый подробный ответ не наблюдался. Поля остаются `NO DATA`.

## Следующий проверяемый шаг

### Штатная Mammotion Kit: извлечённый метод `get_bms_info`

Установленная на ПК Mammotion Kit (PyInstaller/Python 3.10) содержит модуль `mammotion.prod_as`. Его байткод извлечён из PYZ и **дизассемблирован без исполнения метода**. `AbstractBleProtoFun.get_bms_info` формирует `LubaMsg`: `MSG_CMD_TYPE_PDT_PB`, sender `DEV_MOBILEAPP`, receiver `13`, `msgattr=1`, `version=1`, `subtype=19`, вложенный `PdtMessage.to_dev_get_pdt_info_req`, `PdtInfoReq.sesstion_id="bat_req_<unix_ms>"`, `pdt_type=PDT_MOD_BATTERY`. Это та же схема, что использует Service Lab для type 53. `Astool.get_bms_info` делегирует вызов этому методу через `proto_fnc`; `BmsCtrlTask.do_run` вызывает `device.get_bms_info`.

Ответный обработчик Kit требует `LubaMsg.pdt.to_app_get_pdt_info_rsp`, совпадающего `sesstion_id` и активного варианта `PdtInfoRspDetails == "pdt_data"`; другие ответы он игнорирует. Это объясняет, почему generic ACK не может заполнить карточки, но **не объясняет**, почему VAU9JKUY не прислал type 252 вообще.

Одно проверяемое отличие на проводе: Kit записывает `seqs=1` в этот запрос, тогда как Service Lab использует очередной номер последовательности (в захвате 18.11 — 95). Остальные перечисленные поля совпадают. Пока неизвестно, требует ли VA фиксированное `seqs=1`; это гипотеза, а не причина, доказанная захватом. Отдельная функция `get_bms_info_210` принадлежит классу `PC210ProtoFun` и не должна автоматически переноситься на HM442.

В v0.61.44 ручное обновление подробного BMS на LUBA 3 после обычного таймаута однократно отправляет этот read-only запрос с `seqs=1` и новым sessionId. Ответ коррелирует с ожидаемой сессией; фоновые опросы не менялись. Следующий шаг: сравнить RX после ручного запроса с полным FF02 capture на роботе. `getRealTimeBmsData` в MamoSuite 2.13.1 может использовать другой транспорт, что пока не доказано.

## HM442 original OTA: BatteryInfo 23-field descriptor recovery — 26.11.2026

Прямой статический анализ оригинального архива `Luba-VA_2_3_35_12.zip` из Library (492590067 bytes, 22 entries, SHA-256 `89ba0bd4b0a3e78b540599f31dbeef381c940de420d644d25c8be63ea2d08f5d`). Firmware manifest device_version=2.3.35.12. Извлечены только для чтения два H562 MCU OTA 5.1.2.3048 (21d398ac9) и BMS 6S5P. Ничего не запускалось на роботе. SHA-256 GPS MCU `48fd5f806b9a5bbc61ed49c66f28763664b8ff68fabf4450dc87467d6d0cb4e3` (363232 bytes); chassis MCU `5a7efe7740e7f73c42db6085cd9400710de16e25e8ce6d4216521e50bab219d4` (378368 bytes); BMS 6S5P `61b74deae29f5479b574af95ee1a020d4576498348e56b361bd2d1c6dfe2a7c9` (54308 bytes).

**Подтверждена структура DATATRACE BatteryInfo (23 поля)**: GPS: строка file+0x56f59, class descriptor file+0x49680, первые 20 bytes `39 6f 06 08 84 8b 05 08 17 00 00 00 1e 00 00 50 16 46 00 00`. Chassis: строка file+0x592a9, descriptor file+0x49d80, `89 92 06 08 4c a2 05 08 17 00 00 50 58 00 00 00 50 46 00 00`. При отображении кандидата image pointer через file_offset=pointer−0x08010000+0x20 оба указателя имён разрешаются ровно в BatteryInfo; второй указатель — 0x08058b84 / 0x0805a24c — в таблицы file+0x48ba4 / 0x4a26c. GPS count word=0x17, chassis low byte=0x17; обе таблицы 23 consecutive entries × 24 bytes (552 bytes метаданных, НЕ размер передаваемого BatteryInfo). Границы exclusive 0x48dcc / 0x4a494, после них структура меняется или начинается ConnectStatus. Согласуется с ранее зафиксированным dt_collect_task fields=23.

| # | Нормализованное имя | Type candidate | Unit metadata | Word3 low RAW | GPS / chassis OTA offset |
|---:|---|---:|---|---:|---|
| 1 | BatterySOC | 1 | % | 0 | 0x48ba4 / 0x4a26c |
| 2 | BatteryVoltage | 5 | mV | 500 | 0x48bbc / 0x4a284 |
| 3 | BatteryCurrent | 5 | mA | 500 | 0x48bd4 / 0x4a29c |
| 4 | ChargeStatus | 1 | — | 0 | 0x48bec / 0x4a2b4 |
| 5 | IsFullCharge | 1 | — | 0 | 0x48c04 / 0x4a2cc |
| 6 | SmartChargeUpLimit | 1 | — | 0 | 0x48c1c / 0x4a2e4 |
| 7 | SmartChargeIsOpen | 1 | — | 0 | 0x48c34 / 0x4a2fc |
| 8 | PeakValleyCharge | 1 | — | 0 | 0x48c4c / 0x4a314 |
| 9 | BatteryCycleTimes | 3 | — | 0 | 0x48c64 / 0x4a32c |
| 10 | BatteryHealth | 3 | — | 0 | 0x48c7c / 0x4a344 |
| 11 | BatteryTemperature | 6 | 0.01C | 100 | 0x48c94 / 0x4a35c |
| 12 | BatteryHeatFlag | 1 | — | 0 | 0x48cac / 0x4a374 |
| 13 | BatteryHeatPlateTemp | 6 | 0.01C | 100 | 0x48cc4 / 0x4a38c |
| 14 | BatteryChargeTempProtect | 1 | — | 0 | 0x48cdc / 0x4a3a4 |
| 15 | BatteryType | 9 | — | 0 | 0x48cf4 / 0x4a3bc |
| 16 | ChargerInputVoltage | 5 | mV | 500 | 0x48d0c / 0x4a3d4 |
| 17 | ChargerInputCurrent | 5 | mA | 500 | 0x48d24 / 0x4a3ec |
| 18 | ChargerOutputVoltage | 5 | mV | 500 | 0x48d3c / 0x4a404 |
| 19 | ChargerOutputCurrent | 5 | mA | 500 | 0x48d54 / 0x4a41c |
| 20 | ADCChargeInVoltage | 5 | mV | 500 | 0x48d6c / 0x4a434 |
| 21 | ChargerNTCTemperature | 6 | 0.01C | 100 | 0x48d84 / 0x4a44c |
| 22 | IsChargeLowVoltage | 1 | — | 0 | 0x48d9c / 0x4a464 |
| 23 | IsChargeMax…Protect | 1 | — | 0 | 0x48db4 / 0x4a47c |

Имена частично восстановлены по фрагментам двух вариантов; точное написание SmartChargeIsOpen и последнего поля не установлено. Файлы содержат нарушенные/преобразованные байты в строках, указателях и Thumb-инструкциях; не считать их полностью восстановленными исполняемыми образами. Type codes подтверждаются повторением и неповреждённым альтернативным вариантом; назначение Word3 (500/100) не установлено. mV/mA/0.01C являются наблюдаемыми метаданными единиц, а не проверенным коэффициентом wire payload. Полный каталог исходных фрагментов и raw callback pointers в JSON. В этих 23 дескрипторах отсутствуют напряжения отдельных ячеек, FCC и RMC — это не 19-field AGLX 0x007E.

### Частичная статическая цепочка получения и типизации

- GPS #9 BatteryCycleTimes: callback pointer 0x0802b415. BL at 0x0802b41a → 0x08029fe8; MOV r1,r0 at 0x0802b41e; B.W at 0x0802b426 → 0x080490f8. Там STRH r1,[r0,#8]; MOVS r1,#3; B.W → 0x0801aba4. Getter fallback at 0x08029ff4 MOVW r0,#0xffff / BX LR. Это прямое свидетельство typed value storage и значения отсутствия 65535; не установлена связь с BMS-native CYCLE=169 либо текстовым 31.
- GPS #1 BatterySOC: pointer 0x0802b475; BL at 0x0802b478 → 0x0802a1fc; MOV r1,r0; B.W at 0x0802b484 → 0x08049112. STRB r1,[r0,#8]; MOVS r1,#1; B.W → тот же 0x0801aba4. Пролог прерван; полностью функция не восстановлена.
- GPS #15 BatteryType: pointer 0x0802b4b1; BL at 0x0802b4b4 → 0x0802a03c; B.W at 0x0802b4cc → 0x08049090; там store length, code 9, zero terminator (0x080490c2). Поддерживает string-like field; allocator/copy не полностью прослежены.
- GPS дополнительные буквальные anchors FCC file+0x4c536, CYCLE +0x4c53a, SOH +0x4c540, battery_cell_2_voltage +0x4c5ba, bms_ctrl_info_data +0x4a248; chassis battery_cell_2_voltage +0x57e8d, bms_ctrl_info_data +0x47a50. Это другая область исследования, не доказательство wire association.

**Граница доказательств:** 0x0801aba4 — общий typed value dispatch candidate, не доказанный полный wire serializer. PDT53 handler-to-BatteryInfo link, источник BMS-native регистров, полный DATATRACE формат и штатный LIVE путь подробных ячеек остаются открыты. Следующий шаг: надежная статическая реконструкция инструкций/официальный экспорт BatteryInfo; trace common dispatch and BMS field sources, без передачи запросов или изменения firmware, зарядки и защит. Только Markdown/JSON, без EXE.

## HM442 original OTA — DATATRACE value serializer, stage 2 (26.11.2026)

Продолжение от 9748d06. Прочитаны оригинальные GPS/Chassis OTA 5.1.2.3048, SHA-256 совпадают с предыдущей записью. Метод: локальное отображение исходных bytes после 32-byte ATO header на 0x08010000 в синтетическом ELF для LLVM Thumb disassembly; сопоставление обеих версий. Не исправлялись прерванные инструкции, код не запускался. Адреса — mapped image, не runtime trace.

**Уточнение предыдущего этапа:** GPS 0x0801aba4 = bytes `01 70 00 20 70 47`: STRB r1,[r0]; MOVS r0,#0; BX LR. Это только установка tag типа и возврат 0, не сериализация и не транспортный dispatch.

| Участок | GPS | Chassis |
|---|---|---|
| Функция упаковки | 0x0803057c | 0x0802fbcc |
| Value loop | 0x08030606 | 0x0802fc5a |
| Type switch | 0x0803061e | 0x0802fc72 |
| Length store | 0x080306bc | 0x0802fd0e |
| ADR log / BL log | 0x080306c6 / 0x080306c8 | 0x0802fd18 / 0x0802fd1a |
| Следующий call / target | 0x080306d0 / 0x0803b018 | 0x0802fd22 / 0x08039580 |

ADR указывает на частично нарушенный литерал OEM `DATATRACE: ... send: class=%s fields=%u total_len=%u` (GPS 0x08030768, Chassis 0x0802fe0c). В обоих вариантах вычисляется разность output cursor и начала буфера, сохраняется low16 длины; затем вызов отправки. Полный протокол не восстановлен.

### Типы и структура runtime sample

В Chassis 0x0802fc76 сохранилась таблица `05 05 09 09 0d 0d 11 11 24` (GPS первые четыре байта нарушены). Индекс type-1, диапазон 0..8. Сопоставление веток:

| Type IDs | Value bytes | Chassis target | GPS target |
|---|---:|---|---|
| 1/2 | 1 | 0x0802fc80 | 0x0803062c |
| 3/4 | 2 | 0x0802fc88 | 0x08030634 |
| 5/6 | 4 | 0x0802fc90 | 0x0803063c |
| 7/8 | 8 | 0x0802fc98 | 0x08030644 |
| 9 | 4-byte length + variable bytes | 0x0802fcbe | 0x0803066a (частично нарушен) |

Ширины подтверждены STRB/STRH/STR/двумя словами и инкрементами output cursor. Знаковость и семантика типов не установлены. **DATATRACE type codes != AGLX type codes** (AGLX type 8 float32). Все 23 low-byte type codes в двух таблицах BatteryInfo совпадают: 10×1, 2×3, 7×5, 3×6, 1×9. Это проверено непосредственно по исходным descriptor bytes.

- Runtime sample stride=24 bytes (GPS 0x0803067e; Chassis 0x0802fcd0); это отдельная структура, не статический 24-byte descriptor. Первые два 32-bit слова копируются на output+0,+4, tag читается из sample+8; payload из sample+16, для type9 length из +16 и указатель +20. В output value начинается с +8. Размеры serialized sample 9/10/12/16 или 12+length. Назначение первых 8 bytes не установлено (не утверждать timestamp).
- Group stride=56 bytes (index*7*8), сериализуется 12-byte prefix (GPS 0x080305d4..0x080305fc; Chassis 0x0802fc2a..0x0802fc50), затем sample loop. Значения заголовка группы и индексация полей не расшифрованы.
- GPS 0x080305aa..0x080305be: object+8 -> length-like helper 0x08010fe0, запись u16 length, копирование строки. Chassis подтверждает length store. Это кандидат на prefix имени класса, не полный wire layout.
- BatteryType getter: 0x0802b4b4 -> 0x0802a03c; затем length helper и 0x08049090. Здесь length at object+8, tag9 at +0, вызов allocation-like с len+1, pointer at +0xc, копирование len и явный NUL. Внутренний NUL не доказывает его передачу в DATATRACE.
- Следующий обработчик GPS 0x0803b018 -> 0x0803af7c / Chassis 0x08039580 -> 0x080393f0: одинаковая последовательность записей object+0x10=1, halfword +0xc=0, при ненулевом arg1 byte +0xc=4. Транспорт и семантика flags пока не доказаны.

### BatteryCycleTimes — разные статические пути

GPS getter 0x08029fe8: literal slot 0x0802a33c RAW 0x20008df0; LDR r1,[r1,#8], CBZ к fallback 0xffff; далее прерванные инструкции и BX r1 at 0x08029ff2. Поддерживает косвенный вызов функции из таблицы; номер slot не установлен.

Chassis callback 0x0802abf4: LDR r1,[pc,#0x11c], LDR r1,[r1,#0x30], CBZ; LDR r1,[pc,#0x10], LDRH r1,[r1,#0x24] at 0x0802abfc. Literal slot 0x0802ac0c содержит RAW 0x20076148. Это иной условный путь чтения cached halfword; прерванные инструкции ограничивают выводы. Не доказано соответствие источнику 31/169, BMS-native CYCLE, Maintenance или BMS Control field1. Не переносить результаты GPS на Chassis автоматически.

**Открыто:** полного экспортированного BatteryInfo payload нет, размер 311 из лога не воспроизведён. fields=23 не приравнивать к количеству сериализованных групп. Для точного декодера нужны сборка групп, структура заголовков и оригинальный OEM payload; PDT53, источник расширенного AGLX 0x007E и LIVE маршрутизация пока не доказаны. Следующий шаг — статически проследить 0x0803af7c/0x080393f0 и источники BMS getters/0x007E writer отдельно. Только исследование, без отправки запросов, изменения прошивки, зарядных параметров, защит, сборки и публикации EXE.

## HM442 original OTA — DATATRACE internal transport, stage 3 (26.11.2026)

Продолжение от a0f66dc. SHA-256 исходных OTA повторно проверены; использовано LLVM Thumb disassembly mapped ELF и независимое чтение исходных bytes по file_offset=address−0x08010000+0x20. Не восстанавливались неизвестные инструкции.

**GPS DATATRACE message object:** at 0x080306a6 (file+0x206c6) raw `40 f2 23 10 ad f8 1c 00` = MOVW r0,#0x123; STRH r0,[sp,#0x1c]. Объект начинается с sp+0x1c (0x0803068e). Передача r0=r7, r1=1 через BL 0x0803b018 at 0x080306d0. Следовательно, 0x0123 записывается в первый halfword внутреннего объекта DATATRACE. Chassis подтверждает store halfword at 0x0802fcfc, объект sp+0x1c и аргумент 1 перед BL 0x08039580, но непосредственная загрузка константы повреждена. **Не считать 0x0123 внешней BLE-командой, wire ID или PDT-запросом.**

| Участок | GPS | Chassis |
|---|---|---|
| Wrapper | 0x0803b018 | 0x08039580 |
| Router | 0x0803af7c | 0x080393f0 |
| Selector byte object+2 | 0x0803af9a | 0x0803940e |
| Predicate call (после сравнения с 1) | 0x08036414 | 0x08034cfc |
| Alternate branch | 0x0803aae8 | 0x08038f80 |
| Receiver callback | 0x0803823c | 0x08039490 |

Обе версии: если selector=1 или predicate возвращает ненулевое значение, вызывается альтернативная функция; иначе формируется промежуточный объект. GPS BL 0x08038210 at 0x0803affc. Здесь LDRB r2,[r0,#0xa] at 0x08038214, CMP r2,#0x3d at 0x08038218. Chassis прямо показывает CMP r6,#0x3d at 0x0803946a; 0x08039474..7a raw `2f 48 50 f8 26 50 a5 b1`: загрузка literal base, LDR.W r5,[r0,r6,LSL #2], CBZ r5. Это таблица указателей объектов получателей (stride=4) с проверкой на null. Literal slot 0x08039534 RAW 0x2005c574; GPS slot 0x080382cc RAW 0x2001dcd8, но GPS часть index dereference прервана. RAM pointers не являются runtime dump.

GPS 0x08038234..3c bytes `60 68 29 46 c2 68 20 46 90 47`: LDR r0,[r4,#4]; MOV r1,r5; LDR r2,[r0,#0xc]; MOV r0,r4; BLX r2. Chassis 0x0803948a..90 bytes `c2 68 01 a9 28 46 90 47`: LDR r2,[r0,#0xc]; ADD r1,sp,#4; MOV r0,r5; BLX r2. Литералы предупреждений receiver %d / link obj / failed рядом (GPS 0x080382d0/0x080382fc, chassis 0x08039538/0x08039564). Подтверждает непрямой вызов callback получателя. Точное имя модуля, фактическое значение selector и зарегистрированный callback DATATRACE пока неизвестны.

Альтернативная ветка читает первый байт объекта, сравнивает с 0xfc и содержит indexed table с шагом 8. Само сравнение с 252 **не доказывает** связи с LubaMsg PDT type252; семантика другого поля не установлена.

### Поиск producer расширенного BMS

Проверены exact little-endian pointer patterns и кандидаты Thumb ADR/ADR.W (цель ±3 bytes) для FCC, CYCLE, SOH, battery_cell_2_voltage, фрагмента record_bms_ и других выбранных строк GPS, а также SOH и battery_cell_2_voltage Chassis. Прямых ссылок по этим шаблонам не найдено. Это ограниченный отрицательный результат, не доказательство отсутствия ссылок: возможны преобразованные слова, косвенные таблицы и вычисляемые адреса.

GPS кластер file+0x4c532..0x4c6d1 содержит FCC/CYCLE/SOH, SL6S4P/SL6S5P, частично нарушенное имя record_bms_info_data, отдельные имена ячеек, raw_level/show_level. Важное исключение: найденное буквальное RMC\0 at file+0x55ab7 — окончание NMEA `$GNRMC`, не подтверждение BMS RMC. Архивная 49-byte schema остаётся независимо подтверждённой; её firmware producer в этом этапе не локализован.

**Открыто:** регистрация receiver и конкретный SOC-получатель, полная структура сообщения, связь с PDT53, штатная подробная LIVE телеметрия. Следующий шаг — поиск регистрации receiver и сопоставление внутреннего объекта 0x0123 с читаемым SOC-side consumer; producer 0x007e и PDT53 исследовать независимо. Никаких запросов к роботу, модификаций firmware, зарядки, защит, сборок EXE.

## HM442 original OTA — AGLX 0x007E producer, stage 4 (26.11.2026)

Продолжение от 77791dc. SHA-256 исходных GPS/Chassis/BMS OTA повторно проверены. LLVM Thumb disassembly mapped images и независимое чтение raw bytes; отдельное сканирование halfword-aligned Thumb BL. Ничего не исправлялось и не исполнялось.

**Локализован формирователь 49-byte BMS record:** GPS entry 0x08022e6c, Chassis 0x0802191c. GPS 0x08022ee6 MOVS r2,#0x31, 0x08022ef6 MOV r1,r4, 0x08022f00 MOVS r0,#0x7e, POP.W {r4-r8,lr}, B.W 0x08047370 (raw `7e20bde8f04124f033ba`). Chassis 0x080219a0 MOVS r2,#0x31, 0x080219b0 MOV r1,r4, 0x080219ba MOVS r0,#0x7e, POP.W (raw `7e20bde8f04121f00a02`, tail branch interrupted). Совпадают ID, длина и набор смещений с независимо проверенной OEM 49-byte AGLX schema. Это сильное статическое подтверждение producer, не полная реконструкция control flow.

| Payload offset | Поле по архивной схеме | GPS store | Chassis store |
|---:|---|---|---|
| 0 | is_disconnect | 0x08022e78 | — |
| 1 | show_level | 0x08022e80 | 0x08021938 |
| 2 | raw_level | 0x08022e86 | 0x0802193e |
| 3 | voltage | 0x08022e9e | 0x0802194e |
| 7 | current | 0x08022ea2 | 0x08021952 |
| 11 | temperature | 0x08022ed2 | 0x08021990 |
| 13 | bq_level | 0x08022eae | 0x0802195a |
| 14 | status/protect (4 bytes) | 0x08022ede | 0x08021998 |
| 18/22/26/30/34/38 | cells 1–6 | несколько STR.W, часть прервана | несколько STR.W, часть прервана |
| 42 | SOH | 0x08022ee2 | 0x0802199c |
| 43 | FCC | 0x08022ef2 | 0x080219ac |
| 45 | CYCLE | 0x08022efc | 0x080219b6 |
| 47 | RMC | 0x08022eee | 0x080219a8 |

GPS CYCLE: 0x08022ef8 LDRH.W r0,[r12,#0x34], непосредственно затем STRH.W r0,[r4,#0x2d]. Chassis FCC: 0x080219a2 LDRH.W r1,[r12,#0x22], store 0x080219ac; RMC: 0x080219a6 LDRH r0,[r0,#0xc], непосредственно STRH.W r0,[r4,#0x2f]. Это смещения внутренних RAM объектов, **не номера BMS UART registers**. GPS literal pool source candidates: 0x08023250 -> 0x20008560, 0x08022f10 -> 0x2000d984, 0x08023d54 -> 0x20008cc8; destination literal 0x08022f0c -> 0x2000f7e4. Chassis destination 0x080219c4 -> 0x20079620. Raw pointers, не runtime dump. Названия полей происходят из OEM archive schema; отдельные прерванные инструкции не восстанавливались.

Chassis direct BL caller 0x08029730, nearby condition selects constants 100/10000 at 0x0802971a..20 before helper 0x08018608. Units and exact scheduling not established. Independent BL scan found no direct GPS caller; indirect call or transformed word possible.

### Shared writer / CRC independent corroboration

GPS writer 0x08047370: checks r1/r2 !=0, preserves r4=r2 (length), r5=r1 (pointer), r7=r0 (ID); stores halfwords r4 at stack+0xf, r7 at +5. Calls helper 0x08031c00 with length 13, initial 0, and 0x08031bd8 with payload pointer/length; indirect callback at 0x080473e8 via object+0x48. Some instructions interrupted; not a fully recovered frame builder.

Computed lookup tables compared with original GPS OTA bytes:

- CRC8/MAXIM reflected polynomial 0x8c: table 0x080593c0 (file+0x493e0), 224/256 byte entries match. 32 mismatched bytes, eight 4-byte runs at relative offsets 18,54,66,118,130,166,210,238.
- CRC16/MODBUS reflected polynomial 0xa001: table 0x08058dc0 (file+0x48de0), 224/256 u16 entries match; 64 mismatched bytes, sixteen 4-byte runs at 2,34,66,106,130,162,210,226,274,290,322,354,394,418,466,490. Lookup table does not alone establish initialization or exact wire CRC semantics.

Both tables: each aligned 32-byte block contains exactly one 4-byte mismatch run. This directly quantifies the interrupted byte pattern in these selected known tables, **not proof of a global OTA transformation rule**. No reconstruction or firmware modification. CRC evidence independently supports identification of shared AGLX writer.

Next: trace writers of GPS BMS RAM candidates and upstream BMS UART parsing, separately from PDT53 and DATATRACE. Source of 31 vs 169 cycles, native registers, PDT53 and LIVE detailed access remain unverified. Only Markdown/JSON.

## HM442 original OTA — BMS cache getters and receive path, stage 5 (26.11.2026)

Продолжение от ad57c5e. SHA-256 трёх исходных OTA повторно проверены. Exact LE32 pointer scan, PC-relative LDR xrefs, целевой LLVM Thumbv8-M Main disassembly с +fp-armv8 (важно: предыдущий режим не распознавал FPU), независимая проверка raw bytes. Нет исполнения или реконструкции прерванных слов.

### Таблица функций GPS

GPS 0x080585c4 (file+0x485e4) — таблица. Intact entries:

| Slot | Raw Thumb pointer | Назначение по машинному коду |
|---|---|---|
| 0x080585c8 | 0x08031a19 | voltage getter |
| 0x080585cc | 0x08031531 | current getter |
| 0x080585d0 | 0x08031539 | conditional cycle getter |
| 0x080585dc | 0x08022e6d | AGLX 49-byte producer |
| 0x080585f0 | 0x08031549 | unknown |
| 0x08058618 | 0x08023e15 | unknown |

0x08022aae LDR r0,[pc,#0x78] -> literal 0x08022b28 raw c4850508; 0x08022ab0 BL 0x0802a3e0. Callee checks non-null r0 and empty object+8, then STR r0,[r1,#8] at 0x0802a3e8. Это подтверждает передачу таблицы в функцию регистрации; destination literal at 0x0802a3ec raw f08dbfd0 прерван (только младшие 16 bits совпадают с 0x20008df0). Не утверждать полную привязку к wrapper BatteryCycleTimes: 0x08029fe8 использует intact 0x20008df0 / +8, но выбор slot at 0x08029fee..f0 повреждён. Наличие producer pointer объясняет отсутствие прямого BL xref, не доказывает конкретный runtime caller.

### Общие источники измерений

- Voltage getter 0x08031a18: LDR r0, literal 0x08031a20 -> 0x2000d984; VLDR s0,[r0]; BX LR. Current getter 0x08031530: literal 0x080318a4 -> same base, VLDR s0,[r0,#4]; BX LR. Producer 0x08022e88 loads same base, LDRD at 0x08022e96, output STR.W +3/+7 at 0x08022e9e/a2. Shared cache slots strongly corroborated.
- Cycle getter 0x08031538: raw `08b100207047d848808e7047`: CBZ r0,0x0803153e; MOVS r0,#0; BX LR; LDR r0, literal 0x080318a0 -> 0x20008cc8; LDRH r0,[r0,#0x34]; BX LR. Zero argument reads 0x20008cfc; nonzero returns 0. Producer at 0x08022ef8..fc LDRH r0,[r12,#0x34] / STRH r0,[r4,#0x2d], r12 loaded from same base at 0x08022e8a. Intervening disrupted words limit full execution path. No proven relation to conflicting text counter 31 or full DATATRACE callback.
- Exact LE32 occurrences: 0x20008cc8 = 5, 0x2000d984 = 9, 0x20008560 = 12, 0x20008df0 = 6. Full relevant literal list in JSON.

### Receive buffer / cache population

GPS region 0x08023688..0x08023d46 (не доказанная полная граница функции). Stack buffer r10=sp+0x10 at 0x0802368a; input RAM literal 0x08023d58 -> 0x2000dee0. At 0x08023a5a..68 MOV r0,r10; MOVS r1,#0x15; BL 0x0801b992; LDRH r1,[sp,#0x25]; CMP r1,r0; BNE.W 0x08023d40. Helper -> 0x0804ef54; intact byte XOR, shift, conditional XOR loop fragments, literal 0x0804ef94 raw 01a0ffff (low16=0xa001). CRC16-like gate, not full proven CRC variant (init and loop bound interrupted).

0x08023a7a loads 0x08023d54 -> 0x20008cc8. Intact local sequences LDRH from SP / REV / LSRS #16 / STRH to r1:

| Stack offset | Cache offset | Instruction range |
|---|---|---|
| +0x16 | +0x30 | 0x08023aa6..ae |
| +0x1c | +0x36 | 0x08023ac4..cc |
| +0x1e | +0x38 | 0x08023ace..d6 |
| +0x20 | +0x3a | 0x08023ad8..e0 |
| +0x22 | +0x3c | 0x08023ae2..ea |

Supports big-endian input halfwords converted to native cache. **CYCLE source writer not proven:** 0x08023aba..c0 reads stack+0x1a and swaps, but at 0x08023ac2 raw 70 9c is LDR r4,[sp,#0x1c0], not expected STRH to +0x34. Do not fill missing instruction from pattern or assign native BMS register numbers.

FPU: 0x08023a76..8c converts swapped halfword to float and VSTR to cache+0x28; 0x08023aa2 VSTR to +0x2c (source interrupted). Main cache base 0x2000d984 from literal 0x08023e1c; VSTR at 0x080237e4/+0 and 0x0802380a/+4; intermediate flow interrupted. Constants from intact VLDR at 0x080236a2/a6: s16=0x3c23d70a (~0.01), s18=0x3dcccccd (~0.1), used in multiply in both regions. Do not establish complete wire scaling without intact path or capture.

Cell array candidate: 0x080239ba loads 0x20008560; repeated BL 0x0801bbfa and FPU VSTR to +80/+84/+92 (0x080239e4/f8/0x08023a20). Producer computes base+0x4c at 0x08022e8e, but intervening words and converter interrupted: possible overlap, not full six-cell mapping. Nearby original string anchors bw_bms_init_task (file+0x12b6c), bw_bms_msg_sync_send (+0x130e0), bw_bms_recv_task (+0x4c514). No direct xref to exact parser region or hardware UART peripheral verified.

**Граница доказательств:** локализован участок обработки принятых данных, общие cache getters и таблица функций. Не восстановлены полный UART parser, native register map, точное заполнение CYCLE, источник FCC/RMC/SOH, PDT53 и подробный штатный LIVE путь. Не использовать внутренние адреса как команды. Следующий шаг — проследить остальные read-only getters и регистрацию, отдельно от PDT53. Только Markdown/JSON, без запросов к роботу, изменения firmware, зарядки, защит и EXE.

## HM442 original OTA — SOH getter and PDT battery formatter, stage 6 (26.11.2026)

Продолжение от d681d88. SHA-256 исходных трёх OTA совпадают с предыдущими этапами. Независимое чтение raw bytes, LLVM Thumbv8-M Main +fp-armv8, exact LE32 pointer scan к строкам. Без восстановления неизвестных bytes и исполнения firmware.

**SOH candidate getter:** slot 0x080585d4 raw pointer 0x08031755, entry 0x08031754, bytes `b2490028c97d18bf0021c8b27047`: LDR r1,[pc,#0x2c8]; CMP r0,#0; LDRB r1,[r1,#0x17]; IT NE; MOVNE r1,#0; UXTB r0,r1; BX LR. Literal 0x08031a20 = 0x2000d984. Reads u8 at 0x2000d99b for zero argument, returns 0 for nonzero. AGLX producer GPS 0x08022ed0 LDRB r1,[r0,#0x17], 0x08022ee2 STRB.W r1,[r4,#0x2a]; earlier r0 literal 0x08022e88 resolves same base. Strong shared SOH-cache evidence (field name from verified archive), but interrupted intervening instructions prevent full pointer dataflow proof. No native source/algorithm, cache writer, or equality with BMS Control health established.

**Temperature conditional fallback:** GPS 0x08022ebe LDRB r2,[r5]; 0x08022ec0 LDRH r5,[r0,#8]; CMP r2,#0; IT NE; MOVNE r5,#0x19; store at 0x08022ed2 output+0xb. Chassis 0x0802196e LDRB.W r5,[r8,#0x5e]; 0x08021976 LDRH r6,[r0,#8]; CMP r5,#0; 0x0802197e IT NE; MOVNE r6,#0x19; store at 0x08021990 output+0xb. Both choose raw 25 when tested flag nonzero. GPS first byte of 0x20008560 is also used for is_disconnect in producer; interrupted instructions limit full path proof. Raw 25 alone does not establish a healthy sensor, nor does it mean every 25 C reading is invalid.

Additional table entries:

| Slot | Entry | Verified local operation |
|---|---|---|
| 0x08058614 | 0x08031764 | Returns float32 +0.0, literal at 0x0803176c |
| 0x08058618 | 0x08023e14 | Returns 0x2000d984+0x21 = 0x2000d9a5 |
| 0x08058608 | 0x0803688c | Returns integer zero |
| 0x080585ec | 0x08036890 | Reads byte at literal 0x2000849b |
| 0x080585f0 | 0x08031548 | Reads main cache+0x18, compares strings; 0x0803159c adds +0x21; literal 0x080316ac points to SL6S4P |

First four operations verified, parameter semantics unknown. Last supports battery identification-like path, not complete function mapping.

### PDT battery formatter candidate

GPS function region begins at 0x08040c74 (PUSH.W + SUB SP). Exact pointer scan + LDR xrefs establishes:
- 0x08040ce6 -> literal 0x08040dcc -> 0x080635b7 string fragment `pdt bat_level:%d bat_voltag... bat_current:%f bat_...ge_state:%d bat_fw_identfy:%s`.
- 0x08040db2 -> literal 0x08040dd0 -> 0x0806354a similar format with `bat_0_fw_identfy`.
- Intact calls at 0x08040cbc / 0x08040d80 -> 0x0802a1fc (SOC wrapper previously observed); 0x08040cce / 0x08040d92 -> 0x08029fbc; 0x08040cda / 0x08040d9e -> 0x0802a44c; 0x08040cc2 -> 0x0802a3b0. Other call semantics not established here.
- Chassis 0x08023e12 -> literal 0x080246b8 -> 0x0805fe8f analogous battery string fragment containing bat_current and bat_charge_state.

This is direct evidence of a firmware PDT-related battery formatter (basic values), **not proof of handler type53**. Command routing, response serialization, session correlation and detailed external LIVE data remain open. No direct mapping to MamoSuite or Kit request established.

Next: trace registration/callers of 0x08040c74; separate MCU formatting from SOC-side PDT53; locate SOH cache writer and FCC/RMC sources. Only Markdown/JSON; no firmware, charging parameters, protections, requests or EXE changes.

## HM442 original OTA — MCU PDT dispatcher and selector namespaces, stage 7 (26.11.2026)

Продолжение от 63f1ba3. SHA-256 исходных GPS/Chassis/BMS OTA повторно проверены. LLVM Thumbv8-M Main +fp-armv8 disassembly mapped ELF, независимое чтение little-endian u16 из оригинальных OTA (file_offset=address−0x08010000+0x20). TBH destination=table_base+2*entry. Не восстанавливались нарушенные инструкции.

### GPS MCU

Dispatcher candidate entry 0x08025cc4. Intact 0x08025d5a..69 raw `98 f8 01 20 90 1e 7e 28 00 f2 5a 81 df e8 10 f0`: LDRB.W r2,[r8,#1]; SUBS r0,r2,#2; CMP r0,#0x7e; BHI.W 0x0802601a; TBH [pc,r0,lsl #1]. Table base 0x08025d6a, index selector−2, 127 entries.

| Internal selector | Entry address | Original bytes | TBH destination |
|---:|---|---|---|
| 46 | 0x08025dc2 | 99 00 | 0x08025e9c |
| 53 | 0x08025dd0 | 58 01 | 0x0802601a |

46 target raw `22 aa 40 46 29 46 1a f0 e7 fe 81 e1`: ADD r2,sp,#0x88; MOV r0,r8; MOV r1,r5; BL 0x08040c74 at 0x08025ea2; B 0x080261ac. Это прямой вызов ранее найденного basic Battery Formatter с SOC/voltage/current/charge_state/fw identity. В disassembly один direct BL к entry; exact LE32 pointer scan 0x08040c74/75 не дал совпадений, не доказательство отсутствия других callers.

53 target совпадает с out-of-range guard: 0x0802601a raw `8b a1 f4 f7 8d fd c4 e0`: ADR r1,#556 -> 0x08026248, BL 0x0801ab3a, B 0x080261ac. Оригинальный частично нарушенный литерал содержит `[INFO] pdt Unk...typeCommand`. 37 raw entries из 127 указывают на тот же target; не считать это полной инвентаризацией команд из-за нарушенных слов.

### Chassis MCU — независимое подтверждение

0x0802373c LDRB.W r2,[r9]; 0x08023740 SUBS r0,r2,#2; далее нарушенные инструкции, затем intact TBH [pc,r0,lsl #1] at 0x08023748. Table base 0x0802374c. Полная граница диапазона Chassis не установлена.

| Internal selector | Entry address | Original bytes | TBH destination |
|---:|---|---|---|
| 46 | 0x080237a4 | 22 03 | 0x08023d90 |
| 53 | 0x080237b2 | af 02 | 0x08023caa |

46 входит в basic battery formatter region: 0x08023e12 -> literal 0x080246b8 raw 8ffe0508 -> 0x0805fe8f (частично нарушенная строка pdt bat...el:%d ... bat_current:%f bat_charge_state:%d); BL 0x080396f4 at 0x08023e26. 53 target raw `df f8 e0 19 3b e3`: LDR.W r1,[pc,#0x9e0]; B 0x08024328. Literal 0x0802468c -> 0x08062209, raw printable fragment `wINFO] pdt Unkonw typeCommandN...`. Downstream words interrupted; не утверждать конкретный код возврата. В первых 127 raw slots (окно по GPS, не доказанная граница Chassis) 35 destinations равны 0x08023caa. В Chassis также intact substring `pdt typeCommand:%d` at 0x08024593.

### Разделение пространств команд

**Подтверждено:** внутренний MCU typeCommand 46 ведёт к basic battery formatter в обоих образах; internal typeCommand 53 ведёт к unknown-command-like ветке в обоих образах. Согласуется с известным LIVE 130/46 по номеру и именам базовых полей, но полный маршрут от MessageBus до MCU не прослежен.

**Не подтверждено:** тождество internal typeCommand53 и внешнего protobuf PDT_MOD_BATTERY=53 (LubaMsg type252, subtype19, receiver13). Предыдущие логи SOC показывают внутренние PDT53 handlers с совпадающими session IDs и задержками ~768–880 s, поэтому нельзя заключить, что робот вообще не обрабатывает PDT53. Возможный отдельный SOC handler или трансляция в другой MCU selector — гипотеза. Не менять таймауты/polling на основании статической таблицы и не отправлять неподтверждённые команды.

Следующий приоритет: исследовать SOC-side PDT обработку и официальные Kit/APK/MidWare артефакты только статически, а не повторять поиск числового 53 в этом MCU диспетчере. Отдельно продолжать provenance FCC/RMC/cell. Нового LIVE endpoint или полного PDT53 payload нет. Только Markdown/JSON; firmware, приложение, настройки зарядки, защиты, EXE не изменялись.

## HM442 — PDT53 client contract cross-check, stage 8 (27.11.2026)

**Scope: repository-source static reference only; not new firmware binary evidence.** Pinned HEAD 6bcd54d. Original archives listed in Library, but binary-analysis runtime unavailable in this stage; MidWare and MamoSuite not newly extracted or disassembled. No new firmware offsets asserted.

Cross-check `src/LubaLinkInspector/Protocol/LubaProtocol.cs` lines 225–238, 359–372, 427–440 and `ProtocolDecoder.cs` lines 92–115, 1382–1435, 1456–1579. Both CreateBmsRequest (bat_req_) and generic CreatePdtInfoProbeRequest (pdt_probe_53_) use outer type252, field19, nested PDT type53. Expected response: LubaMsg.field19 → PdtMessage.field2 → PdtInfoRsp.field1 session, field3 PdtItem → repeated field1 text dataMsg, field2 RAW dataState. Consistent with prior Kit report; does not prove OEM HM442 SOC response producer.

| Client decoder | Dedicated DecodePdtBms | Generic DecodePdtInfoProbe |
|---|---|---|
| Prefix | bat_req_ (ordinal) | pdt_probe_ (case-insensitive) |
| Field3 container | First via Find | All nonempty via Where |
| Data text | First colon per string | Regex colon/equal, multiple keys |
| dataState | Not parsed here | Parsed |
| Return | BmsSnapshot, early return | PdtInfoSnapshot, including empty |

This documents distinct client paths, not two proven HM442 LIVE routes. Existing BLE exact-session validation is referenced in tools/verify_protocol.py lines 540–544; no assertion that dedicated BMS lacks all correlation. Generic ledger retains timed-out requests for default 30 minutes and classifies late/stale/orphan/duplicate (PdtInfoCorrelationLedger.cs 75–80,128–180).

Two conditional client decoder concerns, recorded only to prevent future misinterpretation of a real OEM payload: ProtocolDecoder.cs 1525–1552 maps rawIndex>0 to index−1, so a genuinely zero-based sequence 0..5 maps to 0,0,1,2,3,4; collision and rewritten canonical keys possible. Line 1576 scales SOC in (0,1] ×100, ambiguous at 1%. These are static code findings, not reproduced HM442 live failures. They cannot explain absent RAW RX. No application changes in firmware-only scope.

Historical registry (PdtFirmwareRegistry.cs 124–149) and docs/MAMMOTION_KIT_4.7.0.9_PROFILE_MATRIX.md describe PDT53 detailed LIVE support generally. That is not equivalent to confirmation on HM442 FW 2.3.35.12 / BmsBwCd6S5P: target evidence remains no matched detailed RX; original historical claim not independently revalidated here. Internal MCU typeCommand53 unknown branch is separate namespace. Client protobuf response contract is distinct from DATATRACE 23-field and AGLX 49-byte serialization.

Next: actual SOC MidWare/official MamoSuite or Kit static inspection to localize getRealTimeBmsData and response producer when binary-analysis runtime available. No new OEM handler or LIVE endpoint established, no requests sent, no firmware, charging parameters, protections, code or EXE changes.

## HM442 stage 9A — SOC PDT handler timing reanalysis (27.11.2026)

**Scope: derived analysis of saved archive evidence, not new binary evidence. Stage 9 binary objectives remain open.** Source HEAD `1744f03c1a3883a5844eb16a89e4c0c21e8846fc`; JSON evidence `hm442_pdt_internal_queue_and_bms_control_counter_conflict_2026_11_26`. Grouped nine preserved events by date, filename and handler timestamp (seven distinct groups), then subtracted session epoch and handler times.

| File / original lines | Types | Same logged handler time | Session creation gap |
|---|---|---|---:|
| pdt_20261125_122710.txt:42313,42319 | 53 then 2 | 13:24:02.427 | 2530 ms |
| pdt_20261125_143639.txt:41358,41362 | 53 then 2 | 15:07:50.101 | 2531 ms |

The delay differences are exactly 2.530 and 2.531 s respectively (at preserved precision). PDT2: n=5, min/median/max 765.150/769.142/877.659 s. PDT53: n=4, 767.680/875.6295/880.115 s. Both types exhibit long delays; selected small sample cannot establish a PDT53-specific latency penalty.

Within pdt_20261126_102225.txt, handler timestamps 10:37:05.722 (53), 10:38:55.724 (2), 10:48:05.703 (2) differ by 110002 and 549979 ms; respective session creation gaps are 214325 and 548858 ms. The handler intervals are close to 1x and 5x 110000 ms (residual +2 and -21 ms). **Candidate only:** investigate shared scheduling, batch release, timestamp reuse/logging batching, and upstream waits. Two intervals cannot establish a 110-second period or queue cause. Matching timestamps do not prove simultaneous execution or outgoing RX. Exact enqueue/dequeue and response transport remain unknown.

All seven requested source files located in Library. Materialization reported success for current VA ZIP, MamoSuite APK and Kit(4), but local container and Python returned ClientError, so original bytes, new SHA-256, MidWare decompression and AOT disassembly were not verified in this stage. No new firmware offsets, OEM schema or LIVE endpoint asserted. Next: restore actual binary read access, inspect original logs for timing distribution and scheduler anchors; continue MidWare/AOT getRealTimeBmsData and PDT53 dataflow. No robot requests, source-code changes, firmware/charge/protection changes or EXE builds.

## HM442 original research artifacts — private GitHub archive (27.11.2026)

Release: [research-hm442-originals](https://github.com/trsque/LUBA-Service-Lab/releases/tag/research-hm442-originals), release ID 460407380, published pre-release, target codex/luba3-bms-telemetry. GitHub release API confirms three uploaded assets. SHA-256 values below are **GitHub-reported asset digests**, not locally recomputed hashes.

| Asset | Bytes | GitHub SHA-256 |
|---|---:|---|
| [Luba-VA_2_3_35_12.zip](https://github.com/trsque/LUBA-Service-Lab/releases/download/research-hm442-originals/Luba-VA_2_3_35_12.zip) | 492590067 | `76325493e5ea55788f9efeddfdec25127eac96d6fc4448de93231088371da822` |
| [MammotionKit.zip](https://github.com/trsque/LUBA-Service-Lab/releases/download/research-hm442-originals/MammotionKit.zip) | 16253303 | `301853201d9989fa1727c9bf64dce7b0652830236aa44c037909b49da57ab4ef` |
| [MamoSuite_2.13.1.0.apk](https://github.com/trsque/LUBA-Service-Lab/releases/download/research-hm442-originals/MamoSuite_2.13.1.0.apk) | 339112273 | `d8f2c794de889a2cb2a7a1498a1fa970dbab1f015eb4cd8a3add0554b54bcffc` |

**Provenance discrepancy:** the uploaded VA ZIP has the same size (492590067 bytes) as the previously studied Library archive, but the reported digest `76325493e5ea55788f9efeddfdec25127eac96d6fc4448de93231088371da822` differs from the previously recorded locally calculated SHA-256 `89ba0bd4b0a3e78b540599f31dbeef381c940de420d644d25c8be63ea2d08f5d`. Do not replace the historical hash or assume byte identity. Independently download/read and hash both copies and compare hashes of extracted MidWare, MCU and BMS entries before using the release copy as evidence for stage 9B. The same size of MammotionKit.zip and Library MammotionKit(4).zip is not proof of identity. No original bytes were read or disassembled in this archival step. No changes to application code, firmware, robot settings, safety protections or executable releases.


## HM442 stage 9B.1 — release asset and archive integrity (27.11.2026)

Binary bytes were obtained from the exact-name Library copies previously uploaded by the user, then independently compared against the SHA-256 values exposed by GitHub Release `research-hm442-originals`. Direct browser download was blocked by the cloud browser's URL-policy gate; no alternate browser path was used. The local copies match the release digests byte-for-byte, so they are valid copies of the published assets.

| Release asset | Size | GitHub SHA-256 | Local SHA-256 | Result |
|---|---:|---|---|---|
| `Luba-VA_2_3_35_12.zip` | 492,590,067 | `76325493e5ea55788f9efeddfdec25127eac96d6fc4448de93231088371da822` | same | MATCH |
| `MammotionKit.zip` | 16,253,303 | `301853201d9989fa1727c9bf64dce7b0652830236aa44c037909b49da57ab4ef` | same | MATCH |
| `MamoSuite_2.13.1.0.apk` | 339,112,273 | `d8f2c794de889a2cb2a7a1498a1fa970dbab1f015eb4cd8a3add0554b54bcffc` | same | MATCH |

All three outer ZIP/APK archives pass `unzip -t` with no CRC errors. The earlier firmware ZIP copy has SHA-256 `89ba0bd4b0a3e78b540599f31dbeef381c940de420d644d25c8be63ea2d08f5d`; the release copy has `76325493e5ea55788f9efeddfdec25127eac96d6fc4448de93231088371da822`. Both are 492,590,067 bytes. Their entry names/count (22), sizes, CRCs and SHA-256 values all match. Each entry's compressed byte stream is also identical. The changed ZIP metadata is the per-entry DOS timestamp: old entries are dated 18 Nov 2026 (10:14–10:15), release entries 27 Nov 2026 (09:35–09:36). This timestamp-only packaging change explains the outer-archive digest difference; no firmware content changed.

Key inner OTA SHA-256 values independently recomputed from the release-copy ZIP:

| Entry | Bytes | SHA-256 | Comparison with prior record |
|---|---:|---|---|
| `442_gps_chassis_h562_v5.1.2.3048(21d398ac9)_20261026123414.ota` | 363,232 | `48fd5f806b9a5bbc61ed49c66f28763664b8ff68fabf4450dc87467d6d0cb4e3` | identical |
| `442_chassis_h562_v5.1.2.3048(21d398ac9)_20261026123414.ota` | 378,368 | `5a7efe7740e7f73c42db6085cd9400710de16e25e8ce6d4216521e50bab219d4` | identical |
| `26AZ010(SL-6S5P)-02-0C-APP_CRC_V517_BmsBwCd6S5P.ota` | 54,308 | `61b74deae29f5479b574af95ee1a020d4576498348e56b361bd2d1c6dfe2a7c9` | identical |
| `APP-HM442-6.0.0.2252-e8a45c54.ota` | 302,049,432 | `bf93b8307d1e8e404cc82bfc98506f55d4ae18e2cc05d442613ae096442b5c04` | new baseline |

Evidence status: confirmed for asset identity, CRC integrity and all 22 firmware ZIP entry bytes. No firmware was executed or modified. Next: inspect ATOY MidWare container and ARM64 Flutter AOT statically.

## HM442 stage 9B.2 — MamoSuite ARM64 fixed-layout response parser (27.11.2026)

Original APK SHA-256 independently reproduced: `d8f2c794de889a2cb2a7a1498a1fa970dbab1f015eb4cd8a3add0554b54bcffc`. Extracted ARM64 libapp.so: 18,547,600 bytes, SHA-256 `c49e09baa76fe278eaa867724910301cf823aaa50eb4675b1c2a0f947ee21411`. ELF64 LE AArch64; .text VA/file offset 0x4e0000..0x11a56ff. Used readelf, llvm-objdump -D, raw instruction bytes and aligned B/BL scan. Prior Work report: Blutter built and run for Dart 3.12.2; its work9b/blutter/out directory is not available in this runtime. Names from that report remain provisional; no need to redo archive integrity stage.

Exact ASCII anchors in original ELF: getRealTimeBmsData failed: code= at file+0xada3d; PDT_MOD_BATTERY 0x632d2; PdtInfoRsp 0x5dc62; PdtItem 0x62b6c; toAppGetPdtInfoRsp 0xab4b5; bmsCtrlInfoMsg 0x77fc5. PdtInfoRspDetails exact ASCII absent (limited negative result). 0x110f100 is code, not literal string storage: ADD x16,x27,#0x1c,lsl#12 followed by LDR pool+0x1c690 and store. Exact pool resolution still required. 0x110ef34 prologue verified; no direct aligned B/BL callers found; indirect closure dispatch possible.

**New direct call chain:** 0x110f0b8 raw 5b05e997 BL 0xb50624; 0xb50668 raw dffa1694 BL 0x110f1e4. Second direct caller 0x11130b4 raw 4cf0ff97 BL 0x110f1e4. Whole .text aligned B/BL scan found these two direct edges to parser. At 0x110f0ac helper 0x103c42c checks class IDs 0x74..0x77, not evidence of request send. Unresolved indirect pool calls at offsets 0x1c648, 0x1c658, 0x1c668, 0x1c698.

**Fixed binary parser 0x110f1e4:** length >=72 and first byte ==0x13 -> skip=1; otherwise skip=0. Remaining length <71 returns null-like value. At 0x110f284..0x110f2a4 uses slice bounds skip and skip+71. Original CMP bytes at 0x110f210/230/250: 7f2001f1 / 3f4c00f1 / 3f1c01f1. Not a proven packet ID or external command. Reads fixed fields relative to 71-byte slice:

| Offset(s), decimal | Native load | Instruction VA |
|---|---|---|
| 0,4,8 | float32 -> double | 0x110f3ec/420/448 |
| 12,14,16 | u16 | 0x110f470/494/4b8 |
| 18,22 | u32 | 0x110f4dc/500 |
| 26+2*i | u16 loop (allocation argument 6; bound from object) | 0x110f384 raw 2b686078 |
| 38 | u16 | 0x110f524 |
| 40,44 | float32 -> double | 0x110f548/59c |
| 48,50,52,54,56,58,60 | u16 | 0x110f65c/684/6ac/6d4/6fc/724/74c |
| 62..66 | u8 | 0x110f774/79c/7c4/7ec/814 |
| 67,69 | u16 | 0x110f83c/864 |

Result object allocated at 0x110f870, normal return at 0x110f8f4: 10 stores at tagged-object offsets +7,+f,+17,+1f,+27,+2f,+37,+3f,+47,+4f, corresponding to input offsets 0,4,8,14,54,56,58,60,67,69 via local stack slots. The 26+2*i array is not stored in this visible result. Do not equate all reads with exported telemetry; no names or units assigned. Adjacent parser 0x110fa3c (direct caller 0xb50ff4) independently checks length >=198 and first byte 0x12 to skip one; minimum remaining 197, slices 197 bytes. No semantic mapping yet.

**Conclusion:** a fixed-layout response/data parsing path is demonstrated in original MamoSuite; not proof of PDT53 protobuf decoder or a new LIVE route. No evidence that this 71-byte block is HM442-specific, AGLX 49-byte or DATATRACE payload. Need Blutter object pool/asm mapping to recover actual caller and response types, trace request construction and transport separately; investigate 197-byte parser and SOC MidWare independently. No robot commands, no source changes, no firmware/protection changes.

## HM442 stage 9B.3 — MamoSuite 197-byte parser and common construction path (27.11.2026)

Rechecked original extracted ARM64 libapp.so SHA-256 `c49e09baa76fe278eaa867724910301cf823aaa50eb4675b1c2a0f947ee21411`; LLVM -D, readelf and raw B/BL scan of .text. Prior Blutter output still not mounted. Stage 9B.2 source HEAD `2ae3a7a4e72d8d6e301188eb4c1687e02122b2f4`.

Parser 0x110fa3c: direct call 0xb50ff4 raw 92fa1694 from parent function 0xb50e74 (only direct B/BL match in .text). Guard length>=198 and first byte==0x12 selects skip=1, otherwise zero; reject remaining <197. Slice 197 bytes. No external command identity inferred.

**String-like fields:** all six direct calls to helper 0x1110184 are (offset,length) (157,31) at 0x110fbdc, (0,32) at 0x110fc68, (32,16) at 0x110fc84, (60,16) at 0x110fd18, (78,16) at 0x110fd5c, (94,32) at 0x110fd78. Helper scans bounded bytes until NUL (0x1110214 raw 005e4039 LDRB; 0x1110218 raw 800000b4 CBZ), then slicing/conversion via 0x5a4dac, 0x500c6c, 0x4fc2a4. Exact encoding unresolved. Byte156 (LDRB 0x110fbb4 raw 49686138) conditionally limits converted field157 length if >0 and <= current converted length; prefix path calls 0x4fa504 and 0x4fc2a4.

| Offset (decimal) | Type | Native load VA |
|---|---|---|
| 48 | u16 | 0x110fcac |
| 50 | u16 | 0x110fcc0 |
| 52 | u32 | 0x110fcd4 |
| 56 | u16 | 0x110fce8 |
| 58 | i16 | 0x110fcfc |
| 76 | u16 | 0x110fd40 |
| 126+2*i | u16 | 0x110fe2c |
| 138 | f32 | 0x110fe64 |
| 142 | f32 | 0x110fea8 |
| 146 | u32 | 0x110ff54 |
| 150 | u32 | 0x110ff68 |
| 154 | u16 | 0x110ff7c |
| 156 | u8 | 0x110fbb4 |
| 188 | u16 | 0x110ffa4 |
| 190 | u16 | 0x110ffcc |
| 192 | u8 | 0x110fff4 |
| 193 | u8 | 0x111001c |
| 194 | u8 | 0x1110044 |
| 195 | u8 | 0x111006c |
| 196 | u8 | 0x1110094 |

Signed load at 0x110fcfc raw 4a68a178 = LDRSH. At 0x110fd9c x2=6 before allocation call 0x4f9704; loop 0x110fde8 uses allocated object length and reads 126+2*i at 0x110fe2c raw 28686078, LDRH. Six-element candidate, not confirmed cell voltages. Float32 loads at 138/142 convert to doubles. No physical units assigned.

**Visible result:** allocation 0x11100a0 -> 0x1110178, only two normal-return stores at 0x11100ac (raw 027000b8, tagged object+7 from stack -0x148, field 0..31) and 0x11100b8 (raw 02b000b8, tagged object+0xb from stack -0x130, field157..187 with conditional length processing). Numeric loads not directly stored in returned object. Parent 0xb50e74: 0xb51044..58 checks first child+7 nonzero, 0xb5105c..70 checks second, otherwise pool+0xc9a8 at 0xb51074..78. Chosen value stored at 0xb51084, later call 0x532420 at 0xb510c0. This supports a string-selection path; identification/serial/firmware interpretation remains hypothesis.

**New common construction path:** wrapper 0xb5035c MOV x2,#0x13 -> BL 0xb50384 at 0xb50368 (07000094); wrapper 0xb50e50 MOV x2,#0x12 (420280d2) -> same BL at 0xb50e58 (4bfdff97). Third direct call 0xb71258 not semantically investigated. Common function preserves x2 at fp-0x18, masks low8 at 0xb50448 (221c0012), shifts left one and stores tagged value into allocated array-like object at 0xb5046c (40f000b8). Conversion helpers 0x84a594 and 0x50c430; result passed to 0xea3f00 at 0xb504c4. Default 5000 at 0xb503e4 (017182d2); cannot yet assert milliseconds or timeout. Later 0x858508 at 0xb5053c, nonnull path calls 0x8d66b0 and 0x10792d8. Their transport/serialization roles remain unknown. Parallel response-like callback paths use unresolved pool slots 0x1c648/658/668 (71 bytes) and 0x1c6f0/700/710 (197 bytes), with similar class-ID tests. The matching 18/19 constants are strong local family evidence, not proof of direct wrapper-to-callback binding or PDT53 mapping. No command construction for execution and no robot interaction.

Next: resolve pool/closure names using Blutter output, trace common builder's object type and official transport separately, and seek actual PDT53/PdtInfoRsp path rather than assuming these fixed blocks are that protocol. No new LIVE route or HM442 SOC handler established. No source/firmware/charge/protection changes.

## HM442 stage 9B.4 — MamoSuite local map builder, lookup and callback serialization candidate (27.11.2026)

APK and ARM64 libapp.so SHA-256 independently rechecked: `d8f2c794de889a2cb2a7a1498a1fa970dbab1f015eb4cd8a3add0554b54bcffc` and `c49e09baa76fe278eaa867724910301cf823aaa50eb4675b1c2a0f947ee21411`. LLVM disassembly, readelf, independent raw instruction reads, aligned B/BL immediate scan over .text 0x4e0000..0x11a56ff. Prior Work Blutter pool output not present locally. Source HEAD `10bf3385d7b9daf91a35060fa80f9e5577170325`.

**Correction/refinement of stage 9B.3:** 0xea3f00 is a map-like key/value setter, not direct serialization or transmission. At 0xea3fbc a key-class dispatch returns a hash-like value; 0xea3ff0 raw a600018a masks by array length minus one, 0xea4034 compares stored hash, 0xea4068 calls class-dependent equality-like dispatch. Collision traversal reads entry+0x17. Matched entry value written at 0xea4080 (raw 20b000b8); empty bucket path calls 0x51f5f8. This is strong direct structural evidence of map semantics; class name still unresolved. The builder 0xb50384 allocates and initializes map-like object at 0xb50414..3c and performs five setter calls:

| Call VA | Pool key offset | Value in x3 | Smi interpretation |
|---|---|---|---|
| 0xb504c4 | 0x1160 | converted argument from 0x50c430 | unknown |
| 0xb504d4 | 0x1788 | 268 | 134 |
| 0xb504e8 | 0x190a0 | 2 | 1 |
| 0xb504fc | 0x19088 | 14 | 7 |
| 0xb50510 | 0x190c8 | 8 | 4 |

Shift-by-one integer tagging is visible elsewhere in this path. These are local map writes, not a wire message, not known protobuf fields and not established distinct keys until pool resolved. 0x858508 calls 0x102f0c4, a masked hash lookup with key equality dispatch and adjacent value-slot read (0x102f24c..250); checks missing-value sentinel and class ID 0x860. Do not label it as device sender.

**Third wrapper:** 0xb71228 -> BL 0xb50384 at 0xb71258 (raw 4b7cff97), constant x2=14 at 0xb7124c (c20180d2). Optional argument at 0xb71244 raw 10e180d2 is tagged 1800 (Smi candidate 900, not 1800 ms). Same descriptor pool+0x1ad30 as 0xb50368. Parent 0x111350c calls wrapper at 0x1113658 (raw f476e997), then callback-related helpers and 0x103eb80 at 0x1113684. Selector interpretation/operation and units not established.

**Parameter flow:** 0xb503e4 default unboxed integer 5000 (017182d2), re-tagged at 0xb50554, supplied on stack at 0xb5058c to call 0x8d66b0 at 0xb505a4. 0x8d66b0 optional argument selection has independent default 10000 (0x8d670c), stores selected unboxed integer to object+0x1f at 0x8d681c. Nested 0x8582bc has tagged default 20000, unboxes at 0x85846c..78; map x3 from builder is carried via x5 and stored at object+0x17 (0x858424). Exact named-argument identity and effective value require pool descriptor; timeout-like interpretation is provisional, units unknown. No causal inference about SOC delay.

**Client serialization candidate:** 0x10792d8 captures lookup result and initialized object into context at 0x1079310/318 and calls 0x1079378. Inside, 0x10793f8 reads previous state at object+7, 0x1079474 stores new state there; if old state non-null calls 0x103eb80 at 0x10794a0 (frame capture/suspend-like helper). Callback loaded from object+0x1f and invoked via BLR x2 at 0x10794b8 (40003fd6). Subsequent result class checks and conditional cleanup compare stored state token with current state before clearing (0x10795f8/0x1079678/0x1079714, all 167000b8). Strong lock/serialized async execution candidate, including exceptional cleanup; not a proven named Dart class, FIFO queue or HM442 SOC scheduler. Callback identity and underlying transport remain unresolved.

Direct aligned B/BL target counts: 0xb50384=3, 0xea3f00=316, 0x858508=110, 0x102f0c4=1269, 0x8d66b0=19, 0x8582bc=70, 0x10792d8=87, 0xb71228=1. These count direct immediate matches only, not runtime calls, and demonstrate substantial reuse of generic helpers. No actual PDT53 mapping or new LIVE endpoint established. Next: resolve pool keys and closure code entry using saved Blutter pp/asm/objs outputs; separate OEM client serialization from SOC scheduling and pursue actual PdtInfoRsp path. No robot commands, no executable code, firmware, charging or protection changes.

## HM442 stage 9B.5 — AOT pool references and first-block Zstd failure (27.11.2026)

Source HEAD `36b6c48b36d0c695c05470a64bb6533750a6ba16`. Original ARM64 libapp.so SHA-256 rechecked: `c49e09baa76fe278eaa867724910301cf823aaa50eb4675b1c2a0f947ee21411`. ELF dynamic symbols identify VM snapshot data 0x340, isolate snapshot data 0x45c0, VM instructions 0x4e0000, isolate instructions 0x4f6a80. Blutter pp.txt/objs.txt not found in current runtime. Aligned AArch64 scan of .text 0x4e0000..0x11a56ff matches direct LDR from x27, ADD x27+page then immediate LDR, or ADD page+low offset then LDP. This is bounded pattern matching, not exhaustive indirect reference analysis.

| Pool offset | Pattern matches |
|---|---:|
| 0x1160 | 129 |
| 0x1788 | 129 |
| 0x19088 | 19 |
| 0x190a0 | 19 |
| 0x190c8 | 21 |
| 0x1ad30 | 3 |
| 0x1c648 | 1 |
| 0x1c658 | 1 |
| 0x1c668 | 1 |
| 0x1c688 | 3 |
| 0x1c690 | 1 |
| 0x1c698 | 1 |
| 0x1c6f0 | 1 |
| 0x1c700 | 1 |
| 0x1c710 | 1 |

LLVM spot checks: 0xb70f24..0xb70f8c and 0x11152ec..0x1115358 both write through 0xea3f00 using the same five pool key slots as builder 0xb50384, with differing values. Descriptor-like slot 0x1ad30 occurs at 0xb50364, 0xb71254 and 0x10f799c (third BL target 0xa93fbc at 0x10f79a0). Common slot 0x1c688 at 0xb506cc, 0xb51110, 0x110f0f8 is stored as first array-like element in logging/error-like paths, with distinct second pool objects 0x1c6a8, 0x1c740, 0x1c690. These support reused client structures, not decoded key names or direct PDT53 association. Serialized isolate snapshot has not been deserialized here.

### New direct SOC OTA evidence

Original `APP-HM442-6.0.0.2252-e8a45c54.ota`, 302049432 bytes, SHA-256 `bf93b8307d1e8e404cc82bfc98506f55d4ae18e2cc05d442613ae096442b5c04` independently reproduced from ZIP. Header bytes 0..31: `41544f59f92600124c4232504c58354d6964576172650000000000001f81cef3`. Modem comparison `19005.1000.00.02.79.10_80514.ota`, 87875269 bytes, SHA-256 `4962645314aa53fdfe524c5f2aaac01649e2f297d2c03342c7254f21966f0438`. Both Zstd magic at file+32. libzstd 1.5.7 ZSTD_getFrameHeader returns 0 (success) for both; ZSTD_decompressStream on first 2 MiB of OTA minus wrapper, 1 MiB output buffer, returns Data corruption detected with input and output positions 0 in both cases.

| Field | MidWare | Modem |
|---|---|---|
| Raw frame header incl. magic | 28b52ffd0068 | 28b52ffd845800e96f2d |
| Frame header length | 6 | 10 |
| Window bytes | 8388608 | 2097152 |
| Content size | unknown | 762308864 |
| Dictionary ID | 0 | 0 |
| Checksum flag | 0 | 1 |
| First block file offset | 38 (0x26) | 42 (0x2a) |
| First block header | 5c0c81 | 5c0700 |
| Block type | 2 (compressed) | 2 (compressed) |
| Last-block flag | 0 | 0 |
| Declared size (LE24 >> 3) | 1057163 | 235 |
| Maximum block size from library | 131072 | 131072 |

**MidWare specific finding:** raw header word 0x810c5c declares compressed block length 1057163, exceeding maximum by 926091 bytes (8.0655x limit). This is sufficient structural reason why standard Zstd cannot process the stored stream at +32. For modem, first declared block length is valid, yet decoding also fails. Exact reason for modem corruption and intended MidWare bytes remain unknown. This is not proof of encryption, a universal 4-of-32 transformation, or a repair method. No modified OTA generated, no SOC executable recovered. No new LIVE route. No robot commands or Service Lab source/firmware/protection changes.

## HM442 stage 9B.6 — cross-version MidWare/BSP and manifest comparison (27.11.2026)

Source HEAD `73d903794a0ede5c48efa6d0a9486a6b0bb42774`. Previous Library archive VA 2.3.31.69 (492440879 bytes, SHA-256 `b4ab0b593c27a38f8ac47fcbc8f6d67db249b4a41f0b3d73aff91881c0b3ac32`) compared directly with release copy VA 2.3.35.12 (492590067 bytes, SHA-256 `76325493e5ea55788f9efeddfdec25127eac96d6fc4448de93231088371da822`). Python zipfile streamed referenced entries to EOF with CRC validation and SHA-256; both original manifests have 23 unique identify records referencing 21 distinct OTA files plus manifest (22 ZIP entries).

16/23 manifest records have identical file SHA-256; 7/23 differ: 1-HM442MCUGPSH5, 1-LB2PLMCuH5, 11-LB2PLX5Bsp, 12-LB2PLX5MidWare, 203-LB2PLFCutterG4, 3-LB2PLWheelG4, 4-LB2PLWheelG4. Two wheel IDs share one OTA. All three BMS files (6S5P 5.17, 6S4P 4.17, 6S4P 9600 6.3) and modem 80514 unchanged byte-for-byte; exact hashes in JSON. This does not imply identical runtime state. X5 BSP, MidWare, MCU Chassis and GPS Chassis changed. Manifest MidWare component revisions: algorithm unchanged 1afdf148a; nav fa355815f -> 38320ac99; mower_perception_v2 65cb481c -> e6b31adb; mower_lidar_mapping 0488f762 -> 8cdb185e; luba-v-midware d6486b72a -> 97605fae9. Manifest labels only, not source-level causation.

| MidWare | Bytes | SHA-256 | First block raw | Declared length |
|---|---:|---|---|---:|
| 6.0.0.1735 | 301913535 | `deefc40db707b2c84640a3c5d79b70a89cae06ebeefac5e268032508a120f669` | 3c9737 | 455399 |
| 6.0.0.2252 | 302049432 | `bf93b8307d1e8e404cc82bfc98506f55d4ae18e2cc05d442613ae096442b5c04` | 5c0c81 | 1057163 |

Both frame headers at file+32 are 28b52ffd0068, window 8388608, unknown content size, no dictionary or checksum, header length6. First block at +38, type2, last=0. libzstd 1.5.7 getFrameHeader succeeds, decompressStream on original 2 MiB prefix with 1 MiB output buffer returns Data corruption detected, input/output positions zero. Both declared sizes exceed max131072; structural failure predates 6.0.0.2252. Modem is byte-identical across versions; first block size235 valid but stream fails. No transformation inferred.

Survey: each ZIP has 20 entries starting ATO. Raw LE32 at offset4 equals neither full entry length nor entry length-32 in any of 40 observations; full size minus raw LE32 ranges -39762..46537 (old) and -39762..49567 (new); all absolute differences <=65535. Not proof of a length field, transformation or repair rule.

### Additional X5 BSP original container evidence

Both BSP versions start CVQH and have Zstd magic at file+128. Frame header 28b52ffd8468f3624638, content size 944136947, window8388608, checksum flag1, dictionary0. First block offset138 (0x8a), compressed type2 and last=0.

| BSP | Bytes | SHA-256 | First block | Declared size | Raw LE64 at +120 | Actual size minus128 |
|---|---:|---|---|---:|---:|---:|
| 1.0.0.439 | 90669059 | `f614f842be10ef22bd803b821ba4d88842c5b666effa0ccb2bb72d047a27e614` | 7c1800 | 783 | 90668931 | 90668931 |
| 1.0.0.442 | 90670309 | `2719f762464a45322cdf392b83f79d7787f9a03b8e98cc8123146b32429e5e51` | 4c1e00 | 969 | 90687319 | 90670181 |

Both first block lengths valid, but libzstd stream test returns Data corruption detected with input/output positions 0. Old BSP raw LE64 at120 equals remaining size; new differs by17138, so semantics not established. Separate CVQH vs ATO wrapper formats. No recovered SOC/BSP executable, no proof of encryption or universal 4-of-32 transformation, no byte repair attempted. Continue OEM app object-pool resolution and static PDT handler research; no robot requests, Service Lab source, firmware, charging or protection changes.

## HM442 stage 9B.7 — original MammotionKit 4.11.2.0 PDT53 descriptors and client bytecode (27.11.2026)

Source HEAD `c209525df6551f8ab529bedc4400b557198d3be8`. Direct static inspection of original Library `MammotionKit(3).zip` (147694846 bytes, SHA-256 `cfd588626498649deeb742b76e8e607f972b7ac11d4fff4074c1f6001cfcb158`). Unlike working-data MammotionKit.zip, this is a Windows distribution with MammotionKit.exe (29920797 bytes, SHA-256 `cab71c8a41cbd0833a7a5df66d4b1424242fb8ac107b5057ca1704f6cbbea5cd`). PyInstaller cookie file+29920709, 88 bytes, package starts311808, Python310, PYZ 29584094 bytes SHA-256 `900cb2b3721a5f605c1f8bc0d74a0298fc2a6ce75aaac81f5adf24ecfb3e5afb`, 3552 entries. Inert CArchive/PYZ metadata parsing, zlib and custom CPython3.10 marshal reader (all selected module buffers consumed), original two-byte wordcode inspection. No OEM modules imported/executed. Version from src.version and src.build_version: 4.11.2.0, build 4.11.2.0.565(06a0e60)[dev-startmode], release profile, mammotion library1.8.0. This is not the historical Kit4.7.0.9 report and not original source text; code objects/descriptor bytes are direct evidence.

**Original protobuf descriptors:** msgbus.pb.pdt_pb2 decompressed marshal SHA-256 `c8112ee39994dd6388cdfe4a7ccb98fd54d68fb00ecd302d7b9ab07195cb7280`, offset567 size2262, FileDescriptorProto pdt.proto SHA-256 `dfdbb6993d797c163a07f294f06d2f66a2d4f9d2b7f07f7f761c87faffa7c6e6`. Luba_msg_pb2 marshal SHA-256 `bb2e40d246275190204e745a1df892a6ae60def8b28c396373d1e5f25211fced`, offset633 size1521, Luba_msg.proto SHA-256 `aeeb24fda366b89f683944a4fee6eee7d12ebc99561ee564299e95fdcf578405`. Both proto3. PDT_MOD_BATTERY=53; MSG_CMD_TYPE_PDT_PB=252; LubaMsg.pdt=19 in LubaSubMsg oneof. PdtInfoReq: sesstion_id(1 string; original spelling), pdt_type(2 enum). PdtInfoRsp: sesstion_id(1 string), modules(2 ModulesName), pdt_data(3 PdtItem), fw_version(4 DeviceFwInfo). **PdtInfoRspDetails is a oneof name, not a separate message class**; members modules/pdt_data/fw_version. PdtItem data_msg=1 repeated string, data_state=2 int32. PdtMessage SubPdtType includes request field1 and response field2. This independently confirms schema for this OEM Kit version and clarifies singular pdt_data.

**Actual OEM client paths:** mammotion.prod_as.AbstractBleProtoFun.get_bms_info co_firstlineno2428, code SHA-256 `fe26e884dddb979f73e48ddace66419229a939ad8bc9de177b88d6886ed25016`; nested data_handle line2460 SHA-256 `1a2dfbe460f3b7b05b5ff05824a9b9d19c4d7eb73209440c26f574962cebee7f`. Request object construction followed by run_opt_msg at wordcode offsets180..198. Callback requires LubaMsg, pdt and to_app_get_pdt_info_rsp presence, exact sesstion_id match at 70..110, WhichOneof("PdtInfoRspDetails") at112..120 and equality to pdt_data at138..144, queues response at164..172. mammotion.subdev.SubModulePdt.get_bms_info line2677 SHA-256 `c9c89ad8a9d025ed7ce3637be96e5b55e9fc3f385a19b927e73cdeb7f65dbfcd`; data_handle line2699 SHA-256 `fd0532c2f3c464a6b3e744e3a98688724da0ba336e67c6e5ef8dd51efab65711`. Message wrapper/protobuf checks, exact session at102..150, same oneof filter at152..190, enqueue216..224. MessageBus path registers handler at222..234, writes at236..246, waits queue.get(timeout) at248..256, unregisters at264..274 and exception/finally paths410..420/450..460. Neither callback directly requires nonempty data_msg or interprets data_state at this point. Static request/response implementation confirmed, not proof either path yields target HM442 live response.

**Battery worker (src.mower.battery_mod.workers):** marshal SHA-256 `f72a96de155bc8dd25b80a40ece421749177e18268699350a4937668750bf2c8`. BmsCtrlTask.do_run line662 calls device.get_bms_info, _normalize_bms_data line635 maps pdt_data/pdtData dict.data_msg; _map_bms_items line628 selects LUBA/YUKA schema. _parse_bms_items line463 splits each string on first colon; duplicate keys overwritten. _parse_bms_value line405 strips value and converts numeric to float/int, otherwise text. _normalize_capacity line416 numeric >100 divides by1000 and rounds to3 decimals; not proven units.

**Important decoder semantics:** _map_luba_bms_items line481 wordcode184..272 parses cellvoltage_ suffix and adds one; 276..348 likewise celltemperature_. This is independent evidence of zero-based OEM client indexing convention (does not prove every firmware emits it). It is not the Service Lab subtract-one rule recorded in stage8. level copied unchanged to bms_level/bat_level/bms_ocv_est_soc. design_cap mapped to design_capacity, cycle_times to cycle_count. At354..366 assigns fcc from design_capacity before merging model-specific fields. Do not equate this client alias with measured full-charge capacity or BMS-native FCC. Model expects BQ/MOS/cell temperatures, protection/status and related fields, but target implementation/source/units remain unconfirmed. Bytecode hashes and exact method anchors in JSON.

Working-data `MammotionKit.zip` SHA-256 `301853201d9989fa1727c9bf64dce7b0652830236aa44c037909b49da57ab4ef`, all ZIP CRCs pass,142 files,22 logs,199561 lines. Explicit text-pattern scan found no 252 command markers, PdtInfoRsp/PdtInfoReq/PdtItem/PDT_MOD_BATTERY, get_bms_info, BmsCtrl or cellvoltage_/celltemperature_/bq_temperature/mos_temperature; 6684 battery field-timing log lines. Negative text scan is not full wire decode. 34 battery_info JSON files contain 26434 numeric pairs, second column1..100, first column successive step2 in26388 cases,4 in11,0 in1; SOC/time-like, not extended telemetry. Both HM442 self-check profiles 2026.07.27 contain31 ordered identical case IDs,28 identical get definitions, no explicit PDT53 case. No PII or raw logs copied.

MamoSuite libapp.so exact contiguous PdtInfoRspDetails ASCII search was negative in earlier stage: not evidence against OEM Kit oneof. No linkage between Kit PDT53 and Flutter 71/197-byte parsers or SOC MidWare proven. Next: Kit device/backend selection and timeout semantics, saved Blutter output, and SOC-side source. No commands to robot, code changes, firmware/charge/protection changes or EXE builds.

## HM442 stage 9B.8 — OEM Kit model routing, timeout and callback lifetime (27.11.2026)

Source HEAD `ce8a6a76d11b424512ec0aca75d655e39139052a`. Reopened original MammotionKit(3).zip and read EXE entry; SHA-256 of archive, EXE and saved PYZ matches 9B.7 (`cfd588626498649deeb742b76e8e607f972b7ac11d4fff4074c1f6001cfcb158`, `cab71c8a41cbd0833a7a5df66d4b1424242fb8ac107b5057ca1704f6cbbea5cd`, `900cb2b3721a5f605c1f8bc0d74a0298fc2a6ce75aaac81f5adf24ecfb3e5afb`). Static inert CPython3.10 marshal parsing and wordcode inspection, including enclosing-class default argument tuples. All method and module hashes in JSON; no OEM imports or execution.

**Actual HM442 model path:** BmsCtrlTask.do_run line662 -> DeviceManager current Session.device -> product class. Session._DevConnectionPromise.__setup_production line327 uses DeviceProxy.get_product_type/get_product_type_by_single and ProductionClass.get at 260..268. mammotion.prod module wordcode12340..12358 defines HM442 deriving AbstractNetProduction; 12612..12618 maps ProductType.HM442 to HM442. HM442.__init__ line5672 registers BMS_DEVICE, SOC_MODULE_PDT, MSG_DEV_BMS_BAK among 17 modules. AbstractNetProduction.get_bms_info line4118 calls sub_device(Device.SOC_MODULE_PDT).get_bms_info() at 0..14; its declared timeout=3 (class body1274..1288) is NOT forwarded to submodule. No direct call to main/backup BMS in this method. The submodule is the previously identified OEM PDT53 client, not the SOC producer.

Transport selection separate from model class: Session.__create_msgbus line533 chooses SerialMessageBus for SERIAL, UdpBridgeBus for NET, BlufiProtoBus for BLE+DevType.ASTOOL and BlufiMixBus otherwise for BLE. AbstractBleProduction.x3_x5_set line4410 includes HM442 among X5BleProtoFun choices at72..110. X5BleProtoFun derives AbstractBleProtoFun, no get_bms_info override. Astool.get_bms_info line5238 delegates to proto_fnc with timeout. Do not equate every HM442 BLE session with the separate ProtoFun path; normal model mapping selects AbstractNetProduction independent of bus name.

| Wait path | Default timeout (seconds) | Attempts | Nominal queue wait |
|---|---:|---:|---:|
| AbstractBleProtoFun.get_bms_info -> run_opt_msg | 3 | 4 | 12 s |
| HM442 -> AbstractNetProduction.get_bms_info -> SubModulePdt.get_bms_info | 3 | 1 | 3 s |

run_opt_msg line182 code SHA-256 `9fe826f62027032efd364cdf1c207d570315fa702260add7251e98e86061e11a`: class default tuple (3,3) at48..66; get_bms_info timeout=3 from954..968 and call180..198 passes timeout only. Rule at18..36 timeout<=5 -> retry_total+1 else1. Registers handler once, same ping_msg and queue reused at50..72, retries on queue.Empty at120..184. Unregister on success/exhaustion/exception. SubModulePdt class body314..328 default (3,), method2677 single register222..234, write236..246, queue.get(timeout)248..256, unregister264..274 and finally paths410..420/450..460. Nominal waits exclude transport overhead, scheduling and outer calls; not runtime stopwatch results. No retry loop found within SubModulePdt.get_bms_info itself.

**Callback lifetime:** msgbus.AbstractMsgBus.register_handler line1222 stores _DataHandler by name. _DataHandler.__init__ line1101 creates separate ThreadPoolExecutor(max_workers=1) for each registered handler. callback line1114 submits work when executor present. unregister_handler line1225 invokes cancel then DELETE_SUBSCR at38. cancel line1121 calls shutdown(wait=False,cancel_futures=True), clears executor. Pending callbacks can be cancelled; already-running callbacks may finish. Normal dispatch after deletion cannot deliver new late response to that named handler; race/other global logging not excluded. No persistent late-response ledger in these inspected methods. This per-handler executor is not evidence of a shared global or SOC queue.

**Diagnostic interpretation:** archived SOC delays of ~768–880 s vastly exceed nominal client waits. A client timeout can precede SOC handler activity for the same session, but this does not establish a transmitted response, cause of queue delay or a remedy. Client behavior is confirmed for OEM Kit4.11.2.0 only, not Flutter or target SOC. No changes to application code, firmware, charging parameters or protections, no device requests. Next: offline analysis of original full PDT logs and correlation against saved client trace, distinguish handler entry from actual response transmission; continue static SOC-side investigation.

## HM442 stage 9B.9 — full original PDT archive retry-cycle correlation (27.11.2026)

Source HEAD `76b6216d80c30d30e9db21b9c43c9fa672a7a319`. Reopened original `Luba-VAMNCL6A_20261126_151718(1).zip`, 453204126 bytes, SHA-256 `a76adaa72171e1ce1c0f82bf8fed4f3fc770d7247fc66ee5ee7fc46590f042d9`. Read all 14 /pdt/pdt_*.txt members with ZIP CRC checked by zipfile, UTF-8 replacement and splitlines. 347899 lines. Exact marker counts independently reproduce prior stage: queue-full 75269, EMBED_SERVICE fail(-35) 17864, retry 16252, Thread pool forwarding 1652, terminal fail/no response 1612, type252 forwarding to device13 373. Nine req/resp ID matches (PDT2=5, PDT53=4). No actual outgoing session-matched wire response identified. Counts are lines, not unique requests/loss rate.

**110-second cadence now directly supported by original full PDT corpus.** Group consecutive Thread pool forwarding lines in file order; start new group if adjacent timestamp difference >1000 ms. 413 groups, every group exactly four messages (all type10, not type252). Group width median150 ms, range0..800 ms. 399 intra-file group-start intervals: median110002 ms, min110001, max601662; 397/399 within 110000±50 ms. Outliers pdt_20261125_111541.txt lines3601/7115 gap110052 ms, pdt_20261125_151232.txt lines15315/16363 gap601662 ms. No intervals across rotated files. Four-message grouping is not proof of four threads or queue capacity.

Retry test: for every forward in each nonfinal cluster, compare expected timestamps t+10000*k ms (k=1..10) to nearest original retry line with remain retry(11-k). 15960 comparisons, residual min/median/max -35/+1/+52 ms, 15958 within ±50 ms, all within ±1000 ms. Nearest matches can reuse a log line; not individual thread identification. Pattern consistent with retry-bound workload at ~110 s cadence. Type10 subtype27 dominates (989/1652); other subtype counts in JSON. No assumption that type10 tasks are PDT53.

| PDT log | type | type line / ID line | delay ms | nearest forward line / delta ms | preceding fail line / elapsed ms | queue-full lines between session and handler |
|---|---:|---|---:|---|---|---:|
| pdt_20261125_122710.txt | 2 | 41187/41192 | 877659 | 41194/0 | 41184/0 | 5012 |
| pdt_20261125_122710.txt | 53 | 42313/42317 | 767680 | 42316/0 | 42309/0 | 623 |
| pdt_20261125_122710.txt | 2 | 42319/42324 | 765150 | 42316/0 | 42309/0 | 623 |
| pdt_20261125_143639.txt | 53 | 41358/41360 | 880115 | 41369/1 | 41355/0 | 3669 |
| pdt_20261125_143639.txt | 2 | 41362/41367 | 877584 | 41369/1 | 41355/0 | 3669 |
| pdt_20261126_102225.txt | 53 | 16080/16082 | 872344 | 16084/0 | 16077/1 | 4383 |
| pdt_20261126_102225.txt | 2 | 16643/16648 | 768021 | 16650/0 | 16640/0 | 3129 |
| pdt_20261126_102225.txt | 2 | 18269/18274 | 769142 | 18276/0 | 18266/0 | 702 |
| pdt_20261126_131351.txt | 53 | 22414/22416 | 878915 | 22418/0 | 22411/0 | 981 |

All nine events within 1 ms of nearest type10 forward, each follows an EMBED_SERVICE fail(-35) line at same timestamp or +1 ms. Seven distinct handler timestamps. Confirms strong temporal coupling to cycle boundaries; exact queue ownership, thread scheduling, enqueue/dequeue timestamps and causal direction not established. Nearby type252 ingress within 1680 ms of session creation is temporal evidence only, not matched wire payload. Four PDT53 blocks contain matching IDs but no detailed fields/count; five PDT2 blocks log SOC/state and data_msg_count=2. No confirmed sent response or new LIVE route. No new device requests, source edits, firmware, charging or protection changes.

Next: inspect original embed_service process logs and message bus counters at cycle boundaries, correlate existing passive traces, find root source of repeated sync-send failure. Preserve distinction between observed client timeout, SOC handler log and actual RX.

## HM442 stage 9B.10 — EMBED_SERVICE cross-log correlation and process lifetime (27.11.2026)

Source HEAD `aa49036e1ca8e67a862b0e81838dafcb2e9d4df1`. Reopened original archive `Luba-VAMNCL6A_20261126_151718(1).zip`, 453204126 bytes, SHA-256 `a76adaa72171e1ce1c0f82bf8fed4f3fc770d7247fc66ee5ee7fc46590f042d9`. Read all 46 embed_service text members (CRC checked), 1174009 lines. Exact marker scan: 3163 GET BAT INFO, 52804 infrInfo get fail, 3564 truepoint_connect fail, 17904 recv pb sys msg(subtype:57), all 17904 followed by literal redirect sys on same line, 5 subtype83, 20 fail(-35) lines in embed logs. Counts are log lines, not unique transactions.

**Cross-process correlation:** nearest EMBED_SERVICE subtype57 timestamp for every PDT marker in same parent folder (time-of-day ms, includes unsynchronized folder, nearest matches may reuse a line; no packet ID). 

| PDT marker | n | Exact ms | Within 1 ms | Within 50 ms |
|---|---:|---:|---:|---:|
| sync_send EMBED_SERVICE fail(-35) | 17864 | 10985 | 17520 | 17859 |
| Thread pool forward | 1652 | 1107 | 1630 | 1652 |
| recv LubaMsg_sys_tag subtype57 | 1652 | 1091 | 1630 | 1652 |

Example folder 68_20261126_131351: pdt_20261126_131351.txt lines22411..22418 at 15:12:06.146 log fail(-35), terminal failure, PDT53 and exact matching req/resp ID, recv subtype57 and type10 forward. embed_service_20261126_131351.txt lines65265..65266 same timestamp logs recv pb sys msg and recv pb sys msg(subtype:57), redirect sys. This is strong temporal association, not proof of identical packet or an outgoing response. Complete EMBED_SERVICE unavailability is inconsistent with continued logging/receive activity; sync reply/dispatch path unresolved.

**Earlier firmware baseline:** folder sequence <61: 38 files,390830 lines,99 reports of 2.3.31.69,99 infrInfo errors,62 truepoint failures,2328 GET BAT INFO,8 fail(-35),zero recv57. >=61: 8 files,783179 lines,34 reports of 2.3.35.12,52705 infrInfo errors,3502 truepoint failures,835 GET BAT INFO,12 fail(-35),17904 recv57. Unequal durations, use and log availability; do not infer regression causality from counts. Earliest embed -35 in this corpus: folder59, embed_service_20261122_151735.txt line5004, 22 Nov15:28:22.078, SSC ssc_result_get_form_msg-120 to MSGBUS_DEV_MC_MCU; other old failures to SOC_MODULE_PROXY_DATA. Different caller/direction, no equivalence with PDT-to-embed. First new firmware report folder61 line116 at22 Nov15:31:51.639. First subtype57 in folder63 line13102 at25 Nov10:04:34.052. First observed marker not necessarily onset. 18 exit_sig_15 marker filenames, no evidence of crash from filename alone.

**Port counters:** all 3371 embed_service port:pdt snapshots (2486 before folder61,885 after) report zero tx_fail, tx_bufffull, rx_buffull, unpk_msg_err, unpk_hdr_err, unpk_leng_err, unpk_alloc_err. Example lines65119/65814 of embed_service_20261126_131351.txt at15:11:53.788 and15:12:53.789: tx_num525->529, rx_num8828->8852 across the PDT53 event. No visible low-level error in sampled fields, not proof of successful sync reply or every packet delivery.

**Process snapshots:** exact executable paths in monitor_system.log ps-style root rows (exclude mdnsd). On 25 Nov folders63/64/65, EMBED_SERVICE PID1596 in 15/15/14 samples; PDT PIDs6065/15334,6065/23769,23769 respectively. On 26 Nov folders67/68, EMBED_SERVICE PID1635 in22/11 samples; PDT PIDs3808,18280,19912,23405,26196 in folder67, only26196 in folder68. In final folder68, embed RSS first19972 ->19076 KiB; PDT RSS323736 ->448928 KiB (increase125192 KiB), ps-style CPU36.9..38.3%. PID snapshots are not continuous tracking; no demonstrated EMBED_SERVICE restart at each cycle, no proof of memory leak or exact restart cause. PDT process changes merit investigation separately.

No new LIVE path or actual SOC reply identified. -35 semantics, causal direction and exact queue ownership remain unknown. Next: OEM system protobuf subtype57 classification, saved passive trace and process restart/RSS analysis. No robot commands, no source, firmware, charging or protection changes.

## HM442 stage 9B.11 — OEM system subtype57 identity and explicit four-thread pool (27.11.2026)

Source HEAD `811434d807cef9ae8fe0897082b98c14ab8a6c5c`. Rehashed saved original PYZ `900cb2b3721a5f605c1f8bc0d74a0298fc2a6ce75aaac81f5adf24ecfb3e5afb`, parsed embedded FileDescriptorProto as inert data; reread all 14 original PDT ZIP members with CRC validation. Original msgbus.pb.mctrl_sys_pb2 marshal SHA-256 `4bb2d676a1607e3b5bd9c4a6b7863884742044ecf916f311cee38cd2e6c5396b`; descriptor mctrl_sys.proto offset3054 length17787 SHA-256 `a7f7b9d493074715444a51d782c610a5d02d9957104675485e72fb195e53f96e`. OEM descriptor confirms MsgCmdType EMBED_SYS=244, PDT_PB=252; LubaMsg.sys field10 and pdt field19; MctlSys.to_dev_msgbus field57, to_app_msgbus field58, bms_ctrl_info_msg field78. msgbus_pkt has nine fields, data is string and remaining fields int32 (full schema in JSON). These field namespaces are distinct; 57 is a nested MessageBus envelope, not a battery-specific command. No direct identity inferred for arbitrary log subtype values.

**Explicit worker-count evidence:** ten original lines say PDT thread pool initialized with 4 threads. Example pdt_20261125_100433.txt line175, 25 Nov10:04:34.052. All anchors in JSON. This supports prior 413 groups of four forwarding messages; not proof of actual occupancy at every time or queue size. Initial four forwards lines177/181/185/189, first four failures382/384/386/388 with retries383/385/387/389. First forward10:04:34.052, first failure10:04:44.052. Later same-ms failure and EMBED_SERVICE receipt can represent subsequent retry/new task, not necessarily immediate failure of that packet. Prior correlation is not same-packet matching.

**Full original PDT ingress/drop proximity:** type244 ingress76853, type252 ingress373, queue-full75269. For each queue-full line strip ANSI color sequences and skip blank preceding lines; classify immediately preceding nonblank ingress marker when present. 74594 preceded by type244, 355 by type252, 320 by other line. Same timestamp subset 61055 and304 respectively. Example pdt_20261125_100433.txt lines375/377 at10:04:42.843 and390/392 at10:04:44.493 show type252 ingress then queue-full at same timestamp. This is strong temporal/line proximity, not identified packet drop or request loss rate; concurrent dispatch and duplicates not excluded. Exact recv LubaMsg_sys_tag subtype58 marker count zero in inspected PDT files; not proof no outgoing response. No new LIVE route or exact -35 semantics. PID/RSS causal analysis still open. No device requests, OEM execution, application source changes, firmware, charging or protection changes.

## HM442 stage 9B.12 — BLE connection correlation and residual PDT work (27.11.2026)

Source HEAD `96e65675a20fc754bd7afe8a910446df9cda119e`. Reopened original archive `Luba-VAMNCL6A_20261126_151718(1).zip`, independently rehashed SHA-256 `a76adaa72171e1ce1c0f82bf8fed4f3fc770d7247fc66ee5ee7fc46590f042d9`. Read original PDT and bluetoothd text members in full (ZIP CRC checked). Parsed exact ingress marker type244/252 and BTD connect/disconnect timestamps, filtered calendar dates 25/26 Nov (18 type244 and 2 type252 undated records excluded from prior totals). Sort events, classify by last observed BLE state within same date; initial state unknown, no cross-day carry. One distinct peer identifier in 52 events (26 connects/26 disconnects); identifier not retained.

| Date | State | type244 | type252 |
|---|---|---:|---:|
| 25 Nov | connected | 57362 | 171 |
| 25 Nov | disconnected / unknown | 0 | 0 |
| 26 Nov | connected | 19232 | 191 |
| 26 Nov | disconnected | 0 | 0 |
| 26 Nov | unknown | 241 | 9 |

Dated totals 76835/371. All ingress with known state during connected intervals. Strong association with BLE sessions, not packet identity or app attribution. Type244 lengths 53 (34326) and 65 (16998) dominate; full histogram in JSON. Maximum observed 24 type244 records per calendar second. Cannot infer actual payload solely from length.

**Residual processing during disconnection:** 25 completed disconnect->next connect intervals within same day, [start,end), total5915963 ms. Zero new type244/252 ingress; 36 thread-pool forward,468 EMBED_SERVICE fail(-35),428 retries,zero queue-full markers. Long interval 25 Nov16:32:52.862..16:56:50.955 (1438093 ms), bluetoothd_20261125_151233.txt lines255/331: pdt_20261125_151232.txt lines13276..15528 include 32 forwards,380 failures,344 retries and zero ingress244/252. Consistent with previously queued work continuing after disconnect; not task identity or continuous log coverage across every second. Does not show that the disconnect itself repairs service.

**Service Lab trace comparison limitation:** original Project trace(6)..trace(10).jsonl materialization denied (no authorized raw-byte path), direct files.read internal error. Used only previously saved capture windows and TX counts from existing JSON evidence, rounded to milliseconds; newly counted original robot log markers. Not independent trace reread or wire matching.

| Trace (26 Nov) | Prior TX count | SOC ingress244 | SOC ingress252 | fail(-35) | retries | queue-full |
|---|---:|---:|---:|---:|---:|---:|
| 6 | 13 | 19 | 1 | 52 | 48 | 16 |
| 7 | 17 | 23 | 2 | 56 | 52 | 21 |
| 8 | 17 | 22 | 2 | 56 | 52 | 20 |
| 9 | 17 | 20 | 2 | 56 | 52 | 18 |
| 10 | 23 | 6 | 2 | 56 | 52 | 6 |

Totals 87 prior TX vs 90 type244 and 9 type252 SOC entries in five windows. Different counting layers and clock precision; no one-to-one correlation. Original Service Lab source at pinned HEAD LubaProtocol.cs line17 type244 constant, lines180..197 and381..396 wrapped diagnostic construction including field57. This proves capability, not actual frequency or identity of all bulk ingress. OEM descriptor from stage9B.11 identifies container, not sender. No attribution of full stream to OEM Kit, Service Lab or other origin without actual capture. No new LIVE route or SOC handler. No device requests, no modifications beyond research documentation.
