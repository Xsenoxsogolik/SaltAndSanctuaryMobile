# Salt and Sanctuary Mobile — аудит графики по ТЗ (этап 1–2, без правок кода)

Дата: 2026-12-24. Базовая точка: ветка `main`, коммит `393e0b9` (рабочее дерево чистое).
Правок кода по этому ТЗ не делалось — только аудит, гипотезы и план проверок.
Репо: `Xsenoxsogolik/SaltAndSanctuaryMobile` (private), пакет `com.Imasoda.SasMobile` 0.3, arm64.

---

## 1. Архитектура графики

### Стек
- .NET 10 Android, `MonoGame.Framework.Android 3.8.6.1`, Android backend `AndroidGameActivity`
  + `MonoGameAndroidGameView`; графический API — OpenGL ES (через MonoGame Android).
- Пакет: `com.Imasoda.SasMobile` (versionCode 3, display 0.3), только `android-arm64`.
- Оригинальный код игры: `salt.exe` (IL) пользователя, загружается из `files/input` через
  `AssemblyLoadContext`; `TitleContainer.ContentProvider = FsContentProvider` (читает `Content/*`
  из `files/input`). В APK игровых данных нет.

### Точка входа
1. `MainActivity` — лаунчер (`Играть / Импортировать данные игры / Отчёт / Выход`, ссылка Telegram).
2. `ProbeActivity` (`AndroidGameActivity`, `Process=":probe"`) → `Probe.Run`:
   - `ApplyFxFix` — копирует `assets/fx/*.fixed` в `Content/fx/*.xnb` (36 файлов, включая `bloom/*`);
   - `SteamServiceMgr.Init()`, `GameLog.Init(dir/logs)`, `Activator.CreateInstance(ProjectTower.Game1)`;
   - `ControlsOverlay` добавляется поверх GameView в FrameLayout; `gameObj.Run()`.
3. `Game1` (ProjectTower):
   - `Initialize`: `ConfigMgr.displayWidth=1920, displayHeight=1080, fullScreen=2`;
     `SetResolution` берёт `GraphicsAdapter.DefaultAdapter.CurrentDisplayMode` (на эмуляторе 640×360;
     на телефоне — размер дисплея) → `ScrollManager.totalScreenSize` / `screenSize`;
     `GraphicsProfile.HiDef`; `CreateTargs()`.
   - `CreateTargs`: `lightTarg, mainTarg, backTarg, auxTarg, sceneTarg` размером `screenSize`;
     `splitScreenTarg[2]`, `BossToast.toastTarg`; `BloomComponent.CreateTargs`
     (`renderTarget1/renderTarget2 = screenSize/2`); `Water.CreateTarg`; `RefractDraw.CreateTarg`
     (`refractTarg` + 3 тестовых); `MapBlood.CreateTarg`.
   - `Draw()` → `GameDraw.Draw(gameTime, GraphicsDevice)`.

### Слои и порядок отрисовки кадра (`GameStateManager.gameState == 1`, `GameDraw.DrawGame`)
1. `backTarg` ← Clear black; `SpriteTools.BeginAlpha()`; `MapMgr.DrawBack(effect=detailBloomTintEffect, 1 - indoors, p)`:
   - `mapBack[background]` (текстура фона) + `map.Draw(0, 4, glowMgr, bloomTintEffect, alpha, p)`
     — слои карты 0..3 через эффект **`fx/bloomtintgrain`** (т.к. `GameDraw.detailRenderMode=true`;
     в `SetBloomTint` задаются r,g,b,sat,tint, MatrixTransform, detailAlpha, screenSizeX/Y,
     detailX1/X2/Y1/Y2, `DetailTexture = parchmentTex`).
2. `MapBlood.Draw(...)`, `MapMgr.DrawBackAdditives(...)`, `sanctuaryMgr.DrawMapBack`, `dotsMgr.DrawBack`,
   `MapBlood.Draw(...)`, `DrawForeEntities` (entityMgr, particles).
3. `RefractDraw.Draw(auxTarg, backTarg)` (`fx/refract`): `refractTarg` (аддитивные частицы 6) →
   `BeginOpaque(refractEffect)` рисует `backTarg` в `auxTarg`.
