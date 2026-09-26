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
