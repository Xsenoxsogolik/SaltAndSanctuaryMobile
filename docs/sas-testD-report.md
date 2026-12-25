# Salt and Sanctuary Mobile — Test D (issue #4)

**Дата:** 24.12.2026  
**Ветка:** `graphics-debug`  
**База:** коммит после Test C (`32d1f7c`) + диагностическая обвязка Test D  
**Стенд:** эмулятор `emulator-5554` (x86_64, ARM-трансляция), Android 15, 640×360  
**Точка:** Shivering Shore, сохранение «New Player, Level 3», `loc={X:900 Y:14848}`, `scroll={X:1099.9988 Y:14748.01}`, `zoom=-10.999971`

Ограничение Test D соблюдено: шейдеры не исправлялись, Effect не подменялись заглушками, `DrawGame`/`SimpleDrawGame` не переписывались, текстуры и ресурсы не менялись. Вся обвязка — только чтение состояния, `GetData` на GL-потоке после кадра и логирование.

---

## 1. Используемый графический фреймворк и версия

- **MonoGame.Framework.Android 3.8.6.1**, `GraphicsProfile = HiDef`.
  - Runtime: `MonoGame.Framework, Version=3.8.6.1, Culture=neutral, PublicKeyToken=null`.
  - `AssemblyInformationalVersion = 3.8.6.1+76ed1c24f7dbe91421023c553978fa723548b22a`, file version `3.8.6.1`.
  - Пакет проекта: `<PackageReference Include="MonoGame.Framework.Android" Version="3.8.6.1" />`.
- Хост: .NET 10 Android (`net10.0-android`, `UseMonoRuntime=true`), ARM64 `arm64-v8a`; оригинальный `salt.exe` (IL) загружается через `AssemblyLoadContext`, `Game1` создаётся динамическим подклассом `SasDiag.DiagGame1` (override `Draw`: `base.Draw` → `TestD.AfterDraw` в GL-потоке).
- Игра использует `Microsoft.Xna.Framework.Graphics.Effect` / `SpriteBatch` / `RenderTarget2D` из этого MonoGame, не FNA и не SharpDX (SharpDX-сборки лежат в папке игры, но в рантайме не загружаются).

## 2. Графический бэкенд Android

- Бэкенд MonoGame Android — **OpenGL ES через EGL** (`MonoGameAndroidGameView`, `libGLESv2/3`, `libEGL`).
- Лог запуска эмулятора:
  ```
  Creating GLES 3.2 Context → EGL_BAD_CONFIG: no ES 3.2 support
  Creating GLES 3.1 Context → EGL_BAD_CONFIG: no ES 3.1 support
  Creating GLES 3.0 Context → Created GLES 3.0 Context
  ```
- Эмулятор: `ro.opengles.version=196608` (0x30000 = ES 3.0); SurfaceFlinger:
  `GLES: Google (Google Inc.), Android Emulator OpenGL ES Translator (Google SwiftShader), OpenGL ES 3.0 (OpenGL ES 3.0 SwiftShader 4.0.0.1)`.
- На реальном устройстве (TECNO/Mali) версия GLES не проверялась в этом тесте; выводы относятся к эмулятору SwiftShader.

## 3. Полный список Effect и Shader

### Как загружаются

- Все `Content.Load<Effect>("fx/...")` — из файлов `files/input/Content/fx/**/*.xnb` (контейнер XNB с MGFX внутри).
- **Важно:** перед запуском `Probe.ApplyFxFix` копирует в `Content/fx/*.xnb` пересобранные OpenGL-эффекты из APK `assets/fx/*.fixed` (наши скомпилированные MGFX-версии, полученные из восстановленных HLSL/DXBC). Это не оригинальные PC DirectX-эффекты. В Test D они не изменялись и не подменялись.
- Шейдеры компилируются заранее (не в рантайме): в APK лежат готовые `.fixed` (MGFX), `fx_src`/`fx_gen` — исходники и сгенерированные `.fx`; при запуске ошибок компиляции не возникает, runtime загружает готовые Effect-объекты.

### Effect, реально загруженные игрой (дампами с устройства)

