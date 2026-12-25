# Issue #14 — вылет в прологе/на старте: `InstancePlayLimitException` (аудио-лимит MonoGame)

Дата: 2026-12-24
Устройство из отчёта: Realme Neo8 (RMX8899), Android 17 (API 37), arm64, .NET 10.0.16, MonoGame 3.8.6.1.
Код/ассеты игры не изменяются на диске; `salt.exe` остаётся неизменным (SHA-256 `FF5247D933B14190C62D3F1EE9A499B889A4851BB9A99CD8E5A829B1A5CD0C53`).

## 1. Итог

**Точная причина подтверждённого вылета — необработанный `Microsoft.Xna.Framework.Audio.InstancePlayLimitException` при исчерпании пула из 32 одновременно играющих `SoundEffectInstance` в MonoGame.**

Стек из приложенного `sas_report (1).txt`:

```
Microsoft.Xna.Framework.Audio.InstancePlayLimitException (0x80004005): External component has thrown an exception.
   at Microsoft.Xna.Framework.Audio.SoundEffectInstance.Play()
   at ProjectTower.audio.Sound.Play3DSound(String name, Vector2 loc, Int32 range)
   at ProjectTower.hit.HitGore.MakeBloodAndSound(Particle p, Boolean block, Boolean parry, MonsterDef mDef, Character c, Single bladeFac)
   at ProjectTower.hit.HitManager.CheckHit(Particle p)
   at ProjectTower.particles.particles.hit.Hit.Update(Particle p, Single frameTime)
   at ProjectTower.particles.ParticleList.UpdateParticles()
   at ProjectTower.particles.ParticleManager.UpdateParticles()
   at ProjectTower.game.GameUpdate.UpdateGame()
   at ProjectTower.game.GameUpdate.Update(Game1 game1, GameTime gameTime)
   at ProjectTower.Game1.Update(GameTime gameTime)
```

Исключение выброшено в `Game1.Update` и не перехвачено → аварийное завершение процесса (в отчёте зафиксированы три одинаковых необработанных исключения: Android, AppDomain и повторно AppDomain).

## 2. Причина в коде

- В MonoGame 3.8.6.1 `Microsoft.Xna.Framework.Audio.SoundEffectInstancePool.SoundsAvailable` возвращает `_playingInstances.Count < 32`.
- `SoundEffectInstance.Play()` при недоступности пула выбрасывает `InstancePlayLimitException`.
- `OpenALSoundController.MAX_NUMBER_OF_SOURCES = 32` — тот же предел голосов.
- `ProjectTower.audio.Sound.Play3DSound` (и `Play3DVox`) использует `cueBank[64]`, создаёт `SoundEffectInstance` через `sound.GetCue(cueIdx)` и вызывает `cue.Play()` **без проверки и без try/catch**.
- `PlayCategory` (2 категории × 16 инстансов) также вызывает `instance.Play()` без защиты.
- `BankWaveSoundEffect.Play` (путь `Sound.PlaySnd`) уже перехватывает исключения, а путь `Play3DSound` — нет.
- `HitGore.MakeBloodAndSound` при попаданиях вызывает несколько `Sound.Play3DSound` подряд (`hit`, `slash`, `crush`, `hammerhit`, `crunch`, `bass` и др.). Серия быстрых ударов/частиц переполняет 32 голоса, и очередной `Play()` роняет игру.

### Про лестницу в прологе

- Логика лестницы: анимации `ladderon/ladderup/ladderdown/ladderupoff` в `Character.Update` (ветки 101168–109259), последовательности `Sequence` с `SEQ_LADDER = 2`: `Sequence.Activate()` → `Sound.Play3DSound("ladderkick", center, 2)`, `Sequence.Update()` → `"laddermid"` и `"ladderbottom"` (122261–122340).
- Эти вызовы идут через тот же незащищённый `Sound.Play3DSound` → `SoundEffectInstance.Play()`. Если к моменту подъёма/боя пул голосов уже заполнен (звуки боя/частиц/окружения), вылет происходит по тому же механизму.
- Собственной загрузки/выгрузки ресурсов или падения в физике лестницы в коде не найдено.
- **Важно:** приложенный `sas_report (1).txt` снят в сессии на Shivering Shore (`loc X:900 Y:14848`), а не на корабле; в нём зафиксирован именно аудио-лимит. Отдельного стека с корабля/лестницы нет. Если после этого фикса вылет на корабле повторится, нужен новый отчёт/logcat — тогда причина будет другой.

