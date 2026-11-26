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
