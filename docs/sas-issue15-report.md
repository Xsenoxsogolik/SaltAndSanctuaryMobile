# Issue #15 — локализация потери контраста и насыщенности Android-рендеринга

Дата: 2026-12-24
Android: эмулятор x86_64 + трансляция arm64, Android 15, SwiftShader GLES 3.0, 640×360, полный `DrawGame` (`simple=0`),
точка `X:900 Y:14848` (Shivering Shore, `curLayer=0 Outside`, `waterLev=14797.267`, `waterTarg` 320×180).
Код, ассеты и APK не изменялись; Test E и Test 7 Fix не затрагивались. Использованы существующие диагностические
токены `hide`/`atmo`/`rtdump` (сборка 0.8).

## Итог

1. **Расхождение локализовано до трёх конкретных операций оригинального конвейера**; все три на Android выполняют
   ровно ту же математику и с теми же параметрами, что и в оригинальном PC-коде (проверено численной сверкой с
   захваченными RT, см. §4). Android-специфичной ошибки формата, цветового пространства или шейдера не найдено.

   | Операция | Что делает | Вклад (clean-маска, full) |
   |---|---|---|
   | `fx/water` (`Water.Prepare`→`Water.Draw`) | вода: `out = 0.25·c + 0.125·(r+g+b)` + рефракция; почти полностью обесцвечивает и затемняет область воды | `aux→main`: mean −26.7, sat −0.025 (в конфигурации `water_only`); 44% пикселей маски меняются на \|Δ\|≈63 уровня. `DrawFore` без воды: +4.5 mean, sat −0.0013 |
   | `fx/main` + `PrepareMainEffect` (mainEffect) | `brite` передаётся как `layer.brite*0.75` = 0.75; `gamma=0.1`; радиальная виньетка `1−clamp(d²+0.05·noise)`; `kcube=0.03` | `main→scene`: mean 126.8→106.1 (−20.7), std 47.2→32.6 (−14.6), p5 52→59, p99 231.8→173.7, max 255→209; sat практически не меняется (+0.0028) |
   | `BloomCombine` (`fx/bloom/BloomCombine`) | `BaseSaturation=0.4`, `BloomSaturation=0.1`, `BloomIntensity=1.2`, `BaseIntensity=1.0`, `BloomVignette=0.5`, `threshold=0.2`, `floorVal=0` (слой Outside) | `scene→финал`: sat 0.0192→0.0047 (×0.25), p5 59.0→74.3, mean 106.1→139.3 (+33.2), std 32.6→40.7; `lightFac=0` (ветка `LightTexture` не выполняется) |

