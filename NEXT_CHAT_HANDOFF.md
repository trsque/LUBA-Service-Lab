# NEXT CHAT HANDOFF — LUBA Service Lab · 2026-10-16

## Что сказать ассистенту в следующем чате

> Продолжаем работу над моим проектом LUBA Service Lab в GitHub: **trsque/LUBA-Service-Lab** (основная ветка **main**). Прочитай **FUTURE_CHANGES.md** целиком, особенно раздел **RTK / POSITIONING — Connect Checking по MamoSuite · утверждённое ТЗ (2026-10-16)**, и этот **NEXT_CHAT_HANDOFF.md**. Не начинай новую архитектуру и не повторяй уже реализованную функциональность. Сначала проверь актуальный код/версию, уточни, что осталось, затем выполняй задачи из ТЗ. Работаем на русском, с проверкой исходных логов/протоколов и реального робота. Не выпускай новый EXE без моего явного запроса.

## Контекст продукта
- Приватный Windows desktop .NET 8/WPF сервисный инструмент для роботов Mammotion LUBA (сессии сервиса, BLE/PDT, диагностика, лог-архивы).
- Актуальная интегрированная версия исходников: **v0.61.0** (RTK History + END TASK + Parking, объединение от 2026-10-16; статус CI и Releases проверять отдельно). Предыдущая выпущенная версия **v0.60.2-test**, проект src/LubaLinkInspector/LubaLinkInspector.csproj. Версия может измениться: всегда перечитать main и последний GitHub Release.
- Отдельные вкладки роботов: их live RTK данные/состояния и статистика не должны смешиваться.
- Приоритет: **RTK Connect Checking / positioning в существующем RTK-разделе**, не Bluetooth/Wi-Fi/4G. Затем live validation Forensic Lab по реальному архиву VSB82NWQ.
- Источник визуального требования: скриншот MamoSuite Connect Checking от пользователя от 2026-10-16. Пример показывает Fusion Good, RTK Good, спутники R:24, BL1:33, BL2:24, CL1:16, CL2:16, R Weak/B Good, Antenna Over Datalink, RTK-base Good, LoRa Connected и Vision/Brightness Good. **Скриншот — UI-эталон, НЕ доказательство декодировки BLE-полей.**

## Что уже реализовано (не выдавать за новые задачи)
1. **v0.60.2 positioning-only RTK Connect Checking** уже добавлен в src/LubaLinkInspector/NodesWindow.xaml (PositioningTestTab); оценка в Services/PositioningConnectChecking.cs; live-binding в NodesWindow.PositioningConnect.cs. Показатели RTK FIX/FLOAT, derived Fusion, 5 GNSS counters, R/B RAW, RTK Mode RAW, поправки по correction age, LoRa ID/RAW, VIO и Brightness RAW. Неизвестные OEM enum не «Good».
2. **v0.60.0 Forensic Lab**: Services/LocalForensicAnalyzer.cs и ForensicSessionRecorder.cs, UI NodesWindow.Forensic.cs и NodesWindow.xaml. Сессии отсортированы от новой к старой, есть отдельные случаи, зарегистрированные ошибки по LF/RF/LR/RR, рабочие интервалы, зарядки после работы и счётчик пустых/коротких сессий. Полная точность на реальных логах ещё не подтверждена.
3. **v0.60.1 GPT ZIP**: Services/ChatGptMainLogsPackagingService.cs — полный оригинал сохраняется, GPT-копия исключает исключительно MINI/.../sensorpub/*.raw; остальной MINI/BlackBox/FULL сохраняется; целевой ZIP строго меньше 500 млн байт или multipart, с проверкой инвентаря.
4. Read-only Motor Health Quick Check существует. **ACTIVE PHYSICAL motor pulse** НЕ разрешать без безопасного hardware STOP/watchdog и real validation.
5. **v0.61.0 END TASK**: fresh pre-state, отдельный MamoSuite PDT Reset только при PAUSED Auto Map 46, NavTaskCtrl action=4 для других рабочих состояний, 2 свежих READY 11 для подтверждения. Изменения интегрированы в код; реальная отмена заданий на железе **ещё не подтверждена**.
6. **v0.61.0 ParkingCharge**: исправлены исходная проверка дока (Charging 15), возврат (Returning 14), partial/stale RX, однократный OEM PARK после undock, журнал ACK/TX/RX. Код и CI объединены; первый цикл после холодного BLE подключения на реальном роботе **ещё не подтверждён**.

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
6. **Текущий запрос пользователя:** внедрить все три изменения (RTK-история, END TASK, первый цикл парковки) в единую v0.61.0. Код объединён и должен проходить общую Windows CI. Реальная проверка робот/маршрут/состояние остаётся отдельным этапом.