| Ресурс | Владелец.поле | Фактический тип | Technique / passes | Параметры |
|---|---|---|---|---|
| fx/main | GameDraw.mainEffect | `Microsoft.Xna.Framework.Graphics.Effect` | Main / 1 | 15: tR,tG,tB,bR,bG,bB,brite,burnR,burnG,burnB,gamma,k,kcube,SampleTexture,CloudsTexture |
| fx/bloomtintgrain | GameDraw.detailBloomTintEffect | Effect | BloomTintGrain / 1 | 16: r,g,b,a,tint,sat,screenSizeX,screenSizeY,detailAlpha,detailX1,detailX2,detailY1,detailY2,MatrixTransform,SampleTexture,DetailTexture |
| fx/pma | GameDraw.pmaEffect | Effect | PMA / 1 | 2: a,SampleTexture |
| fx/parchment | LayerTintCatalog.parchmentEffect | Effect | ParchmentTechnique / 1 | 7: pX,pY,pA,r,g,b,SampleTexture |
| fx/gameparch | LayerTintCatalog.gameParchEffect | Effect | Parchment / 1 | 5: baseFac,parchFac,h,frame,SampleTexture |
| fx/statue | SaltStatueMgr.saltStatueEffect | Effect | TechStatue / 1 | 12: x,y,afac,mx,my,mfac,gx,gy,gfac,min,SamplerTexture,ImgTexture |
| fx/invert | LogoDraw.invertEffect | Effect | Invert / 1 | 3: val,alpha,SampleTexture |
| fx/chardraw | CharSequenceMgr.charDrawEffect | Effect | CharDraw / 1 | 2: a,SampleTexture |
| fx/gorify | CharEffects.goreEffect | Effect | TechGorify / 1 | 3: val,SamplerTexture,ImgTexture |
| fx/metalgorify | CharEffects.metalGoreEffect | Effect | TechMetalGorify / 1 | 3: val,SampleTexture,ImgTexture |
| fx/hittint | CharEffects.hitTintEffect | Effect | HitTint / 1 | 5: r,g,b,p,SampleTexture |
| fx/weapongore | CharEffects.weaponGoreEffect | Effect | WeaponGore / 1 | 11: val,origin,gradstart,gradend,texSize,elemColor,elemHaze,elemFac,elemEnable,SampleTexture,ImgTexture |
| fx/glowingdeath | CharEffects.glowingDeathEffect | Effect | GlowingDeathTechnique / 1 | 6: varIdx,texTL,texBR,frame,SampleTexture,GlowTexture |
| fx/blast | CharEffects.blastEffect | Effect | BlastTechnique / 1 | 5: center,alpha,outFac,SampleTexture,BaseTexture |
| fx/tint | CharEffects.tintEffect | Effect | Tint / 1 | 4: r,g,b,SampleTexture |
| fx/saltchar | CharEffects.saltCharEffect | Effect | SaltChar / 1 | 5: r,g,b,v,SampleTexture |
| fx/mapblood | MapBlood.mapBloodEffect | Effect | MapBlood / 1 | 5: a,bloodAlpha,bloodSat,SamplerTexture,BloodTexture |
| fx/refract | RefractDraw.refractEffect | Effect | Refract / 1 | 3: offset,SampleTexture,RefractTexture |
| fx/water | Water.waterEffect | Effect | PostWater / 1 | 5: horizon,delta,theta,SampleTexture,WaterImg |
| fx/bloom/BloomExtract | BloomComponent.bloomExtractEffect | Effect | BloomExtract / 1 | 2: BloomThreshold,SampleTexture |
| fx/bloom/BloomCombine | BloomComponent.bloomCombineEffect | Effect | BloomCombine / 1 | 15: BloomIntensity,BaseIntensity,BloomSaturation,BaseSaturation,BloomVignette,floorVal,lightFac,lightThresh,lightRed,lightBlue,lightDesat,darkBlur,BloomTexture,BaseTexture,LightTexture |
| fx/bloom/GaussianBlur | BloomComponent.gaussianBlurEffect | Effect | GaussianBlur / 1 | 3: SampleOffsets,SampleWeights,SampleTexture |

- `fx/lightmap` (`GlowMgr.lightEffect`) — в кадре `glowMgr.alpha=0`, поле не найдено среди статических (владелец, вероятно, экземпляр/другое поле); в этом кадре эффект не применялся.
- В `assets/fx` также лежат скомпилированные, но не вызываемые через `Content.Load<Effect>` в декомпиляции: `bloom`, `bloom/RedBloomCombine`, `bloomtint`, `bloomtintblood`, `coopcircle`, `oldmain`, `oldmain2`, `pmagrain`, `worldmapcompositor`, `worldmaptile`.
- Отдельных шейдерных файлов вне Effect нет; все шейдеры — пары VS/PS внутри MGFX. У `main`, `mapblood`, `refract`, `water`, `bloom/*`, `pma` и др. в сгенерированном `.fx` только `PixelShader` (MonoGame SpriteBatch использует свой vertex shader). У `bloomtintgrain` (а также `bloomtintblood`, `pmagrain`) в сгенерированном `.fx` есть собственный `MainVS` с `MatrixTransform`.

## 4. Результаты загрузки Effect

- На момент capture (оба режима) все 22 перечисленных статических Effect-поля **не null**, `object=Microsoft.Xna.Framework.Graphics.Effect`, `techniques=1`, `passes=1`.
- Исключений загрузки/создания Effect в `report.txt`, `testD.log` и logcat нет.
- В `ThreadedContentLoad` загрузка Effect (`Content.Load<Effect>("fx/main")`, `fx/bloomtintgrain`, `fx/pma`, `fx/refract`, `fx/bloom/*`, `fx/water` и т.д.) идёт без try/catch в фоновом потоке; если бы загрузка не удалась, поток упал бы — но игра дошла до меню и мира, Effect созданы.
- `MapDraw.Draw` имеет try/catch и пишет ошибки в `GameConsole.WriteLine` (stdout). В logcat процесса за запуск строк `*** Map draw error! ***` / `Layer:` / `seg:` не найдено.
- Fallback-заглушек для Effect в игре нет; в Test D мы их также не добавляли.

## 5. Фактический call graph DrawGame

Порядок восстановлен по декомпиляции `salt.exe` (строки `salt_all.cs`) и подтверждён состоянием флагов/буферов в runtime (`simpleDraw=False`, `detailRenderMode=True`, `curLayer=0`, `prevLayer=0`, `indoors=0`, `glowMgr.alpha=0`). Method-level перехват не встраивался, чтобы не менять поведение.

