# Issue #11 — импорт, экспорт и резервное копирование сохранений (v0.9)

Дата проверки: 2026-12-24.
Проверка выполнена на эмуляторе Android 15 x86_64 (`emulator-5554`) с Debug-сборкой 0.9 (versionCode 9), release-APK 0.9 подписан release-ключом для ARM64.

## 1. Исследование оригинальной системы сохранений

- На Android игра хранит сохранения в `SpecialFolder.Personal` (`files/Documents`) → `Salt and Sanctuary/savedata`. Фактический путь на устройстве:
  `/data/data/com.Imasoda.SasMobile/files/Documents/Salt and Sanctuary/savedata/`.
- Слоты: `dat0.slv` … `dat9.slv` (10 слотов, в интерфейсе показываются как слоты 1–10).
- Вместе с `.slv` может существовать необязательный файл рандомайзера `datN.rand`; он относится к тому же слоту и должен переноситься/удаляться согласованно с `.slv`.
- `.slv` — оригинальный формат игры (версия сохранения `29`): `int32 29`, далее 7-bit-prefixed UTF-8 строки (`slv|v2` или `enh|v2`), имя персонажа и данные персонажа. Файлы не перекодируются и не пересобираются — копируются байт-в-байт.
- Проверка совместимости: принимаются только `.slv` версии 29 с корректным заголовком и 7-bit-строками; файлы другой версии или повреждённые `.slv` отклоняются до замены сохранений. Оригинальные PC-сохранения того же формата (`.slv`/`.rand` или ZIP экспорта) могут быть импортированы как файлы слотов; несовместимые версии не перезаписывают текущий прогресс.
- Ограничение: проверка выполнена на Android-эмуляторе; перенос между реальными Android-устройствами и PC не проверялся на живом устройстве.

## 2. Реализация

### Изменённые/добавленные файлы

- `SasDiag/SaveManager.cs` (новый) — разбор заголовка `.slv`, список слотов, экспорт/импорт ZIP и отдельных файлов, атомарная запись, автобэкапы и откат при ошибке, резервные копии (`create/list/validate/restore/delete`).
- `SasDiag/SavesActivity.cs` (новый) — экран **Saves / Сохранения**: Import Save, Export Save, Create Backup, Restore Backup, Delete Backup, Back; SAF-выбор файлов (несколько), SAF-выбор папки для экспорта, диалоги подтверждения.
- `SasDiag/Loc.cs` (новый) — общая локализация EN/RU для лаунчера и экрана сохранений; язык в `SharedPreferences` (`sas_launcher/lang`), по умолчанию EN.
- `SasDiag/MainActivity.cs` — пункт «Saves / Сохранения» и переключатель языка «Language / Язык» с `Recreate()`.
- `SasDiag/SasDiag.csproj` — версия 0.9, versionCode 9.
- `docs/sas-issue11-report.md`, `docs/screenshots/issue11/*` — отчёт и скриншоты.

### Импорт

- Кнопка **Import Save / Импортировать сохранение** открывает системный SAF (`ACTION_OPEN_DOCUMENT`, `*/*`, `EXTRA_ALLOW_MULTIPLE`).
- Поддерживаются ZIP экспорта (с `sas_save.json`) и отдельные `datN.slv` / `datN.rand` (можно выбрать несколько файлов одного или разных слотов).
- Проверяются: имена файлов, наличие `datN.slv`, контрольные суммы и размеры из `sas_save.json`, заголовок `.slv` и версия 29.
- Перед заменой показывается подтверждение со списком слотов/имён/размеров. Перед записью при наличии текущих сохранений создаётся автоматическая копия `auto_import`.
- Запись идёт через временный файл и `File.Move(tmp, target, overwrite)`; при ошибке выполняется откат из автоматической копии. Исходные выбранные файлы не удаляются. При ошибке проверки текущие сохранения не меняются.

### Экспорт

- Выбор слота (если слотов несколько — диалог выбора), затем SAF-выбор папки (`ACTION_OPEN_DOCUMENT_TREE`) и создание ZIP через `DocumentsContract.CreateDocument`.
- ZIP: `datN.slv`, при наличии `datN.rand`, а также `sas_save.json`:
  - `format: 1`, `kind: "sas_save_export"`, `createdUtc`, `game`, `platform: "android"`, `slot`, `charName`;
  - `files[]` с `name`, `size`, `sha256` для каждого файла.
- Имя файла: `sas_save_slotN_YYYYMMDD-HHmmss.zip`.

### Резервные копии

