using System.Globalization;
using System.Text;
using Android.Content;

namespace SasDiag;

// Issue #21 P1: выбор разрешения рендеринга (1280x720 / 1600x900 / 1920x1080 / Native).
// Хранится в SharedPreferences, при запуске игры записывается в config.ini игры
// (display_width/display_height/fullscreen); native = fullscreen=2 (родное разрешение экрана).
static class DisplaySettings
{
    const string PrefFile = "sas_display";
    const string Key = "resolution";
    public const string Native = "native";
    public static readonly string[] Values = { "native", "1920x1080", "1600x900", "1280x720" };

    public static string Get(Context c)
    {
        try
        {
            var v = c.GetSharedPreferences(PrefFile, FileCreationMode.Private).GetString(Key, Native);
            return Array.IndexOf(Values, v) >= 0 ? v : Native;
        }
        catch { return Native; }
    }

    public static void Set(Context c, string v)
    {
        if (Array.IndexOf(Values, v) < 0) v = Native;
        try { c.GetSharedPreferences(PrefFile, FileCreationMode.Private).Edit().PutString(Key, v).Apply(); } catch { }
    }

    public static string Label(Context c)
    {
        return Get(c) switch
        {
            "1920x1080" => "1920×1080",
            "1600x900" => "1600×900",
            "1280x720" => "1280×720",
            _ => Loc.Lang == "ru" ? "Нативное" : "Native"
        };
    }

    public static void ApplyToGameConfig(Context c, Action<string> log)
    {
        try
        {
            string pref = Get(c);
            int w = 1920, h = 1080, fs = 2;
            if (pref != Native)
            {
                var p = pref.Split('x');
                if (p.Length == 2 && int.TryParse(p[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int ww)
                    && int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int hh))
                {
                    w = ww; h = hh; fs = 1;
                }
                else pref = Native;
            }
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Personal), "Salt and Sanctuary", "config");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "config.ini");
            var lines = File.Exists(path) ? new List<string>(File.ReadAllLines(path)) : new List<string>();
            SetLine(lines, "display_width", w.ToString(CultureInfo.InvariantCulture));
            SetLine(lines, "display_height", h.ToString(CultureInfo.InvariantCulture));
            SetLine(lines, "fullscreen", fs.ToString(CultureInfo.InvariantCulture));
            File.WriteAllLines(path, lines, new UTF8Encoding(false));
            log($"[res] выбрано '{pref}' -> {path}: display_width={w}, display_height={h}, fullscreen={fs}");
        }
        catch (Exception e)
        {
            log("[res] ошибка записи config.ini: " + e.GetType().Name + ": " + e.Message);
        }
    }

    static void SetLine(List<string> lines, string key, string value)
    {
        string prefix = key + "=";
        for (int i = 0; i < lines.Count; i++)
        {
            if (lines[i].StartsWith(prefix, StringComparison.Ordinal))
            {
                lines[i] = prefix + value;
                return;
            }
        }
        lines.Add(prefix + value);
    }
}
