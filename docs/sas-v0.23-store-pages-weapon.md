# v0.23 — переключение страниц у торговцев и смена оружия (второй слот)

Пакет `com.Imasoda.SasMobile`, версия **0.23** (`versionCode 23`), Release, `arm64-v8a`.

## Что добавлено

### Торговцы: категории и страницы информации

- `SasDiag/ContextControls.cs`: свойство `StoreActive` — определяется по открытому экрану
  магазина (`p.dialog.active`, `dialog.menuMgr.active`, `curLev == 5` (`LEVEL_STORE`),
  `transMode == 0`).
- `SasDiag/ControlsOverlay.cs`: в режиме экрана торговца слева сверху появляются три кнопки:
  - `◀` — предыдущая категория (`Buttons.LeftShoulder` → `keyCatLeft`);
  - `Стр` — переключение страницы информации `page` 1 ↔ 2 (`Buttons.X` → `keyXInfo`);
  - `▶` — следующая категория (`Buttons.RightShoulder` → `keyCatRight`).
- Кнопки работают через виртуальный геймпад и штатную `Storefront.SelectedUpdate` игры
  (категории, страница описания/статов, звук и обновление списка товаров выполняет сама игра).
  Вне магазина кнопки не отображаются и не перехватывают касания.

### Смена оружия (второй слот)

- В боевой оверлей добавлена кнопка `СЛ` (`PadBtn.SwitchWeapon`), которая на 120+ мс нажимает
  `Buttons.LeftShoulder`. В оригинальном `InputProfile` это действие `switch_loadout`
  (по умолчанию `LB`/`Tab`), которое выставляет `CharKeys.keyToggleWeapon`; `Character.Update`
  сам переключает `equipment.loadoutIdx` (второй слот), проигрывает анимацию и звук.
- Кнопка добавлена в редактор раскладки (`PadEditorActivity`): ключ `weapon` в `layout_v2`,
  подпись `СЛ`; старые раскладки без ключа `weapon` получают позицию по умолчанию.
- Позиция по умолчанию: в верхнем ряду левее `2H` (`w - 206*s, 30*s`).

### Изменённые файлы

- `SasDiag/ContextControls.cs`
- `SasDiag/ControlsOverlay.cs`
- `SasDiag/PadEditorActivity.cs`
- `SasDiag/SasDiag.csproj` (`ApplicationVersion` 23, `ApplicationDisplayVersion` 0.23)

## Проверка

- Clean publish — `EXIT=0`, release-подпись (cert SHA-256
  `e13663aecf7b1d4924e96c2d459792cbbc4a25518e3fb28f98e1705ced966a17`).
- APK: 23 197 716 байт, SHA-256
  `FAF40DCD068AD230F4B4325B81702C1A8BBD8E7E8FFBD3A64F53A5ECD89C63C9`.
- Установка на эмулятор Android 15: `versionCode=23`, `versionName=0.23`.
- `ProbeActivity` запустилась: `[vib] IL patch GamePad.SetVibration guarded=2, guard=ProjectTower.audio.SasVibrationGuard`,
  `ContentProvider: запросов=543, не найдено=0`, `IsActive=True`, `GraphicsDevice=есть`, `Content=Content`;
  приложение дошло до экрана загрузки игры, вылетов нет.
- В отчёте отсутствуют новые исключения; `[pad]`/`[ctx]` строки для новых кнопок не проверялись,
  так как на эмуляторе не удалось зайти в магазин и боевую сцену.

## Ограничения

- Кнопки магазина и смены оружия проверены сборкой и запуском, но не нажаты в реальном магазине/бою.
- На реальном ARM64-устройстве v0.23 не проверялась.
- Управление через физический геймпад не менялось.
