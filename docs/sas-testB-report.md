# Test B (issue #2): изоляция отрисовки карты — отчёт

Ветка: `graphics-debug` (база — коммит `190856a`, Test A: `DebugMgr.simpleDraw = true` через рефлексию).
Стенд: эмулятор Android API 35 (x86_64), сохранение «New Player, Level 3», Shivering Shore, координаты персонажа X:900 Y:14848.
Оригинальные файлы игры не изменялись; переключатели реализованы в отладочной обвязке `SasDiag/GfxToggle.cs` через рефлексию и файл-команду `files/gfx_test.txt`.

## 1. Фактический call graph `SimpleDrawGame` (salt_all.cs: 72928–73015)

Порядок операций отрисовки в `Game1.SimpleDrawGame` (вызывается из `DrawGame` при `DebugMgr.simpleDraw`, строка 72696):

1. `SetRenderTarget(auxTarg)`; `Clear(Black)`.
2. `SpriteTools.BeginPMAlpha()/End()` — пусто (только coop-ветка).
3. `SpriteTools.BeginAlpha()`:
   - `MapMgr.sanctuaryMgr.DrawMapBack(p.camMgr.indoors)`;
   - при `indoors < 1`: **`MapMgr.map.Draw(5, 6, MapMgr.glowMgr, null, 1f - indoors, p)`** — слой 5 (O_MID), `effect = null`;
   - при `indoors > 0`: `MapMgr.map.Draw(15, 16, ...)` — слой 15 (I_MID);
   - `End()`.
4. `BeginAlpha`: `p.camMgr.dotsMgr.DrawBack()`; `ParticleManager.Draw(1)`; `MapMgr.entityMgr.Draw(map, 5, ...)`; `SmashMgr.Draw()`; `MapMgr.sanctuaryMgr.Draw(indoors)`; `End()`.
5. `BeginSubtractive`: `ParticleManager.Draw(0)`; `End()`.
6. `BeginAdditive`: `ParticleManager.Draw(2)`; `End()`.
7. `BeginAlpha`: `CharMgr.DrawSanctuaryChars()`; `sanctuaryMgr.DrawFore(indoors)`; `CharMgr.Draw()`; `ParticleManager.Draw(4)`; `End()`.
8. `BeginSubtractive`: `ParticleManager.Draw(3)`; `End()`.
9. `BeginAdditive`: `ParticleManager.Draw(5)`; `End()`.
10. `MapMgr.DrawPortals(p)`.
11. `Water.Update(layer[5], 5, map, p)`; `Water.Prepare(auxTarg)`.
12. `SetRenderTarget(goalTarg)`; `Clear(Black)`; `BeginOpaque`: `sprite.Draw(auxTarg, ...)`; `End()`; `Water.Draw()`.
13. `BeginPMAlpha`:
    - при `indoors < 1`: **`MapMgr.DrawFore(null, 1f - indoors, p)`** → `map.Draw(6, 11, glowMgr, null, alpha, p)` — слои 6..10 (O_FORE_1..5);
    - при `indoors > 0`: `MapMgr.DrawIndoorFore(...)` → `map.Draw(16, 19, ...)` — слои 16..18;
    - `End()`.
14. `BeginAlpha`: `p.camMgr.dotsMgr.DrawFore()`; `HUD.Draw(p)`; `DrawDebug()`; `End()`.

Внутри `Map.Draw` (121643–121807):

- пропуск выключенных/незагруженных текстур: `xTexture.IsLoaded()` (121692), `GetNoDraw`;
- если передан `glowMgr != null` — `mapUpdate.AddGlowsToDrawList(xTexture, seg, glowMgr, layer)` (121763) накапливает glow;
- при `i == 7 || i == 17` — `SpriteTools.End(); BeginAdditive(); MapMgr.glowMgr.Draw(Textures.tex[ParticleManager.spritesTexIdx]); MapMgr.glowMgr.Clear();` (121793–121800) — в `SimpleDrawGame` срабатывает на слое 7 внутри `DrawFore`;
- при `totalNoParchmentSegs > 0` — `mapDraw.SetBloomTint(effect, ...)`, но `effect = null` (в `SimpleDrawGame` эффекты не передаются; при `effect == null` `ResetLayerTintEffect` переключается на `BeginAlpha`).

