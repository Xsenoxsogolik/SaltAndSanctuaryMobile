# Test 7 (issue #7) — NullReferenceException в `LayerTintCatalog.SetBloomTint` при `simpleDraw=True`

Дата: 2026-12-24
База: ветка `graphics-debug`, коммит `26eeed38fc21d9af502f60f8832c5e0aed67f90c` (v0.5 + иконка)

## 1. Точное место исключения и конкретный null

Стек из issue #7:

```
ProjectTower.map.LayerTintCatalog.SetBloomTint(Effect bloomTintEffect, Player p, int l, int layer, int pLayer, float layerProg, float detailFac)
MapEdit.map.Map.Draw(int startLayer, int endLayer, GlowMgr glowMgr, Effect effect, float alpha, Player p)
ProjectTower.map.MapMgr.DrawFore(Effect bloomTintEffect, float alpha, Player p)
ProjectTower.game.GameDraw.SimpleDrawGame(...)
```

В декомпиляции (`salt_all.cs`):

- `GameDraw.SimpleDrawGame` вызывает `MapMgr.DrawFore(null, 1f - p.camMgr.indoors, p)` (строка 73002) и `MapMgr.DrawIndoorFore(null, p.camMgr.indoors, p)` (73006); также `MapMgr.map.Draw(5, 6, MapMgr.glowMgr, null, ...)` (72950) и `Draw(15, 16, ..., null, ...)` (72954). То есть в `Map.Draw` приходит **литерально `null`**.
- `Map.Draw` в конце обработки каждого слоя (строки 121768–121784):
  ```csharp
  if (mapDraw.totalNoParchmentSegs > 0)
  {
      SpriteTools.End();
      if (p != null)
          mapDraw.SetBloomTint(effect, p, i, p.camMgr.curLayer, p.camMgr.prevLayer, p.camMgr.layerTransitionFrame, 0f);
      else
          mapDraw.SetBloomTint(effect, null, i, 0, 0, 1f, 0f);
      effect.Parameters["a"].SetValue(alpha);
      SpriteTools.BeginPMAlpha(effect);
      ...
  }
  ```
  В отличие от `MapDraw.Draw` (строка 56244), здесь нет проверки `if (effect != null)`.
- `MapDraw.SetBloomTint` (56434) вызывает `LayerTintCatalog.SetBloomTint` (58456).
- `SetBloomTint` не возвращается рано: при `layer != -1 && pLayer != -1` первое обращение к параметру — строка 58535:
  ```csharp
  bloomTintEffect.Parameters["r"].SetValue(num);
  ```
  Исключение возникает здесь: **`bloomTintEffect == null`**, потому что его передали `null` из `SimpleDrawGame` через `MapMgr.DrawFore`/`Map.Draw`. `Parameters` у null-объекта не существует; до поиска параметра `"r"` в коллекции дело не доходит.

## 2. Причина появления null и почему не сразу

- В полноценном `DrawGame` (`simpleDraw=false`) в `Map.Draw` передаётся `effect = GameDraw.detailBloomTintEffect` (`fx/bloomtintgrain`), поэтому `SetBloomTint` работает с непустым Effect.
- В отладочном `SimpleDrawGame` (`DebugMgr.simpleDraw=true`) в `Map.Draw`/`DrawFore`/`DrawIndoorFore` передаётся `null`, т.к. простой режим не использует bloom-tint Effect. Ошибка в оригинальном коде: блок `totalNoParchmentSegs > 0` не проверяет `effect` на null.
- `totalNoParchmentSegs` заполняется в `MapDraw.CheckIsDelayedDraw` только для сегментов с `cell.flags` **20, 32, 91** (отложенная отрисовка: листья/частицы, потоки воды, дождь и т.п.). Пока в видимой области слоёв 5–10 (в стеке — слои 6–10 через `MapMgr.DrawFore`) нет таких сегментов, `totalNoParchmentSegs == 0`, и вызов `SetBloomTint` не происходит — игра работает. Как только камера/персонаж перемещаются или сцена с таким сегментом попадает в кадр, блок выполняется и происходит NRE. Этим объясняется вылет не при запуске, а спустя длительное время/после движения (в отчёте — после 90+ с, `loc={X:700 Y:14848}`).
- `MapDraw.Draw` (56244) корректно проверяет `if (effect != null)`, а `Map.Draw` (121768) — нет; это и есть конкретный дефект.

## 3. Сверка параметров OpenGL-эффекта

`SetBloomTint` запрашивает:

- всегда: `r`, `g`, `b`, `sat`, `tint`;
- при `GameDraw.detailRenderMode == true` (поле всегда устанавливается в `true` в `GameInit`, строка 651): `MatrixTransform`, `detailAlpha`, `screenSizeX`, `screenSizeY`, `detailX1`, `detailX2`, `detailY1`, `detailY2`, `DetailTexture`;
- затем `Map.Draw` использует `a`.

Фактический OpenGL-эффект `fx/bloomtintgrain` из APK (лог Test E, `[effect]`/`[eparams]`):

```
name=fx/bloomtintgrain techniques=1 current=BloomTintGrain passes=1 params=16
[r,g,b,a,tint,sat,screenSizeX,screenSizeY,detailAlpha,detailX1,detailX2,detailY1,detailY2,MatrixTransform,SampleTexture,DetailTexture]
```

