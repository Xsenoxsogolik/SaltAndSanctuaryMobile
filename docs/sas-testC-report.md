# Salt and Sanctuary Mobile — Test C (issue #3): диагностика слоя 5

**Ветка:** `graphics-debug` (база `b0e2f7c`, Test B)
**Дата:** 24.12.2026
**Стенд:** эмулятор `emulator-5554`, 640×360; сохранение «New Player, Level 3», Shivering Shore
**Точка:** `loc={X:900 Y:14848}`, `anim=idle`, `scroll=1099.999,14748.01`, `screen=640x360`, `sizeLayer5=0.362`

## Что изменено в диагностическом хосте

- `SasDiag/GfxToggle.cs`:
  - `l5only=N` / `l5hide=N` — скрытие XTexture слоя 5 **только для отрисовки**: у выбранных `XTexture` временно выставляются `isLoaded=false, isLoading=true`, поэтому `Map.Draw` пропускает их сегменты по `xTexture.IsLoaded()`. Сам `layer[5].seg` не изменяется.
  - `l5seghide=a,b,...` — скрытие отдельных сегментов через их `hasVisRect=true, visTL=(1e6,1e6), visBR=(-1e6,-1e6)` (эти поля используются только в `Map.Draw`, логика не затрагивается).
  - `l5dump=1` — дамп 15 XTexture слоя 5 (`testC_l5_textures.txt`).
  - `segdump=1` — CSV видимых сегментов слоя 5 (viewport ±500 px, `testC_l5_segs.csv`).
  - `simple=0/1` — переключение `DebugMgr.simpleDraw` (SimpleDrawGame / полный DrawGame).
- `SasDiag/Probe.cs`: на время диагностики музыка WMA заглушена (`Music.isInited=false`), т.к. на эмуляторе `MediaPlayer.Prepare` падает с `IOException: Prepare failed.: status=0x1` при входе в мир. Игровые данные и логика не менялись.

### Важная находка: подмена `layer[5].seg` ломает игровую логику

Первая реализация фильтра подменяла `layer[5].seg` массивом той же длины с `null` на скрытых местах. Это привело к падению при первом же `l5only=204`:

```
System.NullReferenceException
  at ProjectTower.map.entities.Platform.CheckLand(Character c, Vector2 pLoc, Vector2 v)
  at ProjectTower.map.entities.MapEntityMgr.CheckPlatform(...)
  at ProjectTower.character.update.CharUpdateState.CheckFalloff(...)
```

Вывод: `Map.Draw` к `null` устойчив, а `Platform.CheckLand`/`CheckPlatform` читают `layer[layerIdx].seg[segIdx]` без проверки. Фильтрация через `IsLoaded`/vis-rect сохраняет оригинальный `layer.seg[]` и падений не вызывает (30 прогонов `l5only`/`l5hide` и 4 прогона `l5seghide` — процесс жив).

## Этап 1. Изоляция XTexture слоя 5

`l5dump`: `segs=12775`, `distinctTex=15`, `layerDepth=1`. Все 15 XTexture загружены (`isLoaded=True`, `isLoading=False`, `fmt=Color`):

| idx | name | count | dims | xtype |
|---|---|---|---|---|
| 204 | castle | 4733 | 2048×2048 | 2 |
| 206 | cave | 365 | 2048×2048 | 2 |
| 234 | dome | 107 | 2248×2048 | 2 |
| 238 | dungeon | 641 | 2048×2048 | 2 |
| 240 | entities | 566 | 1600×1024 | 2 |
| 263 | forest | 2797 | 2048×2048 | 2 |
| 309 | glows | 971 | 1024×1024 | 2 |
| 437 | lab | 43 | 2048×2048 | 2 |
| 464 | ocean | 3 | 2048×2048 | 2 |
| 479 | ruins | 362 | 2048×2048 | 2 |
| 519 | ship | 458 | 2048×2048 | 2 |
| 541 | smashables | 92 | 1024×1024 | 0 |
| 567 | swamp | 806 | 2048×2048 | 2 |
| 596 | tomb | 728 | 2048×2048 | 2 |
| 607 | village | 103 | 2048×2048 | 2 |

Прогон `l5only`/`l5hide` (кадры в `docs/screenshots/testC/`, средняя яркость кадра 0–255; тесты шли при `simpleDraw=true` — Test A):

| Текстура | l5only mean | l5hide mean | Вывод |
|---|---|---|---|
| forest (263) | **22.2** | **18.8** | основной вклад: при only виден клин terrain, при hide сцена гаснет |
| glows (309) | **18.8** | **22.2** | аддитивное свечение поверх леса |
| остальные 13 | 15.1–15.2 | 25.7–26.5 | в данном вьюпорте вклада не дают (разброс в пределах шума/анимации) |