**Что НЕ вызывается в `SimpleDrawGame`** (в отличие от полного `DrawGame`):

- `MapMgr.DrawBack` (59661) — фон `mapBack[background]` и `map.Draw(0, 4)` (слои 0..3) — фоновая геометрия и задние слои карты отсутствуют;
- `MapMgr.DrawIndoorBack` (11..14), `MapMgr.DrawBackAdditives`, `MapBlood`, `RefractDraw`, `SaltStatueMgr`, `BottleMessageMgr`;
- `LayerTintCatalog.PrepareMainEffect` / `Finalize` / `SetBloomTint` (effect = null) — LayerTint не применяется;
- `MapMgr.glowMgr.Prepare(...)` / `GlowMgr.Draw(lightTarg)` / `BloomComponent.Draw` — пост-эффекты обойдены (Test A).

## 2. Независимые переключатели (DEBUG-сборка)

`SasDiag/GfxToggle.cs` (`GfxToggle.Tick` вызывается из `ContextControls.Sample`), управление файлом `files/gfx_test.txt` (пишется через `adb run-as`):

| Ключ | Действие | Соответствие A–G |
|---|---|---|
| `hide=0,1,2,3,4` | опустошение `mapGrid.chunk[j,k].layer[i]` для указанных слоёв | B — задние слои карты (0..4) |
| `hide=5` / `only=5` | скрыть / оставить только слой 5 | C — основные тайлы и ландшафт (O_MID) |
| `hide=6,7,8,9,10` / `only=6..10` | слои 6..10 | D — передние слои (O_FORE_1..5) |
| `glow=0` | `GlowMgr.list[].glow -> пустой массив`, `totalGlows = 0` | E — Glow и освещение (аддитивный список) |
| `atmo=0` | `DotsMgr.snowAlpha/dotsAlpha/rainAlpha/leavesAlpha = 0` | G — атмосферные точки (снег/дождь/листья/точки) |
| `dump=1` | однократный дамп слоёв/XTexture в `report.txt` | п.4 |

A (фоновая геометрия / `mapBack` + `MapMgr.DrawBack`) и F (`LayerTint`) в `SimpleDrawGame` не вызываются по call graph — переключать нечего (подтверждено: `hide=0..4` не даёт изменений, `effect=null`).

## 3. Таблица результатов тестов

Метрика яркости — средняя яркость и доля ярких пикселей (luma > 110) в окне x=180..600, y=120..300 (шаг 3), чтобы не захватывать HUD.

| Тест | Режим | Скриншот | avgLum | brightFrac | Диагональная граница |
|---|---|---|---|---|---|
| base | `base` | `testB-base-emulator.png` | 35.5 | 12.4% | **есть** |
| B — задние слои 0..4 | `hide=0,1,2,3,4` | `testB-hide-back-B-emulator.png` | 36.7 | 13.4% | есть (без изменений; слои не рисуются в SimpleDrawGame) |
| C — основные тайлы/ландшафт | `hide=5` | `testB-hide-main-C-emulator.png` | 18.1 | 3.0% | **исчезла** |
| D — передние слои 6..10 | `hide=6,7,8,9,10` | `testB-hide-fore-D-emulator.png` | 26.4 | 10.1% | есть |
| E — glow | `glow=0` | `testB-glow-off-E-emulator.png` | 37.5 | 13.6% | есть |
| G — атмосфера (dots) | `atmo=0` | `testB-atmo-off-G-emulator.png` | 35.6 | 11.8% | есть |
| только слой 5 | `only=5` | `testB-only-5-emulator.png` | 26.8 | 10.4% | **есть (слой 5 сам её даёт)** |
| только слой 6 | `only=6` | `testB-only-6-emulator.png` | 14.8 | 2.9% | нет |
| только слой 7 | `only=7` | `testB-only-7-emulator.png` | 10.0 | 2.7% | нет |
| только слой 8 | `only=8` | `testB-only-8-emulator.png` | 12.8 | 2.7% | нет |
| только слой 9 | `only=9` | `testB-only-9-emulator.png` | 8.6 | 2.7% | нет |
| только слой 10 | `only=10` | `testB-only-10-emulator.png` | 8.6 | 2.7% | нет |

