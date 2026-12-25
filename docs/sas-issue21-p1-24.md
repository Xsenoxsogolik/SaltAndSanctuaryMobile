# v0.22 — вибрация DualShock 4 (#24) и #21 P1 (разрешение рендеринга, размер кнопок)

Пакет `com.Imasoda.SasMobile`, версия **0.22** (`versionCode 22`), Release, `arm64-v8a`.

## Что изменено

### #24 — бесконечная вибрация DualShock 4

- `SasDiag/VibrationFix.cs` (новый): Mason.Cecil-патч `salt.exe` после `AudioFix`.
  Находит оба вызова `GamePad.SetVibration(PlayerIndex, float, float)` и переписывает их на
  `ProjectTower.audio.SasVibrationGuard.SetVibration(bool, float, float)`.
- Гард вызывает оригинальный `GamePad.SetVibration` только если `leftMotor > 0` или
  `rightMotor > 0`; иначе сразу возвращает `false` (`Ldc_I4_0; Ret`) — с моторы не отправляется
  нулевое уведомление, из-за которого DualShock 4 «залипал» с вибрацией.
- Сигнатура гарда возвращает `Boolean` (как и оригинальный `GamePad.SetVibration`), иначе
  возникает `InvalidProgramException` в `Player.UpdateVibration`.
- В `Properties/AndroidManifest.xml` добавлено разрешение `android.permission.VIBRATE`.
- В отчёте: `[vib] IL patch GamePad.SetVibration guarded=2, guard=ProjectTower.audio.SasVibrationGuard, bytes … -> …`.

### #21 P1 — выбор разрешения рендеринга

- `SasDiag/DisplaySettings.cs` (новый): хранит выбор в `SharedPreferences` `sas_display` / `resolution`.
  Варианты: `native` («Нативное»), `1920x1080`, `1600x900`, `1280x720`.
- `DisplaySettings.ApplyToGameConfig` пишет в `config.ini` игры
  `<Personal>/Salt and Sanctuary/config/config.ini` поля `display_width`, `display_height`, `fullscreen`:
  - `native` → 1920×1080, `fullscreen=2`;
  - другие варианты → выбранное разрешение, `fullscreen=1`.
  Применяется при следующем запуске игры (вызов в `Probe` до чтения `salt.exe`).
- `SasDiag/MainActivity.cs`: пункт меню «Разрешение рендеринга: …», диалог выбора,
  Toast «Применится при следующем запуске игры», обновление подписи в `OnResume`.

### #21 P1 — изменение размера кнопок в редакторе

- `SasDiag/PadEditorActivity.cs`: выбор кнопки, кнопки `−`/`+`, диапазон масштаба 0.5–2.0
  (шаг 0.1); сохранение в `layout_v2` в формате `key=x,y,scale` (нормированные координаты);
  обратная совместимость — чтение старого `layout_v1`, при сохранении/сбросе `layout_v1` удаляется.
- `SasDiag/ControlsOverlay.cs`: `layoutScale`/`ScaleOf` (clamp 0.5–2.0), `LoadLayout` читает
  `layout_v2` с fallback на `layout_v1`, `SaveLayout` пишет `layout_v2` и удаляет `layout_v1`;
  радиусы и зоны нажатия всех кнопок умножаются на масштаб; добавлен `qnr` для `quickNext`.
- В игровом оверлее кнопка `EDIT` убрана — редактор открывается только из лаунчера.

### Диагностика и версия

- `SasDiag/TestD.cs`: `LogResolutionOnce()` на первом кадре пишет
  `[res] ConfigMgr: w=… h=… fullscreen=…; ScrollManager: screenSize=…; viewport=…; backbuffer=…`.
- `SasDiag/SasDiag.csproj`: `ApplicationVersion` 22, `ApplicationDisplayVersion` 0.22.

## Проверка на эмуляторе Android 15 (x86_64 + arm64-трансляция, экран 640×360)

- Clean publish — `EXIT=0`, release-подпись.
- Установлен `versionCode=22`, `versionName=0.22`.
- `ProbeActivity`:
  - `[vib] IL patch GamePad.SetVibration guarded=2, guard=ProjectTower.audio.SasVibrationGuard, bytes 1775104 -> 1775104`;
  - `[res] выбрано 'native' -> …/config.ini: display_width=1920, display_height=1080, fullscreen=2`;
  - `[res] ConfigMgr: w=1920 h=1080 fullscreen=2; ScrollManager: screenSize={X:640 Y:360} ...; viewport=640x360@0,0; backbuffer=640x360`;
  - `[dxt] capabilities: SupportsDxt1=False, SupportsS3tc=False`;
  - `ContentProvider: запросов=543` (30 с) → `567` (60 с) → `567` (90 с), `не найдено=0`;
  - статусы через 30/60/90 с: `IsActive=True`, `GraphicsDevice=есть`, `Content=Content`;
  - `InvalidProgramException`, `NotSupportedException`, `FATAL` отсутствуют.
  - `config.ini` игры после запуска: `display_width=1920`, `display_height=1080`, `fullscreen=2`, остальные ключи на месте.
- Повторный запуск с `resolution=1280x720`:
  - `[res] выбрано '1280x720' -> …/config.ini: display_width=1280, display_height=720, fullscreen=1`;
  - `[res] ConfigMgr: w=1280 h=720 fullscreen=1; ScrollManager: screenSize={X:640 Y:360} ...; viewport=640x360@0,0; backbuffer=640x360`;
  - загрузка контента идёт без ошибок (`ContentProvider: запросов=543, не найдено=0` на 30 с).
- Редактор кнопок:
  - запуск `PadEditorActivity`, выбор `light`, нажатие `+` дважды, сохранение;
  - в `pad_layout.xml` записано `layout_v2`: `light=0.9,0.8111111,1.2`, остальные кнопки `scale=1`;
  - после этого игра запускалась с этим `layout_v2` без ошибок.

## Ограничения и что не проверено

- На реальном ARM64-устройстве v0.22 не проверялась; проверен только эмулятор Android 15.
- Эмулятор имеет экран 640×360, поэтому `ScrollManager.screenSize` и `viewport` остаются 640×360
  даже при `ConfigMgr w=1280 h=720` (движок ограничивает размер экраном устройства). На телефоне
  2400×1080 ожидается внутренний буфер 1280×720 / 1920×1080; это не проверялось.
- Реальный DualShock 4 не подключался: проверено применение IL-патча и отсутствие исключений
  при `UpdateVibration`, но эффект «вибрация не залипает после отключения» нужно подтвердить
  на устройстве с геймпадом.
- Визуально увеличенная кнопка на скриншоте не проверялась; подтверждено сохранение масштаба
  в `layout_v2` и загрузка игры с этой раскладкой.
- `layout_v1`-совместимость сохранена; при первом сохранении/сбросе старый ключ удаляется.

## APK

- `SaltAndSanctuary-v0.22-vibration-resolution-padresize-arm64.apk`
- Размер: 23 197 716 байт
- SHA-256: `ABAD51A81441A5A3B5359AB98D97DEDE4403BF4CAA7874A5F2A9659919AFC596`
