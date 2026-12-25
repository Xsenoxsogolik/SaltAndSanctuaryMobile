# Issue #22 — DXT1 на устройствах без S3TC (v0.21)

## Причина (по отчёту `sas_report (2).txt`)

На устройстве `SM-A566B`, Android 17 (API 37), crash в `Loader.Init` ← `Game1.LoadContent`:

```
System.NotSupportedException: The requested SurfaceFormat `Dxt1` is not supported.
  at Microsoft.Xna.Framework.Graphics.GraphicsExtensions.GetGLFormat(...)
  at Microsoft.Xna.Framework.Graphics.Texture2D.PlatformConstruct(...)
  at Microsoft.Xna.Framework.Graphics.Texture2D..ctor(...)
  at Microsoft.Xna.Framework.Content.Texture2DReader.Read(...)
```

Причина — несогласованность флагов `GraphicsCapabilities` в MonoGame 3.8.6.1:

- `SupportsS3tc = HasExtension(GL_EXT_texture_compression_s3tc) || HasExtension(GL_OES_texture_compression_S3TC) || HasExtension(GL_EXT_texture_compression_dxt3) || HasExtension(GL_EXT_texture_compression_dxt5)`
- `SupportsDxt1 = SupportsS3tc || HasExtension(GL_EXT_texture_compression_dxt1)`

На устройстве есть `GL_EXT_texture_compression_dxt1`, но нет S3TC/DXT3/DXT5:
`SupportsDxt1=true`, `SupportsS3tc=false`.

- `Texture2DReader.Read` конвертирует `Dxt1`/`Dxt1a` в `Color` только при `!SupportsDxt1` → формат остаётся `Dxt1`.
- `GraphicsExtensions.GetGLFormat` для `Dxt1`/`Dxt1a`/`Dxt3`/`Dxt5` проверяет только `SupportsS3tc` → бросает `NotSupportedException`.

Сканирование XNB в `Content` игры на эмуляторе: 650 `Dxt5` (формат 6), 20 `Dxt1` (формат 4),
2 `Color` (формат 0), 5 служебных `fx/*.xnb` (не Texture2D). Форматов `Dxt3`/`Dxt*SRgb` нет.

## Исправление

`SasDiag/TestD.cs`:

- добавлен динамический прокси `SasDiag.DiagGame1` (наследник `ProjectTower.Game1`) с override
  `Initialize()`: перед `base.Initialize()` вызывается `TestD.ApplyDxtFix(this)`, то есть до
  `Game1.LoadContent`/`Loader.Init`;
- `ApplyDxtFix` через reflection получает `GraphicsDevice.GraphicsCapabilities`, логирует
  `[dxt] capabilities: SupportsDxt1=..., SupportsS3tc=...`;
- если `SupportsDxt1 && !SupportsS3tc`, флаг `SupportsDxt1` сбрасывается в `false` (private setter,
  резервно — поле `<SupportsDxt1>k__BackingField`), результат проверяется и пишется в `report.txt`:
  `[dxt] SupportsDxt1 сброшен в False (нет S3TC) — Dxt1 будет распакован программно`;
- после этого `Texture2DReader.Read` сам конвертирует `Dxt1`/`Dxt1a` в `Color` и распаковывает
  `DxtUtil.DecompressDxt1` (аналогично `Dxt3`/`Dxt5`, которые уже распаковываются при `!SupportsS3tc`);
- на устройствах с S3TC (`SupportsS3tc=true`) флаги не меняются, поведение прежнее;
- файлы игры, XNB и текстуры не изменяются, массовой конвертации нет.

`SasDiag/SasDiag.csproj`: версия 0.21 (versionCode 21).

## Сборка и проверка

- Clean publish: `dotnet clean -c Release -r android-arm64` + `dotnet publish -r android-arm64 -p:AndroidPackageFormat=apk` — EXIT=0.
- APK: `SaltAndSanctuary-v0.21-dxt1-arm64.apk`, 23 193 620 байт.
- SHA-256: `B2F8CCDEE1B39FF7D0589E7712110CB6D985C5496734FF1974417D7C3C7892D5`.
- Подпись release-ключом: `CN=Salt and Sanctuary Mobile, OU=Imasoda, O=Imasoda, L=Yekaterinburg, ST=Sverdlovsk Oblast, C=RU`
  (SHA-256 сертификата `e13663aecf7b1d4924e96c2d459792cbbc4a25518e3fb28f98e1705ced966a17`).
- Эмулятор Android 15 (arm64-трансляция): APK установлен, `versionName=0.21`, `versionCode=21`;
  `ProbeActivity`: `[testD] Game1 proxy: ok: SasDiag.DiagGame1 : ProjectTower.Game1 dxtHook=True`;
  `[dxt] capabilities: SupportsDxt1=False, SupportsS3tc=False`; `ContentProvider: запросов=567, не найдено=0`;
  статус через 60 с `IsActive=True`; `NotSupportedException`/`FATAL` нет.
- Дополнительная проверка ветки на эмуляторе (временная scratch-сборка, в релиз не входит):
  при `SupportsDxt1=False, SupportsS3tc=False` принудительно выставлялся `SupportsDxt1=True`
  (эмуляция устройства из отчёта) → отчёт:
  `[dxt] capabilities: SupportsDxt1=False, SupportsS3tc=False`,
  `[dxt] SIM: эмуляция устройства без S3TC: SupportsDxt1=True`,
  `[dxt] SupportsDxt1 сброшен в False (нет S3TC) — Dxt1 будет распакован программно`;
  далее `ContentProvider: запросов=567, не найдено=0`, `IsActive=True`, ошибок нет.

## Что осталось проверить на реальном устройстве

Установить v0.21 на телефон из #22 и убедиться, что в `report.txt` после
`[dxt] capabilities: SupportsDxt1=True, SupportsS3tc=False` появляется строка
`[dxt] SupportsDxt1 сброшен в False (нет S3TC) — Dxt1 будет распакован программно`
и отсутствует `NotSupportedException` / `FATAL`. Реальное ARM64-устройство для v0.21 не проверялось.