```
GameDraw.Draw(gameTime, GraphicsDevice)
└─ DrawGame(p, goalTarg=null, coopMode=false, GraphicsDevice)
   ├─ MapBlood.ResetGrids()
   ├─ effect = detailBloomTintEffect; tempPMAEffect = pmaEffect
   ├─ if detailRenderMode: effect = detailBloomTintEffect; tempPMAEffect = detailBloomTintEffect
   ├─ PrepareCompositeTargs(p, tempPMAEffect)
   │  ├─ MapBlood.Prepare(p, detailBloomTintEffect)
   │  │  ├─ [i=0] RT=MapBloodLayer[0].mapBloodTarg (640x360); Clear(0,0,0,0)
   │  │  │        BeginAlpha → MapMgr.DrawBloodBack(5, 1-indoors, detailBloomTintEffect, p)
   │  │  │        → Map.Draw(5, 6, glowMgr, detailBloomTintEffect, alpha, p)
   │  │  │        → MapDraw.Draw → ResetLayerTintEffect(layer=5): End(); SetBloomTint(); a=alpha; BeginPMAlpha(detailBloomTintEffect) → Draw(seg)
   │  │  │        End()
   │  │  │        RT=MapBloodLayer[0].bloodTarg; Clear(0,0,0,1); BeginAdditive; bloodDrops; End()
   │  │  └─ [i=1] то же для слоя 4 → MapBloodLayer[1].mapBloodTarg / bloodTarg
   │  └─ SaltStatueMgr.ProcessSaltStatues (если needsSaltStatue)
   ├─ CharSequenceMgr.Prepare(GraphicsDevice)
   ├─ RT=backTarg; Clear(Color.Black); BeginAlpha()
   ├─ MapMgr.DrawBack(effect, 1-indoors, p)
   │  ├─ SpriteBatch.Draw(mapBack[map.background=0], full 640x360, tint layerTintData[0].bg*)  // default SpriteBatch/VS
   │  └─ Map.Draw(0, 4, glowMgr, detailBloomTintEffect, alpha, p)  // слои 0..3
   │     └─ MapDraw.Draw → ResetLayerTintEffect → BeginPMAlpha(detailBloomTintEffect) → Draw(seg); glowMgr.Add(...)
   ├─ End()
   ├─ MapBlood.Draw(curLayer, prevLayer, layerProg, 1)  // композит слоя 4
   │  └─ RT остаётся backTarg; BeginPMAlpha(mapBloodEffect); Draw(MapBloodLayer[1].mapBloodTarg, full) [BloodTexture=bloodTarg]; End()
   ├─ MapMgr.DrawBackAdditives(indoors, prevLayer, curLayer, layerProg)  // delayed additive сегменты слоя 4
   ├─ BeginAlpha; sanctuaryMgr.DrawMapBack(indoors); dotsMgr.DrawBack(); End()
   ├─ MapBlood.Draw(..., 0)  // композит слоя 5 (O_MID) в backTarg
   │  └─ BeginPMAlpha(mapBloodEffect); Draw(MapBloodLayer[0].mapBloodTarg, full) [BloodTexture=bloodTarg]; End()
   ├─ DrawForeEntities(p, effect, tempPMAEffect)
   │  ├─ MapMgr.DrawForeAdditives(indoors, curLayer, prevLayer, layerProg)  // delayed additive сегменты слоя 5
   │  ├─ BeginAlpha; entityMgr.Draw(map, 5, 1-indoors); sanctuaryMgr.Draw; ParticleManager.Draw(1); End()
   │  ├─ BeginSubtractive; ParticleManager.Draw(0); End()
   │  └─ BeginAdditive; ParticleManager.Draw(2); End()
   ├─ RefractDraw.Draw(auxTarg, backTarg)
   │  ├─ RT=refractTarg; Clear(0,0,0,1); BeginAdditive; ParticleManager.Draw(6); End()
   │  ├─ Textures[1]=refractTarg; refractEffect.RefractTexture=refractTarg
   │  └─ RT=auxTarg; BeginOpaque(refractEffect); Draw(backTarg, full); End(); Textures[1]=null
   ├─ SaltStatueMgr.Draw(); BeginAlpha; SmashMgr.Draw; BottleMessageMgr.Draw; sanctuaryChars; sanctuaryMgr.DrawFore; CharMgr.Draw(); ParticleManager.Draw(4); End()
   ├─ BeginSubtractive ParticleManager.Draw(3) End; BeginAdditive ParticleManager.Draw(5) End
   ├─ MapMgr.DrawPortals(p)
   ├─ Water.Update(map.layer[5], 5, map, p)
   ├─ Water.Prepare(auxTarg)  // рендер в waterTarg 320x180
   ├─ RT=mainTarg; Clear(0,0,0,1); BeginOpaque; Draw(auxTarg, full); End(); Water.Draw()
   ├─ BeginPMAlpha()
   │  ├─ MapMgr.DrawFore(detailBloomTintEffect, 1-indoors, p) → Map.Draw(6, 11, glowMgr, detailBloomTintEffect, ...) // слои 6..10
   │  └─ [если indoors>0] MapMgr.DrawIndoorFore(...) → Map.Draw(16, 19, ...)
   ├─ End()
   ├─ BeginAlpha; dotsMgr.DrawFore(); map.mapEditDraw.DrawCol(); [showCol] DrawLayers(); End()
   ├─ glowMgr.alpha = layerTintData[prev].lightMap + ... = 0 → MapMgr.glowMgr.Prepare(...) НЕ вызывается
   ├─ RT=sceneTarg; Clear(0,0,0,1)
   ├─ LayerTintCatalog.PrepareMainEffect(mainEffect, curLayer=0, prevLayer=0, layerProg=0, p)
   │  mainEffect.SampleTexture=mainTarg; BeginAlpha(mainEffect); Draw(mainTarg, full); End()
   ├─ [glowMgr.alpha>0?] нет
   ├─ LayerTintCatalog.Finalize(...) → DrawParchment(...)  (mainEffect != null)
   ├─ [BossToast.needsTarg?] нет
   ├─ [CharEffects.dyingBossMode?] нет
   ├─ BloomComponent.Draw(goalTarg=null, sceneTarg, lightTarg)
   │  ├─ bloomExtract: DrawFullscreenQuad(sceneTarg → renderTarget1 320x180, BloomExtract, threshold=0.2)
   │  ├─ GaussianBlur horiz: renderTarget1 → renderTarget2
   │  ├─ GaussianBlur vert:  renderTarget2 → renderTarget1
   │  └─ RT=goalTarg(null/backbuffer); BlendState.Opaque + bloomCombineEffect:
   │      Draw(renderTarget1, full) [BloomTexture=r1, BaseTexture=sceneTarg, LightTexture=lightTarg]
   └─ DrawFinalOverlay(p): BeginAlpha; HUD.Draw(p); [layerWorkMode] DrawWorkingLayerTint; DrawDebug; End; [BossToast] Draw
```

