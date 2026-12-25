# Issue #20/#21 — редактор кнопок в лаунчере и возврат кнопок (v0.20)

## Что изменено
- `SasDiag/PadEditorActivity.cs` — новый экран редактирования раскладки, открывается из меню лаунчера
  «Настроить управление». Кнопки и стик перетаскиваются, есть «Сохранить», «Отмена», «Сброс».
  Позиции хранятся в `SharedPreferences` (`pad_layout` / `layout_v1`) в том же формате, что читает
  игровой оверлей.
- `SasDiag/MainActivity.cs` — добавлен пункт меню «Настроить управление»; переход в `PadEditorActivity`.
- `SasDiag/ControlsOverlay.cs` — убран `EDIT`/режим редактирования из игрового оверлея (редактор
  доступен только из лаунчера); при `Interaction` и при открытом инвентаре снова рисуется полный
  набор кнопок (стик, боевые кнопки, `Q`/`E`, `2H`) вместе с контекстными кнопками.
- `SasDiag/ContextControls.cs` — добавлен `InventoryOpen`; `HidesCombat` не скрывает кнопки в
  `Interaction`; полная блокировка остаётся для Dialogue/Confirmation.
- `SasDiag/SasDiag.csproj` — версия 0.20 (versionCode 20).
- Графический рендеринг, текстуры, шейдеры, Water/Refract/Bloom/BaseSaturation не менялись.

## Сборка и проверка
- Clean publish: 0 ошибок; `libxamarin-app.so` проверялся ранее (1 053 152 байта), release-подпись.
- APK: `SaltAndSanctuary-v0.20-layout-editor-arm64.apk`.
- SHA-256: `523403FCB78B0747DC8C952C0EDF18FCAAFDB09CC50EE6FDBD79535F8808C5C5`.
- Эмулятор Android 15: APK установлен, `MainActivity` запускается без FATAL.
- Интерактивная проверка редактора и сценариев у алтаря/инвентаря не выполнялась.
