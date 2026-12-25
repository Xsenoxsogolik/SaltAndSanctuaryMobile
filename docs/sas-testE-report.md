# Test E (issue #5) — исправление `bloomtintgrain` и восстановление слоя O_MID (5)

Дата: 2026-12-24
База: ветка `graphics-debug`, коммит `5957320c4685d51b86ed188313d11ca75521cd39`
Устройство проверки: эмулятор x86_64 + трансляция arm64, Android 15, SwiftShader GLES 3.0, 640×360 (реальный TECNO LG8n не проверялся).

## Итог

Полноценный `DrawGame` на Shivering Shore (Level 3, `X:900 Y:14848`) рисует ландшафт оригинальными текстурами, водой, персонажем и HUD. Белая пелена, закрывавшая мир, исчезла. Причина найдена и исправлена в оригинальном `fx/bloomtintgrain`, без замены упрощённым эффектом. Диагностический `teste_compat` оставлен только как контрольный переключатель (`teste=1`), по умолчанию выключен.

## Этап 1. Диагностический совместимый Effect

Создан `tools/fx_gen/teste_compat.fx` → `SasDiag/Assets/fx/teste_compat.fixed` (2445 байт, SHA-256 `2A32018D3C955E9444CDDAD8711962C2734414B7388D37EA87FD1C4E2FE0B078`).

- Только `PixelShader`, без собственного `VertexShader`: позиция, UV и матрица обрабатываются штатным `SpriteEffect` из `SpriteBatch` (как у работающих `main`/`water`/`refract`).
- PS читает `SampleTexture` по UV, умножает на цвет вершины, сохраняет альфу (премультиплицирует RGB на альфу).
- Без дополнительного освещения и постобработки.
- Объявлены все 16 параметров, которые выставляет игра: `MatrixTransform, r, g, b, a, tint, sat, screenSizeX, screenSizeY, detailAlpha, detailX1, detailX2, detailY1, detailY2, SampleTexture, DetailTexture`.
- Сборка: `mgfxc <fx> <out.mgfx> /Profile:OpenGL`, затем `tools/build_xnb.py tools/main.xnb <in.mgfx> <out.fixed>`.
- В `SasDiag` добавлен токен `teste=1` / `teste=0` (`GfxToggle.cs`), который через `TestD.RequestCompat/ApplyCompat` на GL-потоке подменяет **только** поле `GameDraw.detailBloomTintEffect`; остальные Effect не менялись.

Лог применения:
```
[teste] detailBloomTintEffect -> compat param=True name=fx/teste_compat params=[MatrixTransform,r,g,b,a,tint,sat,screenSizeX,screenSizeY,detailAlpha,detailX1,detailX2,detailY1,detailY2,SampleTexture,DetailTexture]
```

## Этап 2. Проверка полного DrawGame (`simple=0`, `teste=1`)

Снят `rtdump=1` на Shivering Shore в точке `X:900 Y:14848` (Level 3). Метрики: `docs/logs/testE/metrics_baseline_and_compat.txt`.

| Показатель | До (полный full, оригинал) | Диагностика `teste_compat` |
|---|---:|---:|
| `MapBloodLayer[0].mapBloodTarg` lum.mean | 0 | 56.19 |
| `mapBloodTarg` alpha mean / a255 | 0 / 0% | 67.08 / 22.55% |
| `mapBloodTarg` min / max | 0 / 0 | 0 / 255 |
| `GameDraw.mainTarg` lum.mean | 169.83 | 134.08 |
| `GameDraw.auxTarg` lum.mean | 194.43 | 165.78 |
| `GameDraw.backTarg` lum.mean | 195.00 | 165.89 |
| `Water.waterTarg` lum.mean | 76.04 | 62.65 |

1. **`mapBloodTarg` заполняется** — да, слой 5 рисуется.
2. **Ландшафт появляется** — да, видны скалы, деревья и берег.
3. **Оригинальные текстуры** — да, используются атласы игры; в упрощённом `teste_compat` они выглядят как чёрно-белые силуэты, потому что PS не выполняет оригинальную тонировку/detail-постобработку.
4. **Диагональный артефакт** — исчез.
5. **Белая пелена** — больше не закрывает мир (см. этап 5 про оригинальный светлый фон).
6. **Персонажи, вода, HUD** — не сломаны: персонаж и HUD на скриншоте, `waterTarg` заполнен (alpha min 7, mean 242.25).

Скриншоты: `docs/screenshots/testE/testE_00_before_testD_full.png`, `testE_01_compat_ps_only.png`.

## Этап 3. Причина и исправление оригинального Effect

