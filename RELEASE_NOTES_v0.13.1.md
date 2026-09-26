# LUBA Service Lab 0.13.1

## Исправление Windows-сборки

- Исправлена ошибка `CS0104` для `Color` в `Controls/TelemetryGauge.cs`.
- Все потенциально неоднозначные типы нового компонента явно привязаны к WPF: `Color`, `Pen`, `Point`, `Brushes` и `FlowDirection`.
- В `ComplexTestWindow.xaml.cs` также явно квалифицированы `Color`, `ColorConverter` и `Brush`.
- Функциональность версии 0.13.0 сохранена без изменений.
