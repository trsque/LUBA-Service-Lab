# LUBA Service Lab - cumulative release history

Full history merged from the original RELEASE_NOTES_v*.md files.

<!-- source: RELEASE_NOTES_v0.9.2.md -->
# LUBA Service Lab 0.9.2

- На всех телеметрических графиках добавлены актуальные значения у последних полученных точек.
- Живые значения обновляются с каждым новым пакетом независимо от периодических подписей истории.
- Подписи имеют цвет соответствующей кривой и красную индикацию подтверждённого критического значения.
- На насыщенных графиках подписи автоматически раздвигаются и при необходимости размещаются в нескольких колонках.
- При просмотре старого увеличенного интервала живые подписи скрываются, чтобы не смешивать текущие и исторические данные; после сброса масштаба появляются снова.

---

<!-- source: RELEASE_NOTES_v0.9.1.md -->
# LUBA Service Lab 0.9.1

- Подтверждена успешная публикация Windows `Release x64`.
- Удалено неиспользуемое служебное поле чтения истории ошибок.
- Сборка проекта теперь не должна выдавать предупреждение `CS0414`.
- Функциональность версии 0.9.0 сохранена без изменений.

---

<!-- source: RELEASE_NOTES_v0.9.0.md -->
# LUBA Service Lab 0.9.0

## Графики

- Общая временная шкала и синхронный масштаб для связанных графиков.
- Многоуровневое представление: разные физические параметры больше не делят одну шкалу Y.
- Подписи значений в точках с тем же адаптивным интервалом, что и подписи времени.
- Разрыв кривой при отсутствии телеметрии более 15 секунд.
- Критические зоны поддерживаются на уровне конкретной серии и отображаются только при наличии указанного подтверждённого источника порога.
- Состояния не получают бессмысленные min/avg/max; отклонение от заданного нормального состояния отмечается красным.

## Живое состояние

- В верхней строке отображаются имя, Product Name, SOC, прошивка, определённое действие робота и гарантия.
- Видимый `Profile: UNKNOWN` удалён; аппаратный профиль остался внутренней частью протокольной совместимости.
- Активные ошибки вынесены в отдельное всплывающее окно и не подменяют полную историю из памяти робота.
- Статус «Работа» считается неподтверждённым, если нет движения колёс и/или оборотов ножей; в этом случае показывается «Неопределено».

## Тесты и скорость

- Во время работы ножей, колёс, подъёма или комбинированной нагрузки автоматически включается быстрый режим.
- Быстрый BMS-опрос выполняется ориентировочно каждые 0,35 секунды; фактическая частота ограничена временем ответа BLE и контроллеров робота.
- WPF-отрисовка объединяет обновления по кадрам и не тормозит высокочастотный сбор.
- Добавлен раздел комплексных сценариев: пуск/остановка ножей, динамика колёс, парковка и зарядка, стабильность питания, позиционирование, контроллеры и связь.
- Неподтверждённая команда парковки намеренно не отправляется: сценарий доступен как синхронная запись после запуска оператором.

## Метаданные

- Поиск Product Name и гарантии расширен на актуальные каталоги Local/Roaming Mammotion Kit, дополнительные имена полей и LevelDB-журналы.
- Ток каждого мотора остаётся явно помеченной расчётной оценкой: из общего разрядного тока BMS вычитается обучаемый фон, остаток распределяется по активным узлам, скоростям и оборотам.

---

<!-- source: RELEASE_NOTES_v0.8.6.md -->
# LUBA Service Lab 0.8.6

- Исправлена нормализация `bat_voltage`, `bat_current` и температурных snake_case-полей стандартного BMS-ответа.
- Карточки и графики тестов зарядки/разрядки снова получают напряжение, ток, SOC и мощность.
- Расчётные токи моторов используют общий ток BMS за вычетом обучаемого базового потребления электроники.
- Остаточная нагрузка распределяется между колёсами по их скоростям, между ножами по оборотам и на подъём по активности механизма.
- Подробный PDT/BMS-опрос выполняется раз в 10 секунд и возвращает доступные температуры батареи, BQ/MOS, напряжения ячеек, ёмкость и защиты.
- Моторная телеметрия опрашивается примерно раз в секунду; тяжёлый расширенный отчёт — один раз в четыре цикла.
- На время `get_errorcode` фоновый опрос полностью приостанавливается, чтобы не вытеснять отложенный ответ истории ошибок.

Причина установлена по захвату `Luba-VSLHTAS8_20260813_124950.jsonl`: робот передавал реальные `bat_voltage`/`bat_current`, но версия 0.8.5 не преобразовывала их в канонические `voltage`/`current`. В том же захвате приложение создавало около 9.7 BLE-запроса в секунду, тогда как успешное чтение истории ранее выполнялось при ~3.3 запроса в секунду.

---

<!-- source: RELEASE_NOTES_v0.8.5.md -->
# LUBA Service Lab 0.8.5

- Запись теста разрядки и временная шкала запускаются сразу после нажатия кнопки.
- Карточки напряжения, тока, SOC, мощности и температур обновляются до запуска нагрузки и во время её раскрутки.
- Режущие и колёсные моторы запускаются согласованно и подтверждаются в одном цикле вместо двух последовательных ожиданий.
- Во время запуска выполняется отдельный быстрый запрос BMS, поэтому графики не остаются пустыми из-за занятой очереди BLE-команд.
- В журнал теста отдельно записываются начало телеметрии и момент подтверждения нагрузок.
- При неудачном подтверждении обе нагрузки получают защитную команду остановки, а интерфейс показывает число уже полученных точек.
- История ошибок теперь сначала включает PDT, как Mammotion Kit, и только затем вызывает `get_errorcode`.
- Ожидание истории больше не удерживает общую очередь BLE: карточки, графики и тесты продолжают обновляться.
- Два ответа без данных завершают чтение; прежняя блокировка на 12 × 5 секунд устранена.
- Ручная установка высоты сначала подтверждает PDT, затем отправляет `liftMotorSet` и запрашивает фактическое положение.
- Кнопка высоты показывает отдельные состояния «отправляю», «отправлено» и текст реальной ошибки вместо молчаливого ожидания.

Проверка выполнена по захвату `Luba-VSLHTAS8_20260813_121323.jsonl`: регулярные ответы BMS и телеметрия моторов в нём присутствуют, а задержка создавалась последовательностью подтверждения запуска в версии 0.8.3.

---

<!-- source: RELEASE_NOTES_v0.8.4.md -->
# LUBA Service Lab 0.8.4

## Длительные тесты

- По захвату `Luba-VSLHTAS8_20260813_091749.jsonl` подтверждено: BLE и телеметрия продолжали работать 2 часа 50 минут, а перегружалась визуальная часть приложения.
- Экранные графики теперь ограничивают объём WPF-точек и адаптивно уплотняют старую историю с сохранением первой, последней, минимальной и максимальной точек каждого интервала.
- При отрисовке количество сегментов соответствует разрешению экрана: пики токов и температур остаются видимыми, но тысячи линий поверх одного пикселя больше не рисуются.
- Полные данные не теряются: JSONL-захват и модель протокола теста продолжают хранить исходные измерения.
- Графики и карточки активного теста разрядки обновляются не чаще одного раза в секунду, при этом все полученные BMS-точки сохраняются в протокол.
- Служебная таблица пакетов ограничена 300 последними строками и обновляется не чаще четырёх раз в секунду; сырой захват остаётся полным.

---

<!-- source: RELEASE_NOTES_v0.8.3.md -->
# LUBA Service Lab 0.8.3

- Исправлена ошибка Windows-компилятора `CS0177` в функции выбора источника SOC.
- Выходной параметр `TrySoc` теперь гарантированно инициализируется даже при отсутствии поля в BMS-ответе.
- Логика версии 0.8.2 сохранена без изменения: явный `bat_level`, свежий SOC общего состояния и защита от ложного постоянного значения 100%.

---

<!-- source: RELEASE_NOTES_v0.8.2.md -->
# LUBA Service Lab 0.8.2

## Телеметрия и SOC

- SOC берётся из `record_bat_power_info_data.bat_level`; при отсутствии поля используется свежий процент из общего отчёта робота.
- Неоднозначное постоянное значение 100 из вспомогательных полей больше не подменяет реальный заряд.
- Исправленный SOC используется в верхней строке, карточках, графиках и протоколах зарядки/разрядки.
- Быстрый цикл исполнительных систем сокращён примерно до 0.4 секунды; BMS и общий статус читаются примерно раз в секунду.
- Расширенный PDT/BMS, история ошибок, гарантия и другие тяжёлые данные исключены из постоянного быстрого цикла. История ошибок читается при подключении и вручную по кнопке.

## Тест зарядки

- Первый график содержит напряжение, зарядный ток, SOC и мощность с отдельными переключателями.
- Второй график содержит температуры батареи и зарядной станции с отдельными переключателями.
- В таблицу истории добавлено безопасное удаление выбранной завершённой сессии с подтверждением.

## Тест разрядки

- Электропитание, расчётные токи моторов и температуры разделены на три синхронных графика.
- Температурный график поддерживает батарею, четыре колёсных мотора, два режущих мотора и мотор подъёма.
- Все группы имеют собственные чекбоксы серий и сброс масштаба.
- В таблицу истории добавлено удаление выбранного протокола с подтверждением.

## Полевой монитор

- Живые карточки питания, температур, приводов и LiDAR обновляются сразу после подключения.
- Графики не накапливают данные в фоне: запись запускается и останавливается отдельными кнопками.
- Добавлены группы электропитания, исполнительных систем, температур и навигации с общей временной шкалой и переключателями.

## Оформление

- Панели и карточки получили тёмный сине-фиолетовый градиент, контрастные акценты и сохранённую читаемость при наведении.

---

<!-- source: RELEASE_NOTES_v0.8.1.md -->
# LUBA Service Lab 0.8.1

## Единая визуализация тестов

- Тест зарядки теперь выводит на одном графике ток, напряжение, SOC, мощность, температуру батареи и температуру станции.
- Тест разрядки получил те же пять диагностических карточек, единый настраиваемый график и полную синхронизацию архивных и текущих данных.
- На временной шкале сохранена минутная сетка; подписи адаптируются и не накладываются друг на друга, при наведении показывается точное время с секундами.

## Колёсные моторы

- Добавлена наглядная схема LUBA сверху с позициями LF, RF, LR и RR.
- Прямые нулевые поля тока скрыты. В интерфейсе и графиках используется только явно помеченная расчётная оценка по остатку тока BMS.
- Токи, скорости и температуры объединены в один график с переключателями рядов.

## Режущая система

- Добавлена схема расположения левого и правого режущего мотора.
- Прямые токи исключены из диагностического представления; нагрузка и баланс считаются по оценке BMS и оборотам.
- Оценка токов, обороты, заданные обороты, нагрузка, температуры и напряжения объединены в один график с переключателями.

## Интерфейс графиков

- Скрытые ряды больше не занимают место в легенде.
- Все новые единые графики поддерживают общую подсказку по времени, масштаб колесом мыши и сброс двойным щелчком или кнопкой.

---

<!-- source: RELEASE_NOTES_v0.8.0.md -->
# LUBA Service Lab 0.8.0

## Интерфейс и графики

- Профессиональная тёмная тема с явным контрастом обычных, наведённых, выбранных и отключённых элементов.
- Единая верхняя строка: BLE-имя, Product Name, профиль, прошивка, SOC, PDT/LIVE и гарантийный срок.
- Стандартная рамка Windows сохраняет кнопки свернуть, развернуть и закрыть.
- Карточки параметров получили иконки, подсветку и короткую анимацию при наведении.
- Графики используют полный интервал теста, минутную сетку, адаптивные подписи от 5 минут, точное время с секундами при наведении, общий курсор, масштаб колесом и сброс двойным щелчком.
- Серии можно скрывать нажатием на легенду; в зарядном тесте доступны отдельные чекбоксы.

## Зарядка и разрядка

- История фильтруется по стабильному идентификатору текущего робота; записи других роботов не смешиваются.
- Сворачиваемые увеличенные таблицы зарядных и разрядных сеансов.
- Зарядка: SOC, ток, напряжение, температуры батареи/станции, мощность, энергия, ёмкость, скорость и ETA.
- Единый электрический график зарядки с отдельными осями тока и напряжения.
- Разрядка: батарея, SOC, температуры и токи всех выбранных нагрузок на общей временной базе.

## LUBA 3 и LiDAR

- Профили HM430/HM431/HM432/HM434/HM441/HM442/LUBA_2/LUBA_PLUS с собственными возможностями, диапазоном подъёма и командой запуска ножей по Mammotion Kit 4.7.0.9.
- Инициализация PDT повторяется без блокировки обычной BLE-телеметрии.
- Отдельная вкладка LiDAR: модель, температура, PPS, слепая зона, UART, сон, перезапуски и ошибки.
- Неподдерживаемые функции явно отключаются для текущего профиля.
- Пять секунд после запуска используются только для подтверждения фактического тока/оборотов; подтверждённый тест работает до ручной остановки.

## Ошибки и анализ логов

- Официальный английский справочник: 741/741 уникальных кодов.
- Полное чтение истории несколькими запросами, сохранение одинакового кода с разным временем и увеличенная таблица.
- Встроенная безопасная распаковка ZIP/TAR/TAR.ZST/ZST и вложенных архивов; Windows tar.exe больше не используется.
- Подробный технический журнал распаковки доступен в сворачиваемом блоке.
- Анализ рабочих, коротких и пустых сессий, возможных перезапусков, глубокого разряда и повторных парковок сохранён.
- Исправлена Windows-сборка встроенного распаковщика: явно подключена модель прогресса анализа `AnalysisProgress`.
- Исправлены строгие проверки Windows-компилятора: номер запроса температуры станции явно приводится к `byte`, а проверенное Product Name помечено как non-null.

## Проверка

- XML/XAML разметка проверена.
- Все XAML-обработчики сопоставлены с C#.
- Протокольные векторы и границы разрешённых управляющих команд проходят `tools/verify_protocol.py`.

---

<!-- source: RELEASE_NOTES_v0.7.5.md -->
# LUBA Service Lab 0.7.5

## English error database

- Fixed packaging of `ErrorCatalog.en.jsonl`: MSBuild no longer treats `.en` as a satellite culture and the catalog is embedded in the main executable assembly under a stable logical name.
- Re-audited the supplied `Error Code 错误码_20260616.xlsx`: 742 numeric rows, consisting of 741 error codes and code `0` (`Request succeeded`).
- Confirmed there are 741 unique error codes, no duplicate codes and no missing error names.
- All displayed error names and recommendations remain in English. Older hand-written Russian descriptions no longer override the official XLSX records.
- Filled nine empty recommendation fields with an explicit English notice that the official database supplied no recommendation.
- Replaced two non-English recommendation fields with English wording.
- Added a visible runtime check: `English DB: 741/741`.
- Confirmed code `2000801`: `Bumper trigger` / `Check if there is an obstacle in front of the bumper`.
- Code `9023` is not present in the supplied official XLSX and remains explicitly unknown rather than receiving an inferred description.

---

<!-- source: RELEASE_NOTES_v0.7.4.md -->
# LUBA Service Lab 0.7.4

## LUBA 3 / HM442

- BLE-подключение считается успешным сразу после активации канала; недоступность отдельного PDT/BMS больше не отключает весь интерфейс.
- Профиль HM442 определяется автоматически по списку модулей прошивки даже без локальных данных Mammotion Kit.
- Для LUBA 3 используется диапазон подъёма 20–65 мм.
- Батарея сначала опрашивается стандартным read-only запросом; расширенный PDT-BMS используется только как дополнительный источник на совместимых поколениях.
- Добавлен периодический read-only запрос температуры зарядной станции.

## LiDAR и ошибки

- Модуль `LdMid360` отображается как отдельная система LiDAR / 3D-навигации.
- LiDAR-ошибки выделяются в собственный узел и сразу попадают в журнал отклонений.
- В приложение встроен официальный справочник из присланного XLSX: 741 числовой код, название и рекомендация.
- Для распространённых кодов сохранены более удобные русские расшифровки; добавлены отдельные пояснения для 11 LiDAR-кодов.

## Зарядка и разрядка

- Таблица зарядных сеансов больше не зажата кнопками: область регулируется разделителем, строки и заголовки имеют фиксированную читаемую высоту.
- Добавлены столбцы ёмкости и температур зарядки.
- Тест разрядки сохраняется в историю и открывается двойным щелчком с полными графиками.
- Таблица разрядки показывает начало, конец, длительность, SOC, падение SOC, средний/максимальный ток, среднее/минимальное напряжение, Wh, Ah, оценочную полную ёмкость, температуры, нагрузки, прерывания и итог.

## Шапка

- В верхней строке главным идентификатором показано BLE-имя робота `Luba-...`.
- Product Name/модель вынесена в отдельное поле `MODEL`.

---

<!-- source: RELEASE_NOTES_v0.7.3.md -->
# LUBA Service Lab 0.7.3

## Запуск приложения

- Исправлено падение `NodesWindow` с сообщением `Auto is not a valid value for Double`.
- Удалено недопустимое значение `DataGrid.RowHeight="Auto"`; автоматическая высота строк теперь обеспечивается штатным поведением WPF.

## Полная история ошибок

- История больше не ограничивается несколькими записями с распознанным временем.
- Сохраняется каждая валидная пара «код + временная метка», включая повторения одного кода в разные моменты.
- Поддержаны отрицательные signed-коды, packed/unpacked protobuf и Unix-время в секундах, миллисекундах, микросекундах и наносекундах.
- Ошибка с неизвестным форматом времени остаётся в таблице с пометкой «Время не распознано».
- Окно и встроенная таблица увеличены; строки автоматически расширяются под длинное название и рекомендацию, добавлены полноценные полосы прокрутки.

## Верхняя строка

- Поле робота получило собственный контрастный шаблон: выбранное устройство и пункты списка читаются во всех состояниях.
- Вместо Product Number используется `productModelName` (`Product Name`) из локально сохранённого ответа Mammotion Kit.
- Гарантия отображается справа как дата окончания; приложение ищет сохранённые поля `startTime`/`endTime` и совместимые варианты в Roaming и LocalAppData.
- Авторизационные токены официального приложения не копируются. Если Mammotion Kit не сохранил тело ответа `warranty_info`, остаётся локальная ручная запись гарантии.

---

<!-- source: RELEASE_NOTES_v0.7.2.md -->
# LUBA Service Lab 0.7.2

- Исправлена ошибка Windows-сборки `CS0104`: класс приложения теперь явно наследуется от `System.Windows.Application`.
- В проверку проекта добавлена защита от повторного появления конфликта WPF/WinForms `Application`.
- Сохранены контролируемый запуск и аварийный журнал версии 0.7.1.

---

<!-- source: RELEASE_NOTES_v0.7.1.md -->
# LUBA Service Lab 0.7.1

- Удалён автоматический `StartupUri`; главное окно создаётся в контролируемом обработчике запуска.
- Ошибки создания главного окна и необработанные ошибки WPF теперь показываются пользователю.
- Полный стек исключения, версия приложения, ОС и версия .NET сохраняются в `%LOCALAPPDATA%\LUBA Service Lab\CrashLogs`.
- Ошибки фоновых задач также записываются в журнал и больше не остаются полностью невидимыми.
- Все функции версии 0.7.0 сохранены.

---

<!-- source: RELEASE_NOTES_v0.7.0.md -->
# LUBA Service Lab 0.7.0

## История ошибок

- Полный ответ `get_errorcode` теперь ожидается отдельно от короткой карты активных ошибок системного отчёта.
- Отрицательные коды, сериализованные прошивкой как беззнаковые 32-битные числа, нормализуются до расшифровки.
- Заголовок ответа отделяется от пар `код → Unix-время`; повторные случаи одной ошибки с разным временем сохраняются.
- Короткий системный отчёт остаётся резервным вариантом, если память робота не ответила.
- Таблица увеличена, строки имеют автоматическую высоту, длинные названия и рекомендации переносятся.

## Верхняя строка

- Вместо Product Number показывается Product Name, найденное в локальном журнале установленной Mammotion Kit.
- Добавлены компактные поля SOC и версии прошивки.
- Справа показывается дата окончания гарантии, только если она уже получена официальным сервисом и доступна локально или сохранена мастером. Защищённый токен официального приложения не копируется.
- Исправлен контраст выбранного робота на светлом системном поле.

## Анализ логов

- Два прогресс-бара: общий этап и объём текущей операции.
- Показываются название операции, число обработанных файлов, объём данных, пропуски, повреждения и прошедшее время.
- Добавлены отмена, быстрый и полный режимы.
- Неизменившийся источник повторно открывается из локального кэша.
- Поиск кодов ошибок выполняется одним скомпилированным проходом вместо полного перебора базы для каждой строки.
- ZIP читается потоково, TAR/ZST распаковывается одним процессом с заменой недопустимых для Windows символов путей.

## Тест разрядки

- Независимые флажки: колёсные моторы, режущие моторы и подъёмный механизм.
- Скорость колёс 0.2–1.2 регулируется и может изменяться без остановки активного теста.
- Подъём создаёт циклическую нагрузку по полному диапазону 25 → 70 → 25 мм до остановки теста.
- Конфигурация нагрузки и изменения скорости записываются в итоговый протокол.
- Графики сохраняют отдельные кривые токов всех включённых исполнительных механизмов.

## Графики

- Подписи общей шкалы времени идут с шагом одна минута в формате `ЧЧ:ММ`.
- Наведение сохраняет точное время `ЧЧ:ММ:СС` и значения всех синхронных кривых.

---

<!-- source: RELEASE_NOTES_v0.61.84.md -->
# LUBA Service Lab v0.61.84-test — stress duration, motor currents and compact dashboard

Experimental Windows x64 test release. Hardware validation on a guarded workshop stand is still required.

## Stress-test duration
- Presets are now **10, 20, 30, 40, 50, 60, 90 and 120 minutes**.
- Default selection and initial progress display are **10 minutes**.
- Removed manual duration entry.

## Motor-current display and calibration
- Visible motor cards and the overview current chart now show **negative consumption values in A**, without RAW labels.
- Prefer verified extended current channels averaged across the same settled **10-second window** (at least two fresh telemetry frames, absolute current at least **0.05 A**):
  - Left/right drive controller channels: `lWMExtCur` / `rWMExtCur`.
  - Left/right cutter channels: `lKMExtCur` / `rKMExtCur`.
- If a direct channel is missing, stale or near zero, use the corresponding BMS group calibration captured after **3 seconds settling + 10 seconds averaging**.
- The two wheel-side controller currents are split evenly across the front/rear wheel cards on that side; those per-wheel figures are explicitly approximate. The verified PDT control remains group-only (four wheels together, both cutters together).
- Raw phase-current telemetry (`WMCur`, `KMCur`) is not relabelled as amperes and is hidden from stress chart legends.
- The BMS distribution strip contains only labels inside its own segments. Each visible segment places percentage and negative amperes together; labels are hidden if the segment is too narrow.

## Layout and charts
- Lift card moved below the knife motor cards.
- Wheel, knife/lift and temperature blocks are compacted to fit in one row.
- Temperature chart now includes all four wheel-motor temperatures and both knife-motor temperatures.
- Stress chart legends are placed below their plots.
- Lift direct/estimated current chart values are also negative and displayed in A; unscaled raw lift phase current stays hidden.

## Safety and validation
- Direct/estimated display values do **not** replace the real BMS safety current, temperature, stall or emergency-stop checks.
- A missing current channel does not become a fabricated direct reading: the estimator uses the BMS group fallback when available, otherwise the value remains unavailable.
- No individual motor command was added. The PDT interface still operates the wheel group and cutter group.
- GitHub Actions validates the source contracts, BMS-current estimator, WPF chart rendering and self-contained Windows x64 EXE publication.
- Physical robot validation remains pending.

---

<!-- source: RELEASE_NOTES_v0.61.83.md -->
# LUBA Service Lab v0.61.83-test — 10 s BMS calibration and embedded group labels

Experimental Windows x64 test release; hardware validation on a protected workshop stand is pending.

## Changes
- For every preliminary calibration measurement, BMS current is now averaged over a **full 10-second observation window**, instead of 5 seconds. This includes the idle baseline, each sequential wheel-group speed and the pair of cutter motors.
- Preserve the existing **3-second settling delay** after sending each wheel-group or cutter-group start command, before opening the 10-second observation window. Every value used must come from a distinct fresh BMS RX timestamp inside that window. Missing readings/charging conditions continue to invoke the safety fail-stop path.
- In the full-width **single stacked BMS distribution bar**, add prominent bold **black** text directly inside the blue wheel group and purple cutter group segments, e.g. `КОЛЁСА 56%` and `НОЖИ 28%`.
- The labels are automatically hidden in segments too narrow for legibility (measured in actual display pixels). The detailed group current and percentage remain visible in the legend.
- Keep grey unallocated/remaining BMS budget, error indicator if estimates exceed the actually measured BMS current, raw group percentages in the legend, current in amps, and all other compact cards including the lift below the temperatures on the right.
- No changes to motor control commands, maximum wheel speed, cutter duty cycling, calibration current sign, BMS protective thresholds or emergency stop. Bar segments and labels are informational only.

## Validation
The workflow validates source-level contracts, the existing .NET bench stress planner/BMS distribution regression, full WPF compilation and self-contained Windows x64 EXE publication.

**Live robot proof of safety and correctness is still required.** Use a physically guarded, lifted service test stand.

---

<!-- source: RELEASE_NOTES_v0.61.82.md -->
# LUBA Service Lab v0.61.82-test — compact stacked BMS bench dashboard

**Experimental Windows x64 prerelease; physical motor-stand validation pending.**

## Display revision

- Replaced the previous **three separate** progress bars (wheel group, knife group and total BMS current) with **one full-width cumulative segmented bar** directly under the motor/temperature/lift dashboard.
- Blue = estimated four-wheel group current; purple = estimated two-knife group current; grey = remaining measured BMS discharge not explained by those estimates.
- Each coloured bar width is its group's estimated current as a **percentage of the CURRENT observed whole-pack BMS discharge** (not the former 6 A visualization scale). The actual BMS current remains visible in amperes at the right of the bar.
- Under the bar, a compact colour-key gives each group's estimated amperes and individual **group** percentage. There is **no invented per-motor BMS current**.
- If some groups lack calibration, grey means **unallocated**, not confirmed electronics consumption. When modelled group amps sum to >100% of the observed BMS amps, actual computed group percentages are **preserved** in the legend, the visible segments are clipped to the 100% boundary, and an explicit warning appears. No fake normalization.
- When BMS is charging, nearly zero, stale/invalid, the bar shows missing BMS data instead of made-up percentages.

## Compact layout

- Four wheel cards remain in the left column in a tighter 2×2 layout, keeping real speed, phase current (RAW) and temperature per wheel.
- Two knife cards now fit side by side in a tighter centre column, keeping RPM, phase current (RAW), and temperature.
- Seven temperature readings are arranged in a right-side two-column mini-grid.
- The **lift card is moved to the right column, immediately below temperatures**, full column width.
- The single stacked BMS bar sits **below all three top columns** and above the existing detailed telemetry graphs.

## Preserved behaviour and safety

- Motor test control remains the verified group-only PDT protocol; no independent wheel or knife current measurement is claimed.
- The earlier settling and initial calibration remain: 3 seconds waiting after starting a motor group followed by 5 seconds averaging distinct fresh BMS samples, with multi-speed wheel-group calibration.
- Wheel command limit 1.2 m/s and periodic cutting ON/OFF profile are unchanged.
- The new segmented bar is **visualization only**. Protective battery current limits, sensor fault handling, and physical-stop requirements are unchanged.
- CI exercises layout guardrails, BMS aggregation tests, current-model overbudget handling, .NET/WPF build and Windows self-contained single-file release.

Test only with mechanically guarded lifted robot and an effective external emergency stop. Automated build checks are not a substitute for a live hardware validation.

---

<!-- source: RELEASE_NOTES_v0.61.81.md -->
# LUBA Service Lab v0.61.81-test — group BMS telemetry

Experimental Windows x64 workshop test build. Physical robot verification is still pending.

- **Whole-group shares only.** Removed every individual wheel/knife BMS share bar. Instead show one estimated battery-side current and percent below the four-wheel group, and one below the combined two-knife group. Verified PDT control does not independently command wheels or knives. Existing individual **RAW** phase-current / speed / temperature readouts remain (RAW is not amperes).
- **Settled calibration.** Idle BMS baseline: 5-second sampling window. After each verified group starts (or a wheel test speed is commanded and confirmed), wait **3 seconds** for settling, then capture distinct fresh BMS-current samples for a **full 5 seconds** and use their arithmetic mean. At least two fresh readings are required; missing/charging/stale data aborts calibration through the established fail-stop path.
- **BMS progress bar = 0–6 A.** The scale is visualization-only and saturates visually beyond 6 A while the numeric BMS current remains uncapped. **The actual protective current threshold and fail-stop rules remain unchanged.**
- Estimated group current is the excess BMS discharge above the initial idle baseline. Wheel group estimates interpolate among measured commanded speeds; knife group uses ON/OFF calibration. Each group share is expressed as a percent of the **real total signed BMS discharge**, not renormalized to 100%. Group estimates are not measurement and cannot be used for safety decisions.
- Retained the previous 1.2 m/s maximum command, repeating knife ON/OFF, header progress, and full-width lift display.

