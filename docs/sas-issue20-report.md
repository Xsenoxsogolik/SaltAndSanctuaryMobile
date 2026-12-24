# Issue #20 — контекстное управление и движение у алтаря (v0.17)

## P0: движение в Interaction

- В `SasDiag/ContextControls.cs` разделены флаги:
  - `IsInteraction` — активна контекстная подсказка (`Mode.Interaction`);
  - `HidesCombat` — в Interaction/Dialogue/Confirmation/меню скрыты боевые кнопки;
  - `HidesGameplay` — полная блокировка ввода только в Dialogue/Confirmation (диалог/подтверждение), но не в Interaction.
- В `SasDiag/ControlsOverlay.cs`:
  - в Interaction рисуется виртуальный джойстик и контекстные кнопки, боевые кнопки скрыты;
  - касания в Interaction обрабатывают только джойстик и контекстные кнопки; боевые нажатия не создаются;
  - при входе в Interaction сбрасываются только боевые нажатия (`ReleaseButtons`), стик не сбрасывается; контекстные нажатия сбрасываются через `Ctx.CancelAll()`;
  - при уходе из радиуса взаимодействия контекстная кнопка исчезает и возвращается полный боевой набор.
- Сохранены наработки предыдущей версии: скрытие оверлея на загрузке (`gameState=3`), режим `IsMenuNav` (стик + A + B) для титульного/главного меню и игровых меню без собственных кнопок (включая `hijackUpdate`).
- Сохранён фикс Issue #19: `ApplyTestA()` и принудительное `DebugMgr.simpleDraw=true` отсутствуют.

## Файлы

- `SasDiag/ContextControls.cs`
- `SasDiag/ControlsOverlay.cs`
- `SasDiag/SasDiag.csproj` (0.17, versionCode 17)
- `docs/sas-issue20-report.md`

## Сборка и проверка

- Clean publish: `dotnet clean -c Release -r android-arm64` + `dotnet publish -r android-arm64 -p:AndroidPackageFormat=apk` — 0 ошибок.
- `lib/arm64-v8a/libxamarin-app.so`: 1 053 152 байта; release-подпись (сертификат `e13663ae…966a17`).
- APK: `SaltAndSanctuary-v0.17-controls-interaction-arm64.apk`.
- SHA-256 APK: `B6ADBDC55E683962EF4872B91A91EA1741B3642F0A4DF04B8A3FCEBB86661872`.
- Эмулятор Android 15 (x86_64, arm64-трансляция): `ProbeActivity` запущен, `[testA]` в `report.txt` отсутствует,
  переход `gs=3` (загрузка, `[ctx] скрыто`) → `gs=2` (титульный экран, `[ctx] diag`, `ready=True`).
  Снят экран `issue20/v017_title.png`.
- Изменения рендеринга (mapBack, Water, Refract, Bloom, BaseSaturation, шейдеры) не вносились.

## Ограничения проверки

- Сценарий «подойти к алтарю — джойстик остаётся — отойти» на реальном расположении сохранения в этом прогоне не проверялся; проверка выполнена по коду, сборке и запуску на эмуляторе.
- Проверка Multi-touch, Dialogue/Confirmation, быстрых слотов и переключения хвата в живой игровой сцене не выполнялась.
- На реальном ARM64-телефоне сборка не проверялась.
