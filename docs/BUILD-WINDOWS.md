# Автоматические Windows-сборки LUBA Service Lab

Проект автоматически проверяется и публикуется GitHub Actions на `windows-2022`, .NET 8, `win-x64`, `Release`, self-contained, single-file. Visual Studio и .NET Runtime на тестовом ПК для запуска готового EXE не требуются.

## Скачать очередную тестовую версию

1. Откройте вкладку **Actions** → **LUBA Service Lab — Windows x64** в репозитории.
2. Выберите последнюю **успешную** (`✓`) сборку ветки `main`.
3. Внизу страницы, в разделе **Artifacts**, нажмите `LUBA-Service-Lab-vX.Y.Z-win-x64`.
4. Распакуйте скачанный ZIP в отдельную папку и запустите `LubaLinkInspector.exe` на Windows 10 2004+ или Windows 11 x64. Если внутри есть дополнительные файлы, оставьте их рядом с EXE.

Артефакты тестовых сборок хранятся **30 дней**. В приватном репозитории GitHub может потребовать вход в аккаунт для скачивания.

## Выпустить стабильную версию

Перед выпуском обновите `<Version>`, `<AssemblyVersion>` и `<FileVersion>` в `src/LubaLinkInspector/LubaLinkInspector.csproj`. Создайте и отправьте Git-тег **с точно такой же версией**, например `v0.44.0`. CI проверит совпадение тега и версии, соберёт приложение, загрузит проверенный результат и опубликует ZIP в **Releases**.

Только успешная проверка и сборка позволяют создать GitHub Release. Обычные коммиты и pull requests не публикуют релиз.

## Проверки и ограничения

- `python tools/verify_protocol.py`
- `python tools/verify_ui_architecture.py`
- `dotnet restore` для `win-x64`
- `dotnet publish` с `PublishSingleFile=true`, `IncludeNativeLibrariesForSelfExtract=true`, `PublishTrimmed=false`
- Проверка, что self-contained EXE создан и не слишком мал.

Этот workflow выполняет компиляцию и статические проверки, **но не заменяет тестирование на настоящем роботе**. Готовый EXE не подписан цифровой подписью; Windows SmartScreen может показать предупреждение. Не запускайте незнакомые программы без проверки источника.

Workflow: [Windows build](../.github/workflows/windows-build.yml).