GitHub Actions runs .NET planner/estimator regression, stress-specific UI/measurement guardrails, protocol/UI guardrails, and Windows x64 WPF publish. Validation on a shielded raised service stand is required before service use.

---

<!-- source: RELEASE_NOTES_v0.61.80.md -->
# LUBA Service Lab v0.61.80-test — workshop stress monitor

**Experimental, Windows x64. Hardware bench verification is pending.**

## Changes
- Max wheel-command slider defaults to 100%, corresponding to a verified PDT wheel command ceiling of 1.2 m/s (actual speed may be thermally derated).
- Knife motors now cycle together (approximately 28 seconds ON / 14 seconds OFF in seven-second profile phases). There is no verified independent knife control.
- Removed the old adaptive-bench heading/subheading and duplicate 'main load' progress tile. Stress duration progress and time now appear in the top header.
- Full-width lift-position bar in the cutting/lift column; BMS current/limit bar below four wheel cards.
- Added separate motor-card BMS share bars and percentage labels.

## Preliminary BMS calibration (before the configured stress duration)
1. Read three **fresh**, distinct BMS idle samples with actuators OFF.
2. Exercise the **verified four-wheel group** on several commanded speeds, from 0.3 m/s up to the selected maximum (up to 1.2 m/s); record signed BMS discharge-current deltas after each speed settles.
3. Stop wheels. Exercise the **verified two-cutter group** ON, record its additional BMS discharge draw, then STOP.
4. Keep BMS current samples in their signed discharge convention; refuse charging or stale readings. Safety fault checks, motor-group isolation and fail-stop still apply during calibration.
5. Begin the configured stress-duration timer **after** calibration. Display interpolated group-current estimates and their *equal-split per-motor approximation* as a percentage of total actual BMS discharge current. Current shares are **not force-normalized to 100%**.

## Physical and telemetry limitations
- The current verified PDT protocol provides only a common speed command for all four wheels and one ON/OFF command for both cutters. This software **cannot command each motor separately**, so individual motor currents cannot be calibrated one-by-one using the requested method.
- The displayed per-wheel estimates are group delta / 4, and per-cutter estimates are group delta / 2. These are **ESTIMATES**, not independent measurements, and are explicitly labeled on the UI.
- Wheel MotorPhaseCurrent and knife MotorPhaseCurrent telemetry are RAW values; they are **not calibrated battery-side amperes**. The dashboard keeps them separately labeled RAW.
- BMS estimates may deviate during simultaneous loading, low SOC, voltage/temperature changes, acceleration or stalls. Safety shutdowns use **real total BMS current and real safety telemetry**, never synthetic per-motor estimates.
- Verify wheel speed and knife ON/OFF/STOP, BMS sampling and emergency behavior on a protected raised workshop rig before routine use. Never test with accessible blades or loose cables.

## Verification
- BenchStressPlannerRegression now covers 100% speed reachability, repeating knife ON/OFF and BMS estimate/sign/normalization policies.
- Windows WPF compilation and automated release checks are enforced by GitHub Actions. No physical robot test has been performed by this release note.

---

<!-- source: RELEASE_NOTES_v0.61.2.md -->
# LUBA Service Lab v0.61.2-test — Windows x64 Preview (2026-10-20)

> Тестовая версия для сервисной проверки. GitHub Actions Windows CI verifies the build; no robot hardware is connected to CI.