Фактические параметры на кадре full:
- `GameDraw.detailRenderMode=True`;
- `mainEffect`: `tR=tG=tB=1, bR=bG=bB=1, brite=0.75, burnR/G/B=0, gamma=0.1, k=0, kcube=0.03, SampleTexture=mainTarg, CloudsTexture=parchmentTex`;
- Bloom: `bloomIntensity=1.2, bloomBase=1.0, bloomThreshhold=0.2, bloomSat=0.1, baseSat=0.4, bloomVignette=0.5, floorValue=0, lightFac=0, lightThresh=0.5, lightRed=0.5, lightBlue=3, lightDesat=1, darkBlur=0.5`; в bloomCombineEffect те же значения, `BloomTexture=r1`, `BaseTexture=sceneTarg`, `LightTexture=lightTarg` (пустой, alpha=0);
- `mapBloodEffect`: `a=1, bloodAlpha=1, bloodSat=0.5`, `SamplerTexture=MapBloodLayer[x].mapBloodTarg`, `BloodTexture=MapBloodLayer[x].bloodTarg`;
- `refractEffect.offset=(0,0)`.

## 6. Фактический call graph SimpleDrawGame

```
GameDraw.Draw → DrawGame → if (DebugMgr.simpleDraw) SimpleDrawGame(p, goalTarg=null, coopMode, GraphicsDevice) и return
SimpleDrawGame
├─ RT=auxTarg; Clear(Color.Black)                // 640x360
├─ BeginPMAlpha(); [coop branch]; End()
├─ BeginAlpha()
│  ├─ MapMgr.sanctuaryMgr.DrawMapBack(indoors)
│  ├─ MapMgr.map.Draw(5, 6, glowMgr, effect=NULL, alpha=1-indoors, p)  // слой O_MID — ключевое отличие от DrawGame
│  └─ [indoors>0] Map.Draw(15, 16, glowMgr, NULL, ...)
├─ End()
├─ BeginAlpha; dotsMgr.DrawBack(); ParticleManager.indoors=...; entityMgr.Draw(map,5,...); ParticleManager.Draw(1); SmashMgr.Draw(); sanctuaryMgr.Draw(); End()
├─ BeginSubtractive ParticleManager.Draw(0) End
├─ BeginAdditive ParticleManager.Draw(2) End
├─ BeginAlpha; CharMgr.DrawSanctuaryChars(); sanctuaryMgr.DrawFore(); CharMgr.Draw(); ParticleManager.Draw(4); End()
├─ BeginSubtractive ParticleManager.Draw(3) End; BeginAdditive ParticleManager.Draw(5) End
├─ MapMgr.DrawPortals(p)
├─ Water.Update(map.layer[5], 5, map, p)
├─ Water.Prepare(auxTarg)
├─ RT=goalTarg(null/backbuffer); Clear(0,0,0,1)   // 640x360
├─ BeginOpaque; Draw(auxTarg, full); End()
├─ Water.Draw()
├─ BeginPMAlpha()
│  ├─ MapMgr.DrawFore(effect=NULL, 1-indoors, p) → Map.Draw(6, 11, glowMgr, NULL, ...)
│  └─ [indoors>0] MapMgr.DrawIndoorFore(NULL, ...)
├─ End()
├─ BeginAlpha; dotsMgr.DrawFore(); HUD.Draw(p); DrawDebug(); End()
```

Отличия в порядке:
- SimpleDrawGame **не вызывает** `PrepareCompositeTargs`, `MapBlood.Prepare/Draw`, `MapMgr.DrawBack`, `MapBlood`, `RefractDraw`, `mainEffect`, `BloomComponent`, `LayerTintCatalog`.
- SimpleDrawGame рисует `Map.Draw(5, 6, ..., effect=null)` в `auxTarg`; DrawGame рисует слой 5 в `MapBlood.Prepare → MapBloodLayer[0].mapBloodTarg` с `effect=detailBloomTintEffect`, а затем композитит в `backTarg` через `mapBloodEffect`.
- SimpleDrawGame копирует `auxTarg` в `goalTarg` Opaque-проходом; DrawGame проходит цепочку `backTarg → RefractDraw(auxTarg) → mainTarg (aux + water + DrawFore) → sceneTarg (mainEffect) → BloomComponent → backbuffer`.
- В SimpleDrawGame фон чёрный, потому что `Clear(Color.Black)` и нет `mapBack[0]`/Bloom/mainEffect — это не эталон правильного изображения.