2. **Причина «потери» — исходные параметры/формулы оригинальной игры** (`LayerTintData[0] "Outside"`,
   `PrepareMainEffect`, `BloomCombine`), а не дефект порта: каждая стадия воспроизводит оригинальный DXBC-HLSL
   (сверено в #13) и подтверждена численно на живых RT этой сборки (§4).
3. **Непреднамеренной linear/sRGB-конверсии или повторной гамма-коррекции нет**: все RT — `SurfaceFormat.Color`
   (RGBA8 UNORM, без sRGB), глубина/MSAA отсутствуют, альфа в финал не пишется (`o0.w=1`); вся «гамма» выполняется
   вручную в шейдерах, и численная модель в 8-битном пространстве совпадает с захватами до ~1–3 уровней (§4).
4. **Минимальная коррекция**: поскольку доказанной ошибки порта нет, исправлять нечего; менять параметры
   (например `BaseSaturation` 0.4→0.8) можно только как осознанное отклонение от оригинала — варианты и побочные
   эффекты посчитаны в §6, APK с визуальными изменениями не собирался.
5. **Ограничение**: lossless PC-кадр в той же точке/условиях (и PC-этапы RT) по-прежнему отсутствуют, поэтому
   межплатформенное отличие из #13 этим отчётом не опровергается и не подтверждается: локально доказано, что
   Android-цепочка «как в оригинале» на каждом этапе.

## 1. Аудит графического конвейера (Этап 1)

Путь кадра в `DrawGame` (декомпиляция `salt_all.cs`, `GameDraw` ~72721–72866; `BloomComponent` 79969–80200;
`Water` 79775–79965; `SpriteTools` 870–973; `RenderTarget2D` MonoGame декомпилирован):

| Этап | RT / размер | Формат, depth, MSAA, usage | BlendState | SamplerState | Примечание |
|---|---|---|---|---|---|
| `backTarg` | 640×360 | `SurfaceFormat.Color`, `DepthFormat.None`, 0, `DiscardContents` | `BeginAlpha` = **NonPremultiplied** (`SourceAlpha`/`InverseSourceAlpha`), `BeginPMAlpha` = AlphaBlend, additive/subtractive по месту | LinearClamp (default SpriteBatch) | `Clear(Color.Black)`; слои `mapBack0..2`, задний план, MapBlood, chars, частицы |
| `auxTarg` | 640×360 | то же | `RefractDraw.Draw(auxTarg, backTarg)` (шейдер `refract`), затем альфа-спрайты | LinearClamp | в этой точке `RefractDraw` даёт 0 (refract-примитив пуст) |
| `mainTarg` | 640×360 | то же | `Clear(0,0,0,1)`; Opaque-копия `auxTarg`; `Water.Draw()` — `BeginAlpha` (NonPremultiplied); `DrawFore` — `BeginPMAlpha` (AlphaBlend); `dotsMgr.DrawFore` — `BeginAlpha` | LinearClamp | `Water.Prepare(auxTarg)` рендерит `waterTarg` (320×180) шейдером `fx/water`, затем `Water.Draw()` растягивает его на 2× от `screenY(waterLev)` |
| `sceneTarg` | 640×360 | то же | `Clear(0,0,0,1)`; `SpriteTools.BeginAlpha(mainEffect)` = **NonPremultiplied + mainEffect**; `sprite.Draw(mainTarg, …)` | LinearClamp | `mainEffect` (`fx/main`), параметры из `PrepareMainEffect` |
| `BloomComponent.renderTarget1/2` | 320×180 (½ экрана) | то же | `BlendState.Opaque` (все три прохода) | `dev.SamplerStates[1] = LinearClamp`; SpriteBatch default | `BloomExtract` (порог 0.2) → `GaussianBlur` H → V (15 сэмплов, веса `ComputeGaussian`) |
| финал (`goalTarg = null` → backbuffer) | 640×360 | backbuffer | `SpriteSortMode.Deferred, BlendState.Opaque` + `BloomCombine` | — | `BloomCombine(BloomTexture=rt1, BaseTexture=sceneTarg, LightTexture=lightTarg)`; затем сверху HUD (`DrawFinalOverlay`) |

Проверки Этапа 1 по пунктам:
- **формат RenderTarget** — `SurfaceFormat.Color` (8 бит/канал RGBA) у всех RT (`new RenderTarget2D(dev, w, h)` →
  MonoGame default `mipMap:false, SurfaceFormat.Color, DepthFormat.None, multiSampleCount:0, RenderTargetUsage.DiscardContents`,
  `RenderTarget2D.cs:186`);
- **альфа-канал** — есть в текстуре RT, но в `mainEffect` и `BloomCombine` выход пишется с `o0.w = 1`; финальный
  кадр — `BlendState.Opaque`;
- **цветовое пространство** — UNORM без sRGB-флага; `SurfaceFormat.Color` в MonoGame не sRGB-формат, аппаратной
  де/гамма-коррекции нет; преобразования яркости — только ручные в шейдерах (`brite*0.75`, `gamma`, `sat`, `baseSat`);
- **BlendState** — как в оригинальном коде: `SpriteTools.BeginAlpha` = NonPremultiplied, `BeginPMAlpha` =
  AlphaBlend, `BeginOpaque` = Opaque; `BloomComponent.Draw` — Opaque;
- **SamplerState** — SpriteBatch default `LinearClamp`; для `WaterImg` (sampler 1) `Water.Prepare` ставит `LinearWrap`;
- **SurfaceFormat/DepthFormat** — `Color` / `None` (глубины нет ни у одного RT);
- **MSAA** — 0;
- **ограничение диапазона** — `saturate` в шейдерах и `floorVal=0` (в этой сцене не влияет: значения не отрицательные).

## 2. Методика (Этап 2)

- 4 контролируемых конфигурации, по одному кадру на конфигурацию, через `gfx_test.txt` (существующие токены):
  `full` — базовая; `water_only` — `hide=6,7,8,9,10 atmo=0` (вода есть, DrawFore/атмосфера скрыты);
  `fore_only` — `hide=5 atmo=0` (вода скрыта, DrawFore есть); `no_water_no_fore` — `hide=5,6,7,8,9,10 atmo=0` (контроль).
  В каждом кадре `rtdump` снял все RT (`backTarg`, `auxTarg`, `mainTarg`, `sceneTarg`, `waterTarg`,
  `BloomComponent_renderTarget1/2`, `lightTarg`, `toastTarg`, blood) и финальный `screen.png`.
- **Clean-маска** (одна и та же для всех кадров и этапов): исключены HUD/кнопки/джойстик/нижняя полоса —
  прямоугольники `(0,0,340,155) (430,0,640,82) (0,208,205,332) (408,178,640,352) (238,334,402,360)`;
  остаётся 90 428 px (39.2%).
- Для каждого этапа/конфигурации: min, max, mean, median, std, p1/p5/p50/p95/p99, доли ≤40, ≤80, ≥200, ≥220,
  sat (HSV mean), chroma (max−min). Скрипт: `issue15/analyze_issue15.py`, результат: `issue15_metrics.json`.

## 3. Метрики и дельты (Этап 3)

### 3.1. Полная цепочка, конфигурация `full` (clean-маска)

| Этап | min | max | mean | std | p1 | p5 | p50 | p95 | p99 | ≤40% | ≤80% | ≥200% | ≥220% | sat | chroma |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| `backTarg` | 0 | 255 | 147.79 | 51.61 | 40.0 | 51.3 | 164.0 | 196.3 | 229.0 | 1.10 | 13.98 | 2.33 | 1.27 | 0.0406 | 6.54 |
| `auxTarg` | 0 | 255 | 147.47 | 52.03 | 36.0 | 51.0 | 164.0 | 196.3 | 229.0 | 1.45 | 14.24 | 2.33 | 1.27 | 0.0431 | 6.75 |
| `mainTarg` | 1 | 255 | 126.81 | 47.15 | 40.0 | 52.0 | 121.0 | 196.3 | 231.8 | 1.11 | 16.93 | 2.82 | 1.39 | 0.0164 | 2.04 |
| `sceneTarg` | 17.3 | 209 | 106.07 | 32.56 | 48.7 | 59.0 | 102.0 | 161.3 | 173.7 | 0.28 | 25.13 | 0.09 | 0.00 | 0.0192 | 1.98 |
| финальный экран (после Bloom + HUD) | 27 | 220 | 139.27 | 40.71 | 47.7 | 74.3 | 138.0 | 205.0 | 216.0 | 0.56 | 7.21 | 7.89 | 0.00 | 0.0047 | 0.61 |

### 3.2. A/B-конфигурации: mean / std / sat по этапам

| Конфигурация | aux | main | scene | screen |
|---|---|---|---|---|
| `full` | 147.47 / 52.03 / 0.0431 | 126.81 / 47.15 / 0.0164 | 106.07 / 32.56 / 0.0192 | 139.27 / 40.71 / 0.0047 |
| `water_only` (вода есть, fore скрыт) | 145.08 / 50.36 / 0.0432 | 118.39 / 46.07 / 0.0182 | 100.25 / 31.14 / 0.0205 | 131.52 / 41.80 / 0.0055 |
| `fore_only` (вода скрыта, fore есть) | 144.37 / 54.37 / 0.0201 | 148.88 / 53.34 / 0.0188 | 119.41 / 33.81 / 0.0191 | 159.89 / 42.67 / 0.0039 |
| `no_water_no_fore` (контроль) | 145.59 / 55.63 / 0.0200 | 145.59 / 55.63 / 0.0200 | 117.11 / 34.73 / 0.0199 | 154.07 / 42.71 / 0.0045 |

### 3.3. Дельты этапов (clean-маска)

| Переход (что меняется) | \|Δ\|, уровни | Δmean | Δstd | Δsat | Δp5 | Δ≥220% |
|---|---:|---:|---:|---:|---:|---:|
| **Water only**: aux → main | 26.95 | −26.69 | −4.29 | −0.0250 | −4.3 | 0.00 |
| **DrawFore only**: aux → main | 4.51 | +4.51 | −1.03 | −0.0013 | +4.0 | +0.51 |
| **Full**: aux → main (Water+Fore) | 26.58 | −20.66 | −4.88 | −0.0267 | +1.0 | +0.12 |
| **Control** (без воды и fore): aux → main | 0.00 | 0.00 | 0.00 | 0.0000 | 0.0 | 0.00 |
| **mainEffect** (full): main → scene | 23.62 | −20.74 | −14.59 | +0.0028 | +7.0 | −1.39 |
| **mainEffect** (water_only): main → scene | 21.99 | −18.14 | −14.93 | +0.0023 | +9.3 | −0.13 |
| **mainEffect** (fore_only): main → scene | 32.27 | −29.47 | −19.53 | +0.0003 | +9.3 | −0.76 |
| **Bloom** (full): scene → финальный экран | 33.64 | +33.20 | +8.15 | −0.0145 | +15.3 | 0.00 |

Выводы A/B:
- **контроль** `aux→main` = 0.000 по всем пикселям: при скрытых слоях 5–10 и атмосфере `mainTarg` — побитовая копия
  `auxTarg`, артефактов копирования/формата нет;
- **вода** — единственный крупный вклад в `aux→main`: −26.7 mean и −0.025 sat (при том, что весь fore даёт
  +4.5 mean и −0.0013 sat); вода меняет 44% пикселей маски (|Δ|≈63 уровня) и обесцвечивает их;
- **mainEffect** одинаково сжимает контраст во всех конфигурациях (std −14.6…−19.5, p5 +7…+9.3), почти не меняя sat;
- **Bloom** во всех конфигурациях поднимает среднюю (+33) и тени (p5 +15.3), одновременно срезая насыщенность
  (0.0192→0.0047; в контроле 0.0199→0.0045 — то есть эффект не зависит от воды/форе).

## 4. Сверка с формулами оригинальных шейдеров (доказательство «как в оригинале»)

Численные модели воспроизведены на 8-битных данных Android-захватов (`validate_bloomcombine.py`,
`validate_maineffect.py`, `_diag_water2.py`); расхождение — в уровнях яркости 0–255.

### BloomCombine (final = combine(sceneTarg, renderTarget1, lightTarg))

Параметры слоя Outside: `BloomIntensity=1.2, BaseIntensity=1.0, BloomSaturation=0.1, BaseSaturation=0.4,
BloomVignette=0.5, floorVal=0`, `lightFac=0` (`lightTarg` пуст: max=0.0).

| Модель | \|diff\| mean | p50 | p95 |
|---|---:|---:|---:|
| **Outside (1.2 / 1.0 / 0.1 / 0.4 / 0.5)** | **4.54** | **1.43** | 19.63 |
| baseSat=1.0 (без обесцвечивания базы) | 4.58 | 1.51 | 19.72 |
| BloomVignette=0 | 12.90 | 12.41 | 26.10 |
| Bloom выключен (только base) | 49.58 | 49.19 | 76.00 |
| identity | 33.64 | 35.00 | 57.00 |

- предсказанная `sat` модели Outside = **0.0046**, фактическая у экрана = **0.0047** (у модели с baseSat=1.0 = 0.0100);
- грубый перебор (BloomIntensity/BaseSaturation/BloomVignette) даёт минимум в точке (1.2, 0.4, 0.5) — совпадает с
  `LayerTintData[0]`;
- остаток |diff| (p95 ≈ 20) сосредоточен на пикселях, частично перекрытых HUD/кнопками, и на границах маски
  (вне маски средняя разница 28 — там HUD), т.е. это не ошибка шейдера.
- Значит, `BloomCombine` на Android выполняет именно оригинальную формулу XNA-Bloom-sample с исходными параметрами;
  «обесцвечивание ×0.25» и подъём теней — прямое следствие `BaseSaturation=0.4`, `BloomSaturation=0.1`,
  `BloomIntensity=1.2`, `BaseIntensity=1.0`, `BloomVignette=0.5`.

### mainEffect (sceneTarg = main(mainTarg))

Ожидаемые параметры из `PrepareMainEffect` для Outside: `brite = layer.brite*0.75 = 0.75`, `gamma=0.1`,
`tR=tG=tB=bR=bG=bB=1`, `burn=0`, `k=0`, `kcube=0.03`; формула: `out = [c'(uv)·(1−f), c.g·(1−f), c.b·(1−f)]·0.75 + 0.1`,
где `f = clamp(d² + 0.05·(clouds−0.5), 0, 1)`, `uv' = 0.5 + (uv−0.5)·(1+0.03·d³)`.

| Модель | \|diff\| mean | p50 | p95 |
|---|---:|---:|---:|
| **brite=0.75, gamma=0.1, kcube=0.03** | **2.60** | **0.47** | 13.08 |
| brite=1.0, gamma=0.1, kcube=0.03 | 30.23 | 28.91 | 47.86 |
| brite=0.75, gamma=0.1, kcube=0 | 2.70 | 0.50 | 13.22 |
| brite=0.75, gamma=0.1, kcube=0.03, шум облаков +0.025 | 3.20 | 2.18 | 10.59 |
| identity (без mainEffect) | 9.46 | 7.75 | 22.48 |

- предсказанная `sat` = 0.0187 при фактической 0.0192;
- подтверждено, что в шейдере реально применяются `brite=0.75` (а не 1.0) и `kcube=0.03`; остаток p95≈13 — вклад
  шумового терма `CloudsTexture` (parchmentTex), который в модели не учтён поточечно.

### Water (waterTarg против формулы на отражённом auxTarg)

`out = 0.25·c + 0.125·(r+g+b)` (при `waterRGBA` — почти серый: каналы совпадают до 0.5 уровня).

| Полоса `waterTarg` | Факт RGB mean | Предсказано 0.125Σ+0.25c | aux-зеркало RGB mean |
|---|---|---|---|
| строки 0–45 | 80.6 / 80.1 / 79.7 | 80.9 / 80.3 / 79.9 | 130.6 / 128.4 / 126.9 |
| строки 45–81 | 113.2 / 113.3 / 113.5 | 113.1 / 113.2 / 113.4 | 180.7 / 181.0 / 181.9 |

- `waterTarg` (320×180, RGBA) одинаков по покрытию во всех 4 конфигурациях (alpha≥250 на 90% площади — вся
  текстура); `Water.Draw()` ставит его от `screenY(waterLev)` (≈198 px), т.е. на экране видны строки 0…~81 —
  именно они содержат воду; в `no_water_no_fore` и `fore_only` (`hide=5`) вода не рисуется → `aux→main` = 0/±мал;
- формула соответствует оригинальному DXBC `water.ps.hlsl` (сверено в #13) — вода намеренно обесцвечивается и
  затемняется в 0.40–0.625 от исходной яркости.

## 5. Ответ на вопрос «линейное/sRGB преобразование или формат»

- Ни один RT не имеет sRGB-формата и не использует `GraphicsDevice` sRGB-переключений: `SurfaceFormat.Color` —
  RGBA8 UNORM (и на Android GLES, и на PC XNA D3D9 — A8R8G8B8).
- Все стадии читают/пишут 8-битные нелинейные значения; численные модели, посчитанные в этом же пространстве,
  воспроизводят захваты (p50 0.5–1.4 уровня на mainEffect/BloomCombine, 0.5 уровня на воде) — если бы на каком-то
  этапе была лишняя де/гамма-коррекция или другой формат, совпадение с формулой было бы невозможно.
- Альфа: `BloomCombine` и `mainEffect` пишут `o0.w=1`, финальный вывод — `BlendState.Opaque`; промежуточные
  alpha-значения RT на итог не влияют.
- Глубины нет, MSAA=0 — отсутствие этих параметров не может давать «сжатие» диапазона яркости.
- Отдельная сборка с принудительной сменой формата RT (HalfVector4 / sRGB) не делалась: её результат
  предсказуем по модели (линейный/полуfloat-буфер дал бы искажение только при наличии аппаратной конверсии,
  которой в тракте нет), а по условиям issue APK с экспериментальными визуальными изменениями не собирается.

## 6. Возможная минимальная коррекция (не применять без решения владельца)

Доказанной ошибки порта нет, поэтому «исправление» = только осознанное отклонение от оригинальных параметров.
Посчитано моделью BloomCombine на захвате `full` (clean-маска; `whatif_bloom.py`):

| Вариант | mean | std | p5 | ≤80% | ≥220% | sat | chroma |
|---|---:|---:|---:|---:|---:|---:|---:|
| фактический финал (Outside, как есть) | 139.3 | 40.7 | 74.3 | 7.2 | 0.00 | 0.0047 | 0.61 |
| **обход Bloom** (финал = `sceneTarg`) | 106.1 | 32.6 | 59.0 | 25.1 | 0.00 | 0.0192 | 1.98 |
| `BaseSaturation` 0.4 → 0.8 | 139.9 | 42.1 | 74.0 | 7.1 | 0.46 | 0.0082 | 1.04 |
| `BaseSaturation` 0.4 → 1.0 | 139.9 | 42.1 | 74.0 | 7.1 | 0.46 | 0.0100 | 1.27 |
| `BloomIntensity` 1.2 → 1.0 | 131.5 | 39.8 | 69.8 | 9.3 | 0.02 | 0.0050 | 0.60 |
| `BloomSaturation` 0.1 → 0.5 | 139.8 | 42.1 | 74.0 | 7.1 | 0.46 | 0.0085 | 1.10 |
| `BaseSaturation`=1.0 + `BloomSaturation`=0.5 | 139.8 | 42.1 | 73.9 | 7.1 | 0.46 | 0.0136 | 1.77 |

Замечания:
- минимальный по риску вариант «вернуть насыщенность» — `BaseSaturation` Outside 0.4→0.8 (sat 0.0047→0.0082,
  совпадает с PC title-референсом 0.0082), он не меняет mean/std/p5 и не требует правки шейдеров;
- обход Bloom возвращает sat 0.0192 и тёмные пиксели (≤80: 25.1%), но снижает mean/std — и запрещён условиями
  issue («Не удалять Bloom»);
- любые из этих значений меняют **все** сцены слоя Outside (и, через `PrepareMainEffect`, другие слои), поэтому
  решение — за владельцем issue; в основной APK ничего не внесено.

## 7. Ограничения и что осталось непроверенным

- Нет lossless PC-кадра Shivering Shore в точке X:900 Y:14848 (и PC-значений RT/Bloom) — межплатформенное
  отличие «как в #13» по-прежнему не может быть доказано или опровергнуто; отчёт локализует этапы и показывает,
  что Android-код на них работает по оригинальной математике.
- `CloudsTexture` (parchmentTex) не извлечён в модель mainEffect — шумовой терм ±0.025 оценён отдельными прогонами.
- `waterTarg` сверен по средним по полосам (без поточечной реконструкции рефракции — нужна текстура `gfx/water`).

## 8. Артефакты

- `docs/screenshots/issue15/issue15_ab_water_fore_montage.png` — 4 конфигурации × (aux, main, scene).
- `docs/screenshots/issue15/issue15_pipeline_stages_montage.png` — backTarg, auxTarg, mainTarg, sceneTarg, финал, Bloom r1.
- `docs/screenshots/issue15/issue15_screen_{full,water_only,fore_only,no_water_no_fore}.png` — финальные кадры A/B.
- `docs/logs/issue15/issue15_metrics.json` — все метрики этапов и дельты.
- `docs/logs/issue15/validation_bloom.txt`, `validation_main.txt`, `validation_water.txt`, `whatif_bloom.txt` — вывод проверок §4/§6.
- Локальные скрипты (вне репозитория): `issue15/analyze_issue15.py`, `validate_bloomcombine.py`,
  `validate_maineffect.py`, `_diag_water2.py`, `whatif_bloom.py`.
- Сырые захваты: `issue15/captures/<config>/screen.png` + `testD/*` (RT PNG, `testD.log`, `testD_metrics.txt`).