Контактные листы: `docs/screenshots/testB-montage-groups.png`, `docs/screenshots/testB-montage-only.png`.
Все скриншоты сделаны в одном сеансе Shivering Shore (Level 3, X:900 Y:14848) при активном Test A (`simpleDraw = true`).

**Вывод по таблице:** диагональную светлую область и её границу создаёт **слой 5 (`O_MID`)**, рисуемый в `SimpleDrawGame` вызовом `MapMgr.map.Draw(5, 6, MapMgr.glowMgr, null, 1f - indoors, p)` (строка 72950). При его скрытии область исчезает; он один воспроизводит картину; передние слои 6..10, glow, атмосферные точки, задние слои 0..4 и пост-эффекты (Test A) на границу не влияют.

## 4. Проверка текстур (dump=1, полный лог — `docs/sas-testB-dump.txt`)

Слой 5: segs=12775, depth=1, 15 различных XTexture. Топ по числу сегментов:

| idx | name | count | dims | fmt | isLoaded / isLoading | Texture2D | исходный XNB |
|---|---|---|---|---|---|---|---|
| 204 | castle | 4733 | 2048×2048 | Color | True / False | Texture2D@DF7C15FA | 4 194 389 Б |
| 263 | forest | 2797 | 2048×2048 | Color | True / False | Texture2D@7AD32842 | 4 194 389 Б |
| 309 | glows | 971 | 1024×1024 | Color | True / False | Texture2D@487EB166 | 1 048 661 Б |
| 567 | swamp | 806 | 2048×2048 | Color | True / False | Texture2D@B1814CD2 | 4 194 389 Б |
| 596 | tomb | 728 | 2048×2048 | Color | True / False | Texture2D@22D75422 | 4 194 389 Б |
| 238 | dungeon | 641 | 2048×2048 | Color | True / False | Texture2D@65D2A2C6 | 5 592 561 Б |
| 240 | entities | 566 | 1600×1024 | Color | True / False | Texture2D@C228249A | 1 638 485 Б |
| 519 | ship | 458 | 2048×2048 | Color | True / False | Texture2D@CED53E32 | 5 592 561 Б |
| 206 | cave | 365 | 2048×2048 | Color | True / False | Texture2D@F47C9B76 | 5 592 561 Б |
| 479 | ruins | 362 | 2048×2048 | Color | True / False | Texture2D@727FBC5E | 4 194 389 Б |
| 234 | dome | 107 | 2248×2048 | Color | True / False | Texture2D@097D20F2 | 4 603 989 Б |
| 607 | village | 103 | 2048×2048 | Color | True / False | Texture2D@37D7D99E | 5 592 561 Б |

Все загруженные текстуры слоя 5 — `XTexture.type = 2` (карта), формат `Color` (32 бит RGBA → альфа-канал присутствует), `isLoaded = True`, `isLoading = False`, реальный объект `Texture2D` ненулевой. Fallback-текстура (`Game1.nullTex`, `Textures.tex[num]`, type=3) используется только для листа «chars» (индекс = число листов) и в слоях карты не встречается. Заглушек/подмен среди текстур слоя 5 нет; размеры соответствуют исходным XNB-атласам в `input/Content/gfx/`.

Диагностический PNG: `Texture2D.SaveAsPng` для атласа 2048×2048 на UI-потоке эмулятора завис (создан `L5_idx204_castle.png` 0 байт), поэтому PNG-выгрузка отключена; сравнение выполнено по метаданным (dims/format/isLoaded/Texture2D) и файлам-источникам.

## 5. XTexture.ThreadedLoader (исследование, загрузчик не переписывался)

Код: `SheetEdit.TextureSheet.XTexture` (salt_all.cs 120502–120887), `ProjectTower.texturesheet.Textures` (1138–1192).

