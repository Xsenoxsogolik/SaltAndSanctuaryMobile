using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;

namespace SasDiag;

// ТЕСТ B (ветка graphics-debug): независимые переключатели слоёв/подсистем
// отрисовки SimpleDrawGame без правки файлов игры. Управление — файлом-командой
// Report.Dir(ctx)/gfx_test.txt (токены через пробел):
//   hide=5,6,7  — скрыть слои карты (0..19) через опустошение chunk.layer[i]
//   only=5      — оставить видимым только указанный слой (остальные 0..19 скрыть)
//   glow=0      — отключить аддитивный glow (GlowMgr.list[].glow -> пустой массив)
//   atmo=0      — отключить атмосферные точки (DotsMgr alphas -> 0)
//   dump=1      — однократно выгрузить диагностику слоёв/текстур в report.txt и PNG
// Пусто/«base» — всё включено.
static class GfxToggle
{
    const BindingFlags Inst = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    const BindingFlags Stat = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;

    static Type tMapMgr, tMap;
    static object lastMap;
    static Array lastChunk;
    static readonly Dictionary<(int, int), int[]>[] saved = Enumerable.Range(0, 20)
        .Select(_ => new Dictionary<(int, int), int[]>()).ToArray();

    static bool glowOff;
    static object[] origGlowArr;
    static int[] origGlowTotals;
    static bool atmoApplied;
    static float[] origAtmo;
    static float[] lastSetAtmo;
    static bool pendingApply;
    static bool dumpPending;
    static string curMode = null;
    static string appliedMode = null;
    static HashSet<int> curHidden = new();
    static bool curGlowOff, curAtmoOff;
    static DateTime lastFileRead = DateTime.MinValue;

    public static void Tick(Android.Content.Context ctx)
    {
        try
        {
            if (tMapMgr == null)
            {
                tMapMgr = GameBridge.FindGameType("ProjectTower.map.MapMgr") ?? GameBridge.FindSimpleType("MapMgr");
                tMap = GameBridge.FindGameType("MapEdit.map.Map") ?? GameBridge.FindSimpleType("Map");
            }
            if (tMapMgr == null) return;

            if ((DateTime.UtcNow - lastFileRead).TotalMilliseconds >= 300)
            {
                lastFileRead = DateTime.UtcNow;
                string m = "";
                try
                {
                    var path = Path.Combine(Report.Dir(ctx), "gfx_test.txt");
                    if (File.Exists(path)) m = File.ReadAllText(path).Trim();
                }
                catch { }
                if (m != curMode)
                {
                    curMode = m;
                    ParseMode(m, ctx);
                }
            }

            if (pendingApply)
            {
                bool layersDone = ApplyLayers(curHidden);
                bool glowDone = ApplyGlow(curGlowOff);
                bool atmoDone = ApplyAtmo(curAtmoOff);
                if (layersDone && glowDone && atmoDone)
                {
                    pendingApply = false;
                    appliedMode = curMode;
                    Report.Add(ctx, "[testB] применено: hidden=[" + string.Join(",", curHidden.OrderBy(x => x)) + "] glowOff=" + curGlowOff + " atmoOff=" + curAtmoOff);
                    if (dumpPending)
                    {
                        dumpPending = false;
                        try { Dump(ctx, curHidden); } catch (Exception e) { Report.Add(ctx, "[testB] dump ошибка: " + e.Message); }
                    }
                }
            }
        }
        catch (Exception e) { Report.Add(ctx, "[testB] ошибка: " + e.GetType().Name + ": " + e.Message); }
    }

    static void ParseMode(string mode, Android.Content.Context ctx)
    {
        var hs = new HashSet<int>();
        bool glowOn = true, atmoOn = true, wantDump = false;
        string norm = mode.Replace('\n', ' ').Replace('\r', ' ').Replace(';', ' ').Trim();
        foreach (var tok in norm.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (tok.Equals("base", StringComparison.OrdinalIgnoreCase) || tok.Equals("reset", StringComparison.OrdinalIgnoreCase)) continue;
            if (tok.Equals("dump", StringComparison.OrdinalIgnoreCase) || tok.StartsWith("dump=", StringComparison.OrdinalIgnoreCase)) { wantDump = true; continue; }
            int eq = tok.IndexOf('=');
            if (eq <= 0) continue;
            string k = tok.Substring(0, eq).Trim().ToLowerInvariant();
            string v = tok.Substring(eq + 1).Trim();
            if (k == "hide" || k == "only")
            {
                var nums = new List<int>();
                foreach (var part in v.Split(',')) if (int.TryParse(part.Trim(), out int n) && n >= 0 && n < 20) nums.Add(n);
                if (k == "hide") foreach (var n in nums) hs.Add(n);
                else for (int i = 0; i < 20; i++) if (!nums.Contains(i)) hs.Add(i);
            }
            else if (k == "glow") glowOn = !(v == "0" || v.Equals("off", StringComparison.OrdinalIgnoreCase));
            else if (k == "atmo" || k == "dots") atmoOn = !(v == "0" || v.Equals("off", StringComparison.OrdinalIgnoreCase));
        }
        curHidden = hs;
        curGlowOff = !glowOn;
        curAtmoOff = !atmoOn;
        pendingApply = true;
        if (wantDump) dumpPending = true;
        Report.Add(ctx, "[testB] mode=[" + norm + "]");
    }

