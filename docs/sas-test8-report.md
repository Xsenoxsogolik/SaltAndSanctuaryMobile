# Test 8 — инвентаризация и аудит фоновых текстур (без изменений кода/APK)

## 1. Каталог фоновых текстур

Все фоновые текстуры `MapMgr.mapBack` загружаются в `Game1.LoadContent` (`salt_all.cs:712-716`, также 83273-83278 и 83330-83334):
`Content.Load<Texture2D>("gfx/mapback0" / "gfx/mapback1" / "gfx/mapback2")`.
Больше фоновых текстур в коде нет: `MapMgr.DrawBack`/`DrawIndoorBack`/`DrawFore`/`DrawIndoorFore` используют только `mapBack[map.background]`; `SanctuaryMgr.DrawMapBack` рисует мировые объекты святилищ, а не отдельный фон. `gfx/clouds.xnb` и `gfx/waterstain.xnb` не являются mapBack (waterstain используется как `RefractDraw.cloudsTex` для lightEffect).

| Индекс | Ресурс | Размер | Формат | Альфа | Яркость (runtime RGB / XNB decode) | Где используется |
|---|---|---|---|---|---|---|
| 0 | `Content/gfx/mapback0.xnb` | 1920×1080 | XNB v5, Texture2DReader, DXT1 (SurfaceFormat=4), 1 mip | нет (runtime alpha=255) | mean 241.45 / 241.50; min 175, max 249; ≥240: 83.99% | `MapMgr.DrawBack`: значение по умолчанию (`map.background = 0`), все Outside-зоны, включая Shivering Shore (`curLayer=0` «Outside»), а также переходы с prevLayer != 26 |
| 1 | `Content/gfx/mapback1.xnb` | 1920×1080 | XNB v5, DXT1, 1 mip | нет (alpha=255) | mean 146.38 / 146.47; min 66.67, max 227.67 | `MapMgr.DrawBack`: `curLayer == 25` («Rescued») |
| 2 | `Content/gfx/mapback2.xnb` | 1920×1080 | XNB v5, DXT1, 1 mip | нет (alpha=255) | mean 14.46 / 14.46; min 0, max 247 | `MapMgr.DrawBack`: `curLayer == 26` («Starry»), переход при `prevLayer == 26`; также фон экрана world map/skill tree (`MapMgr.mapBack[2]`, tint 0.5) |

XNB SHA-256:
- mapback0: `6c5b7f3a2cab562f4a93305d7899387fa15734ab92b155cc51f5a7c9ad44d1b2`
- mapback1: `5ad5dec68ed5bd192d2d909ba43de3a8d2e498d0f8fa3e6e9e95e3a5f5310ae9`
- mapback2: `a512434808a89d2de4933b604714a1c34a7e001833dd169bd0b5ae5632cad53a`

## 2. Контактный лист

`docs/screenshots/test8/backgrounds-contact-sheet.png`. Оригиналы XNB не изменялись.

Визуальный аудит:
- `mapback0` — бледный туман с силуэтами скал/башен; это и есть штатный фон Shivering Shore (и большинства Outside-локаций).
- `mapback1` — синее море/горизонт (зона 25 «Rescued»).
- `mapback2` — ночное звёздное небо с чёрными силуэтами (зона 26 «Starry» и world map).

## 3. Причина белого фона / визуального несоответствия

Установлено по коду, XNB и runtime-снимкам:

1. **Выбор текстуры правильный.** `MapMgr.DrawBack` (IL и декомпиляция, `salt_all.cs:59661-59727`) в начале каждого вызова принудительно ставит `map.background = 0`, затем меняет на 1 только при `curLayer == 25` и на 2 при `curLayer == 26`. В сохранении Shivering Shore `curLayer=0` («Outside») => используется `mapBack[0]`. В `fortress.zax` строк `background` нет, т.е. это не потерянная команда карты. Привязка `mapBack[0]` к Shivering Shore корректна.
2. **Загрузка и декодирование корректны.** Все 3 XNB — DXT1 1920×1080 (1 036 800 байт данных, offset 85). Независимый DXT1-декодер из XNB и runtime PNG из Android совпадают: max diff = 1/255, mean diff 0.0003–0.092 (округление DXT). Текстуры не повреждены, не инвертированы, каналы не перепутаны.
3. **Tint и alpha применены штатно.** `DrawBack` рисует `mapBack[background]` в `backTarg` цветом `new Color(bgR, bgG, bgB, 1f)`, где `bgR/G/B` берутся из `LayerTintData` текущей/предыдущей зоны с интерполяцией `layerTransitionFrame`. Для зоны 0 «Outside» значения `bgR=bgG=bgB=0.8` (проверено по конструктору `LayerTintData`, поля после `darkBlur`). Ожидаемая яркость 241.45×0.8 = 193.2; runtime `backTarg` baseline ≈195 (с учётом слоёв 0–4). Альфа текстуры 255, альфа цвета 1f; `SpriteTools.BeginAlpha()` (NonPremultiplied) на непрозрачной DXT1 не искажает цвет.
4. **Формат/цвет/порядок:** DXT1 без альфа-канала, sRGB-значения совпадают с XNB; порядок — очистка `backTarg` чёрным → `mapBack[...]` → `map.Draw(0,4)` (дальние слои) → далее MapBlood/RefractDraw/mainEffect/Bloom. Ошибок порядка нет.
5. **Отличие Android MonoGame:** в загрузке/декодировании фона отличий нет. Пиксели совпадают с независимым декодированием XNB.

**Вывод:** бело-серый фон — не результат поломки `mapBack[0]`, не ошибка выбора/декодирования/тинта. `mapback0` сам по себе является светлой туманной текстурой (средняя яркость 241.5, 87% пикселей ≥240) и в оригинальной PC-версии тоже служит белым туманом позади тёмного переднего плана (это подтверждают кадры PC-видео Shivering Shore: белый туман с силуэтами + тёмный каменный/мшистый foreground). Причина воспринимаемой «чрезмерной белизны» в текущей Android-сборке — не фон, а **осветление/забеливание переднего плана и слоёв 0–10**: в full DrawGame поверх фона рисуются слои через `detailBloomTintEffect` (`fx/bloomtintgrain`), чья detail-добавка (`DetailTexture` = parchmentTex, `detailAlpha`, tint/saturation) даёт светлые облачные разводы поверх тёмных слоёв; при этом «сырой» слой 5 (`mapBloodTarg[0]`) тёмный (lum.mean 39.52), а итоговый кадр после пайплайна — mean ~136 и визуально засветлён. Дополнительный кандидат для проверки — масштаб координат detail-текстуры: в шейдере жёстко зашиты множители 1/1280 и 1/720, тогда как на эмуляторе `screenSize=640×360` (detail-узор может браться в другом масштабе). Bloom в этой цепочке — усилитель, не первопричина.

## 4. План исправления (после подтверждения)

1. Не менять `mapback0..2.xnb`, не затемнять и не подменять фон искусственно; сохранить выбор `mapBack[0]` для Shivering Shore, tint `bgRGB` и порядок слоёв/параллакс.
2. Провести A/B на эмуляторе/устройстве: временно отключить только detail-добавку в `bloomtintgrain` (или занулить `detailAlpha`/`DetailTexture` вклад) и сравнить с PC-эталоном Shivering Shore (белый туман позади, тёмный foreground). Это подтвердит/опровергнет вклад detail-пасса.
3. Проверить в `bloomtintgrain` (OpenGL) семантику `v2.xy` (VPOS/PS_POSITION): в DirectX это пиксельные координаты; проверить, что MG OpenGL даёт те же пиксельные координаты, и что масштаб detail-текстуры (1/1280, 1/720) согласован с `screenSize`/`detailX1..Y2`, которые передаёт `SetBloomTint`.
4. При подтверждении причины — минимально исправить только detail-координаты/масштаб или параметры detail в OpenGL-шейдере `bloomtintgrain.fixed` (без отключения Bloom, Refract, Test E и Test 7; PS-параметры и оригинальные текстуры сохранить). При необходимости отдельно проверить `mainEffect`/Bloom после устранения detail-засветки, но не трогать их до подтверждения.
5. Проверка: Shivering Shore (старт + движение камеры/переходы), `simpleDraw=True/False`, сравнение кадров с PC-ориентиром; только после согласования — сборка APK и коммит.