## 3. Исправление

Добавлен `SasDiag/AudioFix.cs` — патч **в памяти** загружаемой сборки `salt.exe` (Mono.Cecil, по аналогии с `Test7Fix`):

- Находит все вызовы `SoundEffectInstance.Play()` в модуле игры (в этой сборке — 5 вызовов).
- Заменяет их на `ProjectTower.audio.SasSoundGuard.Play(SoundEffectInstance)`.
- Guard вызывает `instance.Play()` как обычно; перехватывает **только** `InstancePlayLimitException`, увеличивает счётчик `DroppedCount` и пропускает звук, когда 32 голоса уже заняты.
- Остальные исключения не подавляются; игровая логика, банки звуков, cueBank и воспроизведение при свободном голосе не изменены.
- `salt.exe` на диске не изменяется; Test E и Test 7 Fix сохранены (`Test7Fix.PatchAssembly` применяется до `AudioFix.PatchAssembly`).

### Изменённые файлы

- `SasDiag/AudioFix.cs` — новый файл, IL-патч guard.
- `SasDiag/Probe.cs` — вызов `AudioFix.PatchAssembly(loadBytes, Log)` после Test 7 Fix.
- `SasDiag/TestD.cs` — диагностический `RequestSoundTest(count)` / `RunSoundTest` (выполняется в GL-потоке после кадра; ждёт готовности мира).
- `SasDiag/GfxToggle.cs` — токен `soundtest=N` для диагностики (по умолчанию не активен).
- `SasDiag/SasDiag.csproj` — версия 0.8, versionCode 8.

## 4. Проверка

Сборка Debug (та же логика, что в Release; Release-APK не запускается на x86_64-эмуляторе из-за упаковки .NET Release/ARM-трансляции, поэтому runtime-проверка выполнена на Debug-сборке с release-подписью) на эмуляторе Android 15 x86_64 + ARM-трансляция:

1. При загрузке `salt.exe`:
   `[audio] IL patch SoundEffectInstance.Play guarded=5, guard=ProjectTower.audio.SasSoundGuard, bytes 1774592 -> 1775104`
2. Диагностический тест переполнения: `gfx_test.txt`: `soundtest=64` → 64 вызова `Sound.Play3DSound("hit", ...)` подряд.
3. Результат в `testD.log`:
   ```
   [audio] soundtest start count=64 method=True guard=True droppedBefore=0
   [audio] soundtest done count=64 droppedBefore=0 droppedAfter=32 droppedDelta=32
   ```
   То есть 32 звука запущено, 32 превышения лимита перехвачены guard-ом.
4. Процесс `:probe` продолжил работу, в logcat нет `FATAL EXCEPTION` / `InstancePlayLimitException` (fatal_hits=0), игра осталась активна.

Ограничение: на реальном Realme Neo8 и в сцене корабля/лестницы проверка не выполнялась; проверен подтверждённый аудио-лимит на эмуляторе.

## 5. APK

- Файл: `SaltAndSanctuary-v0.8-audio-limit-fix-arm64.apk`
- Размер: 23 169 044 байт
- versionCode: 8, versionName: 0.8, ABI: arm64-v8a
- Подпись: release-ключ Salt and Sanctuary Mobile, сертификат SHA-256 `e13663aecf7b1d4924e96c2d459792cbbc4a25518e3fb28f98e1705ced966a17` (v1+v2+v3)
- SHA-256 APK: `A90A29F36B0AC2F5C64ACA039ACD02282C313BB607F695658651B82CDEDAFE46`

Установка: поверх v0.7 с той же release-подписью; если установлена debug-сборка — удалить её (данные импортировать заново).
Если вылет на корабле/лестнице повторится — приложить новый `sas_report.txt`/logcat: текущий лог относится к Shivering Shore и подтверждает только аудио-лимит.