- `IsLoaded()` (120793–120837) вызывается из `Map.Draw` на игровом/рендер-потоке на каждый сегмент каждый кадр (`xTexture.IsLoaded()`, 121692). Если текстура не загружена и не грузится: `UGCManager.CheckReplace(name)` → `isLoading = true; isLoaded = false; new Thread(ThreadedLoader).Start();` и `return false`.
- `ThreadedLoader()` (120839–120874) — **фоновый поток**:
  - ждёт, пока `Textures.loading` (глобальный bool) и `StorageJobMgr.jobWorking`, `Thread.Sleep(Rand.GetRandomInt(100, 1000))`;
  - `Monitor.TryEnter(Textures.textureSemaphore, 1000)`; при неудаче — `return` **без сброса `isLoading`** → текстура навсегда остаётся «загружающейся» (`IsLoaded()` вернёт false, повторно поток не стартует);
  - `Textures.loading = true`; затем **в фоновом потоке**:
    - UGC: `FileStream` + `Texture2D.FromStream(Game1.graphics.GraphicsDevice, fileStream)`;
    - обычные: `texture = Textures.StreamingContent.Load<Texture2D>("gfx/" + name)` — `ContentManager.Load<Texture2D>` (чтение XNB, декодирование и создание `Texture2D`/GL-ресурса) выполняется в фоновом потоке;
  - `isLoaded = true; isLoading = false; Textures.loading = false;` (в `finally` только `Monitor.Exit`).
- Риски/гонки:
  1. `ContentManager.Load` и создание `Texture2D` в фоновом потоке — `ContentManager`/`GraphicsDevice` не потокобезопасны; GL-контекст на Android привязан к рендер-потоку (создание/загрузка текстуры из чужого потока может дать некорректный GL-ресурс или упасть).
  2. При исключении внутри `try` (например, ошибка `Load`) `Textures.loading` остаётся `true`, `isLoading` — `true`; все остальные потоки навсегда зависают в `while (Textures.loading)`, глобальная блокировка загрузки текстур.
  3. `Monitor.TryEnter(..., 1000)` при занятом семафоре (загрузка дольше 1 с) оставляет `isLoading = true` навсегда.
  4. `isLoaded`, `isLoading`, `Textures.loading`, поле `texture` — не `volatile`, чтение на главном потоке без барьера памяти: возможна работа с устаревшим состоянием/текстурой.
  5. `catch` вокруг `thread.Start()` глотает исключение, оставляя `isLoading = true`.
- В нашем дампе (сразу после загрузки Shivering Shore) все 15 текстур слоя 5 уже `isLoaded = True`, `isLoading = False`, объекты `Texture2D` живые — то есть в этом прогоне фоновый загрузчик успел отработать без сбоя; причиной диагональной границы он не является (граница воспроизводится в `only=5` без участия загрузчика).

### Подготовленный отдельный эксперимент (не внедрялся)

«Test E1 (main-thread GPU upload)»: вынести декодирование данных в фон (чтение XNB/PNG-байтов, разбор заголовков, декодирование пикселей в CPU-буфер), а создание и загрузку `Texture2D` в `GraphicsDevice` выполнять на главном (рендер) потоке через очередь: фоновый поток складывает готовые данные `(XTexture, decoder data)` в `ConcurrentQueue`, `Game1.Update`/начало `Draw` на главном потоке забирает очередь и создаёт `Texture2D` (`SetData`/`ContentManager.Load`), после чего выставляет `isLoaded = true`. Дополнительно сбрасывать `isLoading`/`Textures.loading` при таймауте `TryEnter` и в `catch`/`finally`. Отдельный тест: сравнить на эмуляторе время первого появления слоёв и отсутствие «застрявших» текстур.

## 6. Подтверждённая причина и оставшиеся гипотезы

**Подтверждено:** диагональная граница между светлой и почти чёрной областями создаётся отрисовкой **слоя 5 (O_MID)** в `Game1.SimpleDrawGame` → `MapEdit.map.Map.Draw(5, 6, ...)` (salt_all.cs 72950 / 121643–121807). Скрытие слоя 5 убирает границу (avgLum 35.5→18.1, brightFrac 12.4%→3.0%); `only=5` воспроизводит её (10.4%); слои 6..10, glow, атмосфера, задние слои и пост-эффекты на неё не влияют.