    static object GetStaticField(Type t, string name)
    {
        if (t == null) return null;
        var f = t.GetField(name, Stat);
        return f?.GetValue(null);
    }

    static object GetField(object o, string name)
    {
        if (o == null) return null;
        var t = o.GetType();
        while (t != null)
        {
            var f = t.GetField(name, Inst | Stat | BindingFlags.DeclaredOnly);
            if (f != null) return f.GetValue(o);
            t = t.BaseType;
        }
        return null;
    }

    static bool ApplyLayers(HashSet<int> hidden)
    {
        try
        {
            var map = GetStaticField(tMapMgr, "map");
            if (map == null) return false;
            var grid = GetField(map, "mapGrid");
            if (grid == null) return false;
            bool needsUpdate = GetField(grid, "needsUpdate") is bool b && b;
            var chunk = GetField(grid, "chunk") as Array;
            if (chunk == null || needsUpdate) return false; // ждём, пока MapGrid.Create построит chunk
            if (!ReferenceEquals(map, lastMap) || !ReferenceEquals(chunk, lastChunk))
            {
                lastMap = map;
                lastChunk = chunk;
                for (int i = 0; i < 20; i++) saved[i].Clear();
            }
            var elemType = chunk.GetType().GetElementType();
            var layerField = elemType.GetField("layer");
            int n0 = chunk.GetLength(0), n1 = chunk.GetLength(1);
            for (int j = 0; j < n0; j++)
            {
                for (int k = 0; k < n1; k++)
                {
                    var boxed = chunk.GetValue(j, k);
                    var layers = layerField.GetValue(boxed) as int[][];
                    if (layers == null) continue;
                    var key = (j, k);
                    int lim = Math.Min(20, layers.Length);
                    for (int i = 0; i < lim; i++)
                    {
                        if (hidden.Contains(i))
                        {
                            if (layers[i] != null && layers[i].Length > 0)
                            {
                                if (!saved[i].ContainsKey(key)) saved[i][key] = layers[i];
                                layers[i] = Array.Empty<int>();
                            }
                        }
                        else if (saved[i].TryGetValue(key, out var orig))
                        {
                            layers[i] = orig;
                            saved[i].Remove(key);
                        }
                    }
                }
            }
            return true;
        }
        catch { return false; }
    }

    static bool ApplyGlow(bool off)
    {
        try
        {
            if (off == glowOff) return true;
            var glow = GetStaticField(tMapMgr, "glowMgr");
            if (glow == null) return !off;
            var list = GetField(glow, "list") as Array;
            if (list == null) return !off;
            if (off)
            {
                origGlowArr = new object[list.Length];
                origGlowTotals = new int[list.Length];
                for (int i = 0; i < list.Length; i++)
                {
                    var gl = list.GetValue(i);
                    if (gl == null) continue;
                    var gt = gl.GetType();
                    var gf = gt.GetField("glow", Inst);
                    var tf = gt.GetField("totalGlows", Inst);
                    if (gf == null) continue;
                    var arr = gf.GetValue(gl);
                    origGlowArr[i] = arr;
                    origGlowTotals[i] = tf != null ? (int)tf.GetValue(gl) : 0;
                    var et = arr.GetType().GetElementType();
                    gf.SetValue(gl, Array.CreateInstance(et, 0));
                    tf?.SetValue(gl, 0);
                }
                glowOff = true;
            }
            else
            {
                for (int i = 0; i < list.Length; i++)
                {
                    var gl = list.GetValue(i);
                    if (gl == null || origGlowArr == null || origGlowArr[i] == null) continue;
                    var gt = gl.GetType();
                    gt.GetField("glow", Inst)?.SetValue(gl, origGlowArr[i]);
                    gt.GetField("totalGlows", Inst)?.SetValue(gl, origGlowTotals[i]);
                }
                glowOff = false;
            }
            return true;
        }
        catch { return false; }
    }