## 7. Таблица RenderTarget

Все RT созданы с `SurfaceFormat.Color` (`Format=Color`), `RenderTargetUsage=DiscardContents` (v3 дамп).

| RT | Размер | Кто пишет / чем очищается | Кто читает | Метрики simple (кадр 2045) | Метрики full (кадр 2260) |
|---|---|---|---|---|---|
| GameDraw.lightTarg | 640×360 | Clear/графика glowMgr только если glowMgr.alpha>0; в кадре alpha=0 → не пишется | bloomCombine LightTexture | пусто: lum 0, alpha 0 | пусто: lum 0, alpha 0 |
| GameDraw.backTarg | 640×360 | Clear(Black opaque) → MapMgr.DrawBack (mapBack[0]+map.Draw(0,4)); затем MapBlood.Draw(...,1) и MapBlood.Draw(...,0) | RefractDraw (текстура backTarg) | stale (не пишется Simple) | lum 195.03, min 123.06, max 255; white≥240 2.448%; alpha 255 везде |
| RefractDraw.refractTarg | 640×360 | SetRenderTarget; Clear(0,0,0,1); Additive ParticleManager.Draw(6) | refractEffect.RefractTexture | stale/0 | lum 0, alpha 255 (чёрный opaque; частиц нет) |
| GameDraw.auxTarg | 640×360 | Simple: Clear(Black) + весь Simple-проход. Full: RefractDraw(backTarg→auxTarg, Opaque, fx/refract) + персонажи/частицы | Simple: копируется в goalTarg; Full: копируется в mainTarg Opaque | **lum 39.42, min 0, max 246.93; 71.87% black; alpha mean 250.34 (min 133)** — видна геометрия слоя 5 и персонаж | lum 194.46, min 0, max 255; white 2.44%; alpha mean 254.92 (min 138) |
| GameDraw.mainTarg | 640×360 | Clear(0,0,0,1) → Opaque Draw(auxTarg) → Water.Draw → PMAlpha MapMgr.DrawFore(6..10) + DrawIndoorFore → dots | mainEffect.SampleTexture → sceneTarg | stale (меню/пред. full) | lum 169.82, min 1.43, max 255; white 3.37%; alpha mean 250.81 (min 137) |
| GameDraw.sceneTarg | 640×360 | Clear(0,0,0,1) → PrepareMainEffect + mainEffect fullscreen quad mainTarg→sceneTarg; Finalize (parchment) | BloomExtract.SampleTexture | stale (меню) | lum 129.07, min 26.72, max 214; white≥240 0; black≤10 0; alpha mean 254.92 |
| BloomComponent.renderTarget1 | 320×180 | BloomExtract(sceneTarg, порог 0.2); затем GaussianBlur vert из r2 | GaussianBlur horiz (1-й проход), BloomCombine.BloomTexture | stale | lum 97.36, min 1, max 192; alpha mean 254.9 |
| BloomComponent.renderTarget2 | 320×180 | GaussianBlur horiz из r1 | GaussianBlur vert | stale | lum 97.49, min 0, max 200; alpha mean 254.91 |
| Water.waterTarg | 320×180 | Water.Prepare(auxTarg) (отражение/вода) | Water.Draw() | stale | lum 76.13, min 0, max 255; black 40.85%; alpha mean 242.25 (мин 7; доли a 1-84/85-169/170-254 по ~3.33%, a255 90%) |
| BossToast.toastTarg | 640×360 | не пишется в этой сцене | BossToast.Draw | lum 0, alpha 0 | lum 0, alpha 0 |
| MapBloodLayer[0].mapBloodTarg | 640×360 | Clear(0,0,0,0); BeginAlpha; MapMgr.DrawBloodBack(5,...,detailBloomTintEffect) → Map.Draw(5,6,...,detailBloomTintEffect) | MapBlood.Draw(...,0), sampler SamplerTexture | не пишется Simple (stale/0) | **lum 0, min 0, max 0; все 230400 пикселей: RGB 0, alpha 0 (a0=1.0)** → слой 5 в буфер не попал |
| MapBloodLayer[0].bloodTarg | 640×360 | Clear(0,0,0,1); BeginAdditive bloodDrops (капель нет) | mapBloodEffect.BloodTexture | stale/0 | lum 0, alpha 255 (чёрный opaque) |
| MapBloodLayer[1].mapBloodTarg | 640×360 | Clear(0,0,0,0); DrawBloodBack(4,...,detailBloomTintEffect) | MapBlood.Draw(...,1) | stale/0 | lum 0.01, max 130; 99.995% чёрных, alpha mean 0.01 (a0 99.995%, a255 0.005%) — практически пуст |
| MapBloodLayer[1].bloodTarg | 640×360 | Clear(0,0,0,1); additive bloodDrops | mapBloodEffect.BloodTexture | stale/0 | lum 0, alpha 255 |

