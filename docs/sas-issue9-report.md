# Issue #9 — Contextual Mobile Controls (v0.10)

## Что сделано

- `SasDiag/ControlsOverlay.cs`:
  - масштаб оверлея `min(w/640, h/360)` и безопасные отступы вместо масштаба только по высоте;
  - кнопки быстрого слота `Q`/`E` над стиком, переключатель хвата `2H` справа сверху;
  - строка HUD с текущим расходником/заклинанием, количеством и состоянием хвата;
  - в состоянии Dialogue/Confirmation обычный оверлей скрывается, касания не передаются персонажу;
  - в состоянии Menu показываются только стик и `A`/`B`, остальные кнопки скрыты и не принимают нажатия.
- `SasDiag/ContextControls.cs`:
  - перераскладка контекстных кнопок и диалоговых меню по центру с ограничением по высоте;
  - определение состояний `DialogActive` и `MenuActive`;
  - удаление двухсимвольного глифа ПК-клавиши из `Prompt.msg` (глифы `ЙЃ`, `ИЅ` и т.п. перед текстом);
  - HUD быстрого слота из оригинальных `PlayerInv`/`Equipment`.
- `SasDiag/GameBridge.cs`:
  - `ToggleTwoHanded()` — переключение `equipment.twoHanded[loadoutIdx]` с проверкой `equipment.active`, запретом для типов оружия 8/10, вызовом оригинальных `stats.PlayMove()` и `anim.SetAnimation("land")`;
  - `QuickHudText()` — чтение `selectedUseRow`, `selConsumable`/`selIncantation`, `PlayerInv.inventory` и названия из `LootCatalog`.
- `SasDiag/SasDiag.csproj` — версия 0.10, versionCode 10.

## Таблица действий

| Действие | Оригинальный метод/поле | Мобильное действие |
|---|---|---|
| Быстрый слот | `InputProfile.inputMapping[13/14]` → `CharKeys.keyDpadLeft/Right` → `Equipment.selConsumable` / `selIncantation` | Кнопки `Q`/`E` (+ оригинальный HUD предмета) |
| Использование предмета | `CharKeys.keyItem` ← `inputMapping[12]` → `StartUseConsumableItem` | Кнопка `RB`/`F` (существующая) |
| Хват оружия | `Character.Update`: `keySpecial` → `Equipment.twoHanded[loadoutIdx]` | Кнопка `2H` → `GameBridge.ToggleTwoHanded()` |
| Диалоги | `PlayerDialog`, `DialogMenuLevel`, `keyQueueAccept`, `selected` | Контекстные кнопки, скрытие игрового оверлея |
| Взаимодействие | `PlayerPrompts` → `CharCols.CheckInteraction` | Контекстные кнопки действий |
| ПК-подсказки | `Prompt.msg` содержит глиф клавиши | Глиф удаляется; действие доступно кнопкой оверлея |

## Проверка

- Debug и Release компилируются: 0 ошибок (7 предупреждений, не связанных с управлением).
- Debug-сборка с release-подписью установлена на эмулятор поверх v0.9; `ProbeActivity` запускается, статус `IsActive=True`, `FATAL EXCEPTION` в logcat нет.
- На 640×360 оверлей полностью в экране, кнопки не обрезаны; `Q`/`E`/`2H` и верхние кнопки видны.
- Нажатие `E`: `[pad] нажата QuickNext`; HUD `Расходник: Pouch of Salt ×1`.
- Нажатие `2H`: `[pad] хват: переключён`, `[pad] нажата TwoHand`, анимация `land`, HUD `двуручный хват`.
- Чёрный фон на скриншоте теста был вызван оставшимся отладочным `files/gfx_test.txt` (`simple=0 rtdump=1 b=5`) и экраном загрузки/меню; файл удалён.
- Ограничение: проверка диалогов, боя и состояния Menu в живой сцене после добавления menu-ограничения не завершена; требуется проверка на реальном устройстве/эмуляторе в игровом мире.

## APK

- Файл: `SaltAndSanctuary-v0.10-controls-arm64.apk`
- Размер: 23 132 180 байт
- versionCode 10, versionName 0.10, arm64-v8a
- Подпись: release-ключ Salt and Sanctuary Mobile (сертификат SHA-256 `e13663aecf7b1d4924e96c2d459792cbbc4a25518e3fb28f98e1705ced966a17`, v1+v2+v3)
- SHA-256 APK: `C01CE6F60452584A577DF494C40845C4D1B3B7FCFAD847387EB562631E00C718`