Все 15 имён, используемых `SetBloomTint` + `a` из `Map.Draw`, присутствуют с точным совпадением регистра; лишних/недостающих нет. `fx/pma` содержит только `a` и `SampleTexture`, но при `detailRenderMode=true` в `DrawGame` передаётся `detailBloomTintEffect` (`tempPMAEffect = detailBloomTintEffect`), поэтому в рабочем full-режиме `pmaEffect` в `SetBloomTint` не попадает. В `SimpleDrawGame` effect вообще не передаётся (null). Таким образом, несовместимость имён шейдера не является причиной этого вылета; параметры OpenGL-эффекта корректны.

## 4. Минимальное исправление

- Добавлен `SasDiag/Test7Fix.cs` (Mono.Cecil): перед загрузкой `salt.exe` в память (файл на диске и его SHA-256 не изменяются) в начало метода `MapEdit.map.Map.Draw(int,int,GlowMgr,Effect,float,Player)` добавляются 4 IL-инструкции:

  ```il
  ldarg effect
  brtrue original_first_instruction
  ldsfld GameDraw.detailBloomTintEffect
  starg effect
  ```

  При `effect == null` (SimpleDrawGame) подставляется штатный `GameDraw.detailBloomTintEffect`; при ненулевом effect (полный DrawGame, Test E) метод работает без изменений. `salt.exe` в `files/input` остаётся неизменным.
- В `SasDiag/TestD.cs` (`DiagGame1.Draw`) добавлен `try/catch` только для диагностики: `TestD.LogDrawException(ex)` пишет полный stack trace, `gameState`, `simpleDraw`, `loc`/`ani`/`state` персонажа, `curLayer/prevLayer/transition/indoors/scroll`, состояние и список параметров `detailBloomTintEffect`/`pmaEffect`, `MapMgr.map` и `mapDraw.totalNoParchmentSegs`, после чего выполняется `rethrow` (исключение не подавляется).

## 5. Проверка на эмуляторе (Android 15, 640×360, SwiftShader GLES 3.0)

Сборка: Debug ARM64 APK `SaltAndSanctuary-v0.3-test7-fix-debug-arm64.apk`, 24 210 562 байт, SHA-256 `7EDF66854132582877371E80FE2499C89798A60F869D5D500E0C1F3FBB4887EA`.

- **Установка IL-патча**: в `report.txt` строка `[test7] IL patch Map.Draw entry: ok (effect==null -> GameDraw.detailBloomTintEffect), bytes 1775104 -> 1774592`; `salt.exe не изменён: True` (SHA-256 файла `FF5247D933B14190C62D3F1EE9A499B889A4851BB9A99CD8E5A829B1A5CD0C53`).
- **`simpleDraw=True`**: `gfx_test.txt = simple=1`, из лаунчера загружено сохранение Level 3 (`gs=1`, `loc={X:900 Y:14848}`), кадр рисуется, персонаж и HUD на месте, процесс `:probe` остаётся жив; в `report.txt`/logcat нет `DRAW EXCEPTION`/`NullReferenceException`/`InvalidProgramException`. Скриншот: `docs/screenshots/test7/test7_simple.png`.
- **`simpleDraw=False`**: переключение `simple=0 rtdump=1` без перезапуска; полный кадр отрисован, `detailBloomTintEffect` = `fx/bloomtintgrain`, 16 параметров; `MapBloodLayer[0].mapBloodTarg` lum.mean=39.52 (min 0, max 193.16), alpha mean=67.20, alpha=255 у 22.59% пикселей; `GameDraw.mainTarg` lum.mean=136.28; `GameDraw.backTarg` lum.mean=158.63; `Water.waterTarg` lum.mean=63.49. Test E не сломан. Скриншот: `docs/screenshots/test7/test7_full.png`, метрики: `docs/logs/test7/metrics_full.txt`, лог: `docs/logs/test7/sas_report_test7.txt`.
- **Проверка диагностического catch**: на промежуточной сборке с ошибочным порядком IL-инструкций `DiagGame1.Draw` перехватил `InvalidProgramException`, записал stack trace, `gameState/simpleDraw/loc/layers/effect params/mapDraw.totalNoParchmentSegs` и повторно выбросил исключение (без подавления); после исправления патча исключений нет.

### Что реально не проверено / ограничения

- Исходный `NullReferenceException` на сборке v0.5 в данном ограниченном прогоне эмулятора **не удалось воспроизвести**: перемещение по Shivering Shore (X≈172…1955, прыжки) не задело видимый сегмент с `cell.flags` 20/32/91, поэтому ветка `totalNoParchmentSegs > 0` не сработала. Вывод о причине основан на точной трассировке кода и стеке из issue #7.
- В финальной сборке ветка подстановки `effect == null` выполняется при каждом вызове `Map.Draw` из `SimpleDrawGame` (слои 5–10); в `simple=1` использован тот же `detailBloomTintEffect`, поэтому визуально простой режим теперь может отличаться от исходного default-SpriteBatch (используется исправленный шейдер с detail/tint). Это не влияет на полный DrawGame.
- Не проверялось на реальном устройстве `24117RN76E` (Android 16, ARM64) и в других локациях, кроме Shivering Shore.
