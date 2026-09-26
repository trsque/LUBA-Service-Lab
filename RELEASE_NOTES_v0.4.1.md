# LUBA Diagnostic Lab v0.4.1

Исправляющий выпуск после первой Windows-сборки версии 0.4.0.

## Исправлено

- Устранён `CS0104` для `Brushes` в `RealtimeChart.cs`: явно используется `System.Windows.Media.Brushes`.
- Устранены десять конфликтов `Application` между WPF и WinForms в `NodesWindow.xaml.cs`: явно используется `System.Windows.Application`.
- В статическую проверку добавлен контроль этих двух неоднозначных типов.

Функции, интерфейс и BLE/PDT-протокол версии 0.4.0 не изменялись.
