# LUBA Service Lab 0.13.4

## Исправление падения интерфейса

- Исправлено `InvalidOperationException: Cannot set a property ... because it is in a read-only state`.
- Причиной была замороженная геометрия молнии, созданная через `Geometry.Parse()` в `TelemetryGauge.DrawBolt`.
- Перед назначением индивидуального масштаба геометрия теперь клонируется через `Clone()`.
- Компактная верхняя строка версии 0.13.3 и остальные диагностические изменения сохранены.
