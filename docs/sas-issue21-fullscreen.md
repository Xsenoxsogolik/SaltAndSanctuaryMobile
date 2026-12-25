# Issue #21 — P0: полноэкранный Immersive Mode (v0.19)

## Что сделано

- Добавлен `SasDiag/UiMode.cs`:
  - `ApplyImmersive(Activity)`:
    - `WindowManagerFlags.Fullscreen | LayoutNoLimits`;
    - API 30+: `Window.SetDecorFitsSystemWindows(false)` + `WindowInsetsController.Hide(statusBars | navigationBars)` + `SystemBarsBehavior = SHOW_TRANSIENT_BARS_BY_SWIPE`;
    - API < 30: legacy `SystemUiVisibility` с `ImmersiveSticky`, `HideNavigation`, `Fullscreen`, `LayoutStable`, `LayoutHideNavigation`, `LayoutFullscreen`;
  - `OnFocusChanged(Activity, bool)` — повторное применение при возврате фокуса.
- `SasDiag/ProbeActivity.cs`: Immersive Mode применяется в `OnResume` и при `OnWindowFocusChanged(true)` (активность игры).
- `SasDiag/MainActivity.cs` и `SasDiag/SavesActivity.cs`: Immersive Mode в `OnCreate` после построения UI, в `OnResume` и при возврате фокуса.
- `SasDiag/SasDiag.csproj`: версия 0.19 (versionCode 19).

Графический рендеринг, текстуры, шейдеры, Input/Water/Refract/Bloom и BaseSaturation не изменялись.

## Сборка и проверка

- Clean publish: `dotnet clean -c Release -r android-arm64` + `dotnet publish -r android-arm64 -p:AndroidPackageFormat=apk` — 0 ошибок.
- `lib/arm64-v8a/libxamarin-app.so`: 1 053 152 байта; release-подпись.
- APK: `SaltAndSanctuary-v0.19-fullscreen-arm64.apk`.
- SHA-256 APK: `038B0B65ACC23E3FFBFEA64A27D99C5E5C147B6B57CF8FD5550F13455613D8A3`.
- Эмулятор Android 15 (arm64-трансляция): APK установлен, `ProbeActivity` активна; в `dumpsys window` — `InsetsSource ... type=navigationBars ... visible=false`.
- `main` / `SavesActivity` не проверялись на устройстве в этом прогоне.

## Ограничения

- Проверка на реальном ARM64-устройстве не выполнялась.
- Не проверены восстановление после сворачивания/разблокировки/возврата из другого приложения (реализовано через `OnResume` + `OnWindowFocusChanged`).
- P1-части Issue #21 (выбор разрешения рендеринга 720p/900p/1080p/Native; полноценный редактор кнопок с изменением размера и входом из лаунчера) не входят в этот коммит.
- Проблема Issue #22 (DXT1), #23 (артефакт у алтаря) и #24 (вибрация DualShock 4) не затрагивались.
