using Android.Content;

namespace SasDiag;

// Единая система локализации мобильной оболочки (EN/RU), часть issue #10/#11.
// Язык хранится в SharedPreferences (не сбрасывается при обновлении APK), по умолчанию — EN.
static class Loc
{
    const string PrefFile = "sas_launcher", KeyLang = "lang";
    static string lang = "en";

    // [0] = English, [1] = Русский
    static readonly Dictionary<string, string[]> Table = new()
    {
        // --- Лаунчер ---
        ["launcher.play"] = new[] { "Play", "Играть" },
        ["launcher.import_data"] = new[] { "Import game data", "Импортировать данные игры" },
        ["launcher.saves"] = new[] { "Saves", "Сохранения" },
        ["launcher.report"] = new[] { "Report", "Отчёт" },
        ["launcher.language"] = new[] { "Language", "Язык" },
        ["launcher.exit"] = new[] { "Exit", "Выход" },
        ["launcher.status.data_ready"] = new[] { "Game data ready • files: {0}", "Данные игры готовы • файлов: {0}" },
        ["launcher.status.no_data"] = new[] { "Game data not found\nTap “Import game data” and select the game folder", "Данные игры не найдены\nНажмите «Импортировать данные игры» и укажите папку игры" },
        ["launcher.status.error"] = new[] { "Game data check error: ", "Ошибка проверки данных: " },
        ["launcher.toast.importing"] = new[] { "Import in progress, please wait", "Идёт импорт, подождите" },
        ["launcher.toast.import_first"] = new[] { "Import game data first", "Сначала импортируйте данные игры" },
        ["launcher.toast.import_running"] = new[] { "Import already in progress", "Импорт уже идёт" },
        ["launcher.toast.folder_err"] = new[] { "Failed to open folder picker: ", "Не удалось открыть выбор папки: " },
        ["launcher.report.title"] = new[] { "Report", "Отчёт" },
        ["launcher.report.none"] = new[] { "No report yet.", "Отчёта пока нет." },
        ["launcher.report.no_text"] = new[] { "No report.", "Отчёта нет." },
        ["launcher.report.close"] = new[] { "Close", "Закрыть" },
        ["launcher.report.save"] = new[] { "Save…", "Сохранить…" },
        ["launcher.report.saved"] = new[] { "Report saved", "Отчёт сохранён" },
        ["launcher.import.progress_title"] = new[] { "Importing game data…", "Импорт данных игры…" },
        ["launcher.import.empty"] = new[] { "No files found in selected folder", "В выбранной папке не найдено файлов" },
        ["launcher.import.error"] = new[] { "Import error: ", "Ошибка импорта: " },
        ["launcher.import.progress"] = new[] { "Import: {0} / {1} — {2}", "Импорт: {0} / {1} — {2}" },
        ["launcher.import.done"] = new[] { "Import finished: copied {0}, already present {1} (total {2})", "Импорт завершён: скопировано {0}, уже было {1} (всего {2})" },
        ["launcher.link"] = new[] { "Link: ", "Ссылка: " },
        ["launcher.footer"] = new[] { "runs the original salt.exe\ngame data is not included in the APK", "запускает оригинальный salt.exe\nданные игры в APK не входят" },
        // --- Экран «Сохранения» ---
        ["saves.title"] = new[] { "SAVES", "СОХРАНЕНИЯ" },
        ["saves.import"] = new[] { "Import Save", "Импортировать сохранение" },
        ["saves.export"] = new[] { "Export Save", "Экспортировать сохранение" },
        ["saves.backup.create"] = new[] { "Create Backup", "Создать резервную копию" },
        ["saves.backup.restore"] = new[] { "Restore Backup", "Восстановить копию" },
        ["saves.backup.delete"] = new[] { "Delete Backup", "Удалить резервную копию" },
        ["saves.back"] = new[] { "Back", "Назад" },
        ["saves.status.none"] = new[] { "No saves found", "Сохранения не найдены" },
        ["saves.status.dir"] = new[] { "Save folder: ", "Папка сохранений: " },
        ["saves.slot.line"] = new[] { "Slot {0} · {1} · {2} · {3}", "Слот {0} · {1} · {2} · {3}" },
        ["saves.slot.no_name"] = new[] { "(no name)", "(без имени)" },
        ["saves.slot.corrupt"] = new[] { "damaged: {0}", "повреждён: {0}" },
        ["saves.slot.rand"] = new[] { "rand", "rand" },
        ["saves.backups.header"] = new[] { "Backups:", "Резервные копии:" },
        ["saves.backups.none"] = new[] { "No backups", "Резервных копий нет" },
        ["saves.backup.line"] = new[] { "{0} · {1} · {2} · files: {3} · {4}", "{0} · {1} · {2} · файлов: {3} · {4}" },
        ["saves.backup.src.manual"] = new[] { "manual", "вручную" },
        ["saves.backup.src.auto_import"] = new[] { "auto (before import)", "авто (перед импортом)" },
        ["saves.backup.src.auto_restore"] = new[] { "auto (before restore)", "авто (перед восстановлением)" },
        ["saves.toast.created"] = new[] { "Backup created: {0}", "Резервная копия создана: {0}" },
        ["saves.toast.exported"] = new[] { "Exported: {0}", "Экспортировано: {0}" },
        ["saves.toast.restored"] = new[] { "Backup restored: {0}", "Копия восстановлена: {0}" },
        ["saves.toast.deleted"] = new[] { "Backup deleted: {0}", "Копия удалена: {0}" },
        ["saves.toast.import_ok"] = new[] { "Import complete: {0}", "Импорт выполнен: {0}" },
        ["saves.toast.import_fail"] = new[] { "Import failed: {0}", "Ошибка импорта: {0}" },
        ["saves.toast.export_fail"] = new[] { "Export failed: {0}", "Ошибка экспорта: {0}" },
        ["saves.toast.restore_fail"] = new[] { "Restore failed: {0}", "Ошибка восстановления: {0}" },
        ["saves.export.choose"] = new[] { "Choose a save slot to export", "Выберите слот для экспорта" },
        ["saves.restore.choose"] = new[] { "Choose a backup to restore", "Выберите копию для восстановления" },
        ["saves.delete.choose"] = new[] { "Choose a backup to delete", "Выберите копию для удаления" },
        ["saves.restore.confirm"] = new[] { "Restore backup {0}?\nCurrent saves will be replaced (an automatic backup is made first).", "Восстановить копию от {0}?\nТекущие сохранения будут заменены (перед этим создаётся автоматическая копия)." },
        ["saves.delete.confirm"] = new[] { "Delete backup {0}?", "Удалить резервную копию от {0}?" },
        ["saves.import.confirm"] = new[] { "Import the following saves?\n\n{0}\n\nExisting progress in these slots will be replaced (an automatic backup is made first).", "Импортировать сохранения?\n\n{0}\n\nСуществующий прогресс в этих слотах будет заменён (перед этим создаётся автоматическая копия)." },
        ["saves.import.line"] = new[] { "Slot {0}: {1} ({2})", "Слот {0}: {1} ({2})" },
        ["saves.common.ok"] = new[] { "OK", "ОК" },
        ["saves.common.cancel"] = new[] { "Cancel", "Отмена" },
    };

    public static string Lang => lang;

    public static void Init(Context c)
    {
        try
        {
            var p = c.GetSharedPreferences(PrefFile, FileCreationMode.Private);
            var v = p.GetString(KeyLang, "en");
            lang = (v == "ru") ? "ru" : "en";
        }
        catch { lang = "en"; }
    }

    public static void SetLang(Context c, string l)
    {
        lang = (l == "ru") ? "ru" : "en";
        try { c.GetSharedPreferences(PrefFile, FileCreationMode.Private).Edit().PutString(KeyLang, lang).Apply(); } catch { }
    }

    public static void Toggle(Context c) => SetLang(c, lang == "ru" ? "en" : "ru");

    public static string T(string key)
    {
        if (Table.TryGetValue(key, out var v)) return lang == "ru" ? v[1] : v[0];
        return key;
    }

    public static string F(string key, params object[] args)
    {
        try { return string.Format(T(key), args); }
        catch { return T(key); }
    }
}