**Что осталось:** внутри слоя 5 конкретный сегмент/атлас не локализован; все 12 показанных атласов слоя 5 загружены корректно (`Color`, 2048×2048, isLoaded=True). Требуется следующий тест — скрытие отдельных XTexture/сегментов внутри слоя 5 или проверка карты высот/освещения слоя 5. Гипотеза: яркая диагональная зона — штатная геометрия/освещение слоя O_MID, а не артефакт текстур; в `SimpleDrawGame` фон (`DrawBack`/`mapBack`, слои 0..4) не рисуется, поэтому светлая область слоя 5 контрастирует с чёрным `Clear(Black)`.

**Предлагаемое минимальное исправление (не внедрено, ждёт результатов диагностики):** для устранения контрастной границы — либо вернуть в `SimpleDrawGame` отрисовку фона (`MapMgr.DrawBack`: `mapBack` + слои 0..4), чтобы фон не был чёрным, либо, если граница — ошибка геометрии слоя 5, скрывать/корректировать конкретный сегмент/атлас после локализации (следующий тест). Отдельно: для `ThreadedLoader` — перенос создания `Texture2D` на главный поток + сброс зависших флагов (см. Test E1), не смешивая с исправлением графики.

## 7. Файлы и методы (декомпиляция `salt_all.cs`)

- `ProjectTower.Game1.SimpleDrawGame` — 72928–73015 (72950: `map.Draw(5, 6, ...)`; 72947: `sanctuaryMgr.DrawMapBack`; 72960–72999: entities/char/water/fore; 73002–73012: `DrawFore`, `dotsMgr.DrawFore`, `HUD.Draw`).
- `ProjectTower.Game1.DrawGame` — 72693–72874 (72696: `if (DebugMgr.simpleDraw) { SimpleDrawGame(...); return; }`).
- `ProjectTower.map.MapMgr`: `DrawBack` 59661, `DrawFore` 59749, `DrawIndoorFore` 59739, `DrawBackAdditives`, `DrawPortals`.
- `MapEdit.map.Map.Draw` — 121643–121807 (121658: цикл по слоям; 121692: `IsLoaded()`; 121763: `AddGlowsToDrawList`; 121768–121784: noParchment/SetBloomTint(effect=null); 121793–121800: `glowMgr.Draw`).
- `ProjectTower.map.MapDraw.Draw` 56194, `ResetLayerTintEffect` 56238, `SetBloomTint` 56434.
- `MapEdit.glows.GlowMgr` 122778 (`Draw(XTexture)` 122813, `Draw(RenderTarget2D)` 122894) и `GlowList` 122706.
- `ProjectTower.particles.env.DotsMgr` 34553 (`DrawFore` 35146, `DrawBack` 35185).
- `SheetEdit.TextureSheet.XTexture` 120502 (`IsLoaded` 120793, `ThreadedLoader` 120839–120874).
- `ProjectTower.texturesheet.Textures.Init` 1170 (`StreamingContent = Content`, `textureSemaphore`; `nullTex` fallback только для «chars», 1190).
- `ProjectTower.map.LayerTintCatalog` 57552 (в `SimpleDrawGame` не применяется).
- `MapEdit.map.Layer` 121313 (константы `O_MID = 5`, `O_FORE_1..5 = 6..10`).

## 8. Ограничения

- Полный `dump=1` снят в отдельном запуске (после отключения тяжёлого PNG-дампа); при загрузке сейва в этом запуске игра упала на `MediaPlayer.Prepare` (`IOException: Prepare failed.: status=0x1`, эмулятор/аудио) — к тестам и дампу отношения не имеет, все скриншоты тестов сняты ранее в рабочем сеансе.
- A (фоновая геометрия) и F (LayerTint) отсутствуют в call graph `SimpleDrawGame` — их переключатели не применимы.