4. На `auxTarg`: `SaltStatueMgr.Draw`, `SmashMgr`, `BottleMessageMgr`, `CharMgr.DrawSanctuaryChars`,
   `sanctuaryMgr.DrawFore`, **`CharMgr.Draw()`** (персонажи, обычный `SpriteTools.BeginAlpha()` — видимы),
   частицы, `MapMgr.DrawPortals`, `Water.Update`; `Water.Prepare(auxTarg)`.
5. `mainTarg` ← Clear; `BeginOpaque` копия `auxTarg`; `Water.Draw()`; `BeginPMAlpha`
   `MapMgr.DrawFore(effect=bloomtintgrain)`; `dotsMgr.DrawFore`, `mapEditDraw.DrawCol`.
6. `glowMgr.Prepare(tex, lightTarg)` если `alpha>0`.
7. `sceneTarg` ← Clear; `LayerTintCatalog.PrepareMainEffect(mainEffect, ...)`;
   `mainEffect.Parameters["SampleTexture"] = mainTarg`; `SpriteTools.BeginAlpha(mainEffect)`;
   `sprite.Draw(mainTarg)`; `LayerTintCatalog.Finalize(...)`.
   (`fx/main`: SampleTexture + CloudsTexture=parchmentTex, параметры tR..tB, bR..bB, brite, gamma,
   burnR/G/B, k, kcube.)
8. `glowMgr.Draw(lightTarg)`; ветка `BossToast` (`toastTarg` → `BloomComponent.Draw`); ветка `dyingBossMode`.
9. `BloomComponent.Draw(null, sceneTarg, lightTarg)` (`fx/bloom/BloomExtract` →
   `GaussianBlur` H → `GaussianBlur` V → `fx/bloom/BloomCombine`, `goalTarg=null` → экран):
   `BloomCombine`: BaseTexture=sceneTarg, BloomTexture=renderTarget1, LightTexture=lightTarg.
10. После `DrawGame`: `HUD.DrawPostHUD()`, `HUD.DrawModalDialog()`, `MouseMgr.Draw()` — обычный
    SpriteBatch без кастомных эффектов (HUD виден).

### Состояния и блендинг
- `SpriteTools`: `BeginAlpha` (NonPremultiplied), `BeginPMAlpha` (AlphaBlend/premultiplied),
  `BeginOpaque`, `BeginAdditive`, `BeginSubtractive` (ReverseSubtract), `BeginAlphaAdd`,
  варианты с кастомным `Effect`.
- `SpriteBatch` с кастомным эффектом (MonoGame): `SpriteBatcher.FlushVertexArray` после
  `pass.Apply()` принудительно ставит `device.Textures[0] = texture` (спрайт), а `EffectPass.Apply`
  до этого раскладывает textures по `sampler.textureSlot` из параметров эффекта.
- Viewport/scissor — стандартные (в коде игры `GraphicsDevice.Viewport` не переопределяется;
  `MatrixTransform` в `LayerTintCatalog.SetBloomTint` и `GameDraw.Draw` = ortho(0,w,h,0) c
  `CreateTranslation(-0.5,-0.5)`).

### Эффекты
- PC-XNB эффекты в MonoGame Android не грузятся («This MGFX effect is for an older release of
  MonoGame…»). Поэтому `Probe.ApplyFxFix` при старте подменяет `Content/fx/*.xnb` на
  `assets/fx/*.fixed` (OpenGL-сборка из 3Dmigoto-дампов HLSL: `tools/fx_src/*.hlsl` →
  `tools/fx_gen/*.fx` с `#if OPENGL` (`SV_POSITION→POSITION`, `PS_POSITION→VPOS`, vs_3_0/ps_3_0) →
  mgfxc → xnb). Список: main, bloomtintgrain, refract, pma, bloomtint, bloomtintblood, water,
  lightmap, tint, chardraw, saltchar, и др. + bloom/BloomExtract|GaussianBlur|BloomCombine|RedBloomCombine.

