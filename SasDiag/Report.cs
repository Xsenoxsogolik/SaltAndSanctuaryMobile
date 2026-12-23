namespace SasDiag;

static class Report
{
    // Данные игры ищем в доступной пользователю внешней папке приложения
    // (/sdcard/Android/data/com.Imasoda.SasMobile/files/input), иначе — во внутренней.
    public static string Dir(Android.Content.Context c)
    {
        var ext = c.GetExternalFilesDir(null)?.AbsolutePath;
        if (ext != null && File.Exists(Path.Combine(ext, "input", "salt.exe"))) return ext;
        var inner = c.FilesDir.AbsolutePath;
        if (File.Exists(Path.Combine(inner, "input", "salt.exe"))) return inner;
        return ext ?? inner;
    }

    public static string File_(Android.Content.Context c) => Path.Combine(Dir(c), "report.txt");

    public static string Input(Android.Content.Context c)
    {
        var p = Path.Combine(Dir(c), "input");
        Directory.CreateDirectory(p);
        return p;
    }

    static readonly object Lock = new();
    // Пишем сразу на диск: отчёт сохранится, даже если процесс упадёт.
    public static void Add(Android.Content.Context c, string line)
    {
        lock (Lock)
        {
            try { File.AppendAllText(File_(c), line + "\n"); } catch { }
        }
    }
}