То есть в стартовой точке Shivering Shore слой 5 рисует `forest` + `glows`; остальные текстуры слоя 5 в текущий кадр не попадают. Диагональная граница воспроизводится в `l5only=263` (клин леса).

## Этап 2. Сегменты, пересекающие диагональ

`segdump`: 74 видимых сегмента (viewport ±500 px) из 12775: `forest` 62, `village` 7, `castle` 3, `entities` 2.

По кадру `testC_only_263_forest.png` верхняя кромка клина аппроксимирована линией:

```
y = -0.12081 * x + 236.08
```

Линию пересекают 10 сегментов (расстояние от центра до линии, px):

| segIdx | tex | cell | screenX,Y | bbox | dist |
|---|---|---|---|---|---|
| 1629 | forest | 20 | 485.0, 173.4 | 452.7,162.7–517.4,184.2 | 4.0 |
| 1628 | entities | 2 | 272.7, 197.8 | 219.7,187.7–325.8,208.0 | 5.3 |
| 1632 | forest | 19 | 662.7, 166.5 | 614.2,147.2–711.3,185.9 | 10.4 |
| 1625 | forest | 27 | 560.6, 179.0 | 522.4,165.2–598.8,192.9 | 10.6 |
| 1636 | forest | 28 | 604.8, 174.8 | 547.5,161.6–662.2,188.0 | 11.7 |
| 1620 | forest | 26 | 481.2, 200.2 | 393.3,161.2–569.0,239.1 | 22.0 |
| 1601 | forest | 26 | 601.5, 193.9 | 513.7,154.9–689.4,232.8 | 30.2 |
| 1621 | forest | 26 | 362.6, 223.5 | 274.8,184.6–450.4,262.5 | 31.0 |
| 1622 | forest | 26 | 247.6, 255.0 | 159.8,216.0–335.4,293.9 | 48.4 |
| 8244 | entities | 11 | 601.8, 59.1 | 551.4,-105.6–652.2,223.8 | 103.5 |

Проверены временные исключения через `l5seghide`:

- `1629,1632,1625,1636` (верхняя кромка) — mean 26.14;
- `1629,1628,1632,1625,1636,1620,1601,1621,1622,8244` (все 10) — mean 26.11;
- `1629` — mean 26.14;
- base — mean 25.86.

Визуально (см. `montage_seg.png`) скрытие отдельных сегментов/всех 10 кандидатов **не убирает диагональную границу**: клин складывается из совокупности forest-сегментов (в т.ч. cell 26, 19, 20, 27, 28), одного сегмента-виновника нет. Метрика pixel-diff против base здесь ненадёжна из-за анимации/освещения; вывод основан на сравнении кадров.

## Этап 3. Сравнение SimpleDrawGame и DrawGame

- `simple=1` (`SimpleDrawGame=true`): mean 25.83 — четко виден «сырой» клин слоя 5 с диагональной кромкой.
- `simple=0` (`SimpleDrawGame=false`, полный DrawGame): mean 151.65 — bloom/туман засвечивают кадр; диагональ визуально маскируется, но сцена не становится полной.
- `testC_simple1.png`, `testC_simple0.png`, `montage_testC.png`.

## Этап 4 (не выполнен)

Выгрузка содержимого атласов через `GetData` вне игрового потока и сравнение с XNB **не выполнены**. `SaveAsPng` в UI-потоке не повторялся. Для завершения этапа нужен отдельный безопасный дамп `Texture2D.GetData` из фонового потока и побайтовое/поячеечное сравнение с исходными XNB.

## Ограничения

- Тесты этапов 1–2 выполнены при `simpleDraw=true` (SimpleDrawGame), чтобы убрать bloom/туман.
- Выводы по сегментам — в пределах текущего вьюпорта (74 сегмента в ±500 px); глобальных 12775 сегментов скрытие не проверялось.
- `l5seghide` меняет только `visTL/visBR/hasVisRect`; оригинальный `layer[5].seg` и логика не меняются.

## Артефакты

- `docs/sas-testC-l5_textures.txt` — дамп 15 XTexture слоя 5;
- `docs/sas-testC-l5_segs.csv` — 74 видимых сегмента слоя 5 с координатами/bbox;
- `docs/screenshots/testC/` — `testC_base.png`, все `testC_only_*`/`testC_hide_*`, `testC_simple1.png`, `testC_simple0.png`, `testC_seg_*.png`, `montage_testC.png`, `montage_seg.png`, `base_zoom.png`.