Сравнение оригинального `bloomtintgrain.fx` (MGFX, сгенерированный из HLSL) и совместимого PS-only показало, что пиксельный шейдер, текстуры и параметры исправны. Отличие — собственный `MainVS` оригинала:

```hlsl
// Было (ошибочно): умножение на строки MatrixTransform = работа с транспонированной матрицей
o2.x = dot(v2.xyzw, c0_0.xyzw); // c0_0 = MatrixTransform[0][0..3]
o2.y = dot(v2.xyzw, c0_1.xyzw);
o2.z = dot(v2.xyzw, c0_2.xyzw);
o2.w = dot(v2.xyzw, c0_3.xyzw);

// Стало (как в рабочем SpriteBatch/Shading sample): правильный порядок умножения
vo.position = mul(v2, MatrixTransform);
```

Транспонированное умножение ортографической проекции `SpriteBatch.MatrixTransform` уводило вершины слоя 5 в неверные координаты, поэтому `MapBloodTarg` оставался полностью пустым. Остальной код PS и все 16 параметров сохранены без изменений.

- Пересобран `SasDiag/Assets/fx/bloomtintgrain.fixed` (4370 байт, SHA-256 `B9129A1486E650C06E3BD9CB92FE28A2D5A209921785E0B8542FB9A472D7B8C1`): `mgfxc /Profile:OpenGL` + `build_xnb.py`.
- В APK Effect остаётся оригинальным: `name=fx/bloomtintgrain`, technique `BloomTintGrain`, passes=1, params=16.
- Упрощённый `teste_compat` в штатной работе не используется (`teste` отсутствует/выключен).

Метрики после исправления (`docs/logs/testE/metrics_fixed_original.txt`):

| Показатель | Значение |
|---|---:|
| `MapBloodLayer[0].mapBloodTarg` lum.mean | 39.52 (min 0, max 193.16) |
| `mapBloodTarg` alpha mean / a255 | 67.20 / 22.59% |
| `MapBloodLayer[1].mapBloodTarg` lum.mean | 22.60 (alpha a255 22.66%) |
| `GameDraw.mainTarg` lum.mean | 135.58 |
| `GameDraw.auxTarg` lum.mean | 157.89 (max 242.28) |
| `GameDraw.backTarg` lum.mean | 158.00 (max 242.28) |
| `Water.waterTarg` lum.mean | 63.92 (alpha min 7, mean 242.25) |
| `RefractDraw.refractTarg` / `lightTarg` | 0 / 0 (как и в baseline) |

Скриншот: `docs/screenshots/testE/testE_02_after_fixed_original.png`, сравнение: `testE_montage_before_after.png`, RT слоя 5: `testE_mapBloodTarg_layer0_fixed.png`.

## Этап 5. Слои 0–10 и `mapBack[0]`

- В полном `DrawGame` (`simple=0`) поочерёдно включался `only=N` для N=0..10. Все 11 слоёв дают непустую отрисовку (монтаж `docs/screenshots/testE/testE_montage_layers.png`), после проверки восстановлено состояние `simple=0` со всеми слоями (`hidden=[]`).
- `MapMgr.mapBack[0]` — оригинальный ресурс `gfx/mapback0` (загружается в `Game1.LoadContent`: `base.Content.Load<Texture2D>("gfx/mapback0")`, декомпиляция `salt_all.cs:712`), 1920×1080, lum.mean 241.28, min 175, max 249, 83.35% пикселей ≥240, alpha 255. Это не однотонный белый лист: на текстуре видны силуэты скал и берега в тумане (см. `testE_mapBack0.png`), она назначена Shivering Shore и используется как фон. Затемнение не применялось.
- Белая пелена в кадре была следствием того, что на почти белом фоне `mapBack[0]` не рисовался слой 5; после исправления `bloomtintgrain` фон остаётся оригинальным туманным, но мир полностью виден.

## Сборка и ограничения

- APK: `SaltAndSanctuary-v0.3-testE-terrain-fixed-debug-arm64.apk` (Debug, arm64-v8a, 23 713 663 байт, SHA-256 `7EBDBE3C223CA7A52F8751E64670D6869D6A7229EB74EA84ADA9F433C7E569A7`).
- Проверка выполнена только на эмуляторе; на реальном TECNO LG8n и в других локациях ещё не проверялось.
- Во время первого запуска был ANR `ProbeActivity` из-за программного рендеринга при быстрой серии тапов (не ошибка шейдера/Effect); после перезапуска и более медленного ввода игра проходит штатно.
- Сенсорное управление и остальные подсистемы не изменялись.
