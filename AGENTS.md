# LUBA ANALYZE TOOL — рабочие правила

- Сборку выполнять только после прямой команды пользователя.
- Изменения вносить сразу в основной код репозитория на ветке `main`.
- Не создавать отдельные ветки или worktree для реализации текущей задачи.
- Вся работа с кодом, коммитами, сборкой и публикацией выполняется только через GitHub.
- Каждая запрошенная сборка должна включать создание готового Windows EXE.
- После каждой сборки обязательно публиковать в чате прямую ссылку на скачивание EXE.
- После команды на сборку предоставить полный список входящих коммитов.
- Для каждого коммита указать краткое понятное пояснение, что именно он изменяет.
- До команды пользователя на сборку не запускать GitHub build/release-процесс и не публиковать EXE.

## Ключевые базы данных и справочники

Основные встроенные базы находятся в src/LubaLinkInspector/Assets/:

- src/LubaLinkInspector/Assets/MammotionErrorCodes.V251021.json — объединённый справочник кодов ошибок Mammotion.
- src/LubaLinkInspector/Assets/MammotionWorkshopReferences.v2026.json — сервисные и диагностические ссылки Mammotion.
- src/LubaLinkInspector/Assets/MamoSuite210ErrorMetadata.jsonl — метаданные ошибок MamoSuite 2.10.
- src/LubaLinkInspector/Assets/ErrorCatalog.en.jsonl — общий каталог ошибок приложения.
- src/LubaLinkInspector/Assets/MamoSuiteBatteryCurves.json — кривые и эталонные данные батареи.

Дополнительные firmware/protocol reference материалы находятся в docs/:

- docs/LUBA3_FIRMWARE_KNOWLEDGE.md
- docs/MAMMOTION_KIT_PROTOCOL_20260807.md
- docs/MAMMOTION_KIT_4.7.0.9_PROFILE_MATRIX.md
- docs/MammotionKit_4.12.6.0_analysis.md
- docs/DRIVE_BOARD_1_30_31_19_*.md

Архив исходных материалов находится в:

- source-archives/LUBA-Service-Lab-v0.43.0-FULL-source.zip

При диагностике сначала проверять соответствующую базу в src/LubaLinkInspector/Assets/, затем связанные материалы в docs/; не смешивать справочники разных производителей и серий.

## Локальные установочные файлы и прошивки

- `C:\Users\user\Documents\ChatGPT\LUBA ANALYZE TOOL\FIRMWARE` — обязательный локальный источник установочных файлов, прошивок роботов и связанных сервисных пакетов.
- Использовать эту папку как справочный источник при анализе совместимости моделей, версий firmware и сервисных приложений.
- Не изменять и не удалять файлы в `FIRMWARE` без отдельной команды пользователя.


## Подключённые Source folders проекта

- `LUBA ANALYZE TOOL` — основной проект и исходный код приложения.
- `LUBA Service Lab` — локальная папка установленного приложения LUBA Service Lab; использовать для запуска и проверки, не считать базой исходников.
- `MammotionKit` — папка Roaming с пользовательскими данными, базами и ресурсами Mammotion App.
- `Mammotion Kit` — установленные файлы официального сервисного приложения Mammotion в Program Files.

`MammotionKit` в Roaming и `Mammotion Kit` в Program Files — разные источники и не должны смешиваться.
