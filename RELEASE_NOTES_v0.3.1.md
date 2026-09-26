# LUBA Diagnostic Lab v0.3.1

Исправляющий выпуск для Windows.

## Исправлено

- Устранена ошибка сборки `CS0104` в `NodesWindow.xaml.cs`.
- Диалог выбора архива для анализа логов теперь явно использует WPF-класс `Microsoft.Win32.OpenFileDialog` и не конфликтует с `System.Windows.Forms.OpenFileDialog`.

Функции и подтверждённые BLE/PDT-команды версии 0.3.0 не изменялись.
