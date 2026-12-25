using System.Diagnostics;
using System.Globalization;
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

    // --- Test C (issue #3): фильтрация отрисовки слоя 5 без изменения mapGrid ---
    static int curL5HideTex = -1;
    static int curL5OnlyTex = -1;
    static HashSet<int> curL5HideSegs = new();
    static bool? curSimple = null;
static object l5MapRef, l5LayerRef;
static Array origL5Segs, filteredL5Segs;
static List<int> l5AllTexIdx;
static readonly Dictionary<int, bool> l5TexOrigLoaded = new();
static readonly Dictionary<int, bool> l5TexOrigLoading = new();
static readonly Dictionary<int, object> l5SegObjs = new();
static readonly Dictionary<int, bool> l5SegOrigHas = new();
static readonly Dictionary<int, float> l5SegOrigTLX = new();
static readonly Dictionary<int, float> l5SegOrigTLY = new();
static readonly Dictionary<int, float> l5SegOrigBRX = new();
static readonly Dictionary<int, float> l5SegOrigBRY = new();
static string l5PrevLoggedSig, l5SegSig;
static bool segDumpPending, l5DumpPending;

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

            RenderFix.Tick(ctx);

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
                bool l5Done = ApplyLayer5(ctx);
                bool simpleDone = ApplySimple(ctx);
                if (layersDone && glowDone && atmoDone && l5Done && simpleDone)
                {
                    pendingApply = false;
                    appliedMode = curMode;
                    Report.Add(ctx, "[testC] применено: mode=[" + curMode + "] hidden=[" + string.Join(",", curHidden.OrderBy(x => x)) + "] glowOff=" + curGlowOff + " atmoOff=" + curAtmoOff + " l5hideTex=" + curL5HideTex + " l5onlyTex=" + curL5OnlyTex + " l5hideSegs=[" + string.Join(",", curL5HideSegs.OrderBy(x => x)) + "] simple=" + curSimple);
                    if (dumpPending)
                    {
                        dumpPending = false;
                        try { Dump(ctx, curHidden); } catch (Exception e) { Report.Add(ctx, "[testB] dump ошибка: " + e.Message); }
                    }
                    if (l5DumpPending) { l5DumpPending = false; try { DumpL5(ctx); } catch (Exception e) { Report.Add(ctx, "[testC] l5dump ошибка: " + e.Message); } }
                    if (segDumpPending) { segDumpPending = false; try { DumpSegs(ctx); } catch (Exception e) { Report.Add(ctx, "[testC] segdump ошибка: " + e.Message); } }
                }
            }
        }
        catch (Exception e) { Report.Add(ctx, "[testB] ошибка: " + e.GetType().Name + ": " + e.Message); }
    }

    static void ParseMode(string mode, Android.Content.Context ctx)
    {
        var hs = new HashSet<int>();
        bool glowOn = true, atmoOn = true, wantDump = false;
        int l5hide = -1, l5only = -1;
        var l5hideSegs = new HashSet<int>();
        bool? simple = null;
        bool? compat = null;
        bool wantSegDump = false, wantL5Dump = false, wantRtDump = false;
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
            else if (k == "l5hide" || k == "l5notex" || k == "l5texhide") { int.TryParse(v, out l5hide); }
            else if (k == "l5only" || k == "l5texonly") { int.TryParse(v, out l5only); }
            else if (k == "l5seghide" || k == "l5segnot")
            {
                foreach (var part in v.Split(',')) if (int.TryParse(part.Trim(), out int n) && n >= 0) l5hideSegs.Add(n);
            }
            else if (k == "simple") simple = !(v == "0" || v.Equals("off", StringComparison.OrdinalIgnoreCase) || v.Equals("false", StringComparison.OrdinalIgnoreCase));
            else if (k == "teste") compat = !(v == "0" || v.Equals("off", StringComparison.OrdinalIgnoreCase) || v.Equals("false", StringComparison.OrdinalIgnoreCase));
            else if (k == "segdump") wantSegDump = true;
            else if (k == "l5dump") wantL5Dump = true;
            else if (k == "rtdump" || k == "testd" || k == "rt") wantRtDump = true;
            else if (k == "soundtest") { if (int.TryParse(v, out int stc) && stc > 0) { TestD.RequestSoundTest(stc); Report.Add(ctx, "[audio] soundtest запрошен: " + stc); } }
        }
        curHidden = hs;
        curGlowOff = !glowOn;
        curAtmoOff = !atmoOn;
        curL5HideTex = l5hide;
        curL5OnlyTex = l5only;
        curL5HideSegs = l5hideSegs;
        curSimple = simple;
        pendingApply = true;
        if (wantDump) dumpPending = true;
        if (wantL5Dump) l5DumpPending = true;
        if (wantSegDump) segDumpPending = true;
        Report.Add(ctx, "[testC] mode=[" + norm + "]");
        if (wantRtDump)
        {
            TestD.RequestCapture();
            Report.Add(ctx, "[testD] rtdump запрошен (обработка в GL-потоке после кадра)");
        }
        if (compat.HasValue)
        {
            TestD.RequestCompat(compat.Value);
            Report.Add(ctx, "[teste] запрошена подмена detailBloomTintEffect -> " + (compat.Value ? "fx/teste_compat" : "оригинал"));
        }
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

    static Type tDebugMgr;
    static string l5Sig = null;

    // Test C: фильтрация отрисовки слоя 5 через подмену ссылки layer[5].seg на массив той же длины
    // с null в отфильтрованных позициях (Map.Draw/Water.Update/entityMgr.Draw пропускают seg == null).
    // mapGrid и оригинальные Seg не изменяются.
    static bool ApplyLayer5(Android.Content.Context ctx)
    {
        try
        {
            var map = GetStaticField(tMapMgr, "map");
            if (map == null) return false;
            var layers = GetField(map, "layer") as Array;
            if (layers == null || layers.Length <= 5) return false;
            var layer5 = layers.GetValue(5);
            if (layer5 == null) return false;
            var segField = layer5.GetType().GetField("seg", Inst);
            if (segField == null) return false;
            if (!ReferenceEquals(l5LayerRef, layer5))
            {
                l5LayerRef = layer5;
                l5MapRef = map;
                origL5Segs = segField.GetValue(layer5) as Array;
                filteredL5Segs = null;
                l5AllTexIdx = null;
                l5Sig = null;
                l5PrevLoggedSig = null;
                l5SegSig = null;
            }
            // ВАЖНО: layer[5].seg не подменяем и не обнуляем — иначе ломается игровая логика
            // (Platform.CheckLand/CheckPlatform читают Seg без null-check). Скрываем только отрисовку:
            // у выбранных XTexture ставим isLoaded=false, isLoading=true — Map.Draw пропускает сегменты
            // по xTexture.IsLoaded(), а логика продолжает видеть оригинальные сегменты.
            var texArr = GetStaticField(GameBridge.FindGameType("ProjectTower.texturesheet.Textures") ?? GameBridge.FindSimpleType("Textures"), "tex") as Array;
            if (texArr == null || origL5Segs == null) return false;
            if (l5AllTexIdx == null)
            {
                var set = new SortedSet<int>();
                for (int i = 0; i < origL5Segs.Length; i++)
                {
                    var seg = origL5Segs.GetValue(i);
                    if (seg == null) continue;
                    int ti = Convert.ToInt32(GetField(seg, "textureIdx") ?? -1);
                    if (ti >= 0 && ti < texArr.Length) set.Add(ti);
                }
                l5AllTexIdx = set.ToList();
            }
            bool active = curL5HideTex >= 0 || curL5OnlyTex >= 0;
            var wantHidden = new HashSet<int>();
            if (active)
            {
                if (curL5OnlyTex >= 0)
                    foreach (var ti in l5AllTexIdx) if (ti != curL5OnlyTex) wantHidden.Add(ti);
                if (curL5HideTex >= 0) wantHidden.Add(curL5HideTex);
            }
            string sig = string.Join(",", wantHidden.OrderBy(x => x));
            if (sig == l5Sig) return true;
            l5Sig = sig;
            var changed = new List<int>();
            foreach (var ti in l5AllTexIdx)
            {
                var xt = texArr.GetValue(ti);
                if (xt == null) continue;
                var t = xt.GetType();
                var fLoaded = t.GetField("isLoaded", Inst);
                var fLoading = t.GetField("isLoading", Inst);
                if (fLoaded == null || fLoading == null) continue;
                bool hidden = wantHidden.Contains(ti);
                bool wasHidden = l5TexOrigLoaded.ContainsKey(ti);
                if (hidden && !wasHidden)
                {
                    l5TexOrigLoaded[ti] = fLoaded.GetValue(xt) is bool b && b;
                    l5TexOrigLoading[ti] = fLoading.GetValue(xt) is bool b2 && b2;
                    fLoaded.SetValue(xt, false);
                    fLoading.SetValue(xt, true);
                    changed.Add(ti);
                }
                else if (!hidden && wasHidden)
                {
                    fLoaded.SetValue(xt, l5TexOrigLoaded[ti]);
                    fLoading.SetValue(xt, l5TexOrigLoading[ti]);
                    l5TexOrigLoaded.Remove(ti);
                    l5TexOrigLoading.Remove(ti);
                    changed.Add(ti);
                }
            }
            if (changed.Count > 0 || sig != l5PrevLoggedSig)
            {
                l5PrevLoggedSig = sig;
                Report.Add(ctx, "[testC] L5 tex-vis: hideTex=" + curL5HideTex + " onlyTex=" + curL5OnlyTex + " hiddenHeads=[" + string.Join(",", wantHidden.OrderBy(x => x)) + "] changed=" + changed.Count + " keptTextures=" + (l5AllTexIdx.Count - wantHidden.Count) + " totalTextures=" + l5AllTexIdx.Count);
            }
            var segSig = string.Join(",", curL5HideSegs.OrderBy(x => x));
            if (segSig != l5SegSig)
            {
                l5SegSig = segSig;
                foreach (var idx in l5SegObjs.Keys.ToList())
                {
                    if (curL5HideSegs.Contains(idx)) continue;
                    var sg = l5SegObjs[idx];
                    if (sg != null)
                    {
                        var fs = sg.GetType();
                        var fH = fs.GetField("hasVisRect", Inst);
                        var fT = fs.GetField("visTL", Inst);
                        var fB = fs.GetField("visBR", Inst);
                        if (fH != null) fH.SetValue(sg, l5SegOrigHas[idx]);
                        if (fT != null) fT.SetValue(sg, Activator.CreateInstance(fT.FieldType, l5SegOrigTLX[idx], l5SegOrigTLY[idx]));
                        if (fB != null) fB.SetValue(sg, Activator.CreateInstance(fB.FieldType, l5SegOrigBRX[idx], l5SegOrigBRY[idx]));
                    }
                    l5SegObjs.Remove(idx); l5SegOrigHas.Remove(idx);
                    l5SegOrigTLX.Remove(idx); l5SegOrigTLY.Remove(idx);
                    l5SegOrigBRX.Remove(idx); l5SegOrigBRY.Remove(idx);
                }
                foreach (var idx in curL5HideSegs)
                {
                    if (idx < 0 || idx >= origL5Segs.Length || l5SegObjs.ContainsKey(idx)) continue;
                    var sg = origL5Segs.GetValue(idx);
                    if (sg == null) continue;
                    var fs = sg.GetType();
                    var fH = fs.GetField("hasVisRect", Inst);
                    var fT = fs.GetField("visTL", Inst);
                    var fB = fs.GetField("visBR", Inst);
                    if (fH == null || fT == null || fB == null) continue;
                    var tl0 = fT.GetValue(sg); var br0 = fB.GetValue(sg);
                    l5SegObjs[idx] = sg;
                    l5SegOrigHas[idx] = fH.GetValue(sg) is bool b && b;
                    l5SegOrigTLX[idx] = F(tl0, "X"); l5SegOrigTLY[idx] = F(tl0, "Y");
                    l5SegOrigBRX[idx] = F(br0, "X"); l5SegOrigBRY[idx] = F(br0, "Y");
                    fH.SetValue(sg, true);
                    fT.SetValue(sg, Activator.CreateInstance(fT.FieldType, 1e6f, 1e6f));
                    fB.SetValue(sg, Activator.CreateInstance(fB.FieldType, -1e6f, -1e6f));
                }
                Report.Add(ctx, "[testC] L5 seg-hide (vis-rect): hidden=[" + segSig + "] count=" + l5SegObjs.Count);
            }
            return true;
        }
        catch (Exception e) { Report.Add(ctx, "[testC] L5 фильтр ошибка: " + e.Message); return false; }
    }

    static bool ApplySimple(Android.Content.Context ctx)
    {
        try
        {
            if (!curSimple.HasValue) return true;
            if (tDebugMgr == null)
                tDebugMgr = GameBridge.FindGameType("ProjectTower.debug.DebugMgr") ?? GameBridge.FindSimpleType("DebugMgr");
            var f = tDebugMgr?.GetField("simpleDraw", Stat);
            if (f == null) return false;
            bool cur = f.GetValue(null) is bool b && b;
            if (cur != curSimple.Value)
            {
                f.SetValue(null, curSimple.Value);
                Report.Add(ctx, "[testC] DebugMgr.simpleDraw=" + curSimple.Value);
            }
            return true;
        }
        catch { return false; }
    }

    static float F(object box, string name)
    {
        if (box == null) return 0f;
        var t = box.GetType();
        var f = t.GetField(name, Inst | Stat);
        if (f != null) return Convert.ToSingle(f.GetValue(box), CultureInfo.InvariantCulture);
        var p = t.GetProperty(name, Inst | Stat);
        return p != null ? Convert.ToSingle(p.GetValue(box), CultureInfo.InvariantCulture) : 0f;
    }

    static int I(object box, string name)
    {
        if (box == null) return 0;
        var t = box.GetType();
        var f = t.GetField(name, Inst | Stat);
        if (f != null) return Convert.ToInt32(f.GetValue(box), CultureInfo.InvariantCulture);
        var p = t.GetProperty(name, Inst | Stat);
        return p != null ? Convert.ToInt32(p.GetValue(box), CultureInfo.InvariantCulture) : 0;
    }

    static string Fmt(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    // Полная диагностика всех XTexture слоя 5: имя, индекс, сегменты, размеры, используемые области атласа.
    static void DumpL5(Android.Content.Context ctx)
    {
        var map = GetStaticField(tMapMgr, "map");
        if (map == null) { Report.Add(ctx, "[testC] l5dump: map=null"); return; }
        var texArr = GetStaticField(GameBridge.FindGameType("ProjectTower.texturesheet.Textures") ?? GameBridge.FindSimpleType("Textures"), "tex") as Array;
        var layers = GetField(map, "layer") as Array;
        var layer5 = layers?.GetValue(5);
        var origSegs = origL5Segs ?? (layer5 != null ? GetField(layer5, "seg") as Array : null);
        if (origSegs == null) { Report.Add(ctx, "[testC] l5dump: segs=null"); return; }
        string extDir = null;
        try { extDir = ctx.GetExternalFilesDir(null)?.AbsolutePath; } catch { }
        if (extDir == null) extDir = Report.Dir(ctx);
        var sb = new StringBuilder();
        var byTex = new SortedDictionary<int, List<object>>();
        for (int i = 0; i < origSegs.Length; i++)
        {
            var seg = origSegs.GetValue(i);
            if (seg == null) continue;
            int ti = Convert.ToInt32(GetField(seg, "textureIdx") ?? -1);
            if (!byTex.TryGetValue(ti, out var list)) { list = new List<object>(); byTex[ti] = list; }
            list.Add(seg);
        }
        Report.Add(ctx, "[testC] l5dump: segs=" + origSegs.Length + " distinctTex=" + byTex.Count + " layerDepth=" + GetField(layer5, "depth"));
        sb.AppendLine("layer=5 segs=" + origSegs.Length + " distinctTex=" + byTex.Count);
        foreach (var kv in byTex)
        {
            int idx = kv.Key;
            var xt = texArr != null && idx < texArr.Length ? texArr.GetValue(idx) : null;
            string name = "?", dims = "null", fmt = "?", loadState = "?";
            int xtype = -1;
            var rectSet = new SortedDictionary<string, int>();
            int minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1;
            int minLx = int.MaxValue, minLy = int.MaxValue, maxLx = int.MinValue, maxLy = int.MinValue;
            foreach (var o in kv.Value)
            {
                var seg = o;
                int lx = (int)Math.Round(F(GetField(seg, "loc"), "X"));
                int ly = (int)Math.Round(F(GetField(seg, "loc"), "Y"));
                if (lx < minLx) minLx = lx; if (lx > maxLx) maxLx = lx;
                if (ly < minLy) minLy = ly; if (ly > maxLy) maxLy = ly;
                if (xt != null)
                {
                    var cellArr = GetField(xt, "cell") as Array;
                    int cellIdx = Convert.ToInt32(GetField(seg, "idx") ?? -1);
                    if (cellArr != null && cellIdx >= 0 && cellIdx < cellArr.Length)
                    {
                        var cell = cellArr.GetValue(cellIdx);
                        var sr = GetField(cell, "srcRect");
                        int sx = I(sr, "X"), sy = I(sr, "Y"), sw = I(sr, "Width"), sh = I(sr, "Height");
                        string key = sx + "," + sy + "," + sw + "," + sh;
                        rectSet.TryGetValue(key, out int cnt); rectSet[key] = cnt + 1;
                        if (sx < minX) minX = sx; if (sy < minY) minY = sy;
                        if (sx + sw > maxX) maxX = sx + sw; if (sy + sh > maxY) maxY = sy + sh;
                    }
                }
            }
            if (xt != null)
            {
                var xtT = xt.GetType();
                name = xtT.GetField("name", Inst)?.GetValue(xt) as string ?? "?";
                xtype = Convert.ToInt32(xtT.GetField("type", Inst)?.GetValue(xt) ?? -1);
                bool isLoaded = xtT.GetField("isLoaded", Inst)?.GetValue(xt) is bool il && il;
                bool isLoading = xtT.GetField("isLoading", Inst)?.GetValue(xt) is bool ing && ing;
                loadState = (isLoaded ? "isLoaded=True" : "isLoaded=False") + " " + (isLoading ? "isLoading=True" : "isLoading=False");
                var tex = xtT.GetField("texture", Inst)?.GetValue(xt);
                if (tex != null)
                {
                    var tt = tex.GetType();
                    try { dims = tt.GetProperty("Width")?.GetValue(tex) + "x" + tt.GetProperty("Height")?.GetValue(tex); } catch { }
                    try { fmt = tt.GetProperty("Format")?.GetValue(tex)?.ToString() ?? "?"; } catch { }
                }
            }
            string union = rectSet.Count > 0 ? "(" + minX + "," + minY + "-" + maxX + "," + maxY + ")" : "none";
            string rectsSample = string.Join(";", rectSet.Take(8).Select(r => r.Key + "x" + r.Value));
            Report.Add(ctx, "[testC][l5tex] idx=" + idx + " name=" + name + " xtype=" + xtype + " count=" + kv.Value.Count + " dims=" + dims + " fmt=" + fmt + " " + loadState + " cells=" + rectSet.Count + " rectUnion=" + union + " rects={" + rectsSample + "}" + (rectSet.Count > 8 ? ";..." : ""));
            sb.AppendLine("idx=" + idx + " name=" + name + " xtype=" + xtype + " count=" + kv.Value.Count + " dims=" + dims + " fmt=" + fmt + " " + loadState + " distinctCells=" + rectSet.Count + " rectUnion=" + union + " worldX=" + minLx + ".." + maxLx + " worldY=" + minLy + ".." + maxLy);
            sb.AppendLine("  rects: " + string.Join("; ", rectSet.Select(r => r.Key + " x" + r.Value)));
        }
        try
        {
            string outPath = Path.Combine(extDir, "testC_l5_textures.txt");
            File.WriteAllText(outPath, sb.ToString());
            Report.Add(ctx, "[testC] l5dump file=" + outPath);
        }
        catch (Exception e) { Report.Add(ctx, "[testC] l5dump write err: " + e.Message); }
    }

    // Дамп всех сегментов слоя 5 (включая отфильтрованные игнорируются — берём origL5Segs):
    // индекс, XTexture, cell/srcRect, loc, depth, rotation, scaling, origin, flags, экранные координаты и bbox.
    static void DumpSegs(Android.Content.Context ctx)
    {
        var map = GetStaticField(tMapMgr, "map");
        if (map == null) { Report.Add(ctx, "[testC] segdump: map=null"); return; }
        var texArr = GetStaticField(GameBridge.FindGameType("ProjectTower.texturesheet.Textures") ?? GameBridge.FindSimpleType("Textures"), "tex") as Array;
        var layers = GetField(map, "layer") as Array;
        var layer5 = layers?.GetValue(5);
        var origSegs = origL5Segs ?? (layer5 != null ? GetField(layer5, "seg") as Array : null);
        if (origSegs == null) { Report.Add(ctx, "[testC] segdump: segs=null"); return; }
        var tScroll = GameBridge.FindGameType("MapEdit.ScrollManager") ?? GameBridge.FindSimpleType("ScrollManager");
        float scrollX = 0, scrollY = 0, halfW = 0, halfH = 0, scrW = 0, scrH = 0, size5 = 1f, zoom = 0;
        if (tScroll != null)
        {
            var sc = GetStaticField(tScroll, "scroll");
            var hs = GetStaticField(tScroll, "halfScreenSize");
            var ss = GetStaticField(tScroll, "screenSize");
            scrollX = F(sc, "X"); scrollY = F(sc, "Y");
            halfW = F(hs, "X"); halfH = F(hs, "Y");
            scrW = F(ss, "X"); scrH = F(ss, "Y");
            zoom = Convert.ToSingle(GetStaticField(tScroll, "zoom") ?? 0f);
            try
            {
                var mSize = tScroll.GetMethod("GetSize", Stat, null, new[] { typeof(float) }, null);
                if (mSize != null) size5 = Convert.ToSingle(mSize.Invoke(null, new object[] { 1f }));
            }
            catch { }
        }
        string extDir = null;
        try { extDir = ctx.GetExternalFilesDir(null)?.AbsolutePath; } catch { }
        if (extDir == null) extDir = Report.Dir(ctx);
        var sb = new StringBuilder();
        sb.AppendLine("# scroll=" + Fmt(scrollX) + "," + Fmt(scrollY) + " halfScreen=" + Fmt(halfW) + "," + Fmt(halfH) + " screenSize=" + Fmt(scrW) + "," + Fmt(scrH) + " zoom=" + Fmt(zoom) + " sizeLayer5=" + Fmt(size5) + " brite=" + Fmt(Convert.ToSingle(GetField(map, "brite") ?? 1f)));
        sb.AppendLine("# filter=viewport+-500px; totalSegs=" + origSegs.Length);
        sb.AppendLine("segIdx,texIdx,texName,cellIdx,flags,srcX,srcY,srcW,srcH,originX,originY,rot,scaleX,scaleY,locX,locY,depth,hasVisRect,visTLX,visTLY,visBRX,visBRY,screenX,screenY,bboxMinX,bboxMinY,bboxMaxX,bboxMaxY,texW,texH");
        int n = 0;
        float fScrW = scrW > 0 ? scrW : 640f, fScrH = scrH > 0 ? scrH : 360f;
        for (int i = 0; i < origSegs.Length; i++)
        {
            var seg = origSegs.GetValue(i);
            if (seg == null) continue;
            var loc0 = GetField(seg, "loc");
            float lx0 = F(loc0, "X"), ly0 = F(loc0, "Y");
            float scrX0 = (lx0 - scrollX) * size5 + halfW;
            float scrY0 = (ly0 - scrollY) * size5 + halfH;
            if (scrX0 < -500f || scrX0 > fScrW + 500f || scrY0 < -500f || scrY0 > fScrH + 500f) continue;
            int ti = Convert.ToInt32(GetField(seg, "textureIdx") ?? -1);
            var xt = texArr != null && ti >= 0 && ti < texArr.Length ? texArr.GetValue(ti) : null;
            string name = ""; int srcX = 0, srcY = 0, srcW = 0, srcH = 0, flags = 0, texW = 0, texH = 0;
            float originX = 0, originY = 0;
            if (xt != null)
            {
                name = xt.GetType().GetField("name", Inst)?.GetValue(xt) as string ?? "";
                var tex = xt.GetType().GetField("texture", Inst)?.GetValue(xt);
                if (tex != null)
                {
                    try { texW = Convert.ToInt32(tex.GetType().GetProperty("Width").GetValue(tex)); texH = Convert.ToInt32(tex.GetType().GetProperty("Height").GetValue(tex)); } catch { }
                }
                var cellArr = GetField(xt, "cell") as Array;
                int cellIdx = Convert.ToInt32(GetField(seg, "idx") ?? -1);
                if (cellArr != null && cellIdx >= 0 && cellIdx < cellArr.Length)
                {
                    var cell = cellArr.GetValue(cellIdx);
                    var sr = GetField(cell, "srcRect");
                    srcX = I(sr, "X"); srcY = I(sr, "Y"); srcW = I(sr, "Width"); srcH = I(sr, "Height");
                    var orig = GetField(cell, "origin");
                    originX = F(orig, "X"); originY = F(orig, "Y");
                    flags = I(cell, "flags");
                }
            }
            var loc = GetField(seg, "loc");
            float lx = F(loc, "X"), ly = F(loc, "Y");
            float depth = Convert.ToSingle(GetField(seg, "depth") ?? 1f);
            float rot = Convert.ToSingle(GetField(seg, "rotation") ?? 0f);
            var sc = GetField(seg, "scaling");
            float sx = F(sc, "X"), sy = F(sc, "Y");
            var tl = GetField(seg, "visTL"); var br = GetField(seg, "visBR");
            bool hasVis = GetField(seg, "hasVisRect") is bool hv && hv;
            float screenX = (lx - scrollX) * size5 + halfW;
            float screenY = (ly - scrollY) * size5 + halfH;
            // Приблизительный bbox: прямоугольник srcW*sx*size5 x srcH*sy*size5 вокруг screenLoc (без поворота, для фильтра кандидатов)
            float bw = srcW * sx * size5, bh = srcH * sy * size5;
            float bMinX = screenX - bw * 0.5f, bMaxX = screenX + bw * 0.5f;
            float bMinY = screenY - bh * 0.5f, bMaxY = screenY + bh * 0.5f;
            sb.AppendLine(i + "," + ti + "," + name + "," + GetField(seg, "idx") + "," + flags + "," + srcX + "," + srcY + "," + srcW + "," + srcH + "," + Fmt(originX) + "," + Fmt(originY) + "," + Fmt(rot) + "," + Fmt(sx) + "," + Fmt(sy) + "," + Fmt(lx) + "," + Fmt(ly) + "," + Fmt(depth) + "," + (hasVis ? 1 : 0) + "," + Fmt(F(tl, "X")) + "," + Fmt(F(tl, "Y")) + "," + Fmt(F(br, "X")) + "," + Fmt(F(br, "Y")) + "," + Fmt(screenX) + "," + Fmt(screenY) + "," + Fmt(bMinX) + "," + Fmt(bMinY) + "," + Fmt(bMaxX) + "," + Fmt(bMaxY) + "," + texW + "," + texH);
            n++;
        }
        try
        {
            string outPath = Path.Combine(extDir, "testC_l5_segs.csv");
            File.WriteAllText(outPath, sb.ToString());
            Report.Add(ctx, "[testC] segdump: rows=" + n + " file=" + outPath + " screen=" + Fmt(scrW) + "x" + Fmt(scrH) + " scroll=" + Fmt(scrollX) + "," + Fmt(scrollY));
        }
        catch (Exception e) { Report.Add(ctx, "[testC] segdump write err: " + e.Message); }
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