### Текстуры
- `Textures.Init` читает `texturesheet/data/master.zcm` → массив `XTexture`.
- `XTexture(BinaryReader, Content)`:
  - type 0 (имя sprites/swooshes/logosegs/smashables/smashbits) и type 0 «default» — синхронно
    в конструкторе; прочие type 0 (`gfx/mapback*`, `castle`, `cave`, …) — `isLoaded=false`,
    ленивая загрузка;
  - `IsLoaded()` при первом запросе стартует **`Thread` (`ThreadedLoader`)** →
    `Textures.StreamingContent.Load<Texture2D>("gfx/" + name)` в фоновом потоке.
  - type 1/4 (одежда/персонажи) — тоже `isLoaded=false`.
- Формат: XNB (MonoGame Texture2DReader) → Texture2D.

---

## 2. Файлы: загрузка ресурсов и отрисовка

Исходники порта (`D:\SaltAndSanctuaryMobileGit\repo\SasDiag\`):
- `Probe.cs` — точка входа хоста игры: `ApplyFxFix`, загрузка salt.exe, `Game1`, GameView+overlay,
  `FsContentProvider`.
- `ProbeActivity.cs` — `AndroidGameActivity` (`:probe`), `OnCreate`.
- `MainActivity.cs` — лаунчер (SAF-импорт, запуск `ProbeActivity`).
- `FsContentProvider.cs` — провайдер контента из `files/input`, трасса `content_trace.txt`.
  **Важно: «OK» в трассе = `File.Exists`/файл найден (резолв имени), НЕ подтверждение GL-загрузки
  текстуры.**
- `ControlsOverlay.cs`, `ContextControls.cs`, `VirtualGamepad.cs`, `GameBridge.cs`, `MusicFix.cs`,
  `Report.cs`, `MenuBackdrop.cs`.
- `Assets/fx/*.fixed` (36 файлов) — GL-эффекты; `Assets/context/*.png`, `Assets/pad/*.png` — UI.

Логика игры (декомпиляция: `C:\Users\zlata\AppData\Local\Temp\gigatool\decomp_out\salt_all.cs`):
- `Game1` — `Initialize` (ок. 410), `SetResolution` (457), `CreateTargs` (553), `LoadContent` (594),
  `ThreadedContentLoad` (641), `Draw` (635).
- `SpriteTools` — 870; `GameDraw.Draw` — 72501; `DrawMenu` — 72593; `DrawGame` — 72693;
  `SimpleDrawGame` (DebugMgr.simpleDraw) — 72928.
- `Map` — 121398, `Map.Draw` — 121643; `MapMgr.DrawBack` — 59661; `MapDraw` — 56143;
  `MapDraw.Draw` — 56194; `ResetLayerTintEffect` — 56238.
- `LayerTintCatalog` — 57552: `PrepareMenuEffect` (~58050), `PrepareMainEffect` — 58113,
  `SetBloomTint` — 58456, `Finalize`.
- `RefractDraw` — 79727 (`Draw` 79759); `Water` — 79775; `BloomComponent` — 79969 (`Draw` 80047,
  `CreateTargs` 80039); `XTexture` — 120502 (`IsLoaded` 120793, `ThreadedLoader` 120839);
  `Textures` — 1138; `DebugMgr` — 80138 (`simpleDraw` 80202, `disableMapDraw` 80192).

---

## 3. Доступные логи и диагностика

Есть (с эмулятора `emulator-5554`, x86_64 Android 15, 640×360, трансляция arm64):
- `report.txt` (`/data/data/com.Imasoda.SasMobile/files/report.txt`): версия MonoGame, Android/модель,
  «fx-фикс: обновлено N файлов», `ContentProvider` Summary («не найдено=0»), статусы, `[ctx] diag`
  (playerID, state, gs, loc, anim, promptPoint, ready, pad).
- `content_trace.txt` — трасса запросов контента (43 `gfx/*` OK, в т.ч. castle, cave, dome, dungeon,
  entities, forest, glows, lab, logosegs, ocean, ruins, ship, smashables, smashbits, sprites, swamp,
  swooshes, tomb, village, waterstain, mapback0..2, worldmap, 1x1).
- `logcat`: только `EGL_emulation: app_time_stats` (40–80 мс на кадр), ошибок GL/EGL/исключений нет.
- Скриншоты: `repo/docs/screenshots/*.png` (11 шт.), на эмуляторе в `gameplay-shivering-shore*` —
  бело-серый «туман», HUD и персонаж видны.

Чего НЕТ:
- Каталог `files/input/logs` отсутствует → `GameLog.WriteLog` игры («Create Draw Targets…»,
  «Graphics Effect load…» и т.п.) не сохраняется.
- Нет логов/скриншотов с реального телефона TECNO LG8n (сейчас не в `adb devices`): там
  другой GPU/разрешение/Android 12.
- Нет инструментальной телеметрии GL (glGetError, лог компиляции шейдеров, framebuffer check) в коде.
- Не воспроизведена на эмуляторе «диагональная граница» из ТЗ.

---

## 4. Таблица гипотез

Статусы: подтверждена / опровергнута / не проверена.

| # | Гипотеза | Статус | Комментарий |
|---|---|---|---|
| H1 | Ресурсы не находятся (регистр путей, SAF/импорт) | Опровергнута (эмулятор) | `content_trace`: 0 «не найдено», все `gfx/*` найдены; на телефоне перепроверить отчётом |
| H2 | Несовместимые/неверно пересобранные GL-эффекты (`fx/bloomtintgrain`, `main`, `refract`, `pma`) — причина «тумана» | Не проверена | fx собраны mgfxc из 3Dmigoto-HLSL; GLES-поведение не верифицировано; нужен тест с подменой/обходом |
| H3 | Параметры `LayerTintCatalog`/`PrepareMainEffect` (tR.., brite, gamma, burn, kcube, CloudsTexture) искажают кадр | Не проверена | зависят от H2 (эффект `main`), изолировать подменой эффекта |
| H4 | Ошибка в `BloomComponent` (порог/интенсивность/floorVal, RT половинного размера, BloomCombine) даёт «вымытый серый» | Не проверена | классический кандидат по симптому, но пока не отделён от H2/H5 |
| H5 | `RefractDraw` (`fx/refract`; ветка uv.x>0.5 копирует без преломления) гасит содержимое `backTarg` | Не проверена | между картой и персонажем; нужен тест «simpleDraw»/подмена |
| H6 | Ленивая загрузка текстур карты в фоновом потоке (`XTexture.ThreadedLoader` → `Content.Load<Texture2D>` вне GL-потока) даёт белые/пустые текстуры на GLES | Не проверена | сильный кандидат: окружение бело/серое, персонаж/HUD ок; `content_trace` «OK» только про файл, не про GL-upload |
| H7 | «Диагональная граница» светлого/тёмного — крупный спрайт/квад (glowMgr/lightTarg, water, mapback) или шов атласа/секции карты | Не проверена | на эмуляторе не воспроизведено; нужны скриншот+координаты с телефона |
| H8 | Ошибка состояния GL (blend/depth/scissor/viewport) или RT-конфликт (чтение цели как текстуры) | Не проверена | в коде игры viewport не меняется; `RefractDraw`/`BloomComponent` — ручные RT-проходы; проверять при изоляции |
| H9 | Масштаб/разрешение (screenSize vs Viewport; bloom половина экрана рисуется в полный viewport) | Не проверена | в коде это штатно; нужен тест на телефоне с другим разрешением |
| H10 | Смена пакета/перенос данных повлияли на графику | Опровергнута (эмулятор) | данные перенесены (`files/input`), игра запускается, текстуры читаются; на телефоне — пользователь импортировал данные в новый пакет |

---

## 5. План изолированных тестов (минимальные изменения)

Все тесты — временные, только для debug-сборки; переключатели ставим рефлексией из SasDiag
(как `ContextControls`), без правки логики игры; отключение эффектов навсегда запрещено ТЗ.

1. **Тест A (ворота №1, 0 правок):** выставить `DebugMgr.simpleDraw = true` через рефлексию
   (в `ContextControls.Sample` / после `GameBridge.Ready`). `DrawGame` пойдёт в `SimpleDrawGame`:
   карта рисуется `map.Draw(5,6,glowMgr,null,...)` без `bloomtintgrain/refract/main/bloom`.
   - Если окружение стало цветным/детальным → карта и её текстуры живы, виновата пост-цепочка
     (`refract → main → bloom`) → идём к тестам C/D.
   - Если осталось белым/серым → виноваты текстуры карты (H6) или `bloomtintgrain` (H2) → тест B.
2. **Тест B:** переключить `GameDraw.detailRenderMode = false` (рефлексия).
   - эффект по-прежнему участвует (код всегда берёт `detailBloomTintEffect`), но меняется ветка
     параметров/времени — наблюдать, меняется ли «туман».
   - Далее — временно подменить `GameDraw.detailBloomTintEffect` на заранее собранный
     passthrough-эффект (один `.fixed`→`.xnb`, без правок C#): менять поле и проверять, что
     значение реально прочитано после записи (а не «до первого кадра»).
3. **Тест C:** поочерёдно подменять `GameDraw.pmaEffect`, затем `GameDraw.mainEffect` на тот же
   passthrough (порядок: `pma` → `main`, т.к. `main` тянет parchment/CloudsTexture/параметры tint).
   Проверять, какое звено возвращает «туман».
4. **Тест D:** при подтверждённой пост-цепочке — изолировать `BloomComponent.Draw`: временно
   подменить `BloomComponent.bloomCombineEffect`/`bloomIntensity` через рефлексию или
   `BloomComponent.showBuffer` (enum IntermediateBuffer: PreBloom/…/FinalResult — переключатель
   уже есть в классе), чтобы увидеть промежуточные RT.
5. **Тест E (если H6 жива):** загрузить текстуры карты в главном потоке до первого
   `MapDraw.Draw`: вызвать `Textures.StreamingContent.Load<Texture2D>("gfx/" + name)` для
   `Textures.tex[i].name` с `isLoaded==false` (рефлексия), либо форсировать синхронную ветку
   `XTexture`; сравнить с потоковой загрузкой.
6. **Тест F (состояния):** при необходимости — логировать в `report.txt` (без спама: один раз
   на смену локации) `GL.GetError`-аналог, размеры RT, viewport/scissor, наличие GL-ошибок из
   `logcat` на телефоне.
7. **Диагональ (P1):** не исследуется до получения данных с устройства: скриншот в исходном
   разрешении, координаты игрока/камеры (в отчёте `[ctx] diag` loc=X,Y), локация, угол диагонали,
   «привязана к миру или экрану» (повернуть камеру на том же месте), повторный вход.
   После этого — тест «слой за слоем»: `DebugMgr.disableMapDraw`, `MapMgr.DrawBack` с
   `effect=null`, отключение `glowMgr`/`Water`/`MapBlood` по одному.

Перед любыми правками: ветка `graphics-debug` от `main@393e0b9`.

---

## 6. Что нужно от пользователя / устройства

1. Уточнить: «туман» и диагональ — на телефоне TECNO LG8n или на эмуляторе тоже?
2. `report.txt` с телефона: `/data/data/com.Imasoda.SasMobile/files/report.txt` (через «Отчёт → Сохранить…» в лаунчере).
3. Скриншот диагонали в полном разрешении + координаты/локация в этот момент + поведение при
   повороте камеры; желательно второй скриншот после выхода и повторного входа.
4. По возможности подключить телефон к adb для `logcat` (GL/EGL-ошибки) и тестов A–E на живом GPU.

---

## 7. Приоритеты (по ТЗ)

- P0 — сохранить рабочее состояние: `main@393e0b9`, правки не начаты; ветка `graphics-debug` перед тестами.
- P1 — диагональ: только после данных с устройства.
- P2 — окружение: тесты A → B → C (эффекты) → E (поток/текстуры).
- P3 — эффекты (bloom/main) — тест D.
- P4 — регрессия: запуск, Shivering Shore, NPC/диалог, HUD, контролы, переходы; проверка на телефоне и эмуляторе.