## В этой сборке
- Единое внутреннее хранилище под `%LOCALAPPDATA%\LUBA Service Lab`; старые записи из Local/Roaming/части Documents копируются без удаления исходников и без перезаписи существующих файлов назначения.
- В общей MamoSuite Connect Checking скрыты отдельные RAW/Live колонки, добавлены широкие многострочные детали и отдельный статус пассивной телеметрии.
- Cutter Motor получает реальные read-only `knifeShow` данные левого и правого привода; данные моторной телеметрии не считаются аппаратным PASS автоматически.
- Внутренние TAR symbolic/hardlinks при корректных целях сохраняются как метаданные в GPT ZIP manifest; источник остаётся нетронутым. Фильтрация применяется только к MINI/sensorpub/*.raw GPT-копии.
- При поздней ошибке архивной выгрузки приложение сохраняет информацию о наличии принятого оригинала.
- Исполняемый файл теперь называется `LUBA Service Lab.exe`, внутри сохранено .NET assembly `LubaLinkInspector` ради совместимости.

## Не подтверждено и/или пока не внедрено
- OEM END TASK на реальном роботе после ранее наблюдавшегося NO ACK.
- Автоматические физические импульсы моторов, особенно на зарядной станции; требует независимой аппаратной остановки и безопасного стенда.
- Фактическая цель TAR-ссылки `userdata/log/full/current` в оригинальном VSQSQ58W.
- Полная модель firmware-совместимости Encoder/Lift/Cutter и аппаратная проверка на разных поколениях.
- Полный UI-мастер миграции, аппаратная валидация первого PARK, глубокий RTK/Forensic regression.

Проверяйте новый EXE отдельно от старого; оставьте старые папки и сохранённый оригинальный TAR.ZST до завершения собственной проверки.

---

<!-- source: RELEASE_NOTES_v0.60.2.md -->
# LUBA Service Lab v0.60.2 — Positioning Connect Checking

## Delivered
- New positioning-only **CONNECT CHECKING · RTK / GNSS / VISION** panel at the top of the existing RTK / VIO / LiDAR page, inspired by the manufacturer's MamoSuite view. No cellular, Bluetooth or Wi-Fi panels are added.
- Live derived positioning status from confirmed RTK FIX/FLOAT, VIO quality and INS sensor-fusion state, clearly labeled as the application's evaluation rather than an OEM Fusion Good equivalent.
- Five real GNSS satellite counts from regular robot reports or, when fresh, PDT_INFO 7: R / BL1 / BL2 / CL1 / CL2.
- Rover/base signal quality raw codes from rpt_rtk/PDT_INFO 7 shown without claiming a Weak/Good mapping. RTK mode raw field is shown without falsely assigning Antenna Over Datalink.
- RTK reference correction health based on FIX/FLOAT plus known correction age <= 10; distinguishes evidence of current corrections from the actual physical status of the RTK base.
- LoRa ID and received connection status shown separately; unknown RAW connection codes are never considered proof of an active radio link.
- Vision Positioning shown from live VIO quality status; Brightness shown as a raw robot value, since Good/Weak brightness thresholds are not verified.
- Refreshes both on regular positioning snapshots and newly received PDT_INFO 7, including limited support for PDT-only satellite values. Resets stale live telemetry, including all colored statuses, to NO DATA.

## Safety and fidelity
- The provided MamoSuite screenshot is a UI/field reference, not a live data source for our app.
- OEM enums/thresholds for R/B quality, mode, link and brightness remain intentionally undecoded until independently validated from protocol evidence. Never claim Good or Weak based solely on byte values.
- All checking is read-only and existing RTK controls/charts/AGC diagnostics are retained.

## Tests
- Regression covers confirmed RTK FIX+VIO+INS, five satellite counts, correction-age link, FLOAT and degraded VIO, PDT-only counts, RAW field safety and stale-data clearing.
- Windows CI and publish required before providing a direct executable.

---

<!-- source: RELEASE_NOTES_v0.60.1.md -->
# LUBA Service Lab v0.60.1 — FULL/MINI preservation hotfix

## Fixed: compact ChatGPT export removed legitimate MINI contents
- The **only** excluded content is `*.raw` inside `MINI/.../sensorpub/`. No deletion of any other MINI/FULL source member is permitted.
- Preserve **all other MINI files**, including BlackBox `.record` across multiple robot log sessions, INS, IMU, RTK, GNSS, VIO and other folders. Non-sensorpub `.raw`, zero-length files and explicit empty directories are retained.
- Previously the repacker dropped all zero-byte files and did not write directory entries to the output ZIP, making portions of the MINI hierarchy disappear. Both issues are corrected.
- The original ZIP/TAR/TAR.ZST/TAR.GZ is extracted without any MINI-wide filtering. The source-file inventory is captured during extraction and compared with the staged files **before filtering**. If anything is missing or has a different length, packaging aborts rather than claiming success.
- ZIP output now contains all staged directories (including folders emptied by image RAW exclusion), with per-directory integrity validation. Multipart outputs carry the directories in the first part and verify the complete contents.
- TAR archive links/special entries that cannot be safely materialized cause explicit failure, not silent omission.
- Manifest reports retained directory count and retained empty-file count. Existing robot original remains unchanged.

## Regression
- Both ZIP and TAR.ZST fixtures include multiple MINI sessions/BlackBox directories, separate GNSS, INS, IMU, VIO, RTK files, unrelated `.raw` files, zero-byte files and empty folders.
- Confirm that only known `MINI/sensorpub/*.raw` files disappear, verify exact retained file bytes and count, and verify all expected MINI directories.
- Old FULL-only export and forensic session regression coverage remain in place.

## Caution
- The archive-size limit remains strictly <500,000,000 bytes per uploaded ZIP; multipart splitting never permits dropping unrelated files.
- For nested containers that still contain excluded sensorpub RAW, refuse misleading export rather than silently omitting that nested archive.

---

<!-- source: RELEASE_NOTES_v0.60.0.md -->
# LUBA Service Lab v0.60.0 — Forensic Lab sessions first

## Implemented
- Replace aggregate-first Forensic Lab with a **chronologically ordered session table** (newest first). Select a session to show its motor/subsystem problems, counts of raw error records, independent episodes and occurrence times.
- Detect technical log session boundaries from the verified timestamped folder identifiers shared across FULL/MINI. Do not conflate independent folders with the same day into a fictitious mowing job. Show uncertain timestamp coverage explicitly.
- Classify **working session** only on logged mowing/task state transitions; otherwise distinguish charging, error-bearing and unconfirmed sessions. Display observed elapsed time separately from **completed, bracketed working intervals**.
- Count a post-work recharge only from a transition into charging after established work activity; repeating the same charge state does not count as a second recharge. A charge signal without work evidence is not a recharge.
- Short error-free sessions with no confirmed work or charge activity (<=5 minutes) are hidden by default; a user toggle reveals them. Show their total and explicit restart/watchdog-related message counts separately. Short sessions are NOT proved reboots.
- Match log errors to the exact session before aggregating and split same error signature by its identified LF/RF/LR/RR motor or cutting drive. Ambiguous multi-wheel errors remain in UNKNOWN wheel group.
- Recognize explicitly labelled Mammotion public error codes from existing official ErrorCatalog.en.jsonl (for example left-front wheel overload code 113). Attach named unit and official description without displaying raw code or log excerpt. Never interpret unlabelled integers as error codes.
- Export session-centric JSON technician summary without raw source log lines or binary data. Full original robot logs stay intact, and 'Выгрузить и анализировать' still performs end-to-end analysis.

## Limitations
- A log-folder capture session is not necessarily an entire robot mowing job. Only verified work start/end and charge start/exit markers support working-duration/recharge metrics. Open intervals are explicitly incomplete.
- Numeric BlackBox payloads and vendor-independent physical motor telemetry are not yet comprehensively time-decoded. Error-free is not fault-free.
- Error counts mean matching log messages; incidents group repeated messages within 12 seconds. Charging cycles use state transitions rather than raw line counts.

## Validation
- Regression covers 3 sorted sessions including empty short session, verified 105-min mowing intervals, exactly one recharge despite duplicated charge markers, LF/RF split motor errors, RTK in the latest session, and manufacturer code 113.
- Windows GitHub Actions CI must pass before merging or publishing v0.60.0-test.

---

<!-- source: RELEASE_NOTES_v0.59.0.md -->
# LUBA Service Lab v0.59.0 — Aggregate-based technician diagnosis

## Forensic Lab redesigned for workshop use
- Lists key aggregates: four individual wheel-drive positions, cutting drives, battery/BMS, charging station, RTK/GNSS, communication, controllers and unknown/unclassified groups when needed.
- Per-unit separate incident counts, error-message counts, problem kinds and frequency based on measured time span or affected sessions.
- Select a unit to see named interpreted problems only. Select a problem to see concise diagnosis, next checks, limits of cause attribution.
- No raw source log lines, binary BlackBox topics, protocol identifiers, file/line references or error codes in the displayed Forensic dashboard.
- An unidentified motor alert is not falsely attributed to any particular wheel.
- JSON export is interpreted technician summary, not the raw source or unredacted internal incident evidence.
- Fix v0.58.1/v0.58.2 file-dialog crash: NodesWindow is detached with its content reparented into the workspace; WPF CommonDialog.ShowDialog(this) fails. File Open and Export now use guarded WinForms dialogs.
- Keep full robot-archive download-and-analyze and offline ZIP/TAR.ZST support.
- Regression exercises LF motor classification, unknown motor side, RTK event, episode/message distinct counts and readable diagnostics.

## Diagnostic limitations
- No detected error is not proof of good hardware. Raw code occurrence does not independently prove the failed component.
- Generation-specific full BlackBox numerical decoding, motor command/actual-speed/load charts and pre/post service comparison remain future phases.

---

<!-- source: RELEASE_NOTES_v0.58.2.md -->
# LUBA Service Lab v0.58.2 — Forensic archive resilience & one-click download

## Fixes
- **FORENSIC LAB:** new **«Выгрузить и анализировать»** button saves the connected mower's complete, unfiltered original service archive and then starts local Forensic analysis automatically. No ChatGPT repack filtering or loss of MINI/sensorpub image evidence. Existing network preflight and log receiver are reused.
- Show archive download progress and allow abort via the same Forensic Lab Cancel control; a cancelled or failed download never launches analysis.
- Show actionable exception type, message and source path on the Forensic screen, plus timestamped local diagnostic stack trace in `%LocalAppData%/LUBA Service Lab/Forensic Errors/`. Never upload error logs automatically.
- Fix potentially large `mcu_nav_*.raw` causing excessive RAM usage: the AGLX MCU decoder now streams binary frames through a 256 KiB sliding buffer instead of loading complete raw files into `MemoryStream`.
- Recognize ZIP archives which themselves contain TAR, TAR.ZST or nested ZIP source files; parse nested evidence up to a bounded size/depth, and report skipped nested files explicitly.
- On damaged individual ZIP members, keep the valid log findings while recording incomplete coverage and precise offending paths. Malformed top-level archives still show their actual exception, not a fabricated pass.

## Regression coverage
- Original ZIP and TAR.ZST forensic incident data, exact source evidence and events.
- Nested TAR.ZST inside ZIP and malformed nested ZIP with valid sibling log; retained findings + warning.
- Large streaming MCU RAW crossing a 256 KiB buffer boundary; preserved CRC-validated 0x190 motor temperature decode.
- Forensic download action wiring, source preservation and cancellation; Windows x64 self-contained EXE build.

## Scope
- This is an offline read-only analyzer. It cannot claim unknown binary payload values are measured motor current. Some damaged or unfamiliar formats remain incomplete and are explicitly marked as such.

---

<!-- source: RELEASE_NOTES_v0.58.1.md -->
# LUBA Service Lab v0.58.1 — Forensic Lab navigation fix

- Fixes v0.58.0 regression: the Forensic Lab content was implemented but not reachable because the main diagnostic TabControl deliberately hides its tab headers.
- Adds a visible **⌕ Forensic Lab** button to the left-hand workspace navigation, between **Ошибки робота** and **ChatGPT логи**.
- The new action selects `ForensicLabTab` through the existing navigation controller and participates in menu collapse and selection highlighting.
- Adds a static regression check that fails if the Forensic Lab tab exists without a reachable navigation button.
- All existing archive analysis remains offline and read-only. No changes to robot actuation or downloaded source files.

---

<!-- source: RELEASE_NOTES_v0.58.0.md -->
# LUBA Service Lab 0.58.0 — LOCAL FORENSIC LAB (initial implementation)

## Implemented
- New **FORENSIC LAB** tab operates completely offline on a user-selected full ZIP, TAR.ZST, TAR, loose log file, or extracted log folder. An archive downloaded from a connected robot is automatically offered as the analysis source.
- **Evidence-first incident engine**: streaming text parsing with bounded evidence storage, timestamp and session reconstruction, named subsystem fault signatures for motors/chassis, RTK/GNSS, charging/BMS, connection and system failures; separate raw occurrence counters and time-clustered episodes (12-second gap).
- Each incident lists original filename, line number, timestamps, original text, related ±25-second incidents and neighboring ±20-second log parameters. Includes explicit recommendations as checks/hypotheses, not invented root causes.
- MINI BlackBox topic counts from verified framing (topic-NUL, timestamp double, uint32 payload length), without claiming undocumented payload fields are physical units.
- Exposes scan/coverage statistics, unparsed sensorpub images and other binaries; archive original never modified. Results can be exported locally to JSON. Preview contains original log lines; review before sharing.
- ZIP and TAR.ZST regression fixtures include repeated motor errors, RTK correlation, voltage/speed context, BlackBox topics, exclusion of encoded images and cancellation.

## Known limitations / next milestones
- Current engine is initial **Event/Session Forensics**. It does not yet resolve full BlackBox numerical GNSS/INS/IMU payload, map specific MCU raw motor commands against actual wheel currents/RPM over time, or compare before/after repair history.
- Incident counts are incomplete if evidence caps are hit, as explicitly warned. No text log is treated as a live connection.
- Fault signatures are conservative; an error code does not, by itself, prove failed hardware. Unknown timestamps (including 1970 resets) are not used as real chronology.
- Local analysis is read-only: no actuators, blades or motors are commanded.

## Verification
- Run Windows GitHub Actions CI, archive/forensic regression tests, and app single-file publish before merging or publishing EXE.

---

<!-- source: RELEASE_NOTES_v0.57.1.md -->
# LUBA Service Lab v0.57.1 — compact GPT archive from FULL + MINI

## Changed
- Replaces the 0.57.0 MAIN + MINI companion upload with a single combined GPT ZIP containing the FULL logs and retained MINI diagnostic traces.
- Extracts the original service archive into a temporary working directory, filters **only `.raw` files under MINI/.../sensorpub/** from the GPT copy, then repacks the rest.
- All BlackBox `.record` traces and other MINI data (GNSS/RTK, INS, IMU, VIO and odometry) are preserved. `.raw` in FULL or outside a MINI `sensorpub` subtree is preserved.
- ZIP is verified against the retained file inventory; its final closed size must be **strictly less than 500,000,000 bytes**. If filtering is insufficient, the app automatically splits into numbered ZIPs under that cap without deleting additional data.
- PACKAGE_MANIFEST.json and UI show the precise paths, file counts and uncompressed bytes of excluded image RAW; the original downloaded source archive is not modified.
- Identifies nested compressed archives containing filtered images and refuses to falsely report a clean export if they cannot be handled safely.
- Refreshes regressions for input ZIP and TAR.ZST, preservation of important MINI and FULL raw data, extension and path exactness, and source immutability.

## Caution
- Filtering `.raw` under MINI/sensorpub intentionally removes encoded camera image evidence from the **GPT export only**. Keep the original downloaded archive if detailed camera/VIO/optics forensics may be needed.
- 500 MB is an output upload ceiling, not a claim that every robot's combined ZIP will be one part. If the filtered output remains over the limit, upload all emitted parts to GPT.
- Physical motor pulses remain gated pending independently verified automatic motor stop; this release does not bypass those safeguards.

---

<!-- source: RELEASE_NOTES_v0.57.0.md -->
# LUBA Service Lab v0.57.0 — service workflow improvements

## Implemented
- **Connect Checking:** compact read-only grid of all known model nodes, with hardware status, raw answer, live status and details visible at once; unsupported nodes remain present in grey/disabled state; verified FAIL/ERROR rows pulse red (no false fault for NO DATA).
- **GPT log export:** lossless MAIN / MINI companion packages in the same folder. The compressed source size no longer drops MINI. MAIN contains non-MINI files, MINI companion contains the complete MINI tree. Each archive or split part stays under 500,000,000 bytes; segmented files have manifests. Source files are never changed by the packager.
- **END TASK:** fixes READ ONLY blocking a separately confirmed end-of-active-task operation, updates old DeviceWorkState completion mapping to a fresh READY(11) plus no detected motor motion, and includes actual TX / ACK / state details. Work/task termination remains hardware-dependent; an ACK by itself cannot constitute task-completion proof.
- **Workshop Wi-Fi:** merged previously validated PR #33. Adds CGE WIFI default profile, per-user Windows DPAPI saved credentials, autofill, BLE-associated-SSID comparison and guarded automatic connect to the workshop AP only for an idle mower. Confirmation queries the mower's actual associated SSID.

## Safety and remaining live validation
- **Active short motor pulses remain DISABLED** until a reliable independent stop/watchdog, guarding, generation-specific command behavior and measured cessation are independently established on the physical mower. Existing read-only Motor Health Quick Check remains available. No invented per-motor or knife-control commands.
- Only genuine post-command state indicates END TASK success. If no fresh confirmation arrives, the result remains INCONCLUSIVE. Verify on LUBA 2 and LUBA 3 hardware in controlled conditions.
- Wi-Fi workshop default is distributed inside the EXE as requested; distribute this EXE only to authorized technicians, as bundled credentials can be extracted. Runtime copies are encrypted with DPAPI.
- Validate all Windows WPF and archive regression tests in CI; a passing automated build does not imply successful physical motor/END TASK operation.

## Test plan
- MAIN/MINI regression across TAR.ZST and ZIP; no MINI payload deleted and both outputs verified.
- Compact Connect Checking markup/model and stale/no-data semantics.
- Field acceptance for END TASK in active, paused, idle and reconnecting robot states.

---

<!-- source: RELEASE_NOTES_v0.56.5.md -->
# LUBA Service Lab v0.56.5 — LUBA 3 LB2PL identity and UI responsiveness hotfix

## Why this build
Analysis of genuine Luba-VAG25P2T BLE capture from v0.56.3, FW **2.3.31.69**, showed:
- BLE connection and real responses worked: state, firmware, wheel/cutter telemetry, BMS, IMU and PDT_INFO.
- The installed module inventory contains **LB2PLX5MidWare, LB2PLX5Bsp, LB2PLMCuH5, LB2PLWheelG4 and LB2PLFCutterG4**, but not an explicit `HM442` name in captured frame strings. v0.56.4 favored literal HM442; with LB2PL-only responses it could therefore leave the profile UNKNOWN or retain an incorrect cached LUBA 2 identity.
- One instrumented UI telemetry update took **1037 ms**, of which **1027 ms** was `robot_state`. This is direct evidence of a slow update, not proof that every freeze has the same cause.
- On one early lift request, a factory `ok` returned but the next sample still showed 70 mm. Later in the capture, **25 mm, 45 mm and intervening heights were independently observed**; the lift is capable of moving. A single ACK is not proof that a movement command has completed at the requested position.
- At 17:37 on that same capture, the cutter command `knifeSet 1` was accepted and left/right measured RPM rose to roughly 2700/-2700 **several seconds later**. Under-one-second blade impulses would neither establish successful spin-up nor ensure physical stop. Do not enable unsafe unverified automated cutter pulse testing.

## Fixes in this version
- Recognize LUBA 3 **LB2PL** hardware when genuine firmware report contains independently observed X5-platform **and** LB2PL H5-MCU/motor-driver module families; keep HM442 preference when explicitly reported. Avoid interpreting a single shared LB2P-like name as complete hardware proof.
- The model/profile catalog now resolves the more specific `LB2PL` *before* `LB2P`. Generation 3 enables the actual verified LUBA 3 feature family. Stale LUBA 2 product names from older local/server caches are ignored when the live LUBA 3 module signature is confirmed; persist corrected family label.
- Compare LUBA 3 firmware inventory with the known VA 2.3.31.69 package when verified by the LB2PL X5/MCU signature, not only by a literal HM442 module.
- Preserve live firmware-confirmed hardware profile if an unrelated legacy Mammotion Kit model lookup returns an absent/stale model.
- Avoid duplicate parent workspace header re-layout on each normal system snapshot (1Hz connection health tick already performs it).
- Defer allocating and assigning LUBA 3 firmware-module DataGrid items while the separate diagnostic window is hidden; rebuild when visible and a genuine snapshot arrives.

## Validation boundaries
- This version does **not** change lift motor control. The log records actual lift movement and multiple height setpoints later in the session; early ACK-only responses can precede physical position changes. Confirm actual final height and movement timing on hardware before declaring success or failure.
- Do not treat firmware ACK alone as proof of motor motion.
- UI responsiveness improvements require checking on the user's Windows machine with the same LUBA 3 and long capture; automated CI only validates compile/regression structure, not physical robot behavior.
- Quick physical wheel+cutter pulse mode remains **disabled** pending proof of reliable independent stop, blade guarding and firmware watchdog.

## Source test
New v0.56.5 regressions require verified LB2PL family signature, precedence over LB2P, protection from stale LUBA2 labels and hidden-grid deferral.

---

<!-- source: RELEASE_NOTES_v0.56.4.md -->
# LUBA Service Lab v0.56.4-test — firmware module visibility for HM442 / LUBA 3

## Source of reference
User-provided original firmware ZIP **Luba-VA_2_3_31_69.zip**, `firmwares.json`. The package declares `device_version=2.3.31.69`, `HM442`, Linux middleware and multiple OEM module variants. **This release does not flash any firmware or assume all alternative hardware is physically installed.**

## Changes
- **Electronics → "ПРОШИВКИ МОДУЛЕЙ · LUBA 3 / HM442"**: an expandable module/version table. Live module names and installed versions come exclusively from `report_info_data.firmware` of the connected robot. The comparison column uses the uploaded HM442 VA 2.3.31.69 manifest. Missing modules do **not** imply disconnected or failed hardware; alternate BMS/GNSS/LiDAR/modem types are not auto-added.
- Normalizes `HM442xxxxx` factory model labels to **LUBA 3**, and gives HM442 chassis components priority when firmware also reports shared `LB2PL...` subsystem identifiers.
- Avoids presenting an old, incompatible `LUBA 2` cached label when the actual connected controller hardware is explicitly HM442. Exact retail model requires a verified service source.
- Firmware version matrix is refreshed **only on changed real robot version data**. No extra BLE commands, no polling inflation and no WPF table rebuilding for each unchanged firmware report.
- Existing read-only motor diagnostics, BMS, RTK, VIO, laser status and Connect Checking remain unchanged. No speculative BMS/laser/CAN commands have been added.

## Research findings, not claimed live features
- The firmware manifest lists middleware **6.0.0.1735**, MCU chassis **5.1.2.3039**, front/rear wheel **1.2.0.520**, FOC cutter **1.2.0.516**, X5 BSP **1.0.0.439**, Mid360 **35.01.0111**, LoRa **5.1.2.64**, GNSS UM960/UM960E variants.
- MCU binary strings include `wheelIndShow`, `cutterIndShow`, CAN bus-off/disconnect reports and motor thermal diagnostics. They are **research leads only**. Presence of a string is not evidence of an authenticated, supported or safe BLE command and no new opcodes are transmitted.
- The middleware OTA uses an OEM container with a compressed/enclosed payload not validated as directly extractable by a stock zstd parser; no undocumented Linux runtime log stream is claimed.
- To expose additional **actual numeric LUBA 3 parameters**, a robot-generated v0.56.4 BLE capture or normal log archive is needed to confirm exact field mapping and response semantics. An OTA manifest cannot establish telemetry wire schema.

## Related responsiveness
- The previous v0.56.3 build already addressed the measured ~1.1-second WPF stall caused by redundant identity reinitialization. This release maintains that guard and does not move firmware package parsing into the UI thread; the firmware ZIP is never opened during a live robot connection.
- Full UI performance remains hardware-dependent. Test scrolling with LUBA 3 and inspect `UI PERFORMANCE` capture events if slow.

## Validation
- Windows CI build, static protocol tests and regression tests required.
- Field verification on a physical HM442 with this firmware has **not** been performed yet.

---

<!-- source: RELEASE_NOTES_v0.56.3.md -->
# LUBA Service Lab v0.56.3-test — avoid unnecessary identity re-initialization during WPF telemetry

## Source of the current stutter

The real LUBA 2 capture from **2026-10-13 12:34–12:36** identifies app **v0.56.2**, and includes repeated `UI PERFORMANCE · slow telemetry flush` markers with **1110–1158ms** on the UI dispatcher.

The existing logs rate-limit these warnings to roughly one per 15 seconds. This is **not evidence that the stall occurs only once in 15 seconds**: the recording may omit repeated expensive passes between warnings.

### Code issue

`RobotWorkspaceControl.ApplySnapshot` was calling `_robot.ConfigureProductModel(...)` and then **`ApplyRobotIdentity(...)` on every firmware-status snapshot containing `HardwareProfile`**. That heavy identity path calls `NodesWindow.SetRobotIdentity`, which reloads saved charging/discharge history, rescans model test catalogs, reinitializes charts/gauges and refreshes various WPF element bindings, even though the robot and hardware hadn't changed. This was synchronous UI dispatcher work and could freeze scrolling.

## Fix

- Normalize the incoming firmware hardware component name with `RobotProfileCatalog.Resolve`, so `LB2PMcuH5` and `LB2P` are treated as the same verified LUBA 2 family. **Only reconfigure the device/profile when the resolved hardware code actually changes**.
- An additional idempotence guard in `NodesWindow.SetRobotIdentity` avoids expensive reloads for the unchanged robot name, product name and hardware family if another caller invokes it again.
- Instrument per-stream WPF application costs for robot snapshot, BMS, station temperature and node telemetry, and include any slow stream list in the existing rate-limited UI PERFORMANCE marker. This can isolate remaining heavy paths after testing.
- Preserve the model display/source precedence and user-selected lift height. No manufacturer protocol changes, no changes to active motor commands, battery diagnostics, stop semantics, log-archive contents or input packet capture.

## Hardware validation and known status

- The 12:34–12:36 v0.56.2 capture shows **`ГОТОВ`** for firmware work state 11, not the previous `RAW 11` UI issue. It shows **three responses, 20 decoded history entries each**, demonstrating that v0.56.2 can now receive at least some persistent history; it does not independently guarantee that every possible historical event was retrieved.
- The robot model family `LUBA 2` is recognized by verified `LB2P` components; exact AWD model 3000/5000/10000 remains unverified without service-source data. Hardware factory ID `HM44102` should not be shown as the retail product name.
- Check actual scroll responsiveness for a few minutes in v0.56.3 under idle/motor telemetry. Look for `UI PERFORMANCE` slow segments. Windows compilation/static tests **do not prove** the UI is smooth on the user's specific GPU/machine.
- Active short wheel/cutter pulse tests remain disabled without verified independent on-controller safety timeouts; the read-only quick motor status test stays available.

---

<!-- source: RELEASE_NOTES_v0.56.2.md -->
# LUBA Service Lab v0.56.2-test — WPF scrolling and 1-Hz stall fixes

This test release is based on v0.56.1 and focuses ONLY on the technician-reported periodic lag, including stutter while scrolling. No new motor command paths and no changes to robot firmware or diagnostic archive protocol.

## Source-grounded performance changes

- The 1-Hz health/freshness timer no longer repeatedly resets positioning indicators and signals after the positioning state has already been marked STALE/NO DATA. The previous routine touched dozens of text, dot, and animation properties every second even after the first reset.
- The battery/power freshness path no longer rewrites its WPF gauge/status elements on every subsequent timer tick after it is already stale. Fresh incoming BMS telemetry immediately resumes normal UI updates.
- Passive motor communications/driver indicators refresh when their freshness window transitions (including expiring), rather than recomputing all per-motor row/card styles on every unchanging 1-Hz timer. Actual incoming wheel/cutter packets still refresh those controls.
- The robot-tab header updates only when its actual robot name/model/SOC/work state/radio/notification status changes. A periodic health tick no longer rebuilds the tab title, icons and border for no reason.
- The chart renderer is now dispatched at BACKGROUND priority (instead of Render priority) and with a 350-ms cadence. Live samples and capture remain at their original frequencies; this affects *visual redraws only*. Charts outside the current ScrollViewer viewport do not schedule unnecessary repaint work, while their bounded diagnostic history still collects.
- Preserve diagnostic safety controls, actual motor/RTK/BMS sampling, connection watchdog, field read-only restrictions, log capture and onboard STOP behavior.

## How to test
1. Start v0.56.2-test and confirm the version in the title bar. The previously supplied log `Luba-VP6TC3AX_20261013_113720.jsonl` identifies application version **0.56.0**, so it cannot prove what is slow in v0.56.1 or v0.56.2.
2. Connect the same LUBA 2, keep automatic polling enabled, and slowly scroll the Field Monitor, Electronics and wheel/cutter/chart sections for a couple of minutes.
3. Compare an idle robot and one with a legitimate active diagnostic. Check responsiveness and whether telemetry remains correct.
4. If any stall remains, send a fresh `JSONL` from this exact test version. v0.56.1 already records a rate-limited `UI PERFORMANCE · slow health timer` or `slow telemetry flush` marker if those specific paths exceed 120ms. These markers do not cover all causes (e.g., individual chart rendering/OS/GPU layout delays); follow-up ETW/WPF profiling may be needed.

**Windows CI compilation/protocol tests are necessary but do not prove smooth scrolling on a particular GPU/Windows laptop. Physical app validation remains required.**

---

<!-- source: RELEASE_NOTES_v0.56.1.md -->
# LUBA Service Lab v0.56.1-test — LUBA 2 naming, READY status and UI responsiveness

**Based on actual v0.56.0 on-robot capture at 11:37–11:47, 2026-10-13.**

## Fixes
- The Mammotion Kit factory label `HM44102` now appears as the **LUBA 2** family in the workspace, with robot BLE identifier displayed separately. This hardware factory code does **not** prove whether the unit is AWD 3000/5000/10000; the app will not invent an exact retail variant.
- Corrected work-state IDs using the manufacturer DeviceWorkState enum: `11 = MODE_READY` ("ГОТОВ"), `13 = WORKING`, `14 = RETURNING`, `15 = CHARGING`, `19 = PAUSE` and others. In v0.56.0 `RAW 11` was caused by an obsolete 0–8 mapping. Updated read-only/working-state gates to the real numeric IDs rather than inappropriate 3/4/5/7/8 values.
- Reduced redundant WPF work: the main robot header/connection panel no longer performs a *full* network/freshness/header refresh on every 200ms incoming telemetry batch; its existing 1Hz timer is authoritative. The BLE performance panel is drawn at most once per second rather than five times. WPF state updates and actual streamed motor/IMU/BMS telemetry remain at their existing cadence.
- Added rate-limited `UI PERFORMANCE` markers to the local capture when telemetry flush or 1Hz header refresh exceeds 120ms. This enables measured WPF-stutter investigation on real hardware instead of assuming the request rate is the cause.

## Log evidence
- User capture from 11:37:20–11:47:01 is from **v0.56.0** (not v0.55.0).
- 13,111 JSONL events in about 580.5 seconds (8,387 raw FF02 frames, 3,243 decoded RX, 1,467 TX, 13 UI, one META); 400 system-state RX samples all report status 11. BLE stays active during the recording.
- The app actually receives per-wheel and both cutter motor telemetry; their presence means robot motor diagnostic response exists, but a stream alone does not prove motor is mechanically sound.
- v0.56.0 already ships the batch of Electronics redesign, archive Wi-Fi preflight and folder selection, conditional MINI preservation, secure SSID password memory and read-only Motor Health check. Those are preserved in this hotfix.

## Hardware validation and known limitations
- CI compile/static tests validate source compatibility; only the customer's Windows real-time observation can confirm the 1-second freeze has been eliminated. If it recurs, upload a new capture and look for `UI PERFORMANCE` markers; a Windows ETW or WPA trace may then help distinguish layout, GC, anti-malware and disk contention.
- The recorded command acknowledgements for `get_errorcode` do not provide the full type-2 persistent error ring for LB2P; previous v0.56.0 reports this as ACK-only, not empty history. No speculative firmware requests were added.
- This version does **not** enable risky on-ground subsecond cutter/wheel pulses without a verified independent device-side stop expiry or equivalent safe stopping protection.

---

<!-- source: RELEASE_NOTES_v0.56.0.md -->
# LUBA Service Lab v0.56.0-test — integrated service diagnostics

## Changes now in application

### Electronics
- Redesigned ultrasonic sensor cards: FOUR large, individually labeled RAW values directly inside sensor zones; values glow only after actual RX changes.
- Redesigned bumper: LEFT / CENTER / RIGHT cards with direct RAW status text; center correctly remains unknown where the firmware provides only separate left/right signals, rather than fabricated data.
- Rain sensor: water-drop illumination reacts to an explicit binary trigger or a real factory rain-test PASS; no fake periodic animation.
- STOP/HOME/UNLOCK/START buttons: live indication from matching factory key test RX as well as the original end-of-test result, physical emergency stop unaffected.
- Connect Checking: larger fonts, large PASS/FAIL labels and green/red/yellow dot; confirmed unsupported model hardware hidden, other missing fields still visible as NO DATA; relevant/pass nodes sorted first.
- MOTOR HEALTH QUICK CHECK: real read-only controller sweep for wheels, cutters and PDT54, shows whether fresh response was observed. Automated brief physical pulses (including cutting disks) remain **DISABLED** until independently effective timeout/stop protection is proven; BLE STOP alone is not sufficient.

### Robot log exports
- Windows destination folder picker BEFORE starting PREPARE ZIP and normal Download Logs / Download & Analyze. Full original export retains its existing destination picker.
- Common download preflight: ask the mower's actual current associated SSID via OEM DevNet GetNetworkInfo 17/18, compare against Windows Wi-Fi SSID and effective local HTTP receive IP/interface. Display warning/Continue/Cancel for mismatch or unknown. Ethernet can share same LAN and is NOT categorically flagged as incompatible. An identical SSID still cannot guarantee guest-network/firewall reachability.
- Conditional MINI retention, using original **compressed source archive** size: source **<500,000,000 bytes** keeps MINI, source >= limit filters only MINI. Actual prepared ZIPs remain individually <500,000,000 bytes; when needed they split losslessly rather than silently discard extra data. Output filenames and PACKAGE_MANIFEST reflect retention policy.
- Only app-owned staged TAR.ZST is removed after verified successful packaging; full original export never modified.

### Identity, Wi-Fi and error decoding
- Firmware LB2P family recognized as LUBA 2, while exact retail SKU is never fabricated. Valid cached/service product name is preserved over an unavailable Mammotion Kit response.
- Windows DPAPI CurrentUser-protected per-SSID Wi-Fi password memory. On successful mower response, save encrypted; selecting same network refills masked password. Users can forget a saved SSID. Password-bearing BLE TX never enters HEX captures.
- An MctlSys systemUpdateBuf **type 1** must not be interpreted as a stored-error ring. Persistent error events are recognized from verified **type 2**, not arbitrary buffer integers.
- Explicit distinction between `get_errorcode` command ACK and full persistent error list. For generations returning ACK only, display a meaningful lack-of-history error and preserve RAW BLE evidence rather than claim "no faults".

### Parking complex scenario
- Initial/each cycle automatic dock departure uses independently documented OEM MctlNav **one-touch leave dock** (field 26, value 1), not a guessed wheelSet pulse while on charger. Still requires **real mower field verification** before claiming successful return/dock behavior.

## Not represented as finished

- Active sub-second cutter and wheel power-pulse testing: unsafe to enable without independent device-side stop guarantee; a command lasting <1s can cause continued blade spin or robot motion. Read-only checks are working, destructive pulse action is disabled.
- Cloud remote raw Linux process logs, authenticated remote diagnostics/SSH, speculative CAN/AGLX opcodes: no verified authorized transport, so not enabled. Offline archive analysis and existing local diagnostics remain.
- LB2P full persistent fault history: an ACK-only response does NOT prove full memory access; verified firmware-specific retrieval route requires further evidence.
- Exact commercial model beyond family labels and live Wi-Fi behavior still require physical testing on compatible hardware.
- First-cycle automatic undock/park is implemented with documented OEM command but requires on-device acceptance test.

**Windows CI compile and archive regression tests are required before merge/release.** Do not treat them as validation of physical blade stop or mower movement.

---

<!-- source: RELEASE_NOTES_v0.55.0.md -->
# LUBA Service Lab v0.55.0 — Electronics visual diagnostic integration

## Electronics interface
- Four graphic diagnostic areas: Ultrasonic, Front Bumper, Rain Sensor and Control Buttons (STOP, HOME, UNLOCK, START).
- Animations are initiated **only after actual telemetry changes / genuine factory response**; absent data remains neutral. The button factory test result is a snapshot of observed transitions, not a claimed continuous key stream.
- Integrates original MamoSuite `rain` and `all_key` tests (plus `safe_key` where supported) into Electronics; preserves individual bumper and ultrasonic quick tests. The dangerous wheel-moving `ultra_1000` shortcut is removed from the quick sensor view.
- Standalone MCU/compute SoC and IMU metric cards are relocated into expandable detail of Connect Checking, preserving their actual status/detail bindings and IMU temperature.
- Connect Checking is a vertical list with hardware RAW, time, data source and manufacturer result distinct from live telemetry. Known unsupported LiDAR nodes for recognized no-LiDAR models are grey and disabled; missing `PDT_INFO 54` fields are **NO DATA**, not automatically NOT SUPPORTED.
- The separate MamoSuite 2.10 tab and workspace menu entry are hidden. OEM test services, descriptors and validation workflows remain in the project, as do all other service tabs.
- v0.54.2 END TASK at the bottom of Electronics and header Wi-Fi menu remain in place.

## Verification and limitations
- This package integrates firmware-backed sensors and existing verified factory workflows; it does **not** add a fictitious live original internal-process log, unauthorized cloud MQTT access, undocumented CAN commands or guessed RTK/AGLX engineering units.
- Real robot validation required for 4-zone ultrasound animation, bumper FL/FR mapping, STOP/START/HOME/UNLOCK manual factory test completeness, model gating and rain sensor transitions.
- Cloud remote full raw diagnostic stream, new unknown AGLX record IDs and additional high-risk factory tests stay research-only pending authorized access and verified transport.

## Security
- The functionality does not invoke undocumented motor commands for illustration, infer PASS from passive telemetry, or disable hardware STOP. END TASK still requires explicit operator confirmation.

---

<!-- source: RELEASE_NOTES_v0.54.2.md -->
# LUBA Service Lab v0.54.2 — END TASK + mower Wi-Fi picker (TEST)

## Wi-Fi network selection from the robot's header icon

- The header Wi-Fi icon opens a dropdown with **the mower's own BLE Wi-Fi scan**. The scan comes from firmware's `DevNet.toapp_wifiscan`, not Windows' Wi-Fi adapter.
- Select a discovered 2.4 GHz-capable SSID, enter its password in a masked box, and click **Подключить робот к Wi-Fi**.
- OEM protobuf commands: `DevNet.todev_wifiscan` (field 34, request id), `DevNet.todev_wificonnect` (field 32, WPA password and station mode), with `toapp_wifiscan` (35) and `toapp_wificonnect` (33) responses.
- The device's firmware reports connection codes (success, incorrect password, AP missing and so on). The app also tries to check the current robot-reported Wi-Fi status/SSID after success. **A positive BLE write alone is never reported as successful network connection**.
- **Sensitive-data safety**: the outgoing Wi-Fi connection packet containing the password is never added to the application's TX HEX capture or logs. The password is cleared from the UI after each attempt, not saved in the application.
- BLE is required for scanning/provisioning; a PC's list of access points is never misrepresented as robot-discovered networks. Some older models/firmwares may not support the documented ESP command; show timeout instead of inventing results. LUBA 2 is a 2.4 GHz Wi-Fi device.

## END TASK — isolated test button at bottom of Electronics

- Added **END TASK** at the bottom of `Электроника` **only**; the rest of the proposed Electronics redesign and removal of the MamoSuite tab are still queued and NOT included in this version.
- Uses `NavTaskCtrl(type=1, action=4)`, as found in OEM MamoSuite and corroborated by the independent PyMammotion cancellation command. `action=5` remains the separate PARK command.
- Requires an explicit operator confirmation warning about ending an in-progress mowing task. Blocks execution in read-only mode, when disconnected, or during active drive/cutter/auto-map test control.
- Separately reports the raw navigation ACK and **actual subsequent robot task/status telemetry**; if a fresh idle/docked state transition is not shown it reports INCONCLUSIVE instead of claiming END TASK succeeded.
- Nothing auto-parks, starts blades, deletes history or auto-executes this command.

## Verification scope

- Compile/build and source/protocol tests must pass on Windows CI before deployment.
- **First live hardware test still required** for target mower firmware, Wi-Fi scan/provisioning interoperability, navigation controller ACK and work-state transitions.
- The Wi-Fi command schema was cross-checked against `mikey0000/PyMammotion` `proto/dev_net.proto` and `mammotion/commands/messages/network.py`. OEM app supports Wi-Fi network selection, while precise model variants are hardware-dependent.

---

<!-- source: RELEASE_NOTES_v0.54.1.md -->
# LUBA Service Lab v0.54.1 — MINI-removal and staging cleanup

## ChatGPT ZIP preparation
- Source TAR, TAR.ZST and ZIP entries under userdata/log/mini are excluded before extraction to staging, with a second filesystem filter as defense in depth.
- All excluded entry counts and uncompressed byte totals are reflected in PACKAGE_MANIFEST.json and the UI.
- Prepared ZIP files must pass post-write checks for MINI-free entry paths, preserved FULL log paths/lengths, and required manifest/charging forensic files. Multipart parts are checked separately.
- Supported nested archive containers containing another MINI path fail explicitly; no false success is reported.
- Only MINI payload is filtered, all other original data is preserved. Large results continue to split into uploadable parts.

## Large source archive retention policy
- The app-owned incoming TAR.ZST source is removed only after successful prepared ZIP verification.
- If preparation fails or is cancelled, source is preserved and its path shown.
- Full EXPORT FULL ARCHIVE, Desktop originals and other user-managed files are never deleted as a side effect.

## Regression coverage
- Synthetic real .tar.zst fixture includes userdata/log/mini and normal userdata/log/full journal files.
- A second test covers source ZIP.
- Both execute the actual archive packager and confirm MINI removal, byte counts and retention of non-MINI entries.
- Windows CI runs these tests before publishing.

Note: real customer archive Luba-VPSWU693 has not been supplied; live exact-file acceptance requires the technician to verify produced ZIP.

---

<!-- source: RELEASE_NOTES_v0.54.0.md -->
# LUBA Service Lab v0.54.0 — Service Forensics

## Prepared robot log archives: keep all main logs, split safely

- One-click **PREPARE ZIP <512 MB** continues to download the robot's official full archive and remove **only MINI** payloads. Full original export remains available and unchanged.
- If the final ZIP would be >=500,000,000 bytes, the new packager deletes that oversized output and creates **multiple ZIP parts** instead of rejecting the data, each verified below 500,000,000 bytes on disk. No extra source files are removed.
- Each ZIP part contains `PACKAGE_MANIFEST.json` with the part index, original relative paths, exact byte offsets and fragment numbers for lossless reconstruction of source files larger than the safe per-part limit. All parts must be uploaded to ChatGPT together.
- Includes `CHARGING_FORENSIC.json` — **OFFLINE SNAPSHOT**, computed only from original internal process lines in the downloaded archive, never from local BLE TX/RX or simulated messages.
- Preserves `CHATGPT_STARTER.txt` and displays every part's exact path/size inside Service Lab. No automatic browser, Explorer or clipboard action.

## Charging Failure Analyzer — original archived process evidence

- Scans `mcu_system*.txt`, `system_io*.txt`, `navigation*.txt` for the original lines and timestamps of charging exits/entries, retries, docking, planned departure, full charge and operator reboot.
- Builds a bounded event ledger with relative path, line number and available original robot-local time, paired `st_charges=2 → 0` intervals, short-interval counts and evidence labels.
- Emits uncertainty when event caps are reached, source clock is unavailable or observed state cannot establish actual positive BMS charge current. **Not** a definitive hardware/board fault verdict.
- The report remains embedded in the user-prepared ZIP, not presented as a newly verified live internal text-log channel.

## MamoSuite 2.10.1.0 error metadata

- Adds **726 exact-matching manufacturer annotations** from the APK as a second embedded data set; does not overwrite the 741 existing app error definitions.
- Each annotation preserves original English/Chinese meaning/remedy, raw module/level/show fields and productKeys, when available.
- Selected history error now shows module/level as RAW and manufacturer meaning. Model-scoped advice is withheld until compatible productKey is validated. Code 0 ('Request succeeded') is omitted; 15 app-only error codes remain intact.

## Complex test: begin docked, undock before first PARK

- From a physical robot already on the station, START now confirms fresh dock evidence, runs the existing guarded service-wheel exit, waits for observed dock/charge state clearing, **then** issues the already-supported PARK command. The first cycle follows the same sequence as later cycles.
- Waits for return telemetry and sustained dock/charge evidence; no inferred state is considered a firmware internal log. Preserves STOP and safe wheel-motor cleanup after failure or cancellation.
- Requires **real robot validation** (first cycle, repeated cycles, return-state variations, telemetry freshness). A green build is not field validation.

## Unimplemented / not confirmed

- Direct live Linux `mcu_system`/navigation process-log streaming by ordinary BLE remains unsupported by the available proof. No SSH unlocking, debug_enable toggling, guessed service opcodes or app TX/RX monitor was added.
- Previous research notes and safe offline firmware decoder stay in the planning branch; there is no need to package large firmware images or third-party service binaries with this application.

---

<!-- source: RELEASE_NOTES_v0.53.1.md -->
# LUBA Service Lab v0.53.1

## One-click upload archive — strip MINI, verify real size

This release simplifies the ChatGPT-log workflow exactly around the 512 MB upload limit.

### Connected robot workflow
Press **PREPARE ZIP <512 MB**:
1. Service Lab downloads the full service archive from the connected robot into app-local temporary storage.
2. No source-file picker and no destination-folder dialog are shown.
3. The source archive is unpacked locally.
4. Payloads whose path/file token is **MINI** are removed.
5. Everything else is repacked into one ZIP with original relative paths preserved.
6. The ZIP is closed and its **actual on-disk size is checked**.
7. A prepared file is accepted only when it is below the safe 500,000,000-byte ceiling, leaving headroom under 512 MB.
8. The large temporary source archive is deleted after successful preparation.

### Important size behavior
- The application no longer trusts an estimated/uncompressed size.
- Size is checked only after the final ZIP has been completely written and closed.
- If the final ZIP is still >= 500,000,000 bytes, it is deleted immediately and the UI reports the real size and how much MINI data was removed.
- An oversized package is never presented as ready for upload.

### What is removed
- The compact workflow removes **only MINI payload paths/files**.
- It does not sample log lines, remove arbitrary diagnostic nodes, or perform the previous broad "main-log" filtering.
- Remaining source files are repacked as-is, preserving relative paths.
- A tiny `PACKAGE_MANIFEST.json` records source size, removed MINI paths/bytes and the upload limit.
- `CHATGPT_STARTER.txt` remains inside the ZIP with the deep forensic instructions for:
  - all-node inventory;
  - BOOT / WORK / DOCK / CHARGE / SERVICE / RECOVERY sessions;
  - exact timestamp correlation;
  - ±1 s / ±5 s / ±30 s / ±5 min event windows;
  - baseline/min/max/median and state transitions;
  - PRECURSOR → TRIGGER → PRIMARY EVENT → SECONDARY EFFECT → RECOVERY chains;
  - timestamp + session + source file + node evidence;
  - PASS/WARNING/FAIL/NO DATA coverage and root-cause ranking.

### No automatic external UI
- Service Lab does **not** open ChatGPT.
- Service Lab does **not** open Explorer.
- Service Lab does **not** copy a prompt to the clipboard.
- The "prepare from an existing archive" file-picker workflow was removed from the visible UI.
- The final path and size are shown directly inside Service Lab.

### Full raw export remains separate
**EXPORT FULL ARCHIVE** remains available separately.
That button keeps the original archive unchanged and still lets the user choose the destination folder.

---

<!-- source: RELEASE_NOTES_v0.53.0.md -->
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

---

<!-- source: RELEASE_NOTES_v0.52.2.md -->
# LUBA Service Lab v0.52.2

## AI Diagnostics — automatic continuation after max_output_tokens

This release fixes the live v0.52.1 failure where a forensic stage could end with:

`status=incomplete · reason=max_output_tokens`

For reasoning models, `max_output_tokens` covers visible answer tokens **and reasoning tokens**, so an otherwise valid forensic stage can exhaust its response budget before it has emitted the complete ledger.

### Automatic continuation
- `incomplete / max_output_tokens` is no longer treated as a fatal AI error.
- Service Lab preserves any text already emitted by the response.
- The same forensic stage is automatically continued up to five times.
- Isolated forensic stages use the Responses API `previous_response_id` chain.
- Stages running inside the main Conversation continue through the same Conversation state.
- Continuations are instructed not to repeat completed sections and to resume from the exact point of interruption.
- Text and token usage from all continuation chunks are merged into one logical stage result.
- TPM retry/backoff remains active independently for every continuation.

### Smarter output budgeting
The model remains **GPT-5.6 Sol with high reasoning** on every stage.

What changes is only visible-output verbosity:
- archive-part forensic extraction: **low verbosity**;
- hierarchical merge: **low verbosity**;
- global timeline/correlation dossier: **medium verbosity**;
- final service diagnosis: **high verbosity**.

This preserves reasoning depth while spending output on timestamps, evidence, sessions and node correlations rather than repeated prose.

Output budgets were also raised:
- per archive part: 12,000 tokens;
- merge block: 14,000 tokens;
- global dossier: 20,000 tokens;
- final diagnosis: 24,000 tokens plus automatic continuation when required.

### Forensic quality rules
Intermediate ledgers now explicitly require the model to:
- programmatically process relevant files before writing narrative;
- cover every node present, including normal/counterevidence channels;
- preserve source + session + exact timestamp + code/state/value evidence;
- aggregate repeated events by count/range/intervals while retaining representative timestamps;
- avoid repeating the same fact across sections;
- preserve precursor chains and temporal ordering.

The global/final stages explicitly require:
- session timelines for boot/work/dock/charge/service/recovery;
- node-by-time correlation around major events;
- PRECURSOR → TRIGGER → PRIMARY EVENT → SECONDARY EFFECT → RECOVERY chains;
- false leads/counterevidence;
- repair-target checks that distinguish the root cause from secondary symptoms.

### Progress UI
When a response budget is exhausted the progress panel now shows an automatic continuation state instead of **AI ERROR**. The current forensic stage continues without restarting the archive download or already completed parts.

---

<!-- source: RELEASE_NOTES_v0.52.1.md -->
# LUBA Service Lab v0.52.1

## AI Diagnostics — forensic multi-stage analysis

v0.52.1 replaces the previous "attach every archive part to one huge response" workflow.

The v0.52.0 large-archive repackager remains unchanged, but the prepared parts are now analyzed **sequentially** so one request no longer tries to ingest all 10–20 archive parts at once.

### Stage 1 — forensic analysis of every archive part
Each package part is uploaded and analyzed independently with GPT-5.6 Sol / high reasoning / Code Interpreter.

For every part the model is explicitly required to build:
- complete file inventory and time range;
- clock/timezone notes;
- boot/reboot, work/mowing, idle, charging/docking, service/factory-test and reconnect/recovery sessions;
- node coverage for every subsystem present, not only failures;
- numeric min/max/median, state transitions, peaks and drops;
- exact error/event timestamps;
- before / at-event / after context;
- counterevidence / normal behavior around failures;
- a chronological event ledger;
- cross-node correlations.

The mandatory subsystem inventory includes:
- Battery/BMS;
- Charging / station / IR / Charge IC;
- Main board;
- Drive board / power;
- LF/RF/LB/RB wheel motors;
- left/right/sub cutter;
- lift;
- GNSS / RTK / LoRa;
- VIO / INS / IMU;
- LiDAR;
- camera;
- ultrasonic / bumper / rain;
- BLE / Wi-Fi / 4G;
- Linux / CPU / RAM / storage;
- firmware / PDT / connectivity / error history.

### Stage 2 — global session/time correlation
The individual part ledgers are merged into a **GLOBAL FORENSIC DOSSIER**.

The AI must:
- align clocks and detect offsets using common events;
- merge local session IDs into global BOOT/WORK/CHARGE/DOCK/SERVICE/RECOVERY sessions;
- de-duplicate only true duplicates;
- preserve independent repeated events;
- correlate subsystems in ±1 s, ±5 s, ±30 s and ±5 min windows where data supports it;
- calculate recurrence intervals, duration, counts and ordering;
- build a complete node coverage matrix;
- keep normal neighboring behavior as counterevidence;
- generate causal candidates with evidence for and against, without jumping directly to a final cause.

If the combined part ledgers are still too large, Service Lab performs an additional hierarchical merge in groups of six before the global timeline stage. This keeps the final request bounded without discarding timestamps/session evidence.

### Stage 3 — final diagnosis
Only the compact global forensic dossier is passed into the main AI conversation for the final service report.

The final report must include:
- verdict;
- data/node coverage;
- global session map;
- exact event chronology;
- PASS / WARNING / FAIL / NO DATA subsystem table;
- quantitative statistics and recurrence;
- cross-node correlation matrix;
- causal chains and root-cause ranking;
- HIGH/MEDIUM/LOW confidence;
- evidence FOR and AGAINST every candidate;
- exclusions based on normal behavior;
- optimal checks before replacement;
- AFTER REPAIR validation;
- remaining uncertainty.

This design preserves the detailed forensic reasoning while avoiding the previous single huge model request.

## TPM rate-limit handling

The v0.52.0 workflow could reach OpenAI TPM limits near the end of a large analysis because all archive parts were attached to one response.

v0.52.1:
- analyzes one archive part per model request;
- spaces independent part analyses slightly;
- detects TPM/rate-limit failures;
- reads the API's suggested retry delay when present;
- automatically waits and retries up to 8 times;
- shows **TPM LIMIT · WAITING** in the progress UI instead of immediately failing the whole analysis;
- gives a clean service message if the TPM bucket still does not recover after all retries.

The raw OpenAI organization identifier is no longer needed for the service workflow.

## Follow-up questions

After the final report, follow-up chat uses the forensic dossier already stored in the main conversation.

The application no longer re-attaches all original archive parts for every follow-up question, avoiding another large TPM spike.

## Progress stages

The existing progress bar now reflects the deeper workflow:
1. robot archive download;
2. extraction / repackaging;
3. upload part N/M;
4. FORENSIC PART N/M;
5. optional FORENSIC LEDGER MERGE;
6. GLOBAL TIMELINE;
7. FINAL DIAGNOSIS;
8. COMPLETE.

## Evidence rules

No subsystem is marked failed only because data is missing.
Correlation is not promoted to causation without temporal ordering.
Clock differences, missing files, unavailable channels and unparsed formats remain explicit limitations.

---

<!-- source: RELEASE_NOTES_v0.52.0.md -->
# LUBA Service Lab v0.52.0

## AI Diagnostics — large archive repackaging

- Connected-robot AI analysis still starts from the real service archive downloaded from the robot.
- Archives larger than the OpenAI single-file limit are no longer rejected just because the original archive is over 500 MiB.
- Service Lab now prepares a local AI package before upload:
  - safely extracts ZIP, TAR, TAR.GZ and TAR.ZST/ZST sources;
  - removes byte-identical duplicate files;
  - excludes obvious media/executable/core-dump payloads from the AI log package while recording every skipped item in the manifest;
  - splits oversized individual files losslessly into numbered segments;
  - repacks diagnostic data into multiple ZIP parts with a target of roughly 10 parts and a hard per-part safety ceiling below the API limit;
  - writes `AI_PACKAGE_MANIFEST.json` into every part so Code Interpreter can treat the parts as one original service archive and reconstruct segmented files when required.
- AI parts are uploaded sequentially to the same OpenAI conversation and attached to the Code Interpreter analysis.
- The AI prompt explicitly requires all package parts to be inspected before a final diagnosis.
- Temporary local AI staging data is deleted best-effort after the parts have been uploaded/analyzed.
- OpenAI HTTP operations no longer use the old fixed client timeout; cancellation is controlled by the user/session cancellation token.

## AI staged progress UI

The AI page now shows a full-width progress area with:
- current stage;
- overall percentage;
- detailed current operation;
- determinate progress where real progress is available;
- indeterminate activity while the robot/OpenAI is preparing or processing.

Stages include:
1. preparation;
2. robot archive download;
3. OpenAI conversation creation;
4. archive extraction;
5. diagnostic-data selection;
6. repackaging;
7. AI package ready;
8. upload part N/M;
9. start AI analysis;
10. OpenAI queued / analyzing;
11. final report generation;
12. complete.

Robot archive transfer bytes are bridged into the AI progress indicator, so a large download no longer appears frozen.

## Manual robot log archive export

- Added **Export robot log archive** directly on the AI Diagnostics page.
- The operator chooses the destination folder before transfer.
- The full original service archive is downloaded from the connected robot and saved to the selected folder.
- Manual export does **not** start OpenAI and consumes no AI tokens.
- The same download progress area shows transfer state and completion path.

## Safety / evidence

- Repackaging never invents diagnostic values.
- Exact duplicate removal is byte-identical only.
- Large files are split losslessly and mapped in the manifest.
- Skipped media/executable/core files remain listed in the manifest so the AI report can disclose that they were not inspected.

---

<!-- source: RELEASE_NOTES_v0.51.2.md -->
# LUBA Service Lab v0.51.2

## Live validation — LUBA 3 VA32XZEJ · 2026-10-08

This release is based on the second long v0.51.x live capture and focuses on LUBA 3 battery diagnostics plus factory-test timing.

### LUBA 3 battery / BMS
- Confirmed that the battery itself is live and readable on VA32XZEJ through MessageBus **130/46**.
- The live packet identifies the BMS as **BmsBwCd6S5P** and provides pack voltage, signed current, SOC and charge state.
- Added a dedicated **BW 6S5P · LUBA 3** BMS family profile. The identifier alone does not imply cells, temperatures, SOH or cycle count.
- Confirmed that this firmware accepts PDT battery module **53** but does not return the detailed `pdt_data` expected by older BMS generations.
- Detailed BMS now waits for a real BMS payload instead of treating the request echo/ACK as data.
- On LUBA 3, when type 53 yields no detailed payload, Service Lab tries the MamoSuite legacy read-only battery enum **PDT_INFO 2** once as a discovery fallback.
- If neither path yields useful detailed data, background detailed-BMS polling is suppressed for the remainder of the BLE session. Manual **Refresh detailed BMS** resets the suppression and retries discovery.
- Standard 130/46 battery telemetry remains active regardless of detailed-BMS support.
- The Battery page explicitly states when the LUBA 3 detailed channel is unavailable instead of showing the entire battery as missing.
- Live **130/9 Charging Information** now also appears in the Battery charge path card: charger→IC V/A and IC→battery V/A.
- Missing cell voltages, temperatures, SOH and cycles remain NO DATA; no values are estimated or fabricated.

### Factory lift tests
- Live testing proved 130/43 lift control/telemetry is functional, but an 8-second test window was too short for a full 70→25 mm or 25→65 mm travel.
- Lift factory tests now receive a **25-second** evidence window.
- Other motion tests retain a shorter bounded service window.
- Cleanup still runs in `finally` so lift/wheel/cutter stop/disable commands are preserved on success, failure or cancellation.

### Chassis / IR / bumper
- Chassis roll and pitch 130/92 are live-confirmed on VA32XZEJ; the capture produced values inside the MamoSuite 4…15 factory interval.
- Charging-station IR 130/6 remains multipart and returns channel-specific RSSI/statistics/pass fields.
- Front bumper 130/0 transitions remain live-confirmed.

### Rain and ultrasonic
- The LUBA 3 rain command can return the explicit text **rain test fail**. This is now classified as a real FAIL instead of INCONCLUSIVE.
- Explicit `ULTRA_RESULT:FAIL` and `UltrasonicTest:FAIL` are also treated as actual failures.
- PDT_INFO 4 value **65535** for ultrasonic channels is displayed as **65535 RAW** / special-limit value and is never rendered as a physical distance.

### Still under live validation
- 130/10 C/N0 on this test setup did not return the expected named C/N0/satellite payload.
- Some HM442/LUBA 3 LiDAR factory commands returned no useful payload or scalar values outside the APK-defined criteria.
- 130/41 ultrasonic service test did not yet return the expected `ULTRA_RESULT` payload in this capture.
- These paths remain conservative: no alternate command or PASS state is invented without live evidence.

---

<!-- source: RELEASE_NOTES_v0.51.1.md -->
# LUBA Service Lab v0.51.1

## Live validation — VA32XZEJ · 2026-10-08

This maintenance release updates the MamoSuite 2.10 service runner from real v0.51.0 capture evidence.

### Multipart MamoSuite responses
- MamoSuite factory commands can return an empty/acknowledgement MessageBus packet first and useful service data in later packets.
- The service runner now keeps a target-aware multipart collector keyed by command, sub-command and expected response sender.
- Empty ACK packets no longer terminate a factory test.
- Useful response chunks are accumulated before the verdict is calculated.

### Correct evidence states
- Missing required fields no longer become an automatic **FAIL**.
- Results now distinguish:
  - **PASS** — complete evidence satisfies the MamoSuite rule;
  - **FAIL** — required evidence exists and violates a confirmed rule;
  - **INCONCLUSIVE** — some evidence exists but the complete criterion is not available;
  - **NO DATA** — no useful response was collected.
- Multi-rule numeric tests no longer reuse a single scalar as if it satisfied several named fields.

### Motion tests
- Wheel, cutter, lift and scoped sub-cutter factory tests now wait for physical telemetry instead of executing SET → GET → DONE almost immediately.
- Motion tests receive a short physical settling interval before the first measurement.
- Cleanup remains guaranteed in the existing finally path.

### IR channel verdict
- Charging-station IR LEFT now requires exactly `ir0_pass:pass`.
- Charging-station IR RIGHT now requires exactly `ir1_pass:pass`.
- A PASS from one IR channel can no longer accidentally make the other channel pass.

### Connect Checking / PDT_INFO 54
VA32XZEJ returned an extended generation-specific 20-module set:
- PDT_4G
- PDT_4G_HUB
- PDT_WIFI
- PDT_IMU
- PDT_CAMERA
- PDT_LIDAR
- PDT_LIDAR_FUNC
- PDT_MCU
- PDT_IR
- PDT_BMS
- PDT_DEVICE_RTK
- PDT_LEFT_MOTOR
- PDT_RIGHT_MOTOR
- PDT_CUTTER_MOTOR
- PDT_LORA
- PDT_FRONT_BUMPER
- PDT_CHARGE_IC
- PDT_LEFT_PROTECT_KEY
- PDT_RIGHT_PROTECT_KEY
- PDT_LIFT_MOTOR

These rows are now first-class Connect Checking cards. The older 13-row set remains supported; module absence is not interpreted as FAIL.

### Additional live observations retained for testing
- 130/0 front-bumper channels are live-confirmed on VA32XZEJ.
- 130/9 returned real charging voltages/currents when docked.
- 130/6 IR is confirmed multipart.
- 130/10 C/N0, 130/41/42 ultrasonic, 130/47 rain, 130/92 chassis angle and model-scoped LiDAR tests remain subject to further live validation where this capture did not provide the complete expected payload.

---

<!-- source: RELEASE_NOTES_v0.51.0.md -->
# LUBA Service Lab v0.51.0

## MamoSuite 2.10 Service Lab

This release turns the reverse-engineered MamoSuite 2.10.1.0 service configuration into a model-aware test laboratory. Command identity now preserves command, sub-command, receiver/target, payload and product scope instead of assuming that every `130/x` means the same thing on every mower.

### Runnable MamoSuite tests
- Complete 51-entry `funtion_test_config.json` source catalog is preserved in the UI. Safe/known mappings are runnable; unresolved or potentially mutating entries stay CATALOG ONLY until their model scope is proven.
- The separate `function_test_group_pool.json` is also retained as an UNMAPPED reference instead of guessing that its reused command IDs belong to current LUBA generations.
- GNSS satellite C/N0: 130/10, factory rules `cno avg >= 43` and `car satelites >= 90`.
- Front bumper left/right/center transition tests using official 130/0 fields.
- Per-port ultrasonic service tests using 130/41. MamoSuite contains two source variants: tuned payloads in `funtion_test_config.json` and generic 60–70 cm payloads in `funtion_test_group.json`; Service Lab preserves both instead of silently reconciling them.
- 1000-cycle ultrasonic durability test using 130/42, with both source variants retained. This remains a separate MOTION test and is never part of automatic polling.
- Rain sensor test using 130/47 with `rainSet 1`, MamoSuite range 0..0.8 and guaranteed `rainSet 0` cleanup.
- Chassis roll/pitch service tests using 130/92 with 4..15 factory range and `off_check` cleanup.
- 230-family lift safety trigger test with `keySet -> 130/95 -> keyClr`.
- Charging information/status, station temperature and station IR service tests. Both MamoSuite charge-limit variants are retained: the stricter function-config limits and the wider function-group limits.
- Button/safety-key/lift-trigger transition tests plus MamoSuite factory wheel, cutter and lift-motion checks with source thresholds.
- Model-scoped LiDAR sleep, EEPROM, temperature, PPS/sync, zero-angle and UART tests for the HM431 / 232 / HM442 / HM432 flows found in the APK.
- HM432 sub-cutter test is represented separately from LiDAR despite reusing 130/110, because its receiver and payload are different.

### Safety
- READ-ONLY tests can be run as a batch.
- MANUAL tests show the required technician interaction first.
- MOTION tests require the existing actuator safety confirmation dialog.
- Potentially mutating after-sale endpoints such as unbind, upgrade and upload remain CATALOG ONLY.

### Electronics
- Existing fast passive ultrasonic and bumper polling remains available.
- Official MamoSuite LEFT/MID/RIGHT ultrasonic and LEFT/CENTER/RIGHT bumper tests are available directly from the Electronics screen.
- The 1000-cycle ultrasonic test is explicitly marked as a motion hazard and cannot enter the fast polling loop.

### MamoSuite knowledge catalog
- Full PDT module symbol catalog, including MAIN/BACKUP BMS, PMU, SC8815, front bumper, LiDAR/LiDAR function, charge IC and cutter2.
- Full service-check point (SCP) catalog.
- Full QC test identifier catalog.
- After-sale endpoint catalog with read-probe vs catalog-only separation.
- Battery curve profiles from the APK retain their 100-point count and RAW X/Y extents as reference metadata; their X-axis physical semantics remain deliberately unassigned until live validation.

### Product profiles
- Embedded LUBA 4 AWD 3000 / 5000 / 10000 and LUBA 4 Pro AWD 3000 profiles are represented as APK-derived service reference profiles.
- MamoSuite lift/path/speed limits are displayed as reference data without claiming commercial availability.
- HM442 9.4 Ah is added to battery capacity matching.

### After-sale read data
- Remote profile loading now also attempts device activation-time and bind-status endpoints.
- A generic experimental endpoint probe is available only for read-oriented MamoSuite paths and requires the existing Mammotion Service authorization.

---

<!-- source: RELEASE_NOTES_v0.50.0.md -->
# LUBA Service Lab v0.50.0

## AI Diagnostics — robot archive first

- **Analyze connected robot** no longer sends the current live diagnostic snapshot/capture to AI.
- The application first requests and receives the real service archive from the connected LUBA through the existing local log receiver, validates that the downloaded file exists and is non-empty, and only then starts the OpenAI session.
- If archive download fails or is cancelled, the OpenAI analysis is not started.
- Selected local archives continue to use the same archive-analysis path.
- AI analysis uses GPT-5.6 Sol with Code Interpreter and the existing Mammotion/LUBA evidence rules.

### Long-running analysis reliability
- Responses now start in OpenAI background mode and are polled by response ID until completion.
- A long analysis is no longer represented as a user cancellation merely because one foreground HTTP request exceeded the previous waiting window.
- Explicit user cancellation and transport/timeout failure are reported separately.
- Best-effort Responses cancellation is sent when a real local cancellation occurs.

### Cost / usage visibility
- Completed archive analyses show archive size, elapsed time, input tokens, output tokens and total tokens.
- Model, Code Interpreter usage, response ID, source size and elapsed time are appended to a local AI usage JSONL history for real-world cost testing.

## Notifications

- Replaced the warning-triangle presentation with a round unread badge.
- The unread count is centered inside the badge and displays **99+** above 99.
- Opening Notifications marks the current events as read and clears the unread badge without deleting notification history.
- New robot notifications after that increment the unread counter from zero.
- Robot-tab unread status now uses unread events rather than the count of currently active faults.

## Electronics service checks

### Ultrasonic sensors
- Added **Repeat poll** manual refresh.
- Added **Automatic fast polling** for live service testing.
- Fast polling is serialized: a new request is not queued while the previous service probe is still running.
- Existing live PDT_INFO 4 channels remain: front-left, front-right, left and right.
- Missing data remains **NO DATA**, never an inferred hardware FAIL.

### Front bumper
- Added a dedicated front-bumper service card.
- Added manual repeat poll and automatic fast polling.
- The read-only PDT_INFO bumper response is shown as RAW until live evidence confirms field/state semantics.
- The UI does not invent FREE/PRESSED/PASS/FAIL mappings for unknown raw values.
- When ultrasonic and bumper auto-polling are both enabled, requests alternate instead of being stacked concurrently.

## Battery / BMS

- Removed the visible **PDT_INFO 53 raw table** from the Battery workspace.
- Detailed BMS collection remains enabled internally.
- Useful received values continue to populate the existing Battery cards:
  - main pack values;
  - cells and balance;
  - temperatures and protection;
  - battery resource/capacity/SOH/cycles;
  - BMS identity;
  - charge/FET/limits/AFE.
- Unconfirmed raw fields remain available internally for captures/reverse engineering instead of cluttering the service UI.

## Cutter test

- Hid the visible **Firmware Cutter PDT 25** technical panel.
- Confirmed 130/25 knife telemetry remains active internally and continues to feed the normal cutter cards, RPM/current logic and diagnostics.

## Workspace navigation

- Added vertical scrolling to the left navigation menu.
- The menu supports normal WPF wheel/touchpad/scrollbar scrolling while the main content remains independent.

---

<!-- source: RELEASE_NOTES_v0.5.1.md -->
# LUBA Service Lab v0.5.1

Исправляющий выпуск после первой Windows-сборки версии 0.5.0.

- Устранены четыре `CS0176` в обработчике сворачивания меню: значения `HorizontalAlignment` полностью квалифицированы как WPF-перечисление.
- Устранено предупреждение `CS4014`: обновление состояния циклической нагрузки подъёма теперь ожидает выполнение WPF Dispatcher.

---

<!-- source: RELEASE_NOTES_v0.5.0.md -->
# LUBA Service Lab v0.5.0

Крупное обновление интерфейса, графиков, теста разрядки и встроенного анализа логов.

## Интерфейс

- BLE-подключение перенесено в единую верхнюю строку со статусом и именем робота.
- Фиксированная панель подключения шириной 340 px удалена.
- Разделы перенесены в сворачиваемое левое меню; в компактном режиме остаются значки и подсказки.
- Повторяющиеся шапки `LUBA Diagnostic Lab` и `Синхронизация BLE` удалены из рабочих вкладок.
- Графики занимают всю свободную ширину, а панели управления колёсами, ножами и подъёмом закреплены над прокручиваемыми данными.
- Цвета текста, кнопок, таблиц, выпадающих списков и подсказок унифицированы для всех состояний.

## Графики

- Временная ось размечена с интервалом 5 минут и подписями `ЧЧ:ММ`.
- При наведении показывается точное время `ЧЧ:ММ:СС` и значения синхронизированных рядов.
- Тесты зарядки и разрядки используют отдельные шкалы тока и напряжения.

## Тест разрядки

- Одна команда запускает режущие и колёсные моторы.
- Опциональный флажок добавляет непрерывную циклическую нагрузку подъёма 25 ↔ 70 мм.
- Одна красная команда останавливает все задействованные механизмы и строит заключение.
- Добавлен синхронный график токов четырёх колёс, двух режущих моторов и подъёма.
- Выбранные прямые либо расчётные токи сохраняются в JSON-протоколе теста.

## Анализ логов

- Добавлены отдельные действия `Выгрузить и анализировать` и `Только выгрузить логи`.
- ZIP и ZST распознаются по сигнатуре, даже если загруженный файл не имеет правильного расширения.
- Исправлена обработка вложенных архивов в подкаталогах ZIP.
- Папки с вложенными ZIP/ZST анализируются рекурсивно.
- Расширено распознавание текстовых журналов и имён сессий.

---

<!-- source: RELEASE_NOTES_v0.49.0.md -->
# LUBA Service Lab v0.49.0

## AI Diagnostics

This release adds a first-class AI service engineer inside LUBA Service Lab.

### Two analysis modes
- **Analyze connected robot** — sends a structured snapshot of actually received live telemetry to GPT-5.6 Sol. If the current capture file is available, it is uploaded as supporting evidence too.
- **Choose archive for analysis** — uploads the selected ZIP/ZST/TAR/JSONL/log file to OpenAI and gives it to Code Interpreter for programmatic inspection.

### Full AI reasoning
The app does not perform the final diagnosis locally. It collects evidence and the AI performs the complete engineering analysis:
- confirmed facts vs hypotheses vs unknowns
- key-event timeline
- subsystem analysis
- correlations
- root-cause ranking
- what is excluded / not confirmed
- next service checks
- pre-replacement validation
- after-repair validation

The embedded diagnostic instructions preserve Service Lab rules such as NONE != FAIL, network OFFLINE != hardware failure, raw-unit uncertainty, charging/BMS separation, 4G/IR/Charging common-module correlation, moisture/corrosion multi-fault pattern and wheel-motor/drive-board interaction.

### Archive analysis with Code Interpreter
Files are uploaded with purpose **user_data** and a 24-hour expiration. GPT-5.6 Sol receives them through the Responses API Code Interpreter container and is instructed to unpack archives, search all relevant logs, calculate counts/intervals/min/max/median and inspect context around key events.

### Follow-up chat
After the initial report the technician can continue asking questions in the same OpenAI Conversation. The archive remains attached to Code Interpreter for follow-up questions.

### API key
The repository contains only a placeholder. During GitHub Actions build, repository secret **OPENAI_API_KEY** is inserted into source immediately before compilation, so the produced EXE contains the key while the key is not committed to Git history. If the secret is absent, the application still builds but AI Diagnostics reports that the key is missing.

### Model
- OpenAI Responses API
- GPT-5.6 Sol
- reasoning effort: high
- Code Interpreter enabled

---

<!-- source: RELEASE_NOTES_v0.48.0.md -->
# LUBA Service Lab v0.48.0

## UI cleanup requested from field use

This release removes technical/duplicate panels from the normal service workflow while keeping their decoding/logging paths available internally.

### Motor tests
- Wheel test: hides **Firmware Wheel PDT 24** panel.
- Cutter test: hides the separate **PDT_INFO 4 cutter group state** line; the useful knife test/RPM-current panel remains.
- Lift test: hides **Firmware Lift handler** panel.
- Charging test: hides **Firmware charging diagnostics** panel. Confirmed station temperature remains visible in the normal charging temperature card.

### Electronics
- Hides **Confirmed module responses**.
- Hides **Firmware BMS**.
- Hides **Maintenance / Usage**.
- Hides **Firmware sensors / chassis**.
- Hides **Telemetry performance**.
- Hides all Electronics charts for now.
- Adds a dedicated **Ultrasonic Sensors** card with Front Left / Front Right / Left / Right RAW values from live-confirmed PDT_INFO 4.
- Existing useful MCU/IMU/network cards remain.

### MamoSuite Connect Checking
The old technical table is replaced by compact service cards:
- node number
- node name
- direct MamoSuite hardware status
- circular indication:
  - green = PASS
  - red = FAIL
  - yellow = NONE / N/A / NO DATA / unresolved

RAW, live/function details and timestamps remain in diagnostics/logging but are no longer shown in the main Connect Checking view.
Internal generic RX labeling is normalized to **TELEMETRY RX**.

### Battery / BMS
Battery becomes the single normal UI location for useful BMS data previously duplicated in Electronics/Firmware BMS.

Visible cards now cover:
- main pack values: SOC, voltage, current, power, charge state
- cells and balance
- temperatures and protection
- battery resource: cycles, design capacity, measured/remain capacity, native SOH when available
- BMS identity: profile, FW/HW, ChemID, SocBQ, battery firmware ID
- charge/FET/limits: CFET/DFET, charge/discharge limits, charge voltage, flags, AFE V/I
- full PDT_INFO 53 RAW table remains available in the Battery section

The Battery live chart is hidden for now; parsing and logging remain intact.

---

<!-- source: RELEASE_NOTES_v0.47.1.md -->
# LUBA Service Lab v0.47.1

## Live Connect Checking validation · Luba-VS57GPQ8 · 2026-10-07

The first real v0.47 capture confirmed the exact MamoSuite connection test.

- `PDT_MOD_CONNECTIVITY = PDT_INFO 54` — live confirmed.
- The test takes about **5.63 s** on VS57GPQ8, so the timeout is now 8 s.
- The response is one PDT data container containing 13 repeated `PDT_*` rows:
  - PDT_4G
  - PDT_4G_HUB
  - PDT_WIFI
  - PDT_CAMERA
  - PDT_MCU
  - PDT_IMU
  - PDT_IR
  - PDT_BMS
  - PDT_DEVICE_RTK
  - PDT_LEFT_MOTOR
  - PDT_RIGHT_MOTOR
  - PDT_LORA
  - PDT_ENCODER
- The speculative 54–59 sweep has been removed.
- Connect Checking now displays the exact MamoSuite PASS / FAIL / NONE result set.

## Decoder fix

v0.47.0 preserved only the first repeated dataMsg in a PDT_INFO data container after the new per-item state work. v0.47.1 preserves **all repeated field-1 dataMsg rows**, which also restores full PDT_INFO 4/7/9/60 decoding.

## Additional live-capture correction

MessageBus sub 6 is context-sensitive. A response starting with `mcu-data:` is now classified as **MCU Data**, not as Charging Station IR Alignment. This prevents guided MCU diagnostics from being shown as station-IR telemetry.

## VS57GPQ8 result captured

- 4G: FAIL
- 4G Hub: FAIL
- Wi-Fi: PASS
- Camera: PASS
- MCU: PASS
- IMU: PASS
- IR: NONE
- BMS: PASS
- RTK: PASS
- Left Motor: PASS
- Right Motor: PASS
- LoRa: PASS
- Encoder: PASS

---

<!-- source: RELEASE_NOTES_v0.47.0.md -->
# LUBA Service Lab v0.47.0

## MamoSuite Connect Checking

- Replaced the visible legacy **Connection Status** card matrix with a MamoSuite-style **Connect Checking** table.
- Hardware status and live/functional evidence are now deliberately separate:
  - **HARDWARE** = direct MamoSuite/PDT connectivity result (`SCP_*`).
  - **LIVE / FUNCTION** = Service Lab telemetry, network state, or active functional-test evidence.
- Network OFFLINE no longer means that the Wi-Fi/4G hardware module failed.
- A successful direct Connectivity response marks unreported nodes as **N/A**, never as FAIL.

## Read-only Connectivity discovery

- Added read-only discovery for MamoSuite `PDT_MOD_CONNECTIVITY`.
- MamoSuite places Connectivity after Battery=53 and before RTK_AGC=60; type 54 is the primary candidate but is not treated as proven until a real robot returns `SCP_*`.
- Service Lab safely probes PDT_INFO types **54–59** and accepts only a response containing `SCP_*` fields.
- Per-item PDT_INFO `data_state` is preserved losslessly. Unknown state semantics are displayed as **RAW STATE**, not guessed as PASS/FAIL.
- The check runs once automatically after PDT initialization and can also be started manually.

## MamoSuite hardware rows

The table includes direct rows for modules (4G/Wi-Fi/Camera/LiDAR/GNSS/LoRa/IMU), BMS/PMU/charging-chip links, MCU/sensors, IR/rain/ultrasonic/wheel sensors, wheel/cutter/lift/collection/unloader motor connectivity, and MCU log/data checks.

## Safety

Connect Checking is read-only. No 4G power-toggle or actuator command is used by this test.

---

<!-- source: RELEASE_NOTES_v0.46.0.md -->
# LUBA Service Lab v0.46.0

## MamoSuite 2.10.1.0 integration

- Added the Mammotion persistent error-ring layout used by `systemUpdateBuf` / `SYSTEM_ERR_CODE_ID=2`: buffer metadata is separated from repeated `[error code, Unix timestamp]` pairs.
- Repeated occurrences of the same error code are preserved when their timestamps differ, matching MamoSuite **Error Code Prompt** behavior.
- Live `SYS_TOAPP_ERR_CODE` events now use the error catalog title/recommendation and are debounced only for near-simultaneous transport duplicates.
- The header **Notifications** popup is now a persistent robot-event journal rather than a current-active-only list. Background history is imported without toast spam and live events still toast immediately.
- Live events and their later robot-memory copies are reconciled when they refer to the same occurrence.

## Charging / station diagnostics recovered from MamoSuite

- Added read-only **IR Align 6** (`130/6`, `ir_test`) with `ir0_pass` / `ir1_pass` decoding.
- Added read-only **Charge Check 40** (`130/40`) with `success=1` decoding.
- Documented MamoSuite Charging Info 9 service limits:
  - charger → IC: **24–28 V**, **>=1.3 A**
  - IC → battery: **21–26 V**, **>=1.3 A**
- Station Temperature 68 keeps the confirmed `getChargeStationTempture` request and now uses the MamoSuite factory service range **20–50 °C** for the high-temperature alert.
- Existing conservative behavior remains: an ACK-only Charging Info response is not shown as measured voltage/current.

## Safety

The MamoSuite 4G open/close service commands discovered in the APK are intentionally **not enabled**. They toggle modem/power state and are not needed for read-only diagnostics.

## Validation

The Windows CI continues to run protocol, UI architecture, live-capture, motor-presence, restore and self-contained x64 publish checks.

---

<!-- source: RELEASE_NOTES_v0.45.1.md -->
# LUBA Service Lab v0.45.1 — disconnected motor false-PASS fix

This release corrects a critical diagnostic assumption discovered by a real technician test: the front-left wheel motor was physically unplugged while `PDT_INFO 4 fl_wheel_motor_state` still returned `1` and passive wheel telemetry still exposed the channel. Therefore neither a state value of 1 nor the mere presence of `130/24` fields can prove that a motor is physically connected.

## Electronics
- Wheel/cutter passive telemetry no longer produces green **PASS**.
- Passive motor cards use neutral **RX**: controller/channel responded, physical motor connection not proven.
- `PDT_INFO 4` motor states remain **RAW**; code 1 is explicitly documented as NOT a motor-presence indication.
- Group/native errors and actual extended error fields still surface as warnings/errors when present.

## Active wheel validation
- `wheelSet` validation now checks **LF, RF, LB and RB separately** from the same direct `wheelShow 130/24` response.
- Each wheel must provide actual measured speed feedback >= 0.05 during the active test.
- One rotating wheel can no longer make the entire wheel test pass.
- The active result is forwarded into Electronics so each wheel is shown PASS/FAIL for a short freshness window, with measured speed and RAW phase current shown as evidence.
- If any wheel does not move, startup fails safely and the error names the missing wheel(s); the existing protective STOP path remains.

## Safety / interpretation
- A driver-board state code, telemetry field presence, zero RPM while idle, or cached/default channel value is not considered proof of a connected motor.
- This test verifies motion feedback, not connector continuity or winding resistance. If firmware itself fabricates encoder speed for a disconnected motor, an additional electrical/load criterion will be needed from a new capture.
- The same passive-health rule is applied to cutter cards: RX is not a functional PASS; cutter functional validation must happen under an active knife test.

---

<!-- source: RELEASE_NOTES_v0.45.0.md -->
# LUBA Service Lab v0.45.0 — Live diagnostic update

Release type: **technician preview**. Windows x64 self-contained direct EXE. CI compilation and static protocol/UI tests do not replace physical hardware validation.

## 1. RTK and positioning
- A separate lossless PDT_INFO read-only response path preserves strings and numeric RAW state codes; each robot tab keeps its own response data.
- Verified PDT_INFO 7 reports LoRa identifier, LoRa/RTK connection/status/quality RAW codes, rover/base/co-view satellite counts.
- Verified PDT_INFO 60 reports MainL1/MainL2/MainL5; connects to existing AGC graphs with source attribution.
- Robot workspace requests these two verified modules on a slow, backoff-protected schedule; active/high-speed test sessions take priority. Manual refresh buttons are available.
- Fresh confirmed rover/base/co-view counts populate existing Field Monitor and RTK cards, with a 130-second validity window. These module state numbers are **not** reinterpreted as confirmed FIX/FLOAT or physical connection quality.
- Existing legacy extended RTK telemetry remains supplemental, not fabricated when absent.

## 2. Wheel and cutting tests
- Preserve real 130/24 LF/RF/LB/RB speeds, RAW phase currents and measured motor temperatures; real 130/25 left/right cutter RPM and phase-current channels.
- Verified PDT_INFO 4 supplies four wheel states and group-wide cutter/lift states, presented RAW until status-code interpretation is confirmed.
- DriverBoard PDT_INFO 4 is now automatically sampled on a slow ~120-second cadence (after 7-second warmup), never during an active/high-speed test.
- Electronic self-check continues to distinguish responsive telemetry from actual active actuator validation. Per-wheel passive freshness logic is retained.
- Do not invent LIVE motor/knife temperatures or individual cutter states that are not in these validated reports.

## 3. Lift electrical measurement
- Confirmed 130/43 height tracks real movement. On the reference capture 130/43 current was 0 during movement; no measured lift amperage can be claimed from that field on this firmware.
- The v0.45 UI flags 0 during movement as **UNVALIDATED RAW** rather than graphing a fake measured zero or presenting a BMS aggregate estimate as direct lift amperage.
- If a real extended motor 134/4 response arrives, its `extendedCurrent`, voltage, temperatures, status and fault fields are captured by the existing decoder. A live getter for 134/4 has NOT been confirmed; no unvalidated actuator or probe opcode is transmitted.
- Further resolution requires a synchronized real-robot RAW capture including motor movement and any actual extended 134/4 RX. There is no supportable proof of a real lift current from the supplied session.

## 4. Charging
- In the reference capture 130/9, 130/62 and 130/67 returned ACK-only, not confirmed independent charger/IR measurements.
- Do not auto-poll ACK-only charging-circuit queries. The primary charging card now uses **actual BMS pack voltage/current/SOC** and the measured station temperature (where received), explicitly without calling the BMS current a separate charger-loop current.
- If a future firmware returns real numeric charger-circuit values, display them with their independent source and RAW marking. ACK-only IR is not a functional IR sensor PASS.

## 5. Electronics decoding
- DriverBoard PDT_INFO 4: wheel/cutter/lift motor states, heartbeat, collector sensor/motor and ultrasonic readings, keeping unverified numeric code semantics and ultrasonic units RAW.
- PDT_INFO 8/9/11/12: preserve multi-word SSIDs, firmware revisions, MAC/hex IP fields, literal IMU and camera states. Prevent numeric-prefix artifacts such as converting a dotted LoRa version to 868 or a hexadecimal IP to 0.
- PDT_INFO 50 has transport-confirmed responses but the captured all-zero motor temperatures conflicted with live 130/24 temperatures: never use those zeroes to override confirmed motor temperature data.
- Unknown native system-status codes are displayed as explicit RAW numeric codes instead of generic UNKNOWN.

## 6. New Battery & BMS section
- Separate "Аккумулятор" navigation item after Electronics, isolated for each robot.
- Full grouped RAW BMS field grid with source attribution for detailed PDT_INFO 53 and lightweight 46.
- Summary cards: signed pack voltage/current/power, SOC, cycle count, six individual cell voltages and calculated cell spread (only when two or more valid cell readings exist), battery/BQ/MOS and cell temperatures, protection bits/flags, charge/voltage/current limits, available capacity/design fields.
- LIVE pack V/A/SOC/power charts append only values actually contained in incoming RX packets. Stale detailed-BMS source is explicitly shown.
- **SOH is not inferred from equal remaining and design capacities.** It appears only if the device supplies a validated native SOH value.

## 7. Transport and distribution
- Passive and active robot safety guards, multi-robot tabs, RTK/AGCL existing logic and AGLX ARCHIVE graphs remain.
- Added sanitized protocol regressions for PDT_INFO 4/7/60, multi-word strings, exact numeric parsing, battery UI and EXE distribution.
- Avoids exhausted GitHub Actions Artifacts storage: build job verifies and publishes **`LubaLinkInspector.exe` directly as a GitHub Release asset** for successful main/tag builds. Test release: `v0.45.0-test` (may be reuploaded after further changes).

## Remaining real-robot validation
- Verify the automatic PDT_INFO 7/60/4 slow polls do not interfere with actual mowing or high-speed test.
- Verify 130/43 during height travel, investigate whether the target firmware emits 134/4 extended motor current at all; do not infer its existence from offline formatter code.
- Confirm native LoRa/RTK numeric state code semantics from controlled paired connected/disconnected experiments before assigning labels.
- Perform charging station loop measurements independently if supported; do not mislabel BMS pack current as circuit-specific charger current.
- Test all 19 passive electronics indicators and battery values on additional models/firmware generations.

---

<!-- source: RELEASE_NOTES_v0.44.0.md -->
# LUBA Service Lab v0.44.0 — Windows test release

**Implementation status:** code complete for the v0.44.0 AGLX/BMS/Electronics scope, pending validation against real robots and large real-world archives. A green Windows build confirms compilation and static protocol/UI guardrails, **not** live actuator or BLE hardware validation.

## AGLX ARCHIVE
- CRC8 Dallas/Maxim + CRC16 Modbus validated streaming scanner, using the proven v0.43.0 checks. Handles `mcu_nav_*.raw` in folders and ZIP; TAR/ZST extraction uses the existing archive service.
- Decodes actual `0x0190`: six motor **Phase Current RAW** channels, all four wheel temperatures, all six MOS temperatures; `0x0191`: raw wheel speed/control commands and cutter RPM; `0x0078`: battery voltage, current, SOC, charge voltage and charging state.
- Dedicated **AGLX · ARCHIVE** tab with synchronized groups of motor/drive MOS thermal plots, six phase currents, wheel speeds and commands, cutter RPM, pack/charger voltage, current and SOC.
- Keeps per-file and detected reboot/reset segments separate; marks telemetry gaps >15 s and CRC failures. Bounded display decimation is marked; sources are never altered.
- No fictional live BLE getter for MOS; extended `134/4` remains unvalidated and is shown RAW only on actual receipt.

## Battery / BMS
- Grouped `PDT_INFO 53` raw-field grid with *all actually received fields* (no invented values), categorized by pack/capacity, cell/AFE, charging/FET, temperatures/BQ and protections/limits.
- Separates real type252 `bat_req_` **LIVE** provenance from lightweight `PDT 46/derived` values. LIVE becomes STALE after 12 seconds without a new validated response. Exact field count is shown after normalization rather than claiming a constant 46 fields from incomplete packets.

## Electronics — passive Self Check
- 19 rows: original subsystem checks, separate left/right cutter controls and all four individual wheel channels (LF/LB/RF/RB), retaining driver-side summaries.
- Motor PASS now means **fresh numeric telemetry**, never mechanically verified running under load. Idle 0 RPM is normal. Missing right-side readings are NO DATA instead of hardware FAIL. Per-motor timestamps expire the response if no new data arrives.
- Native `selfCheckStatus=26` (wheel group), `27` (cutter group) produce visible group-level warnings with no invented per-wheel attribution. Actual extended `134/4` Status/Err/ErrHigh data, if received, appears only as RAW evidence.
- Disconnected Wi-Fi/4G are OFFLINE (not hardware FAIL); RTK without confirmed corrections is a warning (not proven antenna damage). IR PASS requires real PDT62 values, not only ACK. Lift AS5600 readings prove position feedback, not loaded lift actuation.
- Entering Electronics remains **passive**. No new actuator opcode or automatic motor start; original safety prompts and STOP controls are preserved.

## Retained functionality
RTK Field Monitor source merge, AGCL thresholds, cycle-based docking/charging validation, independent multi-robot workspaces, diagnostic history and existing read-only probe/actuator whitelist remain in place.

## Distribution
- The repository's GitHub Actions Windows workflow verifies protocol/UI assumptions and publishes a **.NET 8 self-contained win-x64 single-file EXE** in a downloadable artifact.
- GitHub Release is available when a matching `v0.44.0` tag is created after acceptance.

## Validation limits
- No live hardware validation has yet been performed for this version. Data ranges and diagnostic interpretations not established from captured firmware are displayed as RAW or NO DATA. Six MOS temperatures from AGLX are ARCHIVE, not LIVE.
- Full before/after archive comparisons, standalone driver-board proof and physically exercising each actuator remain future hardware-supported steps, not claims of this release.

---

<!-- source: RELEASE_NOTES_v0.43.0.md -->
# LUBA Service Lab v0.43.0

## Verified telemetry / archive analysis
- Added deterministic AGLX_DAT decoder for `mcu_nav_*.raw` with Dallas/Maxim CRC8 and Modbus CRC16 validation.
- Decodes verified records `0x0190` (6 MotorPhaseCurrent RAW + 4 wheel-motor temperatures + 6 MOS temperatures), `0x0191` (motor speeds/commands) and `0x0078` (battery/power).
- Log analysis now reports AGLX frame counts, CRC failures, wheel/MOS temperature maxima and battery voltage/current range.
- PhaseCurrent labels and graph units are now `RAW`; speculative ampere conversion is not used.

## Battery / BMS
- Extended Firmware BMS card with expandable RAW PDT_INFO 53 field list.
- Existing normalized BMS cards remain, while raw field names/values are preserved for service diagnostics.

## RTK / Field Monitor
- Fixed shared RTK state merge: Field Monitor now keeps the same robot/base/link/mode telemetry used by the RTK section instead of clearing those fields.
- Removed missing `OrangeBrush` runtime dependency; RTK FLOAT uses `WarnBrush`, preventing the v0.42.1 ResourceReferenceKeyNotFoundException crash.
- AGCL service thresholds: L1 green <=70, L2 green <=80, L5 green <=70; values above the green threshold through 100 are warning; values >100 are red.
- AGCL progress bars use an extended scale so >100 values remain visible instead of clipping at the green threshold.

## Complex test: Docking & Charging Cycle
- Parking/charging test is now configurable and cyclic.
- Parameters: cycle count, required stable charging duration, exit distance and verified service wheel-test speed.
- Per cycle: Return-to-Dock -> movement confirmation -> approach monitoring -> electrical/charging confirmation -> stable charge window -> service exit -> charging-state clear -> next cycle.
- Next cycle is blocked if charging state does not clear after exit.
- Wheel exit uses the already verified PDT wheel-test transport; no guessed docking/undocking opcode is introduced.
- Safe stop is sent on cancellation/failure.

## Validation
- `tools/verify_protocol.py`: PASS.
- `tools/verify_ui_architecture.py`: PASS.
- This environment does not contain the .NET SDK, so a native WPF Release build could not be executed here.

---

<!-- source: RELEASE_NOTES_v0.42.1.md -->
# LUBA Service Lab v0.42.1

Build-fix release for the v0.42 telemetry integration.

## Fixed
- Resolved CS0136 in `BleRobotClient.RequestFirmwarePdtProbeAsync` by separating the PDT_INFO response variable from the generic firmware-PDT response variable.
- Added the missing `NodesWindow.FormatMileage` helper used by the Maintenance live card.
- Added the missing `_lastImuTelemetryAt` field used by live IMU telemetry.

## Validation
- `tools/verify_protocol.py`: PASS.
- `tools/verify_ui_architecture.py`: PASS.
- Full Windows/.NET build must be run on a machine with the .NET SDK installed.

---

<!-- source: RELEASE_NOTES_v0.42.0.md -->
# LUBA Service Lab v0.42.0

## Confirmed motor telemetry

- Reclassified `lfWMCur`, `rfWMCur`, `lbWMCur`, `rbWMCur` from PDT `130/24 wheelShow` as the firmware-confirmed four wheel `MotorPhaseCurrent` values.
- Reclassified `lKMCur` / `rKMCur` from PDT `130/25 knifeShow` as `leftKnifeMotorPhaseCurrent` / `rightKnifeMotorPhaseCurrent`.
- Removed the obsolete cutter-current `K×7` scaling from live cards, charts, imbalance checks and Stress Test conclusions.
- Added real `lf/rf/lb/rbWMTemp` wheel-motor temperatures to the visible diagnostics.
- Stress Test now records and summarizes wheel/cutter phase-current maxima from the real firmware fields.
- MessageBus `134/4` remains disabled as an unvalidated transport.

## Lift, Battery and Charging

- PDT `130/43 liftMotorShowEnable` is treated as live height + lift-motor current on the validated legacy route.
- PDT `130/46` exposes `bat_level`, `bat_voltage`, `bat_current`, `bat_charge_state` and `bat_fw_identfy` to Battery diagnostics.
- Added PDT `130/9` Charging Info: `charger2ic_V`, `charger2ic_A`, `ic2battery_V`, `ic2battery_A` and `ic_T` where supplied.
- Charging Info is automatically polled on the same slow cadence as station temperature, keeping it away from high-rate motor traffic.
- Station temperature PDT `68` remains the canonical read-only route.

## RTK and Maintenance

- Extended `RIT_RTK` decoding/display with `pos_level`, correction age, latitude/longitude deviation fields, `top4_total_mean`, `co_view_stars`, `reset` and `rtcm_ready`.
- Nested RTK LoRa/MQTT/score messages are retained as compact raw protobuf summaries instead of guessed semantics.
- Added a visible extended RTK diagnostics card and graph values for the confirmed numeric fields.
- Added visible `RIT_MAINTAIN` mileage, work time, battery cycles, blade-used time and blade interval.

## PDT_INFO 252 read-only probes

- Added a generic `PdtInfoReq` request/response path through message type `252`, receiver `13`.
- Added manual module probes for `0 Modules`, `1 Version`, `2 Battrey`, `3 Keypad`, `4 DriverBoard`, `5 Bumper`, `6 UsageInfo`, `7 LoraRtk`, `8 Wifi_Ble`, `9 G4`, `10 Bus_Info`, `11 IMU_Info`, `12 Camera_Info`, `50 2-wheel`, `51 4-wheel`, `52 Drop/Collect`, `53 Battery`, and `60 RTK AGC`.
- Battery `53` is marked live-confirmed from Mammotion Kit. All other new module entries remain explicitly read-only/unconfirmed until a real response is captured.
- Decoder accepts repeated PDT data items and preserves their numeric text/data-state for inspection.

## Explicitly not implemented

- No separate PhaseCurrent PDT command: the real values are already present in `130/24` and `130/25`.
- No AGLX / raw `type=43,typeCommand=1,data=0x23` recorder route; that hypothesis is not supported by current evidence.
- No automatic MessageBus `134/4` extended-motor polling.
- Internal H723 MOS1/MOS2/MOS3 power-stage temperatures remain unresolved externally and are not synthesized.

No actuator protocol was broadened by this release; newly exposed module probes are read-only.

---

<!-- source: RELEASE_NOTES_v0.41.7.md -->
# LUBA Service Lab v0.41.7

- Added live automatic decoder for MessageBus PDT `128/4` IMU telemetry.
- Confirmed live fields: `status`, `id`, `stamp`, `temp`, `ax`, `ay`, `az`, `gx`, `gy`, `gz`.
- Routed IMU telemetry into the existing Electronics/IMU live card and realtime chart.
- Added canonical IMU aliases for acceleration and gyro axes.
- Updated firmware registry evidence to supplied Luba-VS 1.30.31.10 where applicable.
- No actuator protocol changes.
- Phase-current fields remain unexposed until a live response containing those fields is captured; firmware strings alone are not treated as measured telemetry.

---

<!-- source: RELEASE_NOTES_v0.41.6.md -->
# LUBA Service Lab v0.41.6

## Build fix
- Fixed nullable current handling in `SetMotorMetricReadout`.
- Cutting telemetry may pass unavailable calculated current without compile errors.
- Wheel telemetry can explicitly display N/A for unavailable current.
- No protocol/actuator behavior changes.

---

<!-- source: RELEASE_NOTES_v0.41.5.md -->
# LUBA Service Lab v0.41.5

## Live-current calibration
- Cutting UI no longer exposes raw `lKMCur/rKMCur`.
- User-facing left/right cutter current is `abs(KMCur) × 7.0` (experimental BMS-calibrated DC-current estimate).
- Cutting current graphs overlay left calculated current, right calculated current and absolute total BMS current.
- Phase current, cutter voltage, motor/MOS temperature and extended state remain explicitly `N/A / transport path unresolved`; absence is not interpreted as hardware non-support.

## Wheel drive balance
- Wheel current is `N/A` on this live transport; BMS-derived per-wheel estimates are no longer presented as measured wheel current in Wheels/Field Monitor.
- `WLine` is removed from the user-facing diagnostics.
- `WAng` is exposed as angular drift in rad/s and °/s.
- New Drive Balance card calculates left/right averages, side delta, balance %, LF↔LR and RF↔RR mismatch, and individual wheel deviation. No OK/WARN thresholds are assigned yet.

## RTK / AGC / LoRa
- PDT60 `rover_agc` L1/L2/L5 is routed directly into the existing RTK and Field Monitor progress bars.
- Separate firmware RTK probe UI is hidden; PDT10 raw scalar remains backend/capture-only until its meaning is confirmed.
- Mammotion Kit MessageBus 38/27 LoRa register is decoded as a one-byte length followed by four little-endian UInt16 values. Validated vector `08 64 03 06 00 00 00 D6 C4` -> `868.6.0.50390`.

## BMS and state integrity
- Detailed type252 BMS data is persistently merged with lightweight PDT46 so cycles, design capacity, cells, temperatures and FW/HW are not erased by a shorter fast packet.
- LoRa-only RobotSnapshot updates no longer replace full robot state. This removes the periodic false `ПОДКЛЮЧЁН` state and disappearing Wi-Fi/4G/RTK/VIO/LiDAR indicators during LoRa refresh.
- State/BMS caches are cleared only on real disconnect/workspace reset.

## Firmware debug UI cleanup
- User-facing firmware debug blocks for RTK/GNSS, sensors/chassis and charging diagnostics are hidden. The useful BMS detailed readout remains visible as an auto-updated consolidated battery-telemetry card without a manual probe button. Backend probes/capture remain available for reverse engineering.
- Station temperature PDT68 remains an automatically consumed live value. PDT47/48/62/67/92 replies remain captured but are not falsely labeled unsupported while their numeric payloads are unresolved.

---

<!-- source: RELEASE_NOTES_v0.41.4.md -->
# LUBA Service Lab v0.41.4

## Live telemetry ACK/coalescing fix

- Fixed the v0.41.x regression where real wheel/cutter/lift telemetry was visible in JSONL captures but disappeared from the UI.
- Real VS 1.30.29.26 sends a useful numeric MessageBus reply and then a trailing ACK (`ok` / `wheel_motor`) for the same PDT sub-command. ACK-only replies are no longer converted into core wheel/cutting/lift telemetry snapshots.
- UI coalescing now preserves a richer pending numeric sample when a later ACK-only sample for the same node arrives before the 5 Hz visual flush.
- NodesWindow defensively ignores ACK-only wheel/cutting/lift snapshots even if a future decoder exposes one again.
- Robot/BMS/station/node UI streams are applied independently so one experimental renderer cannot suppress all other live telemetry.
- Core wheel/cutter/lift state is applied before rich graph rendering; a graph/UI exception no longer makes basic live values disappear.
- Capture diagnostics now emit `TELEMETRY UI LIVE · <node>` when the first real sample reaches the UI, and throttled `TELEMETRY APPLY ERROR · <node>` markers if a UI renderer fails.
- Actuator control fixes from v0.41.3 are preserved unchanged.

---

<!-- source: RELEASE_NOTES_v0.41.3.md -->
# LUBA Service Lab v0.41.3

## Actuator read-only latch fix

- Fixed the false read-only interlock visible on real VS8EKG4G: an unknown/not-yet-decoded system status is no longer treated as proof that a mowing task is active.
- A stale inferred ReadOnlyFieldMode is now cleared as soon as live telemetry proves the robot is stationary, even when PDT is already active.
- Manual Cutting, Wheels and Lift commands release only this false inferred latch after safety checks for charging, known work/return states, wheel motion and cutter rotation.
- Lift preset/slider and lift-cycle use the same live safety gate and emit ACTUATOR REQUEST / BLOCKED / MODE RELEASE / DISPATCH markers.
- Real active work, charging, wheel motion or cutter rotation still block actuator control.

---

<!-- source: RELEASE_NOTES_v0.41.2.md -->
# LUBA Service Lab v0.41.2

## Motor actuator dispatch fix based on live 0.41.1 captures

Two real captures from Luba-VS8EKG4G showed continuous read-only PDT telemetry
(`wheelShow`, `knifeShow`, `liftMotorShow`) but no actuator TX at all:
no `wheelSet`, `knifeSet` or `liftMotorSet` was emitted during the failed test session.
Therefore the failure was before BLE actuator transport, in UI/preflight dispatch.

Changes:
- removed stale BMS/wheel UI timestamp as a hard actuator-start interlock;
- wheel test now uses one safety confirmation instead of two sequential confirmations;
- after confirmation, the UI explicitly transitions to `sending wheelSet` / `sending knifeSet`;
- actuator preflight still blocks real safety conditions: disconnected BLE, confirmed charging,
  low SOC, conflicting active actuator, or known work/return state;
- added `UI` records to capture JSONL for actuator REQUEST / BLOCKED / DISPATCH for
  Cutting, Wheels and Lift, including relevant state values;
- added explicit UI error when a NodesWindow actuator event handler is unexpectedly not connected;
- lift presets/slider now expose a visible handler error instead of silently returning;
- physical start confirmation remains read from matching `knifeShow` / `wheelShow` telemetry
  after actuator TX.

This build is intended to make the next live test unambiguous:
either a `knifeSet`/`wheelSet`/`liftMotorSet` TX is visible in the capture,
or the capture contains an `ACTUATOR BLOCKED` UI marker with the exact reason.

---

<!-- source: RELEASE_NOTES_v0.41.1.md -->
# LUBA Service Lab v0.41.1

Live validation patch from real Luba-VS8EKG4G, firmware 1.30.29.26.

## Actuator confirmation
- Cutting start no longer relies only on a background snapshot. The app waits for the matching `130/25 knifeShow` response and parses RPM/current directly.
- Wheel start uses the matching `130/24 wheelShow` response directly.
- Spin-up confirmation window increased from 5 s to 8 s.
- Discharge/combined-load startup uses the same direct confirmation path.
- Existing emergency/safety stop behavior is retained when no live motion/current is confirmed.

## Motor telemetry
- `MessageBus 134/4` extended motor report is no longer auto-polled. A real VS 1.30.29.26 capture showed repeated requests without a validated extended motor response.
- Extended decoder code is retained for future captures, but unsupported target/MOS/phase/status/error fields are displayed as N/A rather than implied live data.
- Main wheel/cutter current charts now include the real direct currents from `wheelShow` / `knifeShow`; BMS-derived estimates remain secondary.

## BMS
- BW 6S4P v2.21 is identified from `softwareVer=221`.
- Native `cycle_times` and `design_cap` are enabled for this profile based on the real robot response.
- Native SOH remains disabled because no native SOH field was observed.
- Firmware/HW version, maximum charge/discharge current and temperature limits are exposed in firmware BMS details.

## RTK / firmware probes
- `130/10` is marked live-transport validated for VS 1.30.29.26.
- A bare numeric reply is preserved as `raw_metric`; its meaning is deliberately left TBD.
- General RTK UI now shows `STATUS —` rather than `NO DATA` when the packet contains RTK auxiliary data but no confirmed RTK state field.
- Manual firmware probes now report success only after the matching MessageBus reply is received; timeout is shown as a failure instead of merely saying the command was sent.

## Validation
- `tools/verify_protocol.py`: PASS
- `tools/verify_ui_architecture.py`: PASS
- Full Windows/.NET build must be confirmed on the user's Windows machine.

---

<!-- source: RELEASE_NOTES_v0.41.0.md -->
# LUBA Service Lab v0.41.0

Firmware PDT validation build based on v0.40.6 / original v0.40.3 FULL source.

## Added / expanded

- Firmware-derived PDT registry remains the single source of truth for confirmed H723 IDs: 10 RTK, 24 Wheels, 25 Cutting, 46 Battery, 47 Rain, 48 Tilt (context-sensitive), 60 AGC, 62 Station IR, 67 Charger/Other Circuit, 68 Station Temperature and 92 Chassis Angle.
- Manual read-only firmware probes for confirmed commands that are not transport-validated yet. Unknown actuator payloads are not guessed or sent.
- Wheels: four-wheel speed/direct current/phase current/temperature, controller extended current/voltage/motor temperature/MOS temperature/status/error, plus stress capture.
- Cutting: left/right RPM, target RPM, direct current, extended current, phase current, voltage, motor temperature, MOS temperature, status/error. Direct current now takes priority over BMS-estimated current when available.
- Lift: live height/current plus extended RPM/target RPM/direct current/voltage/power/motor temperature/MOS temperature/status/error telemetry. Firmware handler command names are shown, while its numeric ID remains explicitly unconfirmed.
- Battery/BMS: firmware family capability profile, native-field gating for SOH/Cycle/DesignCap, ChemID, SocBQ, AFE voltage/current, CFET/DFET and raw cell-voltage presentation.
- RTK/AGC: firmware L1/L2/L5 satellite counters, AGC/CN0-compatible probe parsing and stress traces.
- Charging: Station IR, charger-to-IC voltage/current, IC-to-battery voltage/current, IC temperature and station temperature; sub 68 is canonical with legacy 69 fallback.
- Sensors/chassis: Rain ADC/voltage, Tilt/Pitch/Roll, Station IR RSSI/valid/invalid and Chassis Angle readouts. Ultrasonic remains listed as firmware handler found / numeric ID unknown, so sending is disabled.
- Stress Test: firmware probe card, phase-current tracks, extended cutter/lift fields, charger traces, firmware satellite tracks, rain/IR/orientation traces and raw probe session recording.

## Safety / validation

- FirmwareConfirmed, TransportReady and ReadOnly remain separate flags.
- Newly recovered read-only PDT IDs that are not transport-validated are only exposed as manual empty-payload probes.
- Existing actuator commands (wheelSet/knifeSet/lift legacy flow) were not broadened with guessed payloads or ranges.
- Lift typeCommand in Luba-VS 1.30.29.26 is still not claimed as firmware-confirmed.

## Verification in this package

- `tools/verify_protocol.py`
- `tools/verify_ui_architecture.py`
- XAML/XML parse
- additional source guard checks

A full Windows WPF build still needs to be run on the technician PC because the current packaging environment does not provide the .NET SDK.

---

<!-- source: RELEASE_NOTES_v0.40.6.md -->
# LUBA Service Lab v0.40.6

## Build fix

- Fixed remaining WPF namespace ambiguities in `RemoteRobotWindow.xaml.cs`.
- Warranty colors now use explicit `System.Windows.Media.Brushes`.
- Copy buttons now use explicit `System.Windows.Clipboard`.
- Keeps all v0.40.5 firmware-derived PDT registry, BMS capability profiles, remote copy buttons, warranty coloring, and Stress Test changes.

---

<!-- source: RELEASE_NOTES_v0.40.5.md -->
# LUBA Service Lab v0.40.5

## Build hotfix
- Fixed CS0104 in `RemoteRobotWindow.xaml.cs`: the warranty-row brush now explicitly uses `System.Windows.Media.Brush`, avoiding the `System.Drawing.Brush` / `System.Windows.Media.Brush` ambiguity.


## Firmware-derived PDT registry
- Added a central PDT command registry based on reverse engineering of Luba-VS 1.30.29.26 H723 firmware.
- Firmware-confirmed IDs: 10 RTK, 24 Wheels, 25 Cutting, 46 Battery, 47 Rain, 48 Tilt, 60 Rover AGC, 62 Station IR, 67 Charger/Other Circuit, 68 Station Temperature and 92 Chassis Angle.
- Discovery confidence is separated from transport readiness. Newly discovered IDs are not transmitted until their BLE request payload is validated.
- Lift remains on the existing transport-validated sub 43 path, but is explicitly marked as not yet firmware-ID-confirmed for 1.30.29.26.
- Wheel/Cutting/Battery/AGC protocol builders now reference the central registry instead of duplicated numeric constants.

## Charging station temperature
- Firmware-confirmed sub 68 is now the canonical station-temperature request.
- LUBA 3 keeps sub 69 only as a compatibility fallback after the 68 request.

## BMS capability profiles
- Added BMS family/capability detection for legacy LubaBMS v1.28, BW 6S4P v2.21, BW 6S2P v3.20 and unknown modern BW variants.
- Native SOH/Cycle/DesignCap capabilities are no longer assumed for every battery.
- Stress Test live BMS card shows the detected BMS profile.

## Remote robot check
- Added Copy buttons next to Device Name and Device SN/Serial Number values.
- Warranty Start/End dates and warranty status are green while warranty is active and red when expired.

## Stress Test
- Added a firmware PDT evidence banner documenting the confirmed read-only modules and the actuator safety boundary.

---

<!-- source: RELEASE_NOTES_v0.40.3.md -->
# LUBA Service Lab v0.40.3

## Error timeline
- X-axis labels are now always two-line: full local date above, exact local time below.
- Tick count adapts to available chart width to reduce label overlap.
- Event/cluster hover details use an explicitly opened WPF `Popup`, fixing cases where assigning `ToolTip` during `MouseMove` highlighted the point but never showed a window.
- Hover popup shows error name, exact date/time, code, node and severity; clustered points list their contained events.

## Mammotion Service authentication
- Mammotion Service authentication is shared between robot workspaces in the same application process.
- A new workspace can adopt the active service token/session instead of behaving like a fresh unauthenticated application.
- HTTP/body authentication failures invalidate the stale access token, perform one fresh login with the known service credentials and retry the request once.
- A repeated authentication failure is shown as `ТРЕБУЕТСЯ АВТОРИЗАЦИЯ MAMMOTION` instead of exposing the raw aftersale endpoint/server authentication text.
- Detailed server errors remain in the safe diagnostic log.
- The remote robot window preserves and labels the most recent successfully retrieved profile as cached/stale when authorization is unavailable.

---

<!-- source: RELEASE_NOTES_v0.40.2.md -->
# LUBA Service Lab v0.40.2

## AGCL progress-bar persistence hotfix

- Fixed AGCL L1/L2/L5 bars that filled correctly for a moment and then disappeared.
- Root cause: AGCL is sampled by a dedicated PDT diagnostic request about once per minute, but the generic 3-second streaming telemetry freshness watchdog was clearing the sample.
- AGCL now uses a separate 90-second sample freshness window, covering the normal 60-second poll cadence plus retry time.
- Disconnect/session reset still clears AGCL immediately.
- Stress Test positioning capture now uses the same AGCL sample freshness policy instead of dropping AGCL after three seconds.
- The custom `TelemetryProgressBar` remains responsible for deterministic fill rendering from `Value / Maximum`.

---

<!-- source: RELEASE_NOTES_v0.40.1.md -->
# LUBA Service Lab v0.40.1

Hotfix for multi-robot tab service tooltip startup crash.

- Removed unsupported `ToolTip.StaysOpen = false` from the dynamically created WPF robot-tab tooltip.
- Robot tab warranty/service hover tooltip keeps standard WPF ToolTip lifetime behavior.
- No BLE/PDT or telemetry protocol behavior changed.

- Raised the main robot status/header row from 68/60/44 px to 82/74/60 px so the enlarged BLE/Wi-Fi/4G/VIO/LiDAR/RTK indicators and labels are no longer clipped.

---

<!-- source: RELEASE_NOTES_v0.40.0.md -->
# LUBA Service Lab v0.40.0

## Multi-robot tabs

- Active robot tab is intentionally compact: model + robot name/serial + close button.
- Inactive tabs become mini live dashboards with decoded robot state, SOC, BLE, Wi-Fi, 4G, VIO, LiDAR, RTK and an active-issue badge.
- Robot display names remove the redundant `Luba-` prefix where possible.
- The `+` new-robot button remains immediately after the final tab in browser style.
- Full warranty/service information is now available from the robot tab hover tooltip and is resolved from that tab's own workspace.

## Main robot header

- Robot model is no longer duplicated in the main panel; it lives in the tab.
- Decoded robot state moved from Field Monitor to the main panel.
- Unknown internal status integers are never shown as `КОД xx`; the UI uses `СОСТОЯНИЕ НЕИЗВЕСТНО` when no confirmed decoding exists.
- BLE/Wi-Fi/4G/VIO/LiDAR/RTK indicators remain in the main panel and are larger and easier to read.
- Battery and Notifications are grouped on the far right and have larger hit targets/readouts.
- Field Monitor's duplicate robot-state card is hidden.

## Current-only notifications

- The Notifications popup contains current active errors/warnings instead of a mixed transition log.
- Recovery/clear transitions such as `отклонение снято`, `ошибка устранена`, `состояние нормализовано`, `resolved` and `cleared` remove the current alert and are not presented as a new user notification.
- Queued toast messages are revalidated before display so an already-cleared problem is not shown later from the queue.
- Active issue count is shared with the robot tab/header state.

## Reliable progress bars

- Added `Controls/TelemetryProgressBar.cs`, a custom WPF-rendered progress element independent of the stock Windows ProgressBar template.
- GNSS AGCL L1/L2/L5 use a physical display scale of 0..70 and visibly fill from the actual live value.
- AGCL fill color remains tied to the same state/color logic as the numeric value.
- Stress Test stage progress also uses the same deterministic progress control.

## Error History / timeline

- `ВСЕГО СОБЫТИЙ` is an explicit reset target that restores the all-events view and timeline scale.
- Timeline has a real time X-axis with labels.
- Event markers are larger and easier to target.
- Events with the same node/time region are clustered and display a count badge instead of drawing unreadable overlapping points.
- Hover tooltip includes error name, exact local time, code, node and severity.
- Timeline header is simplified; zoom/hover help moved to an information tooltip.
- Error table keeps only useful columns and uses the available width with larger text/rows.
- Filter ComboBox popup items explicitly use black text on the light dropdown surface.
- Search/filter layout was compacted to avoid the former empty block below the timeline.

## Stress Test continuity

- Existing expanded live Stress Test cards, synchronized graphs, stage timeline and latency-aware RPM mismatch detection are preserved.
- RPM mismatch remains protected by motor ramp/grace time and consecutive-sample confirmation so ordinary telemetry delay is not promoted to a mechanical anomaly.

---

<!-- source: RELEASE_NOTES_v0.4.1.md -->
# LUBA Diagnostic Lab v0.4.1

Исправляющий выпуск после первой Windows-сборки версии 0.4.0.

## Исправлено

- Устранён `CS0104` для `Brushes` в `RealtimeChart.cs`: явно используется `System.Windows.Media.Brushes`.
- Устранены десять конфликтов `Application` между WPF и WinForms в `NodesWindow.xaml.cs`: явно используется `System.Windows.Application`.
- В статическую проверку добавлен контроль этих двух неоднозначных типов.

Функции, интерфейс и BLE/PDT-протокол версии 0.4.0 не изменялись.

---

<!-- source: RELEASE_NOTES_v0.4.0.md -->
# LUBA Diagnostic Lab v0.4.0

Крупное обновление рабочего места диагностики.

## Интерфейс

- Подключение, главная страница, тесты, полевой монитор, ошибки и анализ логов объединены в одном окне.
- Убрана отдельная вкладка «Центр диагностики» и ручные кнопки обновления телеметрии.
- Добавлены устойчивые состояния кнопок: normal, hover, pressed, focus и disabled без белого текста на белом фоне.
- На главной странице отображаются подключённый робот, основные состояния и локальная запись гарантии.

## Графики и тесты

- Временная шкала строится от первой полученной точки до текущего момента без скользящего обрезания истории.
- При наведении рисуются перекрестие, точное время, ближайшие значения с единицами и подписи возле точек; курсор синхронизируется между связанными графиками.
- Ток и напряжение зарядки объединены на одном графике с левой шкалой от 0 A и правой шкалой 18–26 V.
- Таблица зарядных сеансов дополнена SOC, средними током/напряжением/мощностью, энергией, скоростью зарядки и числом прерываний.
- Циклический тест подъёма поддерживает шаг 1, 2, 5, 10 мм и пользовательский целый шаг в диапазоне 25–70 мм.
- Скрыты второстепенные «расширенные» ряды; основные измеренные и расчётные параметры остаются явно подписанными.

## Логи и ошибки

- Кнопка «Анализ подключённого робота» автоматически получает архив в локальную папку и сразу запускает встроенный анализ.
- Для истории ошибок запрашивается системная категория 7 и резервный `SysCommCmd rw=1/id=5/context=2`.
- Добавлен разбор protobuf-карты `signed error code → Unix timestamp`, используемой сервисным приложением.

Температура станции по-прежнему показывается только при получении подтверждённого QC-отчёта типа 3: активная команда чтения для всех прошивок пока не подтверждена и не подменяется выдуманными данными.

---

<!-- source: RELEASE_NOTES_v0.39.1.md -->
# LUBA Service Lab v0.39.1

Hotfix after Windows build validation of v0.39.0.

- Explicitly bind browser-tab UI `Orientation` to WPF `System.Windows.Controls.Orientation`.
- Explicitly bind tab colors to WPF `System.Windows.Media.Color`.
- Explicitly bind cursors in `MainWindow` and `ErrorTimelineChart` to WPF `System.Windows.Input.Cursors`.
- No protocol or robot-control behavior changed.

---

<!-- source: RELEASE_NOTES_v0.39.0.md -->
# LUBA Service Lab v0.39.0

## Multi-robot tabs / top chrome

- Удалена отдельная верхняя шапка приложения; имя и версия теперь находятся в заголовке окна Windows.
- Полоса Robot Tabs стала первой строкой приложения.
- Большая кнопка `+ РОБОТ` удалена; маленький `+` расположен сразу после последней вкладки, как в браузере.
- Исправлен собственный тёмный шаблон вкладок: полная рамка, скругления, active/hover состояния.
- Вкладка показывает реальное состояние робота вместо RTK/«НЕТ ДАННЫХ», SOC и компактные BLE/Wi‑Fi/4G/VIO/LiDAR/RTK индикаторы.
- Внутренняя строка workspace дополнительно уплотнена; дублирующий выбор робота скрывается после назначения робота вкладке.

## Field Monitor / AGCL

- Freshness pulse и live-анимация привязаны отдельно ко всем LF/RF/LR/RR колёсам и обоим режущим дискам.
- AGCL progress bars получили собственный тёмный template; реальный диагностический предел 70 используется как 100% визуальной шкалы.
- AGCL >70 остаётся полной полосой и меняет цвет на fault, не переполняя шкалу.

## Full System Stress Test

- Добавлен расширенный live dashboard в карточках: Battery/Power, Electronics, Positioning, Communication, 4 колеса, 2 cutting motor, Lift, Health, LiDAR, Camera/Sensors/IMU, Current Profile и Session Extremes.
- Live-карточки показывают текущие значения вместе с минимумами/максимумами/peaks текущей Stress Session.
- Добавлена шкала этапов PREPARE → RAMP-UP → VARIABLE LOAD → COMBINED PEAKS → SUSTAINED LOAD → COOLDOWN → COMPLETE.
- Отображаются текущий этап, общий процент и следующий шаг; переходы этапов записываются как Stress events.
- Последние ~5% теста используются как реальный COOLDOWN с остановкой активной нагрузки.
- `Command/RPM mismatch` больше не создаётся по одному запоздавшему пакету: после смены команды действует grace period (wheels 1.2 s, cutting 2.5 s), требуются минимум 3 последовательных samples и ≥1.5 s устойчивого mismatch.
- Нормальный telemetry/motor response lag не считается anomaly; response time сохраняется в метриках Stress Session.
- RPM DROP остаётся отдельным событием после завершения command grace period.

## Ошибки робота

- Карточка `ВСЕГО СОБЫТИЙ` теперь сбрасывает фильтры/масштаб представления и возвращает на timeline все события.
- Временная диаграмма получила более заметную нижнюю шкалу времени и подпись оси.
- Точки событий увеличены; hover дополнительно выделяет точку.
- Tooltip точки показывает имя ошибки, точное локальное время, код и узел.
- Из основной таблицы удалены столбцы `Источник` и `Рекомендация`.
- Оставшиеся столбцы растянуты на всю ширину, увеличены шрифт, заголовки и высота строк.
- Элементы раскрывающихся фильтров имеют чёрный текст на светлом фоне для нормальной читаемости.

## Проверки

- `tools/verify_protocol.py` обновлён под browser-style `+` tab.
- `tools/verify_ui_architecture.py` обновлён под отсутствие старой global header и динамическую версию в title окна.
- Все XAML-файлы проходят XML parse.

---

<!-- source: RELEASE_NOTES_v0.38.3.md -->
# LUBA Service Lab v0.38.3

## Multi-robot UI polish

- Верхние вкладки роботов переведены на собственный тёмный WPF-шаблон без белого системного TabItem.
- Активная вкладка подчёркивается AccentBrush; заголовок и статус робота читаются как единый компактный блок.
- Глобальная шапка приложения уменьшена по высоте; большая кнопка нового робота заменена компактной `＋ РОБОТ`.
- Из каждого RobotWorkspace удалён визуальный дубль `LUBA Service Lab · v... / Тесты и анализ робота`.
- Верхняя robot status bar уменьшена с 72 до 54 px; рабочей области возвращено дополнительное вертикальное место.
- Device selector и Scan остаются только для выбора робота до подключения. После назначения робота вкладке они скрываются: верхняя вкладка становится единственным селектором контекста.
- При автоматическом reconnect chooser не появляется поверх уже назначенного workspace.
- Левое меню остаётся полностью независимым для каждой вкладки; выбранный раздел хранится внутри собственного RobotWorkspace/NodesWindow.
- Убрана лишняя рамка вокруг правого WorkspaceHost, уменьшены отступы и ширина навигации.
- Добавлена компактная тёмная базовая стилизация ScrollBar.

## Compatibility

BLE/PDT, telemetry, Error History, Stress Test и lifecycle вкладок не менялись. Изменения этой версии относятся к оболочке и представлению robot workspace.

---

<!-- source: RELEASE_NOTES_v0.38.2.md -->
# LUBA Service Lab v0.38.2

Build hotfix for the multi-robot workspace introduced in v0.38.0.

- Fixed WPF/WinForms namespace ambiguity in `MainWindow.xaml.cs` by explicitly using WPF `Brush`/`Brushes` aliases.
- Fixed two lift fail-stop compile errors by converting the last measured `double` lift height to the integer millimetre command expected by `SetLiftHeightAsync` using rounding.
- Explicitly discard the shutdown `Dispatcher.BeginInvoke` operation to avoid the unawaited-call compiler warning in the shell window.
- No protocol packet formats or robot-control semantics were changed by this hotfix.

---

<!-- source: RELEASE_NOTES_v0.38.1.md -->
# LUBA Service Lab v0.38.1

Hotfix for the multi-robot workspace build.

- Fixed CS0104 ambiguity between WPF `System.Windows.Controls.UserControl` and WinForms `System.Windows.Forms.UserControl` in `RobotWorkspaceControl`.
- Explicitly uses the WPF `Button` and `MessageBox` types in the multi-robot shell to avoid the same WPF/WinForms ambiguity after the first compiler error is resolved.
- No functional changes to the v0.38.0 multi-robot architecture.

---

<!-- source: RELEASE_NOTES_v0.38.0.md -->
# LUBA Service Lab v0.38.0

## Multi-Robot Workspaces

- Добавлен верхний `RobotTabs`: каждый робот работает в отдельной вкладке.
- Кнопка `＋ НОВЫЙ РОБОТ` создаёт новый независимый `RobotWorkspaceControl`.
- Внутри каждого workspace создаются собственные `BleRobotClient`, `NodesWindow`, telemetry queues, timers, Error History, Charging/Stress sessions и локальные состояния.
- Полное левое меню находится внутри каждого workspace, поэтому выбор вкладки переключает весь контекст приложения, а не только график или имя робота.
- Неактивные вкладки остаются живыми: BLE, polling, telemetry collection и тестовые сессии продолжают работать.
- Заголовок вкладки показывает модель/BLE-имя, подключение, SOC, RTK и непрочитанные ошибки.
- Закрытие вкладки выполняет bounded shutdown только её workspace: останавливает таймеры/тесты, закрывает сервисный UI и освобождает BLE. Остальные роботы не отключаются.
- При активном тесте закрытие вкладки требует подтверждения.
- При закрытии всего приложения последовательно завершаются все Robot Workspace и только затем завершается процесс.

## Architecture

Прежний одно-роботный `MainWindow` перенесён в `RobotWorkspaceControl`. Новый `MainWindow` является только контейнером вкладок. Благодаря этому мульти-роботный режим не использует общий `_currentRobot` и не смешивает телеметрию разных устройств.

## Verification

- `tools/verify_protocol.py` проверяет наличие per-workspace BLE-клиента и lifecycle мульти-вкладок.
- `tools/verify_ui_architecture.py` проверяет RobotTabs, кнопку добавления, per-robot navigation и shutdown отдельной вкладки.

---

<!-- source: RELEASE_NOTES_v0.36.1.md -->
# LUBA Service Lab 0.36.1

## Полевой монитор / RTK

- Карточка позиционирования на основной схеме Полевого монитора приведена к тому же визуальному формату, что и карточка сигналов в «Тест RTK»: отдельные блоки GNSS робота, GNSS RTK-станции и линии робот ↔ RTK.
- Ниже в той же карточке отдельно показаны VIO, INS/Fusion, LoRa и AGCL; цвета берутся из тех же независимых состояний, что и в «Тест RTK».
- Неоднозначные подписи `Signal R 3 / Signal B 3 / Link 3` заменены на явные `УРОВЕНЬ R/B · ... · код N` и `ЛИНИЯ RTK · ... · код N`.
- В интерфейсе указано, что R/B/Link — категориальные коды упакованного `rpt_rtk.disStatus`, а не RSSI/dBm. Код 3 в текущем декодере отображается как GOOD; Link дополнительно оценивается по RTK status и возрасту поправок.

## Устранение «зависшего» RTK-сигнала

- Исправлена причина, по которой R/B/Link могли оставаться видимыми после выключения робота: `ResetLiveTelemetry()` раньше не очищал три текстовых поля RTK Test.
- RTK/GNSS-сигналы больше не наследуются из `_lastPositioningSnapshot` бесконечно. Старые значения разрешено использовать только в коротком трёхсекундном окне между пакетами.
- Watchdog соединения очищает живые RTK/GNSS/VIO/INS-индикаторы, если свежих пакетов нет более 3 секунд. Исторические графики при этом не стираются.
- Номер LoRa как конфигурационное значение не сбрасывается только из-за краткой задержки телеметрии; при реальном отключении/смене робота он очищается обычным reset-процессом.

## LoRa / Mammotion Kit 4.7.1.0

- По приложенному архиву Mammotion Kit подтверждено: DeviceStateWatchService получает поле `lora_no` локально от робота.
- В трассе чтение `lora_no` соответствует MessageBus-запросу к MAINCTL `cmd=38`, `cmd_sub=27`; сразу после ответа Mammotion Kit логирует `get_lora_reg`.
- Подтверждён бинарный формат регистра на двух сохранённых примерах и добавлен его декодер в строку LoRa.
- Сохранён существующий MamoSuite-путь `MctlSys field 33/op=1 → field 34`; дополнительно добавлен безопасный read-only fallback Mammotion Kit `38/27`.
- Источник полученного номера теперь сохраняется в snapshot и показывается в карточке LoRa (`MamoSuite`, `Mammotion Kit · MessageBus 38/27` или `Robot state report`).

## Проверка

- `tools/verify_protocol.py` — PASS.
- `tools/verify_ui_architecture.py` — PASS.
- Все XAML-файлы проходят XML-парсинг; дубликатов `x:Name` в `NodesWindow.xaml` нет.
- В текущей среде отсутствуют .NET SDK/MSBuild, поэтому финальную Windows-компиляцию необходимо выполнить через штатный build-скрипт на Windows.

---

<!-- source: RELEASE_NOTES_v0.36.0.md -->
# LUBA Service Lab 0.36.0

## AGCL

- AGCL больше не полагается на однажды выбранный транспорт: PDT проверяется повторно после смены состояния робота.
- Успешный AGCL обновляется раз в минуту; неудачный запрос повторяется через 10 секунд.
- Прямой канал использует серию до 32 запросов с интервалом 120 мс, затем автоматически проверяется резервный PDT_INFO.
- AGCL разрешён в коротком сервисном окне полевого наблюдения; обычная телеметрия восстанавливается после запроса.
- В Полевом мониторе L1/L2/L5 показаны цветными прогресс-барами и сохраняется время последнего успешного измерения.

## RTK / GNSS

- Исправлено назначение полей MamoSuite: BL1/BL2 относятся к роботу, CL1/CL2 — к опорной RTK-антенне.
- Из `rpt_rtk.disStatus` добавлены отдельные Signal R, Signal B, состояние канала робот–RTK и RTK Mode.
- Эти значения добавлены в Полевой монитор, карточки RTK и временной график теста позиционирования.

## LoRa и Auto Map Run

- Чтение LoRa выполняется серией запросов `MctlSys field 33 / op=1`; ответ ищется также во вложенной структуре.
- Добавлена запись LoRa через `LoraCfgReq op=2` и обязательное контрольное чтение.
- Auto Map Run умеет автоматически прочитать и сохранить номер владельца, установить сервисную RTK и вернуть исходный номер после остановки либо ошибки.
- Добавлен Reset остаточного состояния, проверка станции/RTK, настраиваемая продолжительность и виртуальная траектория робота.

## Интерфейс и устойчивость

- Увеличены шрифты питания, температур, связи и LiDAR на схеме Полевого монитора.
- Состояния робота, RTK, VIO, INS и LoRa выделяются цветными плашками.
- В Полевом мониторе графики и журнал отклонений остаются скрыты и не записываются без явного запуска.
- Раздел Электроника содержит 13 проверок MamoSuite: IR, BMS, RTK, левый/правый мотор, LoRa, AS5600, 4G Module, 4G Hub, Wi-Fi, Camera, MCU и IMU.
- Временная шкала ошибок содержит дату/время, масштабирование, выбор записи и подробную подсказку точки; фильтры используют контрастную тёмную тему.
- Все графики используют отдельные шкалы, ненавязчивые линии MIN/MAX и нулевую нижнюю границу для неотрицательных параметров.
- Сохранено исправление 0.35.1: ограниченная очередь capture и защита интерфейса от падения на единичном пакете.

---

<!-- source: RELEASE_NOTES_v0.35.1.md -->
# LUBA Service Lab 0.35.1

- Устранён риск падения приложения при плотном потоке телеметрии во время возврата робота на базу.
- Запись JSONL переведена на одну ограниченную фоновую очередь вместо множества параллельных файловых операций.
- Убран принудительный сброс файла после каждой строки; данные записываются безопасными пакетами.
- При перегрузке журнал может пропустить часть RAW-пакетов, но BLE и интерфейс продолжают работать.
- Единичная ошибка применения живой телеметрии больше не завершает WPF-приложение.

---

<!-- source: RELEASE_NOTES_v0.35.0.md -->
# LUBA Service Lab 0.35.0

- Полевой монитор упрощён до текущего состояния и единой схемы робота.
- Удалены видимые ссылки на разделы, все графики, журнал отклонений и управление записью.
- Автоматическая генерация отклонений в Полевом мониторе отключена.
- Увеличены шрифты карточек колёс и трёх колонок позиционирования; добавлены более ясные пиктограммы.
- Реализовано штатное чтение номера LoRa по пути MamoSuite 2.5.1.0: `MctlSys` поле 33, `LoraCfgReq.op=1`; ответ разбирается из поля 34, `LoraCfgRsp.cfg`.
- Запрос номера LoRa выполняется при первом системном обновлении после подключения и повторяется не чаще одного раза в 30 секунд.

---

<!-- source: RELEASE_NOTES_v0.34.1.md -->
# Luba Service Lab 0.34.1

- Полная схема робота возвращена на Полевой монитор и больше не скрывается.
- На схеме одновременно выводятся четыре колеса, два режущих мотора, подъём деки, питание, температуры, позиционирование, GNSS AGC, связь и LiDAR.
- Верхняя часть содержит шесть компактных сводок: питание, приводы, позиционирование, связь, здоровье и электроника.
- Сводные карточки не заменяют телеметрию: все подробные графики питания, колёс, ножей, температур и навигации снова находятся на этой же странице.
- Высота подробных графиков уменьшена для более плотного и читаемого размещения.
- В блок схемы добавлены отдельные оценки GNSS Robot, GNSS Antenna и Robot ↔ RTK.
- Блок связи показывает BLE, Wi‑Fi, 4G и LoRa.
- Журнал отклонений текущего подключения снова виден на Полевом мониторе.
- Сохранены пакетный AGCL раз в минуту и исправление запуска Auto Map Run.

---

<!-- source: RELEASE_NOTES_v0.34.0.md -->
# Luba Service Lab 0.34.0

- Полевой монитор реорганизован в пять сводных карточек: питание, приводы, позиционирование, связь и здоровье робота.
- Подробные графики колёс и режущих моторов убраны с главной страницы; сбор телеметрии и отдельные тестовые разделы сохранены.
- Нажатие на сводную карточку открывает соответствующий подробный раздел.
- Из теста позиционирования убраны дублирующие карточки RTK/качества и сырых GNSS-полей над основным блоком Robot/Antenna/Link.
- GNSS робота, GNSS RTK-станции и Robot ↔ RTK показывают оценку GOOD/ATTENTION/POOR вместе с исходными значениями.
- GNSS AGC сокращён до L1, L2 и L5. Значения находятся внутри полос: 0–59,5 — зелёный, 59,5–70 — предупреждение, выше 70 — красный.
- Автоматический AGCL выполняется раз в минуту пакетом до 16 запросов с интервалом 250 мс и прекращается сразу после ответа.
- Исправлено падение Auto Map Run из-за отсутствующего ресурса `FailBrush`.

Чтение LoRa Number всё ещё не подтверждено на прошивках, которые не включают `rtkBaseNum` в общий отчёт. Непроверенная команда чтения/записи намеренно не добавлялась.

---

<!-- source: RELEASE_NOTES_v0.33.0.md -->
# Luba Service Lab 0.33.0

- AGCL сначала запрашивается точной командой MamoSuite `rover_agc`: MessageBus `130/60`, данные `agc 1 5`.
- Старый асинхронный `PDT_INFO` сохранён как резервный путь через сервисный канал `166/1`; после него канал закрывается командой `166/3`.
- Неудачный AGCL больше не блокирует всю телеметрию каждую секунду: интервал увеличен, повтор отсутствующего канала ограничен паузой 30 секунд.
- Пределы `l1_avg`, `l2_avg`, `l5_avg` приведены к конфигурации MamoSuite: 0–70.
- LoRa Number формата `868.2.1.5219` извлекается из живого отчёта робота (`rtkBaseNum`) и автоматически передаётся в карточку позиционирования и Auto Map Run.
- Auto Map Run блокируется при состоянии «Пауза / возврат» и при отсутствии RTK FIX для наружного варианта.
- После команды запуска приложение ждёт реального движения до 12 секунд. При отсутствии подтверждения отправляется защитная остановка и выводится диагностическое сообщение.
- Все графики показывают ненавязчивые линии и подписи MIN/MAX. Автомасштаб неотрицательных показателей начинается с нуля; подписывание каждой промежуточной точки по умолчанию выключено для плавной отрисовки.

Важно: точная упаковка команды Auto Map Run всё ещё восстановлена статически из APK. Автоматический сброс остаточного задания не добавлялся без подтверждённой безопасной protobuf-команды.

---

<!-- source: RELEASE_NOTES_v0.32.0.md -->
# Luba Service Lab 0.32.0

- Локальная запись маршрута заменена на экспериментальный запуск встроенного Auto Map Run через PDT-протокол MamoSuite 2.5.1.0.
- Для обычных RTK-моделей выбирается Outdoor RTK, для профилей с LiDAR — Vision NoStar.
- Перед запуском показаны обязательные условия: зарядная станция, Ready, свободная зона 2×2 м.
- Активные тесты колёс и ножей блокируют запуск.
- Пользовательский таймер завершает штатный тест, а отключение BLE повторяет аварийную команду остановки.
- Виртуальная карта продолжает отображать координаты, RTK-качество, путь и расстояние.
- LoRa робота в этой версии не изменяется: постоянная запись остаётся заблокированной до доказательства точного protobuf-формата.

Важно: упаковка `PdtTestReq` восстановлена статически из Flutter AOT APK и требует первой проверки на роботе. При испытании держите робот в свободной зоне и будьте готовы нажать STOP.

---

<!-- source: RELEASE_NOTES_v0.31.0.md -->
# Luba Service Lab 0.31.0

## AGCL

- AGCL запускается первым после подключения робота.
- На время PDT/AGCL приостанавливаются фоновые исходящие запросы.
- Общий канал удерживается до совпадающего `PDT_INFO_RSP`; тайм-аут увеличен до 5 секунд.
- Ручное обновление в RTK-тесте использует ту же эксклюзивную последовательность и после завершения восстанавливает автоопрос.
- Декодер принимает только собственные сессии `agc_req_*`, чтобы BMS/PDT-ответы не попадали в AGCL.

## Полевой монитор и RTK

- Позиционирование оформлено тремя крупными колонками с иконками: состояние, спутники и GNSS AGC.
- Добавлены отдельные показатели GNSS робота, GNSS RTK-станции и канала робот–RTK на основе доступных сырых полей MamoSuite.

## Электроника

- Состав приведён к 13 тестам MamoSuite: IR Sensor, BMS, RTK, Left Motor, Right Motor, LoRa, AS5600 Sensor, 4G Module, 4G Hub, Wi-Fi, Camera, MCU и IMU.
- Удалены Keypad, общий Wheel Motor, Cutter Motor и Lift Motor.

## Ошибки робота

- Название ошибки и счётчик всегда видны по всей ширине строки, даже при короткой пропорциональной заливке.
- Временная шкала получила адаптивные подписи времени, даты и года; наведение показывает точное время, код, узел и имя ошибки.
- Выпадающие элементы фильтров получили принудительный тёмный шаблон и контрастное выделение.

## Auto Map Run

- Добавлена задаваемая продолжительность 1–240 минут.
- Виртуальная карта рисует текущую позицию, маршрут и расстояние по координатам VIO.
- Сегменты маршрута окрашиваются по RTK: FIX, FLOAT и отсутствие решения.
- Неподтверждённая команда физической записи LoRa не отправляется; номер владельца сохраняется без риска потери клиентской привязки.

---

<!-- source: RELEASE_NOTES_v0.30.0.md -->
# LUBA Service Lab 0.30.0

## AGCL / PDT

- Перестроен глобальный опрос AGCL для всех поддерживаемых моделей по последовательности MamoSuite: подтверждение PDT Mode → пауза 500 мс → `PDT_INFO_REQ` type `181`, module `60`, session `agc_req_<timestamp>`.
- Убрано дополнительное включение отдельного `SYS_TODEV_MSG_BUS` PDT-канала из реализации AGCL.
- `PDT_INFO_RSP` принимается асинхронно из общего входящего protobuf-потока и сопоставляется по `sessionId` с префиксом `agc`.
- AGCL извлекается только из `PdtInfoRsp.pdtData.dataMsg`; рекурсивный поиск произвольных вложенных чисел удалён.
- Принимаются только три корректных целых значения в порядке `AGCL1 / AGCL2 / AGCL5`.
- При пропуске нового ответа сохраняются последние валидные значения и отображается состояние устаревших данных.
- В диагностический журнал добавлены TX sessionId, RX `PDT_INFO_RSP` и исходный `dataMsg`.

## Производительность LUBA Mini

- Входящая телеметрия отделена от UI: интерфейс получает объединённый последний snapshot не чаще 5 раз в секунду.
- При перегрузке устаревшие UI-обновления заменяются последним актуальным состоянием вместо накопления очереди.
- Для Mini ограничена история точек графиков; полная схема робота не перестраивается на каждый BLE-пакет.
- Первичная диагностика запускается последовательно: Communication → IMU → PDT/AGCL; параллельные запросы блокируются.
- Добавлены диагностические счётчики packets/s, UI updates/s, queue size и среднего времени обработки.

## BLE-список и модель робота

- Элементы списка отображаются как `Device Name · Product Model Name`.
- Добавлен постоянный локальный кеш модели по стабильному BLE ID с резервным ключом Device Name.
- После первого успешного подключения модель сохраняется и используется при следующих сканированиях.
- При доступном Mammotion Service модель уточняется один раз по точному Device Name, после чего строка обновляется без повторного BLE-сканирования.
- Для неизвестного робота выводится `Модель не определена`; внутренние обозначения нормализуются перед показом.

## Уведомления

- Hover кнопки «Уведомления» показывает последнее реально полученное событие: время, код, название, полный текст/рекомендацию, уровень и статус `Новое / Прочитано`.
- Если событий нет, выводится `Уведомлений от робота нет`.
- Красная точка и мигание работают только при непрочитанных событиях; hover не помечает событие прочитанным.
- Прочтение происходит только при нажатии на кнопку; история уведомлений сохраняется локально.

## Тест RTK и позиционирование

- RTK, VIO и INS/Fusion на графиках отображаются именованными состояниями вместо внутренних числовых кодов.
- Цвет сегмента зависит от состояния; `НЕТ ДАННЫХ` остаётся серым, а пропуски не превращаются в нули и не соединяются ложной линией.
- Hover показывает время и название состояния; легенда использует ту же цветовую политику.
- На спутниковом графике убраны MIN/AVG/MAX, оставлены текущие фактические значения серий.
- Карточки RTK/Field Monitor получили динамическую высоту, перенос текста и независимые индикаторы RTK, качества, VIO, INS/Fusion, R/BL1/BL2/CL1/CL2, AGCL и LoRa.
- Один плохой параметр больше не перекрашивает всю карточку.
- LoRa Client Number очищается при смене/отключении робота и не переносится между роботами; серверное подтверждённое значение сохраняется и больше не перезаписывается обычным RTK snapshot.
- Неподтверждённый прямой PDT-запрос номера LoRa намеренно не выдуман: до появления точной команды приложение показывает `НОМЕР НЕ ПОЛУЧЕН`, а Mammotion Service используется как подтверждённый дополнительный источник.

## Communication / узлы

- Карточка 13 соединений переработана: цветной индикатор слева, название отдельной колонкой, статус справа.
- Убраны лишние символы возле разделителей; `PASS / FAIL / НЕТ ДАННЫХ` имеют отдельные цвета.
- Сохранён итоговый счётчик `ВСЕГО 13 · PASS … · FAIL … · НЕТ ДАННЫХ …`.
- Camera считается проверкой связи с visual-модулем по фактической VIO/VSLAM-телеметрии.
- Узлы без подтверждённого источника не получают выдуманный PASS и остаются `НЕТ ДАННЫХ`.

## Камеры

- Удалена пустая отдельная карточка «Камеры» с неподтверждёнными полями `Передняя / Задняя / Поток`.
- Строка Camera в Communication оставлена как реальная проверка связи visual-модуля.
- Отдельная карточка камеры может быть возвращена после реализации подтверждённого MamoSuite-запроса `260 / receiver 26 / sender 14 / command 160` и разбора реального `cameraStates`.

## Электроника

- Графики разделены на визуальные группы «Температуры» и «Остальные параметры».
- Температуры электроники используют общую шкалу °C и единую температурную политику.
- CPU/RAM/eMMC %, IMU acceleration/gyro и Wi-Fi/4G RSSI вынесены на отдельные графики по единицам измерения.
- PASS/FAIL не возвращён в числовые графики; графики показывают реальные величины.

## Гарантия

- После успешного получения серверных данных показывается компактное уведомление с датой окончания `ДД.ММ.ГГГГ` и количеством оставшихся дней.
- Цвет зависит от остатка гарантии: зелёный >90 дней, жёлтый 31–90, оранжевый 1–30, красный после окончания.
- Уведомление показывается один раз для конкретного робота в рамках текущего запуска приложения и не попадает в историю уведомлений робота.
- При отсутствии серверных гарантийных данных пустое окно не показывается.

## Ошибки робота

- Для «События по узлам» 100% соответствует максимальному количеству ошибок среди узлов; остальные полосы масштабируются относительно него.
- Для «Топ ошибок выбранного узла» 100% соответствует самой частой ошибке выбранной группы.
- Полосы увеличены по высоте; названия и счётчики размещены внутри с контрастным текстом и внутренними отступами.
- Короткие полосы остаются пропорциональными; полный текст доступен в tooltip, а счётчик выводится внутри, когда физически помещается.
- Hover подсвечивает всю полосу; клик по узлу фильтрует соседний список топ-ошибок.
- Добавлен интерактивный timeline: X = реальный период времени, Y = строки узлов, точки = отдельные события с цветом severity.
- Hover точки показывает время, узел, уровень, код и название; клик выбирает соответствующую запись полной таблицы.
- Близкие точки визуально кластеризуются без удаления исходных событий; zoom перестраивает видимый диапазон.
- Подготовка snapshot и фильтрация выполняются вне UI-потока, число одновременно отрисованных точек ограничено, таблица использует виртуализацию.

## Проверка сборки

- Версия проекта поднята до `0.30.0`.
- XAML/XML и структура проекта проходят статическую проверку в среде подготовки.
- В этой среде отсутствует .NET SDK, поэтому финальный `dotnet publish` необходимо выполнить на Windows через `build-release.bat`.

---

<!-- source: RELEASE_NOTES_v0.3.1.md -->
# LUBA Diagnostic Lab v0.3.1

Исправляющий выпуск для Windows.

## Исправлено

- Устранена ошибка сборки `CS0104` в `NodesWindow.xaml.cs`.
- Диалог выбора архива для анализа логов теперь явно использует WPF-класс `Microsoft.Win32.OpenFileDialog` и не конфликтует с `System.Windows.Forms.OpenFileDialog`.

Функции и подтверждённые BLE/PDT-команды версии 0.3.0 не изменялись.

---

<!-- source: RELEASE_NOTES_v0.3.0.md -->
# LUBA Diagnostic Lab v0.3.0

## Что изменилось

- Главный экран больше не повторяет Mammotion Kit по узлам: доступны диагностические тесты, полевой монитор, анализ логов и история диагностики.
- Тест зарядки сохраняет напряжение, ток, SOC, температуру батареи и температуру станции, когда QC-отчёт станции реально получен.
- Добавлен ручной тест разрядки с временной шкалой, оценкой просадки и автоматическим итогом `PASS / ВНИМАНИЕ / FAIL`.
- Добавлен циклический тест подъёма `25 → 70 → 25 мм` с числом повторов от 1 до 100 и паузой между командами.
- Тесты колёс и ножей сохранили подтверждённые команды Mammotion Kit, PDT и ручную немедленную остановку.
- Полевой монитор объединяет питание, активность колёс/ножей/подъёма, температуры и журнал отклонений.
- Анализатор работает локально с ZIP, вложенными ZIP/ZST, TAR.ZST, JSONL и распакованными папками.
- Сессии классифицируются как рабочие, короткие или пустые/без времени. Пустые сессии не смешиваются с рабочей статистикой, но учитываются при поиске возможных перезагрузок.
- Локальная база ошибок используется для имени, узла и рекомендации. Анализатор также ищет глубокий разряд, повторные парковки и повторяющиеся ошибки.
- Каждый разбор сохраняется в историю для сравнения до и после ремонта.

## Важные обозначения

- `измерение` — значение присутствовало в ответе робота или журнале;
- `оценка` — вычислено из общего тока BMS и активности потребителей;
- `возможный` — вывод сделан по совокупности косвенных признаков.

Приложение не подставляет выдуманный ноль вместо отсутствующей температуры станции или тока отдельного драйвера.

## Сборка

1. Полностью закройте запущенный `LubaLinkInspector.exe`, чтобы файл публикации не был заблокирован.
2. Запустите `build-release.bat` или откройте `LubaLinkInspector.sln` в Visual Studio 2022.
3. Для Visual Studio используйте `Release | x64` и .NET 8 SDK.
4. Готовый одиночный EXE появится в `artifacts\win-x64`.

## Первый контроль после сборки

1. Подключитесь к роботу и убедитесь, что полевой монитор получает BMS и моторную телеметрию.
2. Проведите короткий тест разрядки и проверьте появление JSON в `%LOCALAPPDATA%\LUBA Diagnostic Lab\TestSessions`.
3. На свободном механизме выполните один цикл подъёма.
4. Откройте известный ZIP/JSONL в анализаторе и проверьте вкладки сессий и ошибок.
5. Температуру станции считайте подтверждённой только если в интерфейсе появилось числовое значение из QC-отчёта типа 3.

---

<!-- source: RELEASE_NOTES_v0.29.2.md -->
# LUBA Service Lab 0.29.2

## Ошибки робота

- Полосы графиков «События по узлам» и «Топ ошибок выбранного узла» увеличены по высоте.
- Названия узлов и ошибок перенесены внутрь самих полос.
- Для подписей и счётчиков использован контрастный светлый текст, чтобы они читались поверх заливки.
- Длинные названия продолжают переноситься на несколько строк; высота строки растёт автоматически.
- Нормализация сохранена: 100% получает максимальное количество событий в соответствующем графике, остальные полосы масштабируются относительно этого максимума.
- Отдельные подписи над полосами убраны, чтобы графики стали компактнее и нагляднее.

---

<!-- source: RELEASE_NOTES_v0.29.1.md -->
# LUBA Service Lab 0.29.1

- Исправлена ошибка компиляции CS0019 в выражении выбора wheel/cutter/lift для облегчённого опроса LUBA Mini.
- Все изменения и функции версии 0.29.0 сохранены.

---

<!-- source: RELEASE_NOTES_v0.29.0.md -->
# LUBA Service Lab 0.29.0

- Для LUBA Mini добавлен щадящий опрос: wheel/cutter/lift читаются по очереди вместо пакетной серии.
- Интервалы BMS, подробного BMS, состояния, температуры станции, IMU и Communication на Mini увеличены.
- Автоматическое чтение постоянной истории ошибок при подключении отключено; оно запускается вручную.
- Входящие BLE-пакеты передаются в WPF неблокирующим способом.
- AGCL инициализируется в правильном порядке: PDT Mode → подтверждение → асинхронный PDT-канал → type 60.
- Верхняя строка состояния стала компактнее, все шесть индикаторов помещаются в одну строку.
- Изображения колёсных и режущих моторов на схеме увеличены.
- Позиционирование разделено на три колонки: состояние, спутники и GNSS AGC.
- Карточка состояния подключений расширена до 13 пунктов со сводкой PASS/FAIL/нет данных.
- Тяжёлая временная шкала полностью удалена из раздела ошибок вместе с фоновыми расчётами.
- Графики событий по узлам и топа ошибок получили длинные нормированные полосы, раздельные подписи и счётчики.

---

<!-- source: RELEASE_NOTES_v0.28.0.md -->
# LUBA Service Lab 0.28.0

- Исправлено чтение AGCL на LUBA Mini и прошивках с отличающимся внешним типом PDT; BMS-пакеты и батарейные сессии не могут быть приняты за AGCL.
- Тяжёлое чтение метаданных и локальной истории перенесено из первого BLE-подключения в фон.
- BLE-обработчики состояния переведены на неблокирующее обновление интерфейса.
- Схема Полевого монитора переведена на адаптивную сетку без перекрывающихся карточек.
- Значения в карточках переносятся на отдельные строки; блоки получили минимальную ширину.
- Подъём показывает только фактическую высоту и отдельный графический индикатор.
- Последняя корректная температура сохраняется до получения нового корректного значения; ложные точки на графики не добавляются.
- В Электронике добавлена карточка состояний 4G Module, 4G Hub, Wi-Fi, Camera, MCU, IMU и IR Sensor с цветными PASS/FAIL/нет данных.
- Уведомления перемещены вправо к индикатору подключения; кнопка обновления модели удалена.
- Под BLE, Wi-Fi и 4G добавлены трёхточечные индикаторы уровня сигнала.
- RTK, VIO и LiDAR получили компактные цветные подписи состояния.
- В Полевом мониторе и вкладке RTK добавлена оценка качества сигнала RTK GOOD/POOR.
- Исправлены предупреждения nullable-декодирования и необработанного Dispatcher.BeginInvoke.

---

<!-- source: RELEASE_NOTES_v0.27.0.md -->
# LUBA Service Lab 0.27.0

## Исправление AGCL

- Устранена причина неверных значений вроде `38 / 56 / 0`: параллельный ответ BMS больше не может быть принят за ответ AGC.
- Декодер принимает AGCL только из внешнего сообщения PDT типа `181` и проверяет сессию `agc_req_*`.
- AGCL1, AGCL2 и AGCL5 читаются из фактического `PdtItem.dataMsg` в том же порядке, что MamoSuite 2.8.1.0.
- Поддержаны подписанные варианты `AGCL1/AGC1/L1`, `AGCL2/AGC2/L2`, `AGCL5/AGC5/L5`.
- Пределы индикации: AGCL1 — 70, AGCL2 — 80, AGCL5 — 80.
- Круглая кнопка ручного обновления и автоматический опрос раз в секунду сохранены; ошибочный новый запрос не стирает последние корректные значения.

## Ошибки робота

- Подготовка сводок, узлов, топа и шкалы выполняется вне UI-потока.
- Близкие входящие обновления объединяются, чтобы не запускать несколько тяжёлых перестроений подряд.
- Временная шкала группирует все события максимум в 250 визуальных интервалов.
- Полная история сохраняется, а таблица отображает по 500 записей с кнопкой дальнейшей загрузки.
- Выбор узла динамически перестраивает топ и отфильтрованный список.

## Уведомления

- Новое событие, действительно переданное роботом, появляется всплывающей карточкой рядом с кнопкой «Уведомления».
- Цвет карточки зависит от важности; несколько событий показываются по очереди.
- Карточка закрывается автоматически через пять секунд, задерживается при наведении и открывает сохранённую историю по нажатию.

## Полевой монитор

- Дублирующие верхние карточки скрыты.
- Расширенная схема робота теперь содержит питание и мощность, температуры батареи/BQ/MOS/станции, четыре колеса, два ножа, подъём, RTK/VIO/Fusion, спутники, AGCL, Wi-Fi/4G и поддерживаемый LiDAR.
- Поля колёс и схема увеличены, длинный текст переносится.
- RTK, VIO, Fusion, спутники и сетевые сигналы окрашиваются независимо друг от друга.

---

<!-- source: RELEASE_NOTES_v0.26.2.md -->
# LUBA Service Lab 0.26.2

## AGCL и позиционирование

- Исправлен бинарный запрос включения PDT message-bus mode по точной схеме MamoSuite 2.8.1.0: `type=166`, `typeCommand=1/3`, `recvDeviceId=30`, `sendDeviceId=14`.
- Ответ AGCL разбирается по реальной цепочке `PdtInfoRsp.field3 → PdtItem.field1 dataMsg`; поддерживаются как подписанные, так и позиционные значения AGCL1/AGCL2/AGCL5.
- Автоматический AGCL-опрос выполняется раз в секунду без накопления параллельных запросов; добавлена круглая кнопка немедленного обновления.
- Последние корректные AGCL сохраняются при тайм-ауте или ошибке следующего чтения и очищаются только при отключении/смене робота.
- R, BL1, BL2, CL1 и CL2 читаются из фактических полей отчёта RTK; спутники окрашиваются: меньше 10 — красный, 10–20 — оранжевый, больше 20 — зелёный.
- RTK показывает только состояние; RTK, VIO, INS и спутниковые значения получают независимую подсветку.

## Ошибки и уведомления

- Удалены диагностические цепочки.
- Раздел ошибок полностью прокручивается; события по узлам и топ ошибок динамические, выбор узла автоматически фильтрует топ и полную таблицу.
- Внизу сохранены полный список найденных ошибок и общая временная шкала телеметрии со всеми маркерами ошибок.
- Подготовка временной шкалы, сортировка маркеров и объединение локальной JSON-истории выполняются вне UI-потока; число одновременно рисуемых интервалов ограничено без удаления записей из таблицы.
- Переход на раздел не запускает блокирующий BLE-запрос; повторное чтение выполняется явно или фоном.
- Добавлены мгновенные уведомления из настоящего `selfCheckStatus`: физический STOP, аварийный STOP, ключ безопасности, подъём/наклон, моторы, RTK, спутники, позиционирование, заряд и другие состояния робота.
- Верхняя кнопка уведомлений принимает только события робота; непрочитанная точка мигает и снимается после открытия, история сохраняется.

## Сервер, подключение и интерфейс

- Удалённая карточка оставляет только Device Name, Device SN, Product Model Name, Device Version, Region Spec и гарантию: начало, окончание, оставшиеся дни и статус. Даты отображаются без времени.
- При активной серверной сессии кнопка облака сразу открывает отдельное окно поиска по Device Name без повторного логина и пароля.
- Первое BLE-подключение сначала использует сохранённый Bluetooth address и только при неудаче выполняет полный поиск устройств.
- В верхней панели показываются живые Wi-Fi и 4G; индикатор LoRa удалён.
- Все оперативные карточки, графики и параметры очищаются при отключении или смене робота.

## Графики и цветовая политика

- Из электроники удалены PASS/FAIL-графики; температуры и другие измерения соединяются линиями, а график связи не показывает min/avg/max.
- В тесте зарядки оставлена одна основная кривая фактического тока BMS.
- В полевой монитор добавлена текущая мощность.
- Измеряемые числовые параметры выводятся до десятых; счётчики, коды, версии и идентификаторы остаются целыми.
- Для тока, мощности и скорости применяется знаковый градиент: отрицательные значения от светло-красного к красному, положительные от светло-зелёного к зелёному, ноль нейтральный.
- Температуры используют общие зоны: до 30 °C — нейтральная, 30–40 °C — жёлтая, 40–50 °C — оранжевая, от 50 °C — красная.

---

<!-- source: RELEASE_NOTES_v0.26.1.md -->
# LUBA Service Lab 0.26.1

- Исправлена ошибка Windows-сборки `CS0104` в `RemoteRobotWindow.xaml.cs`.
- Обработчик ввода Device Name теперь явно использует WPF-тип `System.Windows.Input.KeyEventArgs` и не конфликтует с `System.Windows.Forms.KeyEventArgs`.
- Все функции версии 0.26.0 сохранены.

---

<!-- source: RELEASE_NOTES_v0.26.0.md -->
# LUBA Service Lab 0.26.0

Накопительное обновление протокола, ошибок и удалённой диагностики.

- AGCL переведён с неподдерживаемой текстовой команды на MamoSuite PDT: включение канала, `PdtInfoReq` type 60, уникальная сессия и асинхронный `PdtInfoRsp`.
- AGCL работает в независимом приоритетном цикле, не ждёт Communication/IMU; добавлена круглая кнопка ручного обновления.
- Последние корректные AGCL не стираются при таймауте. Пределы: L1 70, L2 80, L5 70; значения выше 100 отмечаются как вероятная аппаратная неисправность.
- Исправлены поля GNSS: R=`gpsStars`, BL1/BL2 извлекаются из `disStatus`, CL1/CL2 — из `latStd`.
- VIO читает состояние, X/Y, курс, яркость и число признаков; прежний выдуманный INS заменён реальным Fusion/VSLAM из `vslamStatus`.
- Добавлен разбор push-событий работы, ошибок, задания и навигации. Только эти пакеты создают непрочитанное уведомление в верхней строке.
- Wi‑Fi и 4G получают состояния из сетевого блока системного отчёта; LoRa удалена из верхней панели.
- Раздел ошибок прокручивается; диагностические цепочки удалены. Выбор узла динамически перестраивает топ ошибок и фильтрует полную таблицу.
- На общей шкале ошибок отображаются SOC, RTK, VIO и все маркеры событий. Открытие раздела не запускает блокирующий запрос BLE.
- При подключённом Mammotion Service кнопка облака открывает отдельное окно удалённой проверки по Device Name: основное, гарантия, прошивки, SIM/4G, ремонты, отчёты и безопасный статус камер.
- Первое BLE-подключение ускорено: короткая установка соединения, cached-first поиск FFFF и две быстрые полные попытки вместо многократного ожидания.
- В тесте зарядки оставлена одна кривая тока — фактический ток BMS со знаком.

---

<!-- source: RELEASE_NOTES_v0.25.0.md -->
# LUBA Service Lab 0.25.0

Накопительное обновление полевого мониторинга, позиционирования и диагностики.

- Исправлена очистка всех живых графиков и приборов после отключения: элементы очищаются независимо от того, в каком окне WPF они размещены.
- При потере BLE очищаются текущие параметры, модель, прошивка и серверная карточка; накопительная история ошибок и завершённые тесты сохраняются.
- Автоматическое переподключение повторно восстанавливает модель, профиль, системный снимок, фоновый опрос и серверную карточку.
- Серверная кнопка сокращена до облака и цветного статуса: зелёная галка, красный крест или жёлтое ожидание.
- Серверное поле `productModelName` имеет приоритет; внутренние китайские суффиксы удаляются, название приводится к формату `LUBA 2 AWD 5000`.
- Верхняя строка показывает только уведомления, реально переданные роботом. Непрочитанное уведомление отмечается мигающей красной точкой; после открытия история остаётся.
- Раздел ошибок больше не открывает отдельное окно. Добавлены встроенная большая таблица, фильтры, сводки, топы, диагностические цепочки и временная шкала.
- В электронике удалена дублирующая карточка CPU/памяти. PASS окрашивается зелёным, FAIL — красным; история результатов отображается на графиках.
- AGCL1/2/5 опрашиваются приоритетно каждые 8 секунд одним коротким запросом. Ошибка нового запроса не стирает последний успешный результат; показывается время обновления и признак устаревания.
- Пределы AGCL приведены к значениям Mammotion Kit: L1 70, L2 80, L5 80.
- Добавлено чтение отдельных protobuf-категорий LOCATION и VIO, отдельный INS-статус и резервное извлечение подробных спутниковых счётчиков из вложенного GNSS-отчёта.
- Последние корректные RTK/VIO/INS и R/BL1/BL2/CL1/CL2 сохраняются до получения новых значений и очищаются только при фактическом отключении робота.

---

<!-- source: RELEASE_NOTES_v0.24.1.md -->
# LUBA Service Lab 0.24.1

- исправлена ошибка компиляции `CS0246` в `MammotionOpenApiClient.cs`;
- добавлен обязательный импорт `System.Net.Http` для `HttpClient` и `HttpResponseMessage`;
- все функции версии 0.24.0 сохранены без изменений.

---

<!-- source: RELEASE_NOTES_v0.24.0.md -->
# LUBA Service Lab 0.24.0

- авторизация через Mammotion Service/Kit (`grant_type=password`) вместо developer Open API;
- DPAPI-хранилище логина и пароля с автоматическим входом при запуске;
- серверная карточка, гарантия и модель применяются только к точному BLE-имени подключённого робота;
- повторный вход при истечении токена и безопасный журнал без пароля;
- автоматический монитор MCU/SoC, CPU/X3, памяти, IMU, камер и Bluetooth/Wi‑Fi/4G;
- GNSS AGCL1/AGCL2/AGCL5 в верхней карточке RTK, повторный опрос и корректные зоны 70/80/70;
- отдельная навигация LiDAR убрана, данные LiDAR сохранены в RTK и общей схеме робота;
- накопительная история ошибок по роботу: повторения, события без времени, сводки узлов, топ, цепочки и фильтры;
- обнаружение ненормальной остановки рабочей задачи с уведомлением в верхней строке;
- при потере телеметрии очищаются volatile-параметры и запускается автоматическое BLE-переподключение.

---

<!-- source: RELEASE_NOTES_v0.23.0.md -->
# LUBA Service Lab 0.23.0

## Исправлено

- Серверная модель больше не переносится от ранее подключённого робота: автоматическое сопоставление выполняется только по точному нормализованному имени.
- Запоздавший ответ API не может перезаписать карточку уже другого подключённого устройства.
- Контроль живого BLE-соединения учитывает только входящие пакеты. При зависании телеметрии GATT-транспорт принудительно пересоздаётся, после чего переподключение продолжается без ограничения числа попыток.
- После разрыва оперативная телеметрия и графики очищаются.
- В верхней строке показывается последнее активное уведомление или ошибка робота; полный текст доступен во всплывающем окне.

## Добавлено

- Подтверждённые по журналам Mammotion Kit сервисные проверки:
  - MCU Log, MCU Data, SoC Self-Check и X3 Core Temperature;
  - IMU Data Check;
  - GNSS Antenna / RTK AGC: AGCL1, AGCL2 и AGCL5 с официальными порогами 70/80/80.
- Результаты GNSS AGC отображаются в позиционировании полевого монитора.
- Maintenance-параметры запрашиваются заново при подключении робота: пробег, наработка и циклы батареи.

## Ограничения источников

- Даты гарантии предоставляет закрытый aftersales-интерфейс Mammotion Kit. В полученных журналах присутствует только признак успешного запроса без URL и тела ответа, поэтому приложение не подставляет вымышленные даты.
- R, BL1, BL2, CL1 и CL2 показываются только при наличии этих полей в реальном пакете робота. Для точного добавления мобильного источника нужен захват обмена мобильного приложения во время открытия Connect Checking.

---

<!-- source: RELEASE_NOTES_v0.22.0.md -->
# LUBA Service Lab 0.22.0

- BLE-переподключение после официального Mammotion App больше не останавливается после шести попыток. Повтор идёт до восстановления связи или ручного отключения.
- При каждом успешном BLE-подключении и переподключении автоматически обновляются список роботов и карточка в Mammotion Open API.
- Из `rpt_maintain` читаются Total Mileage, общая наработка и циклы батареи. Пробег и гарантия выводятся в подсказке модели; гарантия окрашивается по сроку.
- RTK расшифовывается как NONE, SINGLE, FIX и FLOAT; только FIX считается фиксированным решением.
- VIO отображает имена подтверждённых состояний 0–3. Составный raw-код 257 остаётся в диагностическом захвате, но не отображается как ложный `OK`.
- Статус робота на графиках размещается в одной полосе без наложения надписей. При наведении на точку выводятся параметры и статус робота на этот момент.
- В полевом мониторе напряжение, ток и SOC окрашиваются по направлению энергии и уровню батареи. Температурные кривые окрашиваются по диапазонам 30/40/50 °C, а общий дублирующий график температур скрыт.
- В тестах зарядки и разрядки SOH и число циклов окрашиваются по износу. Скрыты служебные строки текущего состояния и нагрузок теста разрядки.

AGCL1/AGCL2/AGCL5 не подменяются числами со скриншота: для них нужен сырой BLE-ответ проверки GNSS Antenna от этой модели. До подтверждения команды приложение показывает только реальные R/BL1/BL2/CL1/CL2.

---

<!-- source: RELEASE_NOTES_v0.21.0.md -->
# LUBA Service Lab 0.21.0

- Защищённое сохранение Mammotion Open API client ID/secret через Windows DPAPI.
- Автоматическая авторизация на сервере при запуске и автоматическое обновление access token.
- Карточка серверной модели в верхней строке с гарантией и Total Mileage во всплывающей подсказке.
- Полное взаимное исключение тестов зарядки и разрядки.
- Единый знак и цвет тока: заряд `+` зелёным, разряд `−` красным.
- Единые температурные пороги: до 30 °C без изменения, 30–40 °C жёлтый, 40–50 °C оранжевый, 50+ °C красный.
- Обновлённая схема полевого монитора с пиктограммами и построчными параметрами.
- GNSS Antenna R/BL1/BL2/CL1/CL2 в тесте RTK, включая карточку и график реального времени.
- Целевое значение теста подъёма перенесено влево над шкалой, фактическое значение увеличено.

---

<!-- source: RELEASE_NOTES_v0.20.0.md -->
# LUBA Service Lab 0.20.0

Накопительное обновление полевого мониторинга и сервисных тестов.

- Питание и температуры объединены в одну карточку с вертикальным разделителем.
- Колёсные моторы RF/LF/RR/LR и режущие моторы показаны таблицами «скорость/обороты · ток · температура».
- Общая схема полевого монитора перенесена из теста разрядки; LiDAR отображается непосредственно на схеме и только на поддерживаемых моделях.
- Удалены отдельная строка «Навигация / LiDAR», график исполнительных систем и схема позиционирования в тесте RTK.
- VIO 257 показывается как зелёный статус `OK`, RTK FIX — зелёным; спутники ниже 20 — красным, от 20 — зелёным. Raw-код VIO сохраняется в подсказке и журнале.
- Любое отключение BLE очищает все оперативные параметры, графики, расчёты, таймеры и анимации; интерфейс переходит в состояние «Нет подключения».
- В зарядке удалены нижние линейные графики Ah/Wh. Для Ah и Wh остаются две живые колонки: номинал слева и расчётный факт справа.
- Карточки теста колёс показывают только пиктограмму, значение и единицу измерения скорости, тока и температуры.
- Схема ножей оформлена тем же способом и дополнена температурой каждого режущего мотора; в карточке наработки удалён режим.
- В тесте подъёма убраны служебные подписи под схемой; сверху остаётся только дельта, фактическая высота увеличена справа от деки, а диапазон до цели полупрозрачно подсвечивается и пульсирует во время движения.
- Красные маркеры графиков получили минимальные значимые пороги по типу параметра. Для температуры требуется локальный перепад не менее 5 °C.
- OAuth поддерживает вложенные форматы токена и выводит безопасную причину отказа сервера. Диагностический журнал не содержит `access_token`, `client_secret`, пароли или заголовок Authorization.

---

<!-- source: RELEASE_NOTES_v0.19.0.md -->
# LUBA Service Lab 0.19.0

Исправление 0.19.1: добавлен импорт `System.Net.Http`, необходимый для компиляции `MammotionOpenApiClient` в Windows/.NET 8.

Накопительное обновление полевого мониторинга, позиционирования и энергетических тестов.

- Полевой монитор получил общую схему робота, отдельные live-карточки питания, температур, четырёх колёс, двух ножей, подъёма и позиционирования.
- Добавлены подробные графики каждого колеса и каждого ножа; питание, активность, температуры и навигация сохраняют общую временную шкалу.
- На графиках отображаются интервалы состояния: работа, зарядка, остановка с ошибкой, ожидание, переход и отсутствие BLE.
- Ток BMS и мощность показываются со знаком. Расчётные нагрузки моторов остаются явно помеченными как оценки.
- При захвате BLE официальным приложением фиксируется разрыв телеметрии, команды приостанавливаются, а соединение автоматически восстанавливается после освобождения робота.
- RTK/VIO/INS/LiDAR оформлены отдельными карточками, схемой и графиками. LiDAR-блоки показываются только для поддерживаемого профиля.
- Для RTK приведены значения FIX/FLOAT/SINGLE/NONE; неизвестные коды VIO/INS не выдаются за подтверждённые состояния.
- Для LUBA 3/HM442 обороты ножей нормализуются из eRPM, а знаки правых колёс переводятся из электрического направления в направление движения корпуса. Raw остаётся в подсказках и полном захвате.
- Колёса в отдельном тесте увеличены.
- Температуры во всех графиках и основных карточках используют один диапазон: до 30 °C — штатный цвет, 30–40 °C — жёлтый, 40–50 °C — оранжевый, от 50 °C — красный.
- Токи и напряжения выводятся с точностью до одной десятой.
- Графики расчётной ёмкости Ah и энергии Wh по текущему сеансу зарядки теперь видимы и обновляются в реальном времени рядом с номиналом.
- Номинал LUBA 2: 25.2 V max, 9.6 Ah, 207.36 Wh. Для других профилей используется BMS `design_cap` и локальный каталог Mammotion Kit.
- В шапке показывается версия из assembly, без ручного дублирования номера.
- Добавлена авторизация официального Mammotion Open API по `client_id`/`client_secret`, список роботов и серверная карточка выбранного устройства. Секрет не сохраняется.

Ограничения:

- Один BLE GATT-сеанс нельзя гарантированно разделить между официальным приложением и сервисной программой; реализовано безопасное восстановление, а не фиктивное параллельное подключение.
- Официальный Open API использует учётные данные разработчика, а не пароль обычного аккаунта, и на момент выпуска заявляет поддержку моделей 2025 года.
- Запись LoRa в робота остаётся заблокированной до подтверждения команды для конкретной прошивки и безопасного возврата исходной привязки.

---

<!-- source: RELEASE_NOTES_v0.18.0.md -->
# LUBA Service Lab 0.18.0

Исправление 0.18.1: добавлена отсутствовавшая кнопка перехода «Тест RTK / VIO / LiDAR» в левое меню рабочего окна.

- Тест RTK, VIO и LiDAR вынесен в самостоятельную вкладку.
- Расчёт ёмкости батареи переведён на устойчивую оценку накопленных Ah относительно SOC.
- Участок 95–100%, длинные разрывы телеметрии и выбросы не искажают итоговую оценку.
- Wh рассчитываются через оценённые Ah и номинальное напряжение профиля батареи.
- Добавлены столбцы «номинал / расчёт» и процент достоверности без временной шкалы.
- Расширено чтение SOH и циклов для обычного и двухпакетного BMS; резервная оценка по циклам явно помечается.
- Новый сеанс зарядки и запуск теста разрядки очищают соответствующие графики.
- Подписи подключений в верхней строке заменены компактными значками; BLE, RTK, VIO и LiDAR отражают подтверждённую телеметрию.
- Wi-Fi, 4G и LoRa остаются серыми при отсутствии подтверждённых данных вместо показа фиктивного подключения.

Серверная авторизация и запись LoRa в робота намеренно не включены: для них требуется подтверждённый официальный API/формат команды и безопасное восстановление исходной привязки.

---

<!-- source: RELEASE_NOTES_v0.17.0.md -->
# LUBA Service Lab 0.17.0

## Основные изменения

- Автоматическая парковка в сценарии «Парковка и начало зарядки» отправляет штатную команду возврата на станцию и ожидает устойчивого зарядного тока.
- Окна комплексных тестов открываются развёрнутыми; завершение приложения закрывает служебные окна, останавливает исполнительные механизмы и ограничивает ожидание фоновых BLE-задач.
- Зарядка и разрядка используют одинаковую сетку из шести карточек: время, ток, напряжение, батарея, температуры и мощность/расчётная ёмкость.
- Ток и напряжение выводятся с точностью до одной десятой. Средние ток, напряжение и мощность рассчитываются как взвешенные по времени.
- В карточке «Батарея» отображаются SOC, SOH и количество циклов, если BMS передаёт соответствующие поля.
- Температуры 30–40 °C выделяются жёлтым, 40–50 °C — оранжевым, 50 °C и выше — красным; нормальные значения сохраняют основной цвет темы.
- Для зарядки добавлены два графика расчётной полной ёмкости — Ah и Wh — с экстраполяцией неохваченных участков SOC и сравнением с номиналом модели.
- Для LUBA 2 5000 используется профиль 25,2 V max, 9,6 Ah, 207,36 Wh. Другие поддерживаемые ёмкости выбираются по `design_cap` BMS либо локальному каталогу профилей Mammotion Kit 4.7.1.
- В разрядке убраны лишние строки состояния и кнопка применения скорости. Параметры применяются автоматически, а серии выключенных нагрузок скрываются по умолчанию.
- Тест подъёма получил увеличенную рабочую шкалу без верхнего ползунка и зелёные анимированные стрелки направления движения деки.
- Подтверждение поднятого и закреплённого робота перенесено в предупреждающее окно тестов ножей, колёс и разрядки.
- Добавлен комплексный сценарий «RTK, VIO и LiDAR» с записью статуса RTK/FIX, спутников, VIO/INS и LiDAR для поддерживаемых моделей.
- Тестовый LoRa и последнее значение клиента сохраняются локально. Автоматическая запись LoRa пока не выполняется: в доступном протоколе не подтверждена безопасная модель-независимая команда записи и восстановления.
- Верхняя строка стала компактнее, повторяющаяся карточка робота удалена, добавлены индикаторы батареи, Wi‑Fi, 4G, RTK и LiDAR.
- При отключении робота оперативная телеметрия, графики и старые значения очищаются.
- Полученный архив логов автоматически переименовывается по имени робота; папка выбирается пользователем.
- Product Model Name повторно читается из локального кэша уже авторизованного Mammotion Kit без копирования пароля или токенов.

## Проверка

- XAML корректно разбирается как XML.
- Все XAML-обработчики найдены в соответствующем code-behind.
- Проверки архитектуры интерфейса и протокольных инвариантов проходят.
- Финальную Windows-сборку необходимо выполнить через `build-release.bat` на машине с .NET 8 SDK.

---

<!-- source: RELEASE_NOTES_v0.16.0.md -->
# LUBA Service Lab 0.16.0

- Комплексное окно теста открывается сразу развёрнутым на весь экран и восстанавливается развёрнутым после повторного вызова.
- Сохранено исправление ресурса `PageBrush` в окне подтверждения; выпуск блокируется, если XAML ссылается на отсутствующий `StaticResource`.
- Сценарий «Парковка и начало зарядки» автоматически отправляет подтверждённую навигационную команду возврата на станцию; ручной запуск парковки после старта теста не требуется.
- Приложение использует явное завершение WPF: скрытые рабочие окна закрываются сразу, фоновые операции отменяются, а очистка BLE и хранилищ ограничена по времени.
- Карточки зарядки и разрядки унифицированы: время, ток, напряжение, SOC и температура занимают одинаковые позиции.
- В зарядке удалён отдельный блок «Текущий тест зарядки», а верхний статус вместо числа точек показывает длительность текущего цикла в формате `ЧЧ:ММ:СС`.
- Индикатор поступающего зарядного тока стал зелёным и пульсирует только при подтверждённом положительном токе BMS.
- В зарядку добавлены время начала, прогноз окончания и скорость роста SOC; последняя карточка рассчитывает полную ёмкость батареи по полученным Ah и фактическому изменению SOC.
- В разрядке время и ток разделены на самостоятельные карточки. Время показывает старт, прогноз окончания и падение SOC в час, ток — текущее, среднее и максимальное значения.
- Температура и мощность разрядки разделены; мощность показывает текущее, среднее и максимальное значения.
- Строка «Запись идёт» в тесте разрядки удалена.
- Все длительности отображаются единообразно как `ЧЧ:ММ:СС`.

---

<!-- source: RELEASE_NOTES_v0.15.1.md -->
# LUBA Service Lab 0.15.1

- Исправлено открытие отдельных окон комплексных тестов: окно принудительно активируется и выводится поверх главного рабочего пространства.
- Повторное нажатие во время выполняющегося сценария восстанавливает существующее окно вместо молчаливого игнорирования команды.
- Ошибки создания и инициализации `ComplexTestWindow` больше не скрываются во вкладке: приложение показывает причину и сохраняет полный стек в `Documents\LUBA Link Inspector\Diagnostics\complex-test-errors.log`.
- Обработчик закрытия привязан к конкретному экземпляру окна и не может очистить ссылку на только что открытое новое окно.
- Сборка заранее проверяет, не запущен ли `LubaLinkInspector.exe`, чтобы заблокированный файл не оставлял в `artifacts\win-x64` старую версию приложения.

---

<!-- source: RELEASE_NOTES_v0.15.0.md -->
# LUBA Service Lab 0.15.0

- Верхняя строка получила фиксированную высоту, короткое имя выбранного робота, компактный индикатор ошибок и однословный статус подключения.
- При отключении очищаются оперативная телеметрия, активные ошибки, текущие графики и данные предыдущего робота; сохранённая история тестов на диске не удаляется.
- Экран разрядки полностью прокручивается, а карточки, схема робота и подписи узлов переразмещены для более полезной площади графиков.
- Тесты колёс и ножей используют единые анимации вращения; направление колёс соответствует знаку скорости, режущие моторы отображаются дисками.
- Подъёмный механизм получил интерактивную шкалу 25–70 мм: цель задаётся ползунком, пресетом или непосредственно на шкале, рядом видны команда и фактическая высота.
- Циклический комплексный тест подъёма ждёт устойчивого подтверждения фактического положения перед переходом к следующему этапу.
- Комплексные сценарии запускаются в отдельных окнах с относящимися к тесту графиками и динамической таблицей результатов.
- Длительность тестов отображается как `ММ:СС`, а после одного часа автоматически переключается на `ЧЧ:ММ:СС`.
- Графики обновляются пакетно с ограниченной частотой перерисовки; длинная визуальная история прореживается с сохранением выбросов и пиков, исходные измерения остаются в протоколе теста.
- Зарядный сеанс по-прежнему начинается только после подтверждённого положительного тока BMS; краткое прерывание не закрывает запись автоматически.

---

<!-- source: RELEASE_NOTES_v0.14.2.md -->
# LUBA Service Lab 0.14.2

- Подключение к роботу больше не возобновляет старый незавершённый тест зарядки.
- Новый зарядный сеанс создаётся после трёх устойчивых отсчётов положительного тока BMS и временного подтверждения.
- Старые незавершённые записи закрываются с явной причиной при новом подключении.
- Тест разрядки использует общие анимированные компоненты колёс и режущих дисков; RPM, расчётный ток и температура ножа разведены по строкам.
- Из тестов колёс и ножей удалена центральная декоративная модель робота, чтобы карточки узлов занимали доступную ширину.
- Вертикальные подписи дорожек показывают назначение графика: токи, скорости/обороты, температуры и напряжение.
- Индикатор температуры обновлён на основе силуэта Lucide Thermometer (ISC License).
- Главное диагностическое окно открывается развёрнутым, при этом стандартные кнопки Windows сохранены.

---

<!-- source: RELEASE_NOTES_v0.14.1.md -->
# LUBA Service Lab v0.14.1

- Весь экран теста разрядки прокручивается целиком: панель управления, история, карточки, схема робота и графики больше не образуют слишком высокую закреплённую шапку.
- Возвращена видимая панель запуска теста колёс с подтверждением безопасности, направлением, скоростью и аварийной остановкой.
- В тесте ножей прежняя трёхлучевая пиктограмма заменена двумя анимированными режущими дисками. Направление и скорость вращения соответствуют фактическим RPM.
- Диапазон подъёма унифицирован как 25–70 мм, включая LUBA 3. Повторное определение профиля больше не сбрасывает выбранную высоту на 70 мм.
- Кнопка «Установить» удалена. Ползунок отправляет команду автоматически после короткой паузы, а кнопки шага и пресеты 25/45/70 мм применяются сразу.
- Комплексные тесты больше не зависят от скрытого чекбокса. Перед каждым сценарием открывается отдельное предупреждение с явными действиями «НАЧАТЬ ТЕСТ» и «ОТМЕНА».
- Добавлены статические проверки перечисленных элементов и обработчиков.

---

<!-- source: RELEASE_NOTES_v0.14.0.md -->
# LUBA Service Lab 0.14.0

## Подключение работающего робота

- Три полных попытки открытия BLE/GATT вместо двух.
- Принудительное uncached-обновление таблицы GATT Windows между попытками.
- Резервный поиск FF01/FF02 сначала без кэша, затем по кэшу во всех сервисах.
- Подключение к роботу, выполняющему задачу, остаётся read-only: PDT и исполнительные команды автоматически не включаются.

## Телеметрия и LUBA 3

- Расширены варианты имён температуры батареи, BQ и MOS в обычном и подробном BMS-ответах.
- Отсутствующие температуры не заменяются нулевыми значениями.
- Скорость колёс подписана как м/с; расчётная «нагрузка колёс» удалена.
- Опрос LiDAR выполняется реже моторных отчётов, чтобы не блокировать BMS, команды и длительные графики.

## Диагностические экраны

- Полевой монитор собран из четырёх функциональных карточек и отдельной полосы навигации/LiDAR.
- Зарядка показывает этапы старта, прерывания и возобновления прямо на общей шкале; история текущего робота перенесена вниз и свёрнута.
- Разрядка разделена на питание, колёсные моторы, режущие моторы и температуры.
- Режущая система использует средние фактические обороты вместо суммы двух сторон.
- Подъёмный механизм получил единый многоуровневый график цели, фактической высоты, дельты, скорости, токов, напряжения и температур.
- Добавлены быстрые шаги −5/−1/+1/+5 мм и позиции 25/45/70 мм.
- Высота дорожек графиков увеличена; единая шкала времени, адаптивный верхний предел, живые значения, сохранение пиков и красные участки отклонений сохранены.

## Проверка

- XML всех WPF-окон проверен.
- Протокольные векторы и ограничения команд проверены `tools/verify_protocol.py`.
- Архитектурные связи интерфейса проверены `tools/verify_ui_architecture.py`.
- Полная Windows-сборка выполняется через `build-release.bat` на компьютере с .NET 8 SDK.

---

<!-- source: RELEASE_NOTES_v0.13.4.md -->
# LUBA Service Lab 0.13.4

## Исправление падения интерфейса

- Исправлено `InvalidOperationException: Cannot set a property ... because it is in a read-only state`.
- Причиной была замороженная геометрия молнии, созданная через `Geometry.Parse()` в `TelemetryGauge.DrawBolt`.
- Перед назначением индивидуального масштаба геометрия теперь клонируется через `Clone()`.
- Компактная верхняя строка версии 0.13.3 и остальные диагностические изменения сохранены.

---

<!-- source: RELEASE_NOTES_v0.13.3.md -->
# LUBA Service Lab 0.13.3

## Исправление компоновки

- Верхняя строка подключения помещена в фиксированный ряд высотой 82 px.
- Высота самой панели ограничена 72 px, внутренней рабочей строки — 50 px.
- Кнопки, BLE-селектор, карточки состояния и индикатор телеметрии выровнены по центру и ограничены по высоте.
- Длинный текст текущей операции обрезается внутри шапки и больше не вытесняет основное рабочее пространство.
- Всплывающий список активных ошибок остаётся поверх интерфейса и не участвует в расчёте высоты строки.

---

<!-- source: RELEASE_NOTES_v0.13.2.md -->
# LUBA Service Lab 0.13.2

## Исправление Windows-сборки

- Исправлена ошибка `CS0104` для `Binding` в `ComplexTestWindow.xaml.cs`.
- Динамические колонки таблицы комплексного теста теперь явно используют `System.Windows.Data.Binding`.
- Все изменения диагностической версии 0.13.0 и исправления 0.13.1 сохранены.

---

<!-- source: RELEASE_NOTES_v0.13.1.md -->
# LUBA Service Lab 0.13.1

## Исправление Windows-сборки

- Исправлена ошибка `CS0104` для `Color` в `Controls/TelemetryGauge.cs`.
- Все потенциально неоднозначные типы нового компонента явно привязаны к WPF: `Color`, `Pen`, `Point`, `Brushes` и `FlowDirection`.
- В `ComplexTestWindow.xaml.cs` также явно квалифицированы `Color`, `ColorConverter` и `Brush`.
- Функциональность версии 0.13.0 сохранена без изменений.

---

<!-- source: RELEASE_NOTES_v0.13.0.md -->
# LUBA Service Lab 0.13.0

## Подключение и живая диагностика

- Исправлено отображение выбранного BLE-устройства: показывается имя `Luba-…`, а не имя класса модели.
- Кнопка подключения становится красной кнопкой отключения; лишние кнопки остановки поиска и отключения удалены.
- В верхнюю строку добавлен цветной индикатор реального соединения, свежесть последнего пакета, текущее состояние и список активных ошибок.
- Подключение к уже работающему роботу использует повторное uncached-обнаружение FFFF/FF01/FF02, поддерживает переподключение и остаётся в режиме только чтения.
- Подробный BMS LUBA 3 читается во время активного задания без включения PDT. Это возвращает температуры батареи, BQ/MOS и ячеек на прошивках, где обычный пакет их не содержит.
- Запрос LiDAR LUBA 3 выполняет пробуждение/чтение модели и повторный запрос состояния; короткий ответ без чисел больше не теряется.

## Комплексные тесты

- Каждый сценарий открывается в отдельном окне с 10-секундной шкалой, собственной таблицей этапов и только относящимися к нему параметрами.
- Тест подъёма замкнут по обратной связи: видны заданная и фактическая высота и скорость, а переход выполняется после трёх устойчивых подтверждений положения.
- Тесты запуска/остановки ножей и динамики колёс выполняют автоматические последовательности и сохраняют пиковые обороты, скорость, нагрузку и ток.
- Парковочный сценарий записывает наведение, колёса, переход состояния, BMS, начало зарядки и температуры. Автоматическая отправка в станцию не реализована до подтверждения точного штатного пакета из сервисного приложения.

## Графики и интерфейс

- Единый анимированный компонент используется для SOC, напряжения 18–26 V, температур, четырёх колёс, двух ножей и подъёма.
- Графики показывают живое, периодическое и пиковое значение; отрицательные RPM рисуются по модулю с сохранением исходного знака в подписи.
- Явные пики, подтверждённые критические диапазоны и реальные прерывания процесса выделяются красным.
- Верхняя граница шкалы автоматически поднимается выше фактического максимума; длинные графики сохраняют минимум и максимум при прореживании.
- Продолжительность и обратный отсчёт унифицированы в формате `MM:SS`.

## Проверка

- Пройдены статические векторы протокола, разбор всех XAML, проверка обработчиков и архитектурные guardrail-тесты.
- В среде сборки архива отсутствует Windows .NET SDK, поэтому финальную компиляцию необходимо выполнить на Windows через `build-release.bat` или Visual Studio 2022.

---

<!-- source: RELEASE_NOTES_v0.12.1.md -->
# LUBA Service Lab 0.12.1

## Исправление сборки

- Исправлена ошибка `CS0246` для `Border` в `NodesWindow.xaml.cs`.
- Параметр визуального элемента колеса теперь явно использует `System.Windows.Controls.Border`.
- Устранены четыре связанные ошибки `CS1503` при передаче WPF-элементов колёс.

Функциональность версии 0.12.0 сохранена без изменений.

---

<!-- source: RELEASE_NOTES_v0.12.0.md -->
# LUBA Service Lab 0.12.0

- Подключение к уже работающему роботу повторяет устойчивую последовательность сервисного приложения: сохраняется полный `DeviceInformation.Id`, создаётся `GattSession` с `MaintainConnection`, а подключение ожидается до 10 секунд.
- Первый отсутствующий FFFF больше не считается фатальной ошибкой. Адресный поиск FFFF/FF01/FF02 повторяется в Cached/Uncached режимах, затем при необходимости выполняется совместимый поиск по всем сервисам.
- Перед подпиской FF02 выдерживается пауза Windows; Notify/Indicate имеет повторную попытку. При сбое GATT весь транспорт и системный сеанс создаются заново; предусмотрены две внешние попытки.
- PDT и профиль робота не участвуют в установлении BLE-транспорта и остаются отдельным этапом после стабильной FF02-подписки.
- На каждом графике есть кнопка «Очистить». Она сбрасывает только отображаемые точки текущего вида и начинает кривую заново, не удаляя сохранённые завершённые тесты.
- Диапазон напряжения батареи закреплён на базовой шкале 18–26 V. Остальные заданные максимумы работают как нормальный потолок, но автоматически расширяются при реальном выходе за него, поэтому пики не обрезаются.
- Карточки зарядки получили прогресс SOC, анимированную молнию зарядного тока, визуальное заполнение батареи по напряжению 18–26 V, цветной термометр и зелёный мигающий индикатор активной записи.
- Карточки разрядки используют те же принципы: убывающий SOC, поток энергии из батареи, напряжение, температура, текущая/средняя/максимальная мощность и красный мигающий индикатор активного теста.
- В тест разрядки добавлена интерактивная схема робота сверху: четыре колеса в реальных позициях, два режущих диска и центральная батарея. Отображаются скорости, обороты, температуры, SOC, BMS-ток и мощность.
- Потоки энергии к активным потребителям анимируются; толщина зависит от расчётного потребления. Остановленные моторы перестают анимироваться. Все расчётные нагрузки подписаны как «оценка» и не выдаются за прямое измерение.

---

<!-- source: RELEASE_NOTES_v0.11.0.md -->
# LUBA Service Lab 0.11.0

- Добавлено безопасное подключение к уже работающему роботу: до подтверждения простоя используется read-only режим без PDT и команд исполнительным механизмам.
- Поиск BLE-транспорта выполняется повторно в режимах Uncached/Cached, перечисляет все GATT-сервисы, поддерживает штатный FFFF и альтернативный сервис с FF01/FF02 и показывает точную диагностику ошибки.
- После потери BLE приложение пытается переподключиться автоматически, повторно подписывается на Notify и продолжает ту же запись. На всех графиках кривая разрывается в месте отсутствия телеметрии.
- Числовые шкалы стали адаптивными: верхняя граница округляется выше фактического максимума, поэтому реальные пики — например 66 °C — больше не обрезаются. Состояния сохраняют точную дискретную шкалу.
- Очевидные пиковые участки кривой выделяются красным, значение показывается без лишней подписи «пик»; постоянные подписи автоматически разрежаются при длинном временном диапазоне.
- Для зарядки добавлено красное выделение внезапного падения тока до нуля и расширенный анализ причин: температура станции, контакт, питание, повторная парковка и ошибки.
- Краткое прерывание тока не завершает зарядную сессию. Приложение ждёт возобновления; кнопка «Завершить сеанс зарядки» вручную фиксирует диагностический конец записи.
- В карточках, таблице и заключении зарядки отображаются измеренная ёмкость Ah, энергия Wh, скорость %/ч и Ah/ч, мощность и ETA.
- Запись многочасовой зарядки оптимизирована: полный поток остаётся в графиках, а JSON и строка таблицы обновляются с безопасным интервалом и немедленно при прерывании/возобновлении.
- В тесте разрядки исключена температура станции; температура батареи читается по расширенному набору BMS-полей и явно показывает «нет данных», если прошивка её не передала.
- Циклический тест подъёмного механизма перенесён в «Комплексные тесты». Настраиваются минимум, максимум, шаг, число циклов и пауза; каждый подъём и спуск является отдельным этапом.
- Графики комплексных тестов динамически показывают только параметры текущего сценария. Этапы таблицы накладываются на единую временную шкалу цветными интервалами, сетка комплексного сценария имеет шаг 10 секунд.
- Для сценария восстановления позиционирования на график добавлены RTK, VIO, GPS и L2; для остальных сценариев набор BMS, моторов, оборотов, скоростей и высоты выбирается автоматически.

---

<!-- source: RELEASE_NOTES_v0.10.0.md -->
# LUBA Service Lab 0.10.0

- «Комплексные тесты» больше не являются ссылками на существующие вкладки.
- Добавлены самостоятельные автоматические сценарии пуска/остановки ножей, ступенчатой проверки колёс, питания под нагрузкой, парковки и начала зарядки, восстановления позиционирования и стабильности контроллеров.
- Каждый сценарий имеет список этапов, текущий прогресс, высокочастотный сбор телеметрии, немедленную безопасную остановку, итог и отдельный JSON-протокол.
- В протокол сохраняются BMS, SOC, мощность, температуры, расчётные токи, скорости колёс, обороты ножей, положение подъёма и временные метки этапов.
- Для парковки используется безопасный наблюдающий алгоритм: приложение не отправляет неподтверждённую команду, но после штатного запуска возврата автоматически распознаёт движение/возврат, контакт и устойчивый зарядный ток.
- Все числовые графики отображаются кривыми без заливки.
- Обычная высота графика увеличена до 380 px, отдельный уровень многоуровневого графика — до 165 px.
- Слева добавлено компактное вертикальное имя основного параметра или уровня.
- Сохранены подписи значений по временной сетке и актуальные значения последних точек.
- Добавлено выделение очевидных кратковременных пиков: пиковый участок и его подпись становятся красными.
- Подтверждённые критические диапазоны продолжают иметь приоритет; обычные рабочие максимумы не объявляются критическими без основания.

---