Дополнительно (Texture2D, не RT):
- `MapMgr.mapBack[0]` = 1920×1080, `Color`, **lum.mean=241.28, min=175, max=249, white≥240=83.35%, black≤10=0%, alpha 255 у всех 2 073 600 пикселей**;
- `MapMgr.mapBack[1]` = 1920×1080, lum.mean=143.31, min=59.93, max=228.94, alpha 255;
- `MapMgr.mapBack[2]` = 1920×1080, lum.mean=12.52, min=0, max=247, alpha 255 (99.99%).
- На кадре `map.background=0` (`curLayer=0`).

## 8. Результаты анализа альфа-канала и BlendState

`SpriteTools`:
| Метод | BlendState | Фактическое смешивание |
|---|---|---|
| BeginOpaque | `BlendState.Opaque` | One / Zero |
| BeginAlpha | `BlendState.NonPremultiplied` | SourceAlpha / InverseSourceAlpha |
| BeginPMAlpha | `BlendState.AlphaBlend` | One / InverseSourceAlpha (премультиплицированная альфа) |
| BeginAdditive | `BlendState.Additive` | SourceAlpha / One |
| BeginSubtractive | кастомный | SourceAlpha, One, ReverseSubtract |
| BeginAlphaAdd | кастомный | SourceAlpha / InverseSourceAlpha, Add |

Clear:
- `backTarg`, `mainTarg`, `sceneTarg`, `refractTarg`, `SimpleDrawGame.auxTarg`: `Clear(Color.Black)` / `Clear(0,0,0,1)` — непрозрачный чёрный.
- `MapBloodLayer[i].mapBloodTarg`: `Clear(0,0,0,0)` — прозрачный чёрный.
- `MapBloodLayer[i].bloodTarg`: `Clear(0,0,0,1)` — непрозрачный чёрный.
- `lightTarg`: в этом кадре не очищается/не пишется, alpha 0.
- `renderTarget1/2`: не очищаются, полностью перезаписываются fullscreen-квадом с BlendState.Opaque.

Фактические альфы:
- `mapBack[0..2]`: все пиксели alpha=255 (непрозрачные). `mapBack[0]` рисуется через `BeginAlpha` (NonPremultiplied) с alpha=1 — расхождения premultiplied/обычной альфы здесь нет.
- `detailBloomTintgrain` (PS): `o0.w = a * vColor.a * tex.a`, `o0.xyz = color * o0.w`, то есть выход премультиплицированный; вызывается через `BeginPMAlpha` (AlphaBlend One/InvSrcAlpha) — формально согласовано.
- `mainEffect`: `o0.w=1` (opaque) — рисуется через `BeginAlpha(mainEffect)` NonPremultiplied, alpha=1 — корректно.
- `fx/refract` / `fx/water` / bloom — fullscreen-квады с Opaque/своим blend; в кадре full `auxTarg` после RefractDraw имеет alpha mean 254.92 (min 138), `mainTarg` 250.81 (min 137), `sceneTarg` 254.92 (min 253). Потери альфы при копировании между `backTarg → auxTarg → mainTarg → sceneTarg` не видно.
- `MapBloodLayer[0].mapBloodTarg`: **alpha=0 у 100% пикселей** (и RGB=0) — это не «потеря альфы при копировании», а отсутствие какого-либо вывода в этот RT.
- Признаков инверсии premultiplied/NonPremultiplied на подтверждённых рабочих проходах не выявлено; гипотеза alpha-mismatch для `bloomtintgrain` не подтверждена (нужен отдельный тест вывода Effect).
- Форматы RT: `Color` (RGBA8) у всех; `SurfaceFormat` и `RenderTargetUsage=DiscardContents` одинаковы у всех RT. Несовместимых RenderTargetFormat/DepthStencil не обнаружено.

## 9. Ошибки OpenGL и Logcat

Логи: `docs/logs/testD/logcat_probe_v3.txt`, `logcat_probe_v3_filtered.txt`, `testD_metrics.txt`, `testD.log`, `surfaceflinger_gles.txt`.

- `EGL_BAD_CONFIG` при попытках GLES 3.2 и 3.1 на эмуляторе — ожидаемый фолбэк MonoGame на GLES 3.0; контекст успешно создан (`Created GLES 3.0 Context`).
- Ошибок компиляции/линковки шейдеров, `GL_INVALID_ENUM/OPERATION`, `MonoGameGLException`, `Map draw error` в logcat процесса не найдено.
- В logcat есть только несвязанные предупреждения: отсутствуют `System.ServiceModel`, `System.Windows.Forms`, `Steamworks.NET`, `CSteamworks`, `libdbus`, OpenAL thread priority, dex/EGL служебное.
- `GameConsole.WriteLine` пишет в stdout; сохранён полный logcat процесса (`--pid`), строк Map draw error нет.

## 10. Сравнительные скриншоты

- **A. SimpleDrawGame**: `testD_screen_simple.png` — средняя яркость 26.01; чёрный фон, видна геометрия слоя 5 (клин terrain), персонаж, HUD; вода/glow отсутствуют как и задумано в этом режиме.
- **B. Полный DrawGame без изменения эффектов**: `testD_screen_full.png` — mean 151.56; бело-серый фон-туман, силуэты шпилей, персонаж и волна воды, terrain слоя 5 отсутствует; HUD сверху.
- **C. Полный DrawGame с оригинальными эффектами (тот же путь) + диагностический захват промежуточных буферов**: `testD_screen_full_C.png` — mean 152.37; визуально идентичен B (разница — анимация/шум кадра). Отдельного «режима без эффектов» не делали: по ТЗ B и C идентичны по поведению, а C — это B + чтение RT в AfterDraw, не меняющее поведение игры; чтение RT выполнялось после `base.Draw` с восстановлением `SetRenderTarget(null)`.
- Сводный монтаж: `testD_montage_rt.png` (simple screen/full screen, simple auxTarg, full backTarg, MapBloodLayer[0].mapBloodTarg/bloodTarg, full aux/main/scene, Bloom r1/r2, Water, lightTarg, mapBack0). PNG-файлы RT лежат в `docs/screenshots/testD/`.

