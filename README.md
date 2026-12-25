# Salt and Sanctuary Mobile

Android ARM64-порт (лаунчер) для запуска вашей собственной копии **Salt and Sanctuary**
(`salt.exe` + `Content/`) на Android через **.NET 10 + MonoGame.Framework.Android 3.8.6.1**.

> В репозитории и APK нет файлов игры. Пользователь импортирует свою купленную копию игры
> через системный выбор папки. Не загружайте `salt.exe`, ассеты, сохранения и ключи в репозиторий.

## Скачать

Актуальный релиз: **[v0.20](https://github.com/Xsenoxsogolik/SaltAndSanctuaryMobile/releases/tag/v0.20)**
(APK, arm64-v8a, release-подпись).

Все версии: [Releases](https://github.com/Xsenoxsogolik/SaltAndSanctuaryMobile/releases).
Состояние проекта и ограничения: [`STATUS.md`](STATUS.md).

## Возможности

- запуск игры из вашей копии через файловый `ContentManager` (`files/input`);
- импорт данных игры и работа с сохранениями через SAF;
- сенсорное управление: виртуальный стик, боевые кнопки, быстрые слоты `Q`/`E`,
  переключение хвата `2H`, контекстные действия, диалоги, подтверждения и уведомления о подборе;
- перенос раскладки и размера кнопок (редактор открывается из лаунчера);
- поддержка физического геймпада (Bluetooth/USB);
- исправления рендеринга: полный `DrawGame` с небом и фоновыми слоями, коррекция насыщенности фона;
- музыка и звук: патч путей треков для Android;
- полноэкранный Immersive Mode (скрытие системных панелей);
- диагностический отчёт `report.txt` и экспорт отчёта.

## Управление

| Действие | Сенсор | Геймпад |
|---|---|---|
| Движение | левый стик | левый стик |
| Лёгкая / тяжёлая атака | `X` / `Y` | `X` / `Y` |
| Перекат / блок | `RT` / `LT` | `RT` / `LT` |
| Прыжок / подтвердить | `A` | `A` |
| Лечение / предмет | `RB` | `RB` |
| Инвентарь / пауза | `≡` / `B` | `Start` / `B` |
| Быстрый слот | `Q` / `E` | — |
| Двуручный хват | `2H` | — |

Раскладку можно изменить в лаунчере: **«Настроить управление»**.

## Сборка

Требования: .NET 10 SDK, Android SDK (platform 35/36), JDK 17, MonoGame.Framework.Android 3.8.6.1.

```powershell
dotnet clean SasDiag/SasDiag.csproj -c Release -r android-arm64
dotnet publish SasDiag/SasDiag.csproj -c Release -r android-arm64 -p:AndroidPackageFormat=apk
```

Для рабочего APK важна **чистая** сборка: `lib/arm64-v8a/libxamarin-app.so` должен быть
1 053 152 байта (иначе возможен `UnsatisfiedLinkError` при запуске). APK подписывается release-ключом
вне репозитория; `artifacts/` и `bin/`, `obj/` в git не входят.

## Структура репозитория

- `SasDiag/` — Android-проект (`com.Imasoda.SasMobile`): лаунчер, `ProbeActivity`/`Probe.cs`,
  сенсорный оверлей и контекстное управление, виртуальный геймпад, сохранения, музыка,
  полноэкранный режим, диагностика.
- `SasDiag/Assets/` — PNG-кнопки, контекстные панели и OpenGL-шейдеры `fx/*.fixed`.
- `docs/` — отчёты по задачам и диагностике, см. [`docs/README.md`](docs/README.md).
- `.github/workflows/` — сборочные workflow.
- `src/RuntimeProbe/` — ранний Stage 0 probe (оставлен для истории).

## Статус

Проект играбелен; открытые задачи и известные ограничения перечислены в [`STATUS.md`](STATUS.md)
и в [Issues](https://github.com/Xsenoxsogolik/SaltAndSanctuaryMobile/issues).
Часть сценариев проверена только на эмуляторе; проверка на реальном ARM64-устройстве
для последних сборок не выполнялась.
