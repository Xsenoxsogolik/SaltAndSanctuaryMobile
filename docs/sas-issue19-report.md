# Issue #19 — восстановление задних фоновых слоёв (v0.16)

## Причина

`DebugMgr.simpleDraw` в оригинальном коде по умолчанию `false` (`salt_all.cs:80202`).
В проблемной сборке `ContextControls.Sample()` вызывал `ApplyTestA()`, который принудительно
устанавливал `DebugMgr.simpleDraw = true` при каждом запуске (подтверждено отчётом:
`[testA] DebugMgr.simpleDraw = True`).

При `simpleDraw = true` `Game1.Draw` (`salt_all.cs:72696`) уходит в `SimpleDrawGame`, минуя
полный `DrawGame`. `SimpleDrawGame` не вызывает `MapMgr.DrawBack`/`DrawIndoorBack`, поэтому
не рисуются `mapBack` (небо) и дальние фоновые слои — за средним и передним планами остаётся
чёрный фон.

## Исправление

- `SasDiag/ContextControls.cs`: удалены временный метод `ApplyTestA()`, поле `testATried` и
  автоматический вызов; `DebugMgr.simpleDraw` больше не форсируется в `true` и остаётся
  оригинальным `false`. Ручной диагностический токен `gfx_test.txt simple=` в `GfxToggle` сохранён.
- `SasDiag/SasDiag.csproj`: версия 0.16 (versionCode 16).
- `mapBack0..2`, спрайты, слой 3, Water, Refract, Bloom, BaseSaturation, шейдеры и порядок
  отрисовки не изменялись.

## Сборка и проверка

- Clean publish: `dotnet clean -c Release -r android-arm64` + `dotnet publish -r android-arm64 -p:AndroidPackageFormat=apk`.
- `lib/arm64-v8a/libxamarin-app.so`: 1 053 152 байта.
- Release-подпись: SHA-256 сертификата `e13663aecf7b1d4924e96c2d459792cbbc4a25518e3fb28f98e1705ced966a17`.
- APK: `SaltAndSanctuary-v0.16-bg-layers-arm64.apk`.
- SHA-256 APK: `9DCE30B460611866A15A85E432F020480B4F0AB2F1CA26907F91ECAD7F5E4B91`.
- Эмулятор Android 15 x86_64 (arm64-трансляция): `ProbeActivity` запущен, в `report.txt`
  отсутствует `[testA]`, состояние прошло `gs=3` (загрузка) → `gs=2` (титульный экран),
  в `[testC] применено` `simple=` пустой. Снят титульный экран `issue19/v016bg_title.png`.

## Ограничения проверки

- В этом прогоне не снят кадр внутри игровой локации для визуального сравнения неба/дальних
  слоёв до/после; проверка выполнена по runtime-журналу и титульному экрану.
- Прямая строка `simpleDraw=False` из `testD.log` не получена; отсутствие `[testA]` и пустой
  `simple=` подтверждают, что принудительное включение убрано.
- На реальном ARM64-телефоне сборка не проверялась.
- Базой для коммита Issue #19 является v0.15 (с `RenderFix` из Issue #15); в этом коммите
  `BaseSaturation` не изменялся. Правки сенсорного управления, не завершённые ранее, в
  коммит и APK не включены.