## 11. Первый этап, на котором появляется туман

**Первый этап — `MapMgr.DrawBack` → первый `SpriteBatch.Draw(mapBack[0], full, tint)` в `backTarg`** (сразу после `GraphicsDevice.SetRenderTarget(backTarg); Clear(Color.Black); BeginAlpha()`), до `RefractDraw`, `mainEffect` и `BloomComponent`.

Доказательства:
- `backTarg` после кадра full: средняя яркость **195.03** (min 123.06, max 255), белых ≥240 — 2.448%, альфа 255 везде. Это уже светлый серо-белый фон.
- Исходная текстура `MapMgr.mapBack[0]` (1920×1080, `gfx/mapback0.xnb`) сама по себе почти белая: **lum.mean=241.28, min=175, max=249, 83.35% пикселей ≥240**, alpha=255. При тонировании `layerTintData[0].bg*` ≈ 0.809 получается ~195 — совпадает с `backTarg` (сравнение: fit k=0.8086, mean abs diff 4.03; отличия 4.9% пикселей >8 — в основном края/силуэты и, возможно, вклад слоёв 0–3).
- До этого RT `backTarg` был очищен в чёрный; никакие Effect/Refract/Bloom в формировании этой базовой светлой картинки не участвуют.
- Далее туман распространяется по цепочке: `backTarg 195.03 → auxTarg 194.46 (RefractDraw Opaque copy) → mainTarg 169.82 (копия aux + Water + DrawFore) → sceneTarg 129.07 (mainEffect) → Bloom renderTarget1/2 97.36/97.49 → финальный экран 151.56`.
- Bloom не создаёт светлый фон (он уже в `mapBack[0]`/`backTarg`), но усиливает «пелену»: при `BloomThreshold=0.2` (≈51/255) большая часть sceneTarg выше порога, `renderTarget1/2` имеют яркость ~97 и размывают сцену; `BloomCombine` с `BloomIntensity=1.2, BaseIntensity=1.0, BloomVignette=0.5, bloomSat=0.1, baseSat=0.4` поднимает яркость финального кадра до 151.56 (относительно 129.07 у sceneTarg).

**Почему туман закрывает весь экран, а не только фон:** в полноценном `DrawGame` слой 5 (O_MID, содержащий terrain) не попадает в `MapBloodLayer[0].mapBloodTarg` — буфер после кадра пуст (lum=0, alpha=0 у всех 230400 пикселей), хотя `MapBlood.Prepare` вызывает `Map.Draw(5, 6, glowMgr, detailBloomTintEffect, alpha, p)`. В `SimpleDrawGame` тот же слой 5 рисуется с `effect=null` и виден (auxTarg mean 39.42, 71.87% чёрных, terrain-клин и персонаж). В full-кадре на экране остаются только `mapBack[0]` (белый фон), персонаж/сущности, вода и HUD; terrain слоя 5 и передний план отсутствуют.

## 12. Подтверждённые причины

1. **Источник бело-серого фона — сама фоновая текстура `mapBack[0]`**, а не ошибка Bloom/Refract/RenderTarget на этапе `DrawBack`: 1920×1080, mean lum 241.28, 83.35% пикселей ≥240, alpha=255; в `backTarg` она тонируется до ~195.0. Первый RT с «туманом» — `backTarg`, сразу после `SpriteBatch.Draw(mapBack[0])` в `MapMgr.DrawBack`.
2. **В полноценном DrawGame отсутствует геометрия слоя 5 (O_MID)**: `MapBlood.Prepare → MapMgr.DrawBloodBack(5, ..., detailBloomTintEffect) → Map.Draw(5, 6, ..., detailBloomTintEffect)` оставляет `MapBloodLayer[0].mapBloodTarg` полностью нулевым (RGB=0, alpha=0 во всех пикселях). При `SimpleDrawGame` тот же слой 5 с `effect=null` рисуется в `auxTarg` и даёт видимый terrain (mean 39.42, 71.87% чёрных). Без слоя 5 фон `mapBack[0]` виден по всему экрану, что и воспринимается как бело-серый туман.
3. **Bloom усиливает засветку, но не является первопричиной**: `sceneTarg` 129.07 → bloom RT 97.36/97.49 → финальный экран 151.56; параметры Bloom в кадре: intensity 1.2, base 1.0, threshold 0.2, vignette 0.5, sat 0.1/0.4, lightFac 0, lightMap=0 (lightTarg пустой alpha=0).
4. **Ошибок GL/компиляции/линковки шейдеров в runtime не зафиксировано**: все 22 статических Effect загружены (не null, 1 technique / 1 pass), EGL успешно создаёт GLES 3.0 после фолбэка с 3.1/3.2; в logcat нет GL_INVALID/Map draw error.

## 13. Неподтверждённые гипотезы