- Расположение: внутренняя папка приложения `/data/data/com.Imasoda.SasMobile/files/save_backups/<id>/` (не удаляется при обновлении APK).
- Каждая копия: копии `datN.slv`/`datN.rand` и `meta.json`:
  `format: 1`, `id`, `createdUtc`, `source` (`manual`, `auto_import`, `auto_restore`), `files[]` (`name`, `size`, `sha256`).
- Автоматические копии создаются перед импортом (`auto_import`) и перед восстановлением (`auto_restore`); ручная — кнопкой Create Backup.
- Валидация перед восстановлением: наличие файлов, корректность заголовков `.slv`, совпадение размеров и SHA-256 с `meta.json`.
- Восстановление заменяет набор сохранений содержимым копии (атомарная запись каждого файла); при ошибке — откат из автоматической копии.
- Удаление удаляет каталог выбранной копии. В списке отображаются дата/время, размер, источник, число файлов и id.

## 3. Проверка на эмуляторе

Исходное сохранение (слот 1, «New Player»): `/data/data/com.Imasoda.SasMobile/files/Documents/Salt and Sanctuary/savedata/dat0.slv`, 14 176 байт, SHA-256 `4dac7940799542fd046eb91fa88c39194818a24ece7a91a39e926c789e5fdfc8`.

| Проверка | Действие | Результат |
|---|---|---|
| EN-интерфейс | Лаунчер и Saves в EN | Пункты меню и экран Saves на английском (`01_launcher_en.png`, `02_saves_en.png`) |
| Ручная копия | Create Backup | Создана `20261224-201820`, `source=manual`, файл 14 176 байт, SHA-256 совпадает; показана в списке (`03_backup_created.png`) |
| Экспорт | Export Save → SAF-папка | Создан `sas_save_slot1_20261224-202114.zip` (748 байт); внутри `dat0.slv` (SHA-256 `4dac…`) и `sas_save.json` с корректными size/sha256 (`04_export_picker.png`, `05_export_done.png`) |
| Импорт | Выбор ZIP через SAF → подтверждение → OK | Копия `auto_import` `20261224-202234` создана; импорт выполнен, слот 1 «New Player»; содержимое `.slv` не изменилось (`06_import_picker.png`, `07_import_confirm.png`, `08_import_done.png`) |
| Восстановление | Текущий `dat0.slv` изменён (дописан байт: 14 178 байт, SHA-256 `5be71d…`), затем Restore Backup → копия `20261224-201820` → OK | Создана `auto_restore` `20261224-204623` с изменённым файлом; `dat0.slv` восстановлен: 14 176 байт, SHA-256 `4dac…`; тост «Backup restored: 20261224-201820» (`09_restore_done.png`) |
| Удаление | Delete Backup → копия `20261224-204623` (`auto_restore`) → OK | Каталог `20261224-204623` удалён; остались `20261224-201820` и `20261224-202234` (`10_delete_done.png`) |
| RU-интерфейс | Language: Русский в лаунчере → открыть «Сохранения» | Лаунчер полностью на русском (`11_launcher_ru.png`), экран «СОХРАНЕНИЯ» и все 6 пунктов меню на русском, статус слота на русском (`12_saves_ru.png`) |

## 4. Сборка и совместимость

- Сборка: `dotnet publish -c Release` (net10.0-android, RuntimeIdentifier android-arm64), zipalign 4, подпись release-ключом Salt and Sanctuary Mobile (alias `salt`, RSA 4096, схемы v1+v2+v3).
- Файл: `SaltAndSanctuary-v0.9-saves-arm64.apk`, 23 181 332 байта, versionCode 9, versionName 0.9, ABI arm64-v8a.
- Сертификат: SHA-256 `e13663aecf7b1d4924e96c2d459792cbbc4a25518e3fb28f98e1705ced966a17` — тот же, что у v0.7/v0.8, установка поверх release-сборок без потери данных.
- SHA-256 APK: `B6FD3F37BD898AF8089954A9FD46C11A31CACE21DE62579EF07F33F91FD82BEC`.
- Release: https://github.com/Xsenoxsogolik/SaltAndSanctuaryMobile/releases/tag/v0.9
- Совместимость: изменения не затрагивают `salt.exe`, Test E (terrain), Test 7 Fix, AudioFix issue #14, виртуальное управление и локализацию лаунчера; версия 0.9 включает все предыдущие исправления ветки `graphics-debug`.

## 5. Ограничения проверки

- Runtime-проверка выполнена на эмуляторе, не на физическом Realme Neo8.
- Не проводилось отдельного fault-injection теста с повреждённым архивом/копией через UI; проверка целостности реализована в `SaveManager.ValidateBackup` и `SaveManager.ParseImport` (size/sha256/заголовок/версия) и выполняется до замены сохранений. Позитивный сценарий восстановления проверен после изменения текущего сохранения.
