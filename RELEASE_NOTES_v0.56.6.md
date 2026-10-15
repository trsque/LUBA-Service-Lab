# LUBA Service Lab v0.56.6 — Wi-Fi password save/autofill reliability

- **Новая кнопка «Сохранить пароль»** в раскрывающемся меню Wi-Fi робота. Сохраняет пароль для выбранного SSID сразу, даже если робот сейчас не подключён или не возвращает ESP Wi-Fi connect result.
- **Автосохранение** при установке «Запомнить пароль в Windows» теперь происходит **до запроса подключения**, а не только после подтверждения CONNECT_SUCCESS. Это сохраняет введённые данные при BLE timeout, когда прошивка не присылает ожидаемый ответ. Сохранение **не означает**, что пароль верен или робот подключён.
- При повторном выборе той же сети программа подставляет зашифрованный сохранённый пароль в замаскированное поле и показывает явный статус.
- После попытки подключения поле также заполняется ранее сохранённым паролем — можно сразу повторить попытку.
- «Забыть пароль» удаляет запись выбранного SSID, не затрагивая другие сети.
- Пароли защищены Windows DPAPI (только текущая учётная запись Windows), не отправляются в диагностические архивы, HEX TX capture или GitHub. Внешние сети не используются для передачи паролей.
- Основано на v0.56.5, в котором уже присутствуют прежние улучшения определения LUBA2/LUBA3, статуса робота, производительности интерфейса, архива и Electronics.

**Hardware validation:** Wi-Fi scan/connect result is device/firmware-dependent. This update verifies local Windows secure persistence independently of robot's Wi-Fi acknowledgement. Actual Wi-Fi connection requires an independently confirmed device response.

**Tests:** Windows CI protocol/UI assertions and executable compile; no claims of real-hardware testing.