- **Почему `detailBloomTintEffect` (`fx/bloomtintgrain`) не выводит геометрию слоя 5** — не локализовано внутри Effect. Наблюдение: у `main`, `mapblood`, `bloom/*`, `refract`, `water` и др. в сгенерированном `.fx` только `PixelShader` (работают через стандартный SpriteBatch/VS), а у `bloomtintgrain` есть собственный `MainVS` с `MatrixTransform` (как и у `bloomtintblood`, `pmagrain`). Возможные причины, требующие отдельной проверки:
  - неверное преобразование вершин в сгенерированном `MainVS` (`MatrixTransform`, транспонирование/порядок строк, cbuffer-офсеты);
  - несоответствие карты параметров/офсетов нашего MGFX (`assets/fx/bloomtintgrain.fixed`) исходному XNB;
  - настройка `detailRenderMode=true` / `MatrixTransform` в конкретном кадре.
  Прямого A/B доказательства (например, рендер тестового спрайта через один `detailBloomTintEffect`) в Test D не делалось.
- **`ThreadedLoader`**: по коду `XTexture.ThreadedLoader` действительно вызывает `Textures.StreamingContent.Load<Texture2D>("gfx/"+name)` и `Texture2D.FromStream(Game1.graphics.GraphicsDevice, ...)` в фоновом `Thread`, то есть обращается к GraphicsDevice из фонового потока. В кадре full: `Textures.tex count=629 nonNull=629 loaded=29 loading=1`. Это потенциальный риск гонки/неопределённого состояния GPU-ресурсов, но в текущем кадре не доказано, что именно он причина нулевого вывода `mapBloodTarg` (в Simple-режиме те же текстуры слоя 5 отрисовались).
- **`mapBack[0]` как «неправильный» фон**: измерено, что текстура сама почти белая; является ли это оригинальным артом Shivering Shore или неверно выбранным фоном/слоем (`curLayer=0`, `background=0`) — без эталонного PC-кадра не классифицируется как баг. В Test D зафиксирован факт: светлый фон приходит из неё.
- **alpha/premultiplied mismatch** между `mapBack[0]`/`BeginAlpha` и `detailBloomTintgrain`/`BeginPMAlpha`: формально код согласован (mapBack alpha=255; shader выдаёт premultiplied RGB+alpha, используется AlphaBlend), подтверждённого несоответствия нет.
- **Legacy DirectX 9 несовместимость оригинальных XNB**: runtime использует не оригинальные PC Effect, а наши OpenGL-пересобранные `assets/fx/*.fixed`; на этом стенде все они загрузились, поэтому утверждение «проблема в DX9» не подтверждено.

## 14. Предложения по следующим экспериментам

1. **Изолированный тест `detailBloomTintEffect` (bloomtintgrain)**: нарисовать один тестовый спрайт (или полноэкранный quad) отдельно с `detailBloomTintEffect` в диагностический RT и с `effect=null` в другой RT; сравнить пиксели/альфу. Если с Effect пусто — подтверждена проблема MGFX/VS; следующий шаг — сравнить скомпилированный `bloomtintgrain.fixed` с исходным XNB/эталоном и проверить `MatrixTransform` (транспонирование, cbuffer-офсеты `r,g,b,a,tint,sat,...`).
2. **Снять `MapBloodLayer[0].mapBloodTarg` сразу после `MapMgr.DrawBloodBack(5, ...)`** (а не в конце кадра) или добавить в TestD диагностический отдельный RT с вызовом `map.Draw(5,6, ..., detailBloomTintEffect)` — исключить влияние `DiscardContents`/последующих проходов.
3. **Проверить слои 0–3 и 6–10 отдельно**: сравнить `backTarg`/`mainTarg` с `mapBack[0]` и кадрами `Map.Draw` с `effect=null` и `effect=detailBloomTintEffect`; выяснить, пропадают ли все слои, рисующиеся через `bloomtintgrain`.
4. **Проверить `ThreadedLoader`**: логировать thread id и момент `StreamingContent.Load<Texture2D>`/`FromStream` относительно GL-потока; проверить, все ли XTexture слоя 5 имеют `isLoaded=true` до `MapBlood.Prepare` (без переписывания загрузчика).
5. **Сверить `mapBack[0]` с оригинальным PC-эталоном Shivering Shore** и проверить выбор `background`/`layerTintData[0]` (curLayer=0/prevLayer=0) — является ли белый фон штатным.
6. **Закрыть этап 3 Test C** (сравнение атласов через `GetData` вне игрового потока с XNB) и проверить, нет ли в `forest`/`glows` искажений альфы/формата, влияющих на `detailBloomTintgrain`.

---

### Приложение: изменённые файлы и артефакты

- `SasDiag/TestD.cs` — новый диагностический класс Test D (динамический подкласс `Game1`, захват RT, метрики, PNG-энкодер, дамп Effect/параметров/состояния).
- `SasDiag/Probe.cs` — создание `DiagGame1` через `TestD.CreateGameObject`, `TestD.Init`.
- `SasDiag/GfxToggle.cs` — токен `rtdump=1` для запроса захвата (в дополнение к существующим `simple=0/1`).
- `docs/sas-testD-report.md` — этот отчёт.
- `docs/screenshots/testD/` — 32 PNG (скриншоты режимов simple/full/full_C, все RenderTarget-дампы, монтаж `testD_montage_rt.png`).
- `docs/logs/testD/` — `testD.log`, `testD_metrics.txt`, `logcat_probe_v3.txt`, `logcat_probe_v3_filtered.txt`, `surfaceflinger_gles.txt`, `sas_report_testD.txt`.