    static bool ApplyAtmo(bool off)
    {
        try
        {
            if (!off && !atmoApplied) return true;
            var p = GameBridge.MainPlayer();
            if (p == null) return false;
            var cam = GetField(p, "camMgr");
            var dots = GetField(cam, "dotsMgr");
            if (dots == null) return false;
            var dt = dots.GetType();
            var names = new[] { "snowAlpha", "dotsAlpha", "rainAlpha", "leavesAlpha" };
            if (off)
            {
                if (origAtmo == null)
                {
                    origAtmo = new float[names.Length];
                    for (int i = 0; i < names.Length; i++) origAtmo[i] = Convert.ToSingle(dt.GetField(names[i], Inst)?.GetValue(dots) ?? 0f);
                }
                for (int i = 0; i < names.Length; i++) dt.GetField(names[i], Inst)?.SetValue(dots, 0f);
                atmoApplied = true;
            }
            else
            {
                for (int i = 0; i < names.Length; i++) dt.GetField(names[i], Inst)?.SetValue(dots, origAtmo != null ? origAtmo[i] : 0f);
                atmoApplied = false;
                origAtmo = null;
            }
            return true;
        }
        catch { return false; }
    }

    static void Dump(Android.Content.Context ctx, HashSet<int> hidden)
    {
        var map = GetStaticField(tMapMgr, "map");
        if (map == null) { Report.Add(ctx, "[testB] dump: map=null"); return; }
        var texArr = GetStaticField(GameBridge.FindGameType("ProjectTower.texturesheet.Textures") ?? GameBridge.FindSimpleType("Textures"), "tex") as Array;
        var layers = GetField(map, "layer") as Array;
        if (layers == null) { Report.Add(ctx, "[testB] dump: layer=null"); return; }
        Report.Add(ctx, "[testB] dump: layers=" + layers.Length + " hidden=[" + string.Join(",", hidden.OrderBy(x => x)) + "] texCount=" + (texArr?.Length ?? 0));
        string extDir = null;
        try { extDir = ctx.GetExternalFilesDir(null)?.AbsolutePath; } catch { }
        if (extDir != null) { try { Directory.CreateDirectory(Path.Combine(extDir, "texdiag")); } catch { } }
        int dumpedPng = 0;
        for (int i = 0; i < layers.Length; i++)
        {
            var layer = layers.GetValue(i);
            if (layer == null) continue;
            var segs = GetField(layer, "seg") as Array;
            if (segs == null || segs.Length == 0) { Report.Add(ctx, "[testB] L" + i + ": segs=0 depth=" + GetField(layer, "depth")); continue; }
            var counts = new Dictionary<int, int>();
            foreach (var s in segs)
            {
                if (s == null) continue;
                int ti = Convert.ToInt32(GetField(s, "textureIdx") ?? -1);
                if (ti < 0) continue;
                counts.TryGetValue(ti, out int c); counts[ti] = c + 1;
            }
            Report.Add(ctx, "[testB] L" + i + ": segs=" + segs.Length + " depth=" + GetField(layer, "depth") + " distinctTex=" + counts.Count + " hidden=" + hidden.Contains(i));
            int shown = 0;
            foreach (var kv in counts.OrderByDescending(x => x.Value))
            {
                if (shown >= 12) break;
                shown++;
                int idx = kv.Key;
                var xt = texArr != null && idx < texArr.Length ? texArr.GetValue(idx) : null;
                if (xt == null) { Report.Add(ctx, "[tex] L" + i + " idx=" + idx + " count=" + kv.Value + " XTexture=null"); continue; }
                var xtT = xt.GetType();
                var tex = xtT.GetField("texture", Inst)?.GetValue(xt);
                bool isLoaded = xtT.GetField("isLoaded", Inst)?.GetValue(xt) is bool il && il;
                bool isLoading = xtT.GetField("isLoading", Inst)?.GetValue(xt) is bool ing && ing;
                string name = xtT.GetField("name", Inst)?.GetValue(xt) as string;
                int xtype = Convert.ToInt32(xtT.GetField("type", Inst)?.GetValue(xt) ?? -1);
                string dims = "null", fmt = "-", texObj = "null", alpha = "?";
                if (tex != null)
                {
                    var tt = tex.GetType();
                    try { dims = tt.GetProperty("Width")?.GetValue(tex) + "x" + tt.GetProperty("Height")?.GetValue(tex); } catch { }
                    try { fmt = tt.GetProperty("Format")?.GetValue(tex)?.ToString() ?? tt.GetField("Format")?.GetValue(tex)?.ToString() ?? "?"; } catch { }
                    texObj = tt.Name + "@" + RuntimeHelpers.GetHashCode(tex).ToString("X8");
                    alpha = (fmt != "?" && fmt != "Bgr565" && fmt != "Bgr24" && fmt != "Rgb24" && fmt != "Dxt1") ? "likely" : "unknown";
                }
                Report.Add(ctx, "[tex] L" + i + " idx=" + idx + " count=" + kv.Value + " name=" + name + " xtype=" + xtype + " isLoaded=" + isLoaded + " isLoading=" + isLoading + " tex=" + texObj + " dims=" + dims + " fmt=" + fmt + " alpha=" + alpha);
            }
        }
    }
}
