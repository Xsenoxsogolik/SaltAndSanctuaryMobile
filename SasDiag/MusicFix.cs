using System.Reflection;
using System.Runtime.CompilerServices;
using Android.App;
using Android.Content;
using Android.Net;
using Android.OS;

namespace SasDiag;

// Исправление музыки на Android: MonoGame Android играет Song через AssetManager.OpenFd(_filePath),
// т.е. только файлы внутри APK. У нас музыка лежит в files/input/Content/sfx/music/*.wma.
// Патчим каждому Song путь на "file:///.../input/Content/..." — Song.Play тогда вызывает
// MediaPlayer.SetDataSource(file://...) и музыка играет; оригинальный код игры не меняется.
static class MusicFix
{
    static bool inited, ready;
    public static string Err;
    public static bool Ready => ready;

    static FieldInfo fFilePath;     // Song._filePath
    static object songStatic, mediaStatic;   // Song._androidPlayer, MediaPlayer._androidPlayer

    public static void Init(string inputDir)
    {
        if (inited) return;
        inited = true;
        try
        {
            var asm = typeof(Microsoft.Xna.Framework.Media.Song).Assembly;
            fFilePath = typeof(Microsoft.Xna.Framework.Media.Song).GetField("_filePath", BindingFlags.NonPublic | BindingFlags.Instance);
            if (fFilePath == null) { Err = "Song._filePath not found"; return; }

            var tSong = typeof(Microsoft.Xna.Framework.Media.Song);
            var tMp = typeof(Microsoft.Xna.Framework.Media.MediaPlayer);
            songStatic = tSong.GetField("_androidPlayer", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null);
            mediaStatic = tMp.GetField("_androidPlayer", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null);

            Apply();
            ready = true;
        }
        catch (Exception e) { Err = e.GetType().Name + ": " + e.Message; ready = false; }
    }

    public static void Apply()
    {
        if (!ready) return;
        try
        {
            var p = GameBridge.MainPlayer();
            // Ищем объекты Song по всей игре через рефлексию по известным полям сложно; вместо этого
            // просматриваем все Song, которые реально создала игра: их держит Music.musicSnd и Sound.sndMgr.
            int fixedCnt = 0;
            foreach (var root in Roots())
                fixedCnt += PatchTree(root, 0, new HashSet<object>(ReferenceEqualityComparer.Instance));
            if (fixedCnt > 0) Report.Add(_ctx, $"[music] пропатчено путей Song: {fixedCnt}");
        }
        catch (Exception e) { Report.Add(_ctx, "[music] ошибка Apply: " + e.Message); }
    }

    static Context _ctx;
    public static void Attach(Context ctx) => _ctx = ctx;

    static IEnumerable<object> Roots()
    {
        var list = new List<object>();
        try
        {
            var tSnd = GameBridge.FindGameType("ProjectTower.audio.Sound");
            var sm = tSnd?.GetField("sndMgr", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null);
            if (sm != null) list.Add(sm);
            var tMusic = GameBridge.FindGameType("ProjectTower.audio.Music");
            var mb = tMusic?.GetField("musicSnd", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
            if (mb != null) list.Add(mb);
            var mb2 = tMusic?.GetField("sndMgr", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null);
            if (mb2 != null) list.Add(mb2);
        }
        catch { }
        return list;
    }
    static int PatchTree(object o, int depth, HashSet<object> seen)
    {
        if (o == null || depth > 4 || !seen.Add(o)) return 0;
        int n = 0;
        var t = o.GetType();
        if (o is Microsoft.Xna.Framework.Media.Song s) { if (FixSong(s)) n++; return 1; }
        if (o is string || o is ValueType) return 0;
        if (o is Array arr)
        {
            foreach (var e in arr) n += PatchTree(e, depth + 1, seen);
            return n;
        }
        if (t.FullName != null && (t.FullName.StartsWith("AudioEdit") || t.FullName.StartsWith("ProjectTower.audio") || t.FullName.StartsWith("Microsoft.Xna.Framework.Media")))
        {
            foreach (var f in t.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
            {
                if (f.FieldType == typeof(Microsoft.Xna.Framework.Media.Song)) { if (FixSong((Microsoft.Xna.Framework.Media.Song)f.GetValue(o))) n++; }
                else if (!f.FieldType.IsPrimitive && f.FieldType != typeof(string) && !f.FieldType.IsEnum && !f.FieldType.IsValueType)
                    n += PatchTree(f.GetValue(o), depth + 1, seen);
            }
        }
        return n;
    }

    static bool FixSong(Microsoft.Xna.Framework.Media.Song song)
    {
        try
        {
            string path = fFilePath.GetValue(song) as string;
            if (string.IsNullOrEmpty(path) || path.StartsWith("file://")) return false;
            string input = Report.Input(_ctx);
            string full = Path.Combine(input, path.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(full)) return false;
            fFilePath.SetValue(song, "file://" + full.Replace('\\', '/'));
            return true;
        }
        catch { return false; }
    }
}
