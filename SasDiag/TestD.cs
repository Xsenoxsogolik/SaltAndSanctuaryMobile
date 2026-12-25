using System.IO.Compression;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace SasDiag;

// Test D: диагностика графического конвейера без изменения поведения игры.
// Выполняется в GL-потоке сразу после base.Draw (хук через динамический подкласс Game1).
public static class TestD
{
    static Android.Content.Context ctx;
    static string outDir;
    static string logPath, metricsPath;
    static readonly object logLock = new object();
    static int captureRequested;
    static int compatReq = -1;
    static int soundTestReq;
    static Effect compatEffect, origDetailEffect;
    static int frameNo;
    static bool inited;

    public static void Init(Android.Content.Context c)
    {
        if (inited) return;
        inited = true;
        ctx = c;
        try
        {
            string ext = null;
            try { ext = c.GetExternalFilesDir(null)?.AbsolutePath; } catch { }
            if (string.IsNullOrEmpty(ext)) ext = Report.Dir(c);
            outDir = Path.Combine(ext, "testD");
            Directory.CreateDirectory(outDir);
            logPath = Path.Combine(outDir, "testD.log");
            metricsPath = Path.Combine(outDir, "testD_metrics.txt");
            File.WriteAllText(logPath, "=== TestD log ===\n");
            File.WriteAllText(metricsPath, "");
        }
        catch { }
    }

    public static void Log(string s)
    {
        try
        {
            lock (logLock)
            {
                if (logPath != null) File.AppendAllText(logPath, s + "\n");
            }
        }
        catch { }
    }

    public static void RequestCapture()
    {
        Interlocked.Exchange(ref captureRequested, 1);
    }

    public static void RequestSoundTest(int count)
    {
        Interlocked.Exchange(ref soundTestReq, count > 0 ? count : 1);
    }

    static void RunSoundTest(int count)
    {
        try
        {
            var tSound = T("Sound");
            var m = tSound?.GetMethod("Play3DSound", BindingFlags.Public | BindingFlags.Static, null,
                new[] { typeof(string), typeof(Vector2), typeof(int) }, null);
            var guard = Probe.GameObj?.GetType().BaseType?.Assembly.GetType("ProjectTower.audio.SasSoundGuard");
            var fDropped = guard?.GetField("DroppedCount", BindingFlags.Public | BindingFlags.Static);
            int before = fDropped != null ? Convert.ToInt32(fDropped.GetValue(null)) : -1;
            Log("[audio] soundtest start count=" + count + " method=" + (m != null) + " guard=" + (guard != null) + " droppedBefore=" + before);
            if (m == null) return;
            var loc = new Vector2(900f, 14848f);
            for (int i = 0; i < count; i++) m.Invoke(null, new object[] { "hit", loc, 2 });
            int after = fDropped != null ? Convert.ToInt32(fDropped.GetValue(null)) : -1;
            Log("[audio] soundtest done count=" + count + " droppedBefore=" + before + " droppedAfter=" + after + " droppedDelta=" + (after - before));
        }
        catch (Exception e)
        {
            Log("[audio] soundtest exception: " + (e.InnerException ?? e));
        }
    }

    public static void ReportDiag(string s)
    {
        Log(s);
        try { Report.Add(ctx, s); } catch { }
        try { Android.Util.Log.Info("SasMobile:probe", s); } catch { }
    }

    static string DescribeEffect(Effect e)
    {
        if (e == null) return "null";
        var names = new List<string>();
        try { foreach (var p in e.Parameters) names.Add(p.Name); } catch { }
        return e.Name + " params=[" + string.Join(",", names) + "]";
    }

    // Test 7 (issue #7): подробный лог исключения отрисовки + обязательный rethrow в DiagGame1.Draw.
    public static void LogDrawException(Exception ex)
    {
        try
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== DRAW EXCEPTION " + DateTime.UtcNow.ToString("o") + " ===");
            sb.AppendLine(ex.ToString());
            try
            {
                var tDbg = T("DebugMgr");
                var simple = StaticField(tDbg, "simpleDraw");
                var gs = GameBridge.GameState();
                var p = GameBridge.MainPlayer();
                var c = GameBridge.PlayerCharacter(p);
                var cam = p != null ? GameBridge.Get(p, "camMgr") : null;
                sb.AppendLine("[state] gameState=" + gs + " simpleDraw=" + simple + " player=" + (p != null)
                    + " loc=" + GameBridge.Get(c, "loc") + " anim=" + GameBridge.Str(GameBridge.Get(c, "anim"), "animName")
                    + " charState=" + GameBridge.Get(c, "state"));
                sb.AppendLine("[state] cam curLayer=" + GameBridge.Get(cam, "curLayer")
                    + " prevLayer=" + GameBridge.Get(cam, "prevLayer")
                    + " layerTransitionFrame=" + GameBridge.Get(cam, "layerTransitionFrame")
                    + " indoors=" + GameBridge.Get(cam, "indoors") + " scroll=" + GameBridge.Get(cam, "scroll"));
                var gd = T("GameDraw");
                var det = StaticField(gd, "detailBloomTintEffect") as Effect;
                sb.AppendLine("[effect] GameDraw.detailBloomTintEffect=" + DescribeEffect(det));
                var pma = StaticField(gd, "pmaEffect") as Effect;
                sb.AppendLine("[effect] GameDraw.pmaEffect=" + DescribeEffect(pma));
                var map = StaticField(T("MapMgr"), "map");
                sb.AppendLine("[map] MapMgr.map=" + (map != null));
                if (map != null)
                {
                    var layers = GameBridge.Get(map, "layer") as Array;
                    sb.AppendLine("[map] layers=" + (layers?.Length ?? -1));
                    var mapDraw = GameBridge.Get(map, "mapDraw");
                    sb.AppendLine("[map] mapDraw=" + (mapDraw != null)
                        + " totalNoParchmentSegs=" + GameBridge.Get(mapDraw, "totalNoParchmentSegs")
                        + " additive=" + GameBridge.Get(mapDraw, "additive"));
                }
            }
            catch (Exception e2) { sb.AppendLine("[state] error: " + e2.GetType().Name + ": " + e2.Message); }
            var s = sb.ToString();
            Log(s);
            try { Report.Add(ctx, s); } catch { }
            try { Android.Util.Log.Error("SasMobile:probe", s); } catch { }
        }
        catch { }
    }

    // Test E, этап 1: по запросу из GfxToggle (UI-поток) подменяет на GL-потоке
    // ТОЛЬКО поле GameDraw.detailBloomTintEffect диагностическим Effect fx/teste_compat.
    public static void RequestCompat(bool on)
    {
        Interlocked.Exchange(ref compatReq, on ? 1 : 0);
    }

    static void ApplyCompat(bool on)
    {
        try
        {
            var tGd = T("GameDraw");
            var f = tGd?.GetField("detailBloomTintEffect", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (f == null)
            {
                Log("[teste] GameDraw.detailBloomTintEffect field=null");
                return;
            }
            if (on)
            {
                if (compatEffect == null)
                {
                    var content = Probe.GameObj?.Content;
                    if (content == null) { Log("[teste] Content=null"); return; }
                    compatEffect = content.Load<Effect>("fx/teste_compat");
                }
                var cur = f.GetValue(null) as Effect;
                if (origDetailEffect == null && cur != null && !ReferenceEquals(cur, compatEffect)) origDetailEffect = cur;
                f.SetValue(null, compatEffect);
                var names = new List<string>();
                try { foreach (var p in compatEffect.Parameters) names.Add(p.Name); } catch { }
                Log("[teste] detailBloomTintEffect -> compat param=" + (compatEffect != null) + " name=" + compatEffect?.Name + " params=[" + string.Join(",", names) + "]");
            }
            else
            {
                if (origDetailEffect != null) f.SetValue(null, origDetailEffect);
                Log("[teste] detailBloomTintEffect -> original=" + (origDetailEffect != null) + " name=" + origDetailEffect?.Name);
            }
        }
        catch (Exception e)
        {
            Log("[teste] ApplyCompat ошибка: " + e.GetType().Name + ": " + e.Message);
        }
    }

    static bool dxtFixApplied;

    // Issue #22: на устройствах с GL_EXT_texture_compression_dxt1, но без S3TC, MonoGame
    // выставляет SupportsDxt1=true, хотя GetGLFormat для Dxt1 проверяет SupportsS3tc и
    // бросает NotSupportedException. Сбрасываем SupportsDxt1 до загрузки контента — тогда
    // Texture2DReader конвертирует Dxt1/Dxt1a в Color и распаковывает через DxtUtil.DecompressDxt1.
    public static void ApplyDxtFix(Game game)
    {
        if (dxtFixApplied) return;
        dxtFixApplied = true;
        try
        {
            var gd = game?.GraphicsDevice;
            if (gd == null) { ReportDiag("[dxt] GraphicsDevice=null — фикс Dxt1 не применён"); return; }
            var pCaps = typeof(GraphicsDevice).GetProperty("GraphicsCapabilities", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            var caps = pCaps?.GetValue(gd);
            if (caps == null) { ReportDiag("[dxt] GraphicsCapabilities=null — фикс Dxt1 не применён"); return; }
            var t = caps.GetType();
            bool supportsS3tc = GetCapBool(t, caps, "SupportsS3tc");
            bool supportsDxt1 = GetCapBool(t, caps, "SupportsDxt1");
            ReportDiag($"[dxt] capabilities: SupportsDxt1={supportsDxt1}, SupportsS3tc={supportsS3tc}");
            if (supportsDxt1 && !supportsS3tc)
            {
                var p = t.GetProperty("SupportsDxt1", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                bool reset = false;
                try
                {
                    var setter = p?.GetSetMethod(true);
                    if (setter != null)
                    {
                        setter.Invoke(caps, new object[] { false });
                        reset = !GetCapBool(t, caps, "SupportsDxt1");
                    }
                }
                catch (Exception ex)
                {
                    ReportDiag("[dxt] setter: " + ex.GetType().Name + ": " + ex.Message);
                }
                if (!reset)
                {
                    var f = t.GetField("<SupportsDxt1>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);
                    if (f != null)
                    {
                        f.SetValue(caps, false);
                        reset = !GetCapBool(t, caps, "SupportsDxt1");
                    }
                }
                ReportDiag($"[dxt] SupportsDxt1 сброшен в {GetCapBool(t, caps, "SupportsDxt1")} (нет S3TC) — Dxt1 будет распакован программно" + (reset ? "" : " [FAIL]"));
            }
        }
        catch (Exception e)
        {
            ReportDiag("[dxt] ошибка фикса Dxt1: " + e.GetType().Name + ": " + e.Message);
        }
    }

    static bool GetCapBool(Type t, object caps, string name)
    {
        try
        {
            var p = t.GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            return p != null && (bool)p.GetValue(caps);
        }
        catch { return false; }
    }

    // Создаёт динамический подкласс ProjectTower.Game1, перекрывающий Initialize (фикс Dxt1)
    // и Draw: base.Draw(gameTime) → TestD.AfterDraw() (тот же GL-поток, сразу после кадра).
    public static Game CreateGameObject(Type gameType, out string info)
    {
        try
        {
            var baseCtor = gameType.GetConstructor(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null, Type.EmptyTypes, null);
            var baseDraw = gameType.GetMethod("Draw", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new[] { typeof(GameTime) }, null);
            var baseInit = gameType.GetMethod("Initialize", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
            if (baseCtor == null || baseDraw == null || baseDraw.IsFinal)
            {
                info = "fallback: baseCtor=" + (baseCtor != null) + " baseDraw=" + (baseDraw != null) + " final=" + (baseDraw?.IsFinal ?? true);
                return (Game)Activator.CreateInstance(gameType);
            }
            var ab = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("SasDiag.DynGame"), AssemblyBuilderAccess.Run);
            var mb = ab.DefineDynamicModule("SasDiag.DynGame");
            var tb = mb.DefineType("SasDiag.DiagGame1", TypeAttributes.Public | TypeAttributes.Class, gameType);
            var ctor = tb.DefineConstructor(MethodAttributes.Public, CallingConventions.Standard, Type.EmptyTypes);
            var ilc = ctor.GetILGenerator();
            ilc.Emit(OpCodes.Ldarg_0);
            ilc.Emit(OpCodes.Call, baseCtor);
            ilc.Emit(OpCodes.Ret);
            var draw = tb.DefineMethod("Draw", MethodAttributes.Family | MethodAttributes.Virtual | MethodAttributes.HideBySig, typeof(void), new[] { typeof(GameTime) });
            var il = draw.GetILGenerator();
            var tryEnd = il.DefineLabel();
            il.BeginExceptionBlock();
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldarg_1);
            il.Emit(OpCodes.Call, baseDraw);
            il.Emit(OpCodes.Leave, tryEnd);
            il.BeginCatchBlock(typeof(Exception));
            il.Emit(OpCodes.Call, typeof(TestD).GetMethod(nameof(LogDrawException), BindingFlags.Public | BindingFlags.Static));
            il.Emit(OpCodes.Rethrow);
            il.EndExceptionBlock();
            il.MarkLabel(tryEnd);
            il.Emit(OpCodes.Call, typeof(TestD).GetMethod(nameof(AfterDraw), BindingFlags.Public | BindingFlags.Static));
            il.Emit(OpCodes.Ret);
            tb.DefineMethodOverride(draw, baseDraw);
            if (baseInit != null && !baseInit.IsFinal)
            {
                var init = tb.DefineMethod("Initialize", MethodAttributes.Family | MethodAttributes.Virtual | MethodAttributes.HideBySig, typeof(void), Type.EmptyTypes);
                var ili = init.GetILGenerator();
                ili.Emit(OpCodes.Ldarg_0);
                ili.Emit(OpCodes.Call, typeof(TestD).GetMethod(nameof(ApplyDxtFix), BindingFlags.Public | BindingFlags.Static));
                ili.Emit(OpCodes.Ldarg_0);
                ili.Emit(OpCodes.Call, baseInit);
                ili.Emit(OpCodes.Ret);
                tb.DefineMethodOverride(init, baseInit);
            }
            var dynType = tb.CreateType();
            info = "ok: " + dynType.FullName + " : " + gameType.FullName + " dxtHook=" + (baseInit != null && !baseInit.IsFinal);
            return (Game)Activator.CreateInstance(dynType);
        }
        catch (Exception e)
        {
            info = "emit failed: " + e.GetType().Name + ": " + (e.InnerException ?? e).Message;
            try { return (Game)Activator.CreateInstance(gameType); } catch { return null; }
        }
    }

    public static void AfterDraw()
    {
        try
        {
            frameNo++;
            if (frameNo == 1) LogResolutionOnce();
            int st = Interlocked.Exchange(ref soundTestReq, 0);
            if (st > 0)
            {
                if (GameBridge.Ready && GameBridge.MainPlayer() != null) RunSoundTest(st);
                else Interlocked.Exchange(ref soundTestReq, st);
            }
            int cr = Interlocked.Exchange(ref compatReq, -1);
            if (cr >= 0)
            {
                ApplyCompat(cr == 1);
                // Если в том же токене был rtdump=1 — снимок должен быть уже после кадра с новым Effect,
                // поэтому переносим захват на следующий AfterDraw.
                if (Interlocked.Exchange(ref captureRequested, 0) == 1) Interlocked.Exchange(ref captureRequested, 1);
                return;
            }
            if (Interlocked.Exchange(ref captureRequested, 0) == 0) return;
            var game = Probe.GameObj;
            var gd = game?.GraphicsDevice;
            if (gd == null) { Log("[rtdump] GraphicsDevice=null"); return; }
            Capture(gd);
        }
        catch (Exception e)
        {
            Log("[rtdump] ошибка AfterDraw: " + e.GetType().Name + ": " + e.Message);
        }
    }

    static void LogResolutionOnce()
    {
        try
        {
            var gd = Probe.GameObj?.GraphicsDevice;
            if (gd == null) { ReportDiag("[res] GraphicsDevice=null"); return; }
            var scroll = T("ScrollManager");
            var cfg = T("ConfigMgr");
            var ss = StaticField(scroll, "screenSize");
            var ts = StaticField(scroll, "totalScreenSize");
            ReportDiag($"[res] ConfigMgr: w={StaticField(cfg, "displayWidth")} h={StaticField(cfg, "displayHeight")} fullscreen={StaticField(cfg, "fullScreen")}; ScrollManager: screenSize={ss} totalScreenSize={ts}; viewport={gd.Viewport.Width}x{gd.Viewport.Height}@{gd.Viewport.X},{gd.Viewport.Y}; backbuffer={gd.PresentationParameters.BackBufferWidth}x{gd.PresentationParameters.BackBufferHeight}");
        }
        catch (Exception e) { ReportDiag("[res] ошибка диагностики: " + e.GetType().Name + ": " + e.Message); }
    }

    static object StaticField(Type t, string name)
    {
        try
        {
            var f = t?.GetField(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            return f?.GetValue(null);
        }
        catch { return null; }
    }

    static Type T(string name) => GameBridge.FindSimpleType(name) ?? GameBridge.FindGameType(name);

    static string Fmt(float v) => v.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);

    static void Capture(GraphicsDevice gd)
    {
        string label = "full";
        try
        {
            var tDbg = T("DebugMgr");
            if (StaticField(tDbg, "simpleDraw") is bool sd && sd) label = "simple";
        }
        catch { }
        var sb = new StringBuilder();
        sb.AppendLine("=== CAPTURE frame=" + frameNo + " label=" + label + " utc=" + DateTime.UtcNow.ToString("o") + " ===");
        try
        {
            sb.AppendLine("[framework] Game assembly: " + (typeof(Game).Assembly.FullName ?? ""));
            var asm = typeof(Game).Assembly;
            try
            {
                var ver = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
                var fileVer = asm.GetCustomAttribute<AssemblyFileVersionAttribute>()?.Version;
                sb.AppendLine("[framework] MonoGame informational=" + ver + " file=" + fileVer + " version=" + asm.GetName().Version);
            }
            catch { }
            try { sb.AppendLine("[framework] GraphicsProfile=" + gd.GraphicsProfile + " RenderTargetCount=" + gd.GetRenderTargets().Length + " Viewport=" + gd.Viewport.Width + "x" + gd.Viewport.Height); } catch (Exception e) { sb.AppendLine("[framework] profile error " + e.Message); }
            try
            {
                var ad = GraphicsAdapter.DefaultAdapter;
                var parts = new List<string>();
                foreach (var pn in new[] { "Description", "DeviceName", "DriverVersion", "Revision", "VendorId", "DeviceId" })
                {
                    try { var pp = ad.GetType().GetProperty(pn, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic); if (pp != null) parts.Add(pn + "=" + pp.GetValue(ad)); } catch { }
                }
                sb.AppendLine("[framework] Adapter: " + string.Join(" ", parts));
            }
            catch (Exception e) { sb.AppendLine("[framework] adapter error " + e.Message); }
        }
        catch { }

        // Состояние кадра
        try
        {
            var tGsm = T("GameStateManager");
            var gs = StaticField(tGsm, "gameState");
            var tDbg = T("DebugMgr");
            bool simple = StaticField(tDbg, "simpleDraw") is bool b && b;
            object p = GameBridge.MainPlayer();
            var cam = p != null ? GameBridge.Get(p, "camMgr") : null;
            sb.AppendLine("[state] gameState=" + gs + " simpleDraw=" + simple
                + " curLayer=" + GameBridge.Get(cam, "curLayer") + " prevLayer=" + GameBridge.Get(cam, "prevLayer")
                + " indoors=" + GameBridge.Get(cam, "indoors") + " layerTransitionFrame=" + GameBridge.Get(cam, "layerTransitionFrame")
                + " scroll=" + GameBridge.Get(cam, "scroll") + " zoom=" + GameBridge.Get(cam, "zoom"));
            var tB = T("BloomComponent");
            sb.AppendLine("[state] Bloom: intensity=" + StaticField(tB, "bloomIntensity") + " base=" + StaticField(tB, "bloomBase")
                + " thresh=" + StaticField(tB, "bloomThreshhold") + " bloomSat=" + StaticField(tB, "bloomSat") + " baseSat=" + StaticField(tB, "baseSat")
                + " vignette=" + StaticField(tB, "bloomVignette") + " floorVal=" + StaticField(tB, "floorValue")
                + " lightFac=" + StaticField(tB, "lightFac") + " lightThresh=" + StaticField(tB, "lightThresh")
                + " lightR=" + StaticField(tB, "lightRed") + " lightB=" + StaticField(tB, "lightBlue")
                + " lightDesat=" + StaticField(tB, "lightDesat") + " darkBlur=" + StaticField(tB, "darkBlur"));
            var tWater = T("Water");
            sb.AppendLine("[state] Water.waterLev=" + StaticField(tWater, "waterLev"));
            var tMapMgr = T("MapMgr");
            var glowMgr = StaticField(tMapMgr, "glowMgr");
            sb.AppendLine("[state] glowMgr.alpha=" + GameBridge.Get(glowMgr, "alpha") + " glowMgr.tex=" + (GameBridge.Get(glowMgr, "texture") != null));
            var gdType = T("GameDraw");
            sb.AppendLine("[state] GameDraw: mainEffect=" + (StaticField(gdType, "mainEffect") != null) + " pmaEffect=" + (StaticField(gdType, "pmaEffect") != null)
                + " detailBloomTintEffect=" + (StaticField(gdType, "detailBloomTintEffect") != null)
                + " detailRenderMode=" + StaticField(gdType, "detailRenderMode") + " drawTicks=" + StaticField(gdType, "drawTicks"));
            try { sb.AppendLine("[state] RenderTargets bound now: " + gd.GetRenderTargets().Length); } catch { }
        }
        catch (Exception e) { sb.AppendLine("[state] error: " + e.Message); }

        // Список Effect
        try
        {
            sb.AppendLine("--- EFFECTS ---");
            var defs = new (string type, string field, string res)[] {
                ("GameDraw","mainEffect","fx/main"), ("GameDraw","detailBloomTintEffect","fx/bloomtintgrain"), ("GameDraw","pmaEffect","fx/pma"),
                ("LayerTintCatalog","parchmentEffect","fx/parchment"), ("LayerTintCatalog","gameParchEffect","fx/gameparch"),
                ("SaltStatueMgr","saltStatueEffect","fx/statue"),
                ("LogoDraw","invertEffect","fx/invert"), ("CharSequenceMgr","charDrawEffect","fx/chardraw"),
                ("CharEffects","goreEffect","fx/gorify"), ("CharEffects","metalGoreEffect","fx/metalgorify"),
                ("CharEffects","hitTintEffect","fx/hittint"), ("CharEffects","weaponGoreEffect","fx/weapongore"),
                ("CharEffects","glowingDeathEffect","fx/glowingdeath"), ("CharEffects","blastEffect","fx/blast"),
                ("CharEffects","tintEffect","fx/tint"), ("CharEffects","saltCharEffect","fx/saltchar"),
                ("MapBlood","mapBloodEffect","fx/mapblood"), ("RefractDraw","refractEffect","fx/refract"),
                ("Water","waterEffect","fx/water"),
                ("BloomComponent","bloomExtractEffect","fx/bloom/BloomExtract"), ("BloomComponent","bloomCombineEffect","fx/bloom/BloomCombine"),
                ("BloomComponent","gaussianBlurEffect","fx/bloom/GaussianBlur"),
                ("GlowMgr","lightEffect","fx/lightmap"),
            };
            foreach (var d in defs)
            {
                var t = T(d.type);
                var f = t?.GetField(d.field, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                var v = f?.GetValue(null) as Effect;
                if (v == null) { sb.AppendLine($"[effect] {d.type}.{d.field} res={d.res} object=NULL (поле {(f == null ? "не найдено" : "найдено")})"); continue; }
                int techs = 0, passes = 0, pars = 0;
                string techName = "", parsList = "";
                try { techs = v.Techniques.Count; } catch { }
                try { techName = v.CurrentTechnique?.Name ?? ""; passes = v.CurrentTechnique?.Passes.Count ?? 0; } catch { }
                try { pars = v.Parameters.Count; parsList = string.Join(",", v.Parameters.Select(x => x.Name)); } catch { }
                sb.AppendLine($"[effect] {d.type}.{d.field} res={d.res} object={v.GetType().FullName} name={v.Name} techniques={techs} current={techName} passes={passes} params={pars} [{parsList}]");
            }
        }
        catch (Exception e) { sb.AppendLine("[effect] error: " + e.Message); }

        // Текущие значения параметров ключевых Effect (после последнего применённого прохода)
        void DumpParams(string owner, string field, string[] names)
        {
            try
            {
                var eff = StaticField(T(owner), field) as Effect;
                if (eff == null) { sb.AppendLine($"[eparams] {owner}.{field}=NULL"); return; }
                var parts = new List<string>();
                foreach (var pn in names)
                {
                    try
                    {
                        var par = eff.Parameters[pn];
                        if (par == null) { parts.Add(pn + "=<missing>"); continue; }
                        string val = "";
                        try { val = Fmt(par.GetValueSingle()); }
                        catch
                        {
                            try { var v4 = par.GetValueVector4(); val = "(" + Fmt(v4.X) + "," + Fmt(v4.Y) + "," + Fmt(v4.Z) + "," + Fmt(v4.W) + ")"; }
                            catch
                            {
                                try { var v3 = par.GetValueVector3(); val = "(" + Fmt(v3.X) + "," + Fmt(v3.Y) + "," + Fmt(v3.Z) + ")"; }
                                catch
                                {
                                    try { var v2 = par.GetValueVector2(); val = "(" + Fmt(v2.X) + "," + Fmt(v2.Y) + ")"; }
                                    catch { try { val = par.GetValueMatrix().ToString(); } catch { val = "<" + par.ParameterType + ">"; } }
                                }
                            }
                        }
                        parts.Add(pn + "=" + val);
                    }
                    catch { parts.Add(pn + "=ERR"); }
                }
                sb.AppendLine($"[eparams] {owner}.{field}: " + string.Join(" ", parts));
            }
            catch (Exception e) { sb.AppendLine($"[eparams] {owner}.{field} error: {e.Message}"); }
        }
        DumpParams("GameDraw", "mainEffect", new[] { "tR", "tG", "tB", "bR", "bG", "bB", "brite", "burnR", "burnG", "burnB", "gamma", "k", "kcube" });
        DumpParams("GameDraw", "detailBloomTintEffect", new[] { "r", "g", "b", "a", "tint", "sat", "screenSizeX", "screenSizeY", "detailAlpha", "detailX1", "detailX2", "detailY1", "detailY2" });
        DumpParams("BloomComponent", "bloomExtractEffect", new[] { "BloomThreshold" });
        DumpParams("BloomComponent", "bloomCombineEffect", new[] { "BloomIntensity", "BaseIntensity", "BloomSaturation", "BaseSaturation", "BloomVignette", "floorVal", "lightFac", "lightThresh", "lightRed", "lightBlue", "lightDesat", "darkBlur" });
        DumpParams("RefractDraw", "refractEffect", new[] { "offset" });
        DumpParams("MapBlood", "mapBloodEffect", new[] { "a", "bloodAlpha", "bloodSat" });

        // RenderTarget-ы
        var targets = new List<(string name, RenderTarget2D rt)>();
        void AddRT(string owner, string field)
        {
            try
            {
                var t = T(owner);
                var f = t?.GetField(field, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                var v = f?.GetValue(null);
                if (v is RenderTarget2D rt) targets.Add((owner + "." + field, rt));
                else targets.Add((owner + "." + field, null));
            }
            catch (Exception e) { sb.AppendLine($"[rt] {owner}.{field} ошибка: {e.Message}"); }
        }
        AddRT("GameDraw", "lightTarg"); AddRT("GameDraw", "mainTarg"); AddRT("GameDraw", "auxTarg");
        AddRT("GameDraw", "backTarg"); AddRT("GameDraw", "sceneTarg");
        AddRT("BloomComponent", "renderTarget1"); AddRT("BloomComponent", "renderTarget2");
        AddRT("RefractDraw", "refractTarg"); AddRT("Water", "waterTarg");
        AddRT("BossToast", "toastTarg");
        try
        {
            var tMb = T("MapBlood");
            var arr = StaticField(tMb, "mapBloodLayer") as Array;
            if (arr != null)
            {
                for (int i = 0; i < arr.Length; i++)
                {
                    var lyr = arr.GetValue(i);
                    if (lyr == null) { targets.Add(("MapBloodLayer[" + i + "].mapBloodTarg", null)); targets.Add(("MapBloodLayer[" + i + "].bloodTarg", null)); continue; }
                    var lt = lyr.GetType();
                    var mbt = lt.GetField("mapBloodTarg", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(lyr) as RenderTarget2D;
                    var bld = lt.GetField("bloodTarg", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(lyr) as RenderTarget2D;
                    targets.Add(("MapBloodLayer[" + i + "].mapBloodTarg", mbt));
                    targets.Add(("MapBloodLayer[" + i + "].bloodTarg", bld));
                }
            }
            else sb.AppendLine("[rt] MapBlood.mapBloodLayer = null/не найдено");
        }
        catch (Exception e) { sb.AppendLine("[rt] MapBloodLayer ошибка: " + e.Message); }
        sb.AppendLine("--- RENDER TARGETS ---");
        foreach (var (name, rt) in targets)
        {
            if (rt == null) { sb.AppendLine($"[rt] {name} = null"); continue; }
            string fmt = "?"; int w = 0, h = 0;
            try { w = rt.Width; h = rt.Height; } catch { }
            try { var pf = rt.GetType().GetProperty("Format", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic); if (pf != null) fmt = Convert.ToString(pf.GetValue(rt)); } catch { }
            if (fmt == "?") { try { var ff = rt.GetType().GetField("_renderTargetFormat", BindingFlags.Instance | BindingFlags.NonPublic); if (ff != null) fmt = Convert.ToString(ff.GetValue(rt)); } catch { } }
            string usage = ""; try { usage = rt.RenderTargetUsage.ToString(); } catch { }
            string png = null;
            string metrics;
            try
            {
                var data = new Color[w * h];
                rt.GetData(data);
                metrics = ComputeMetrics(data);
                png = Path.Combine(outDir, $"testD_{label}_{name.Replace('.', '_')}.png");
                string p = png; int pw = w, ph = h; Color[] buf = data;
                System.Threading.Tasks.Task.Run(() =>
                {
                    try { SavePng(p, buf, pw, ph); } catch (Exception e) { Log("[png] " + p + " ошибка: " + e.Message); }
                });
            }
            catch (Exception e)
            {
                metrics = "GetData FAIL: " + e.GetType().Name + ": " + e.Message;
            }
            sb.AppendLine($"[rt] {name} = {w}x{h} format={fmt} usage={usage} png={png ?? "-"} :: {metrics}");
        }
        try { gd.SetRenderTarget(null); } catch { }

        // Исходные фоновые текстуры mapBack[0..2] (что именно даёт светлый фон в backTarg)
        try
        {
            var tMapMgr2 = T("MapMgr");
            var mapObj = StaticField(tMapMgr2, "map");
            sb.AppendLine("[map] background=" + GameBridge.Get(mapObj, "background"));
            var arr = StaticField(tMapMgr2, "mapBack") as Array;
            sb.AppendLine("[textures] MapMgr.mapBack length=" + (arr?.Length ?? 0));
            if (arr != null)
            {
                for (int i = 0; i < arr.Length && i < 3; i++)
                {
                    var tex = arr.GetValue(i) as Texture2D;
                    if (tex == null) { sb.AppendLine($"[tex] mapBack[{i}] = null"); continue; }
                    int tw = tex.Width, th = tex.Height;
                    try
                    {
                        var data = new Color[tw * th];
                        tex.GetData(data);
                        string metrics = ComputeMetrics(data);
                        string png = Path.Combine(outDir, $"testD_tex_mapBack{i}.png");
                        var buf = data; int pw = tw, ph = th;
                        System.Threading.Tasks.Task.Run(() => { try { SavePng(png, buf, pw, ph); } catch (Exception e) { Log("[png] " + png + " ошибка: " + e.Message); } });
                        sb.AppendLine($"[tex] MapMgr.mapBack[{i}] = {tw}x{th} png={png} :: {metrics}");
                    }
                    catch (Exception e) { sb.AppendLine($"[tex] MapMgr.mapBack[{i}] = {tw}x{th} GetData FAIL: {e.GetType().Name}: {e.Message}"); }
                }
            }
        }
        catch (Exception e) { sb.AppendLine("[map] error: " + e.Message); }

        // ThreadedLoader / XTexture summary
        try
        {
            var tTex = T("Textures");
            var arr = StaticField(tTex, "tex") as Array;
            int total = 0, loaded = 0, loading = 0, nullTex = 0;
            if (arr != null)
            {
                for (int i = 0; i < arr.Length; i++)
                {
                    var xt = arr.GetValue(i);
                    if (xt == null) { nullTex++; continue; }
                    total++;
                    if (GameBridge.Get(xt, "isLoaded") is bool b1 && b1) loaded++;
                    if (GameBridge.Get(xt, "isLoading") is bool b2 && b2) loading++;
                }
            }
            sb.AppendLine($"[threaded] Textures.tex count={arr?.Length ?? 0} nonNull={total} loaded={loaded} loading={loading} null={nullTex}");
        }
        catch (Exception e) { sb.AppendLine("[threaded] error: " + e.Message); }

        try
        {
            lock (logLock)
            {
                File.AppendAllText(metricsPath, sb.ToString());
                File.AppendAllText(logPath, $"[capture] frame={frameNo} label={label} targets={targets.Count} at {DateTime.UtcNow:o}\n");
            }
        }
        catch { }
    }

    static string ComputeMetrics(Color[] d)
    {
        if (d == null || d.Length == 0) return "pixels=0";
        int n = d.Length;
        double sumL = 0; double minL = 255, maxL = 0;
        int white = 0, black = 0;
        int aZero = 0, aFull = 0, aOther = 0;
        long sumA = 0; int minA = 255, maxA = 0;
        int a1 = 0, a2 = 0, a3 = 0; // 1-84, 85-169, 170-254
        int nonOpaqueRgb = 0;
        for (int i = 0; i < n; i++)
        {
            Color c = d[i];
            int r = c.R, g = c.G, b = c.B, a = c.A;
            double lum = 0.2126 * r + 0.7152 * g + 0.0722 * b;
            sumL += lum;
            if (lum < minL) minL = lum;
            if (lum > maxL) maxL = lum;
            if (r >= 240 && g >= 240 && b >= 240) white++;
            if (r <= 10 && g <= 10 && b <= 10) black++;
            if (a == 0) aZero++;
            else if (a == 255) aFull++;
            else { aOther++; if (a <= 84) a1++; else if (a <= 169) a2++; else a3++; }
            sumA += a; if (a < minA) minA = a; if (a > maxA) maxA = a;
            if (a != 255 && (r != 0 || g != 0 || b != 0)) nonOpaqueRgb++;
        }
        return string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "pixels={0} lum.mean={1:0.##} min={2:0.##} max={3:0.##} white>=240={4:0.#####} black<=10={5:0.00000} | alpha: hasNon255={6} mean={7:0.##} min={8} max={9} a0={10:0.#####} a1_84={11:0.#####} a85_169={12:0.#####} a170_254={13:0.#####} a255={14:0.#####} nonOpaqueRGB={15:0.#####}",
            n, sumL / n, minL, maxL, white / (double)n, black / (double)n,
            (aOther > 0), sumA / (double)n, minA, maxA,
            aZero / (double)n, a1 / (double)n, a2 / (double)n, a3 / (double)n, aFull / (double)n, nonOpaqueRgb / (double)n);
    }

    static uint[] crcTable;
    static uint Crc(byte[] b, int off, int len)
    {
        if (crcTable == null)
        {
            crcTable = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                uint c = i;
                for (int k = 0; k < 8; k++) c = ((c & 1) != 0) ? (0xEDB88320u ^ (c >> 1)) : (c >> 1);
                crcTable[i] = c;
            }
        }
        uint crc = 0xFFFFFFFFu;
        for (int i = 0; i < len; i++) crc = crcTable[(crc ^ b[off + i]) & 0xFF] ^ (crc >> 8);
        return crc ^ 0xFFFFFFFFu;
    }

    static void WriteChunk(Stream s, string type, byte[] data)
    {
        byte[] len = BitConverter.GetBytes(data.Length); Array.Reverse(len); s.Write(len, 0, 4);
        byte[] t = Encoding.ASCII.GetBytes(type); s.Write(t, 0, 4); s.Write(data, 0, data.Length);
        var crcBuf = new byte[4 + data.Length]; Buffer.BlockCopy(t, 0, crcBuf, 0, 4); Buffer.BlockCopy(data, 0, crcBuf, 4, data.Length);
        uint c = Crc(crcBuf, 0, crcBuf.Length); byte[] cb = BitConverter.GetBytes(c); Array.Reverse(cb); s.Write(cb, 0, 4);
    }

    static void SavePng(string path, Color[] px, int w, int h)
    {
        int stride = 1 + w * 4;
        byte[] raw = new byte[stride * h];
        for (int y = 0; y < h; y++)
        {
            int ro = y * stride; raw[ro] = 0;
            for (int x = 0; x < w; x++)
            {
                Color c = px[y * w + x];
                int o = ro + 1 + x * 4;
                raw[o] = c.R; raw[o + 1] = c.G; raw[o + 2] = c.B; raw[o + 3] = c.A;
            }
        }
        byte[] idat;
        using (var ms = new MemoryStream())
        {
            using (var z = new ZLibStream(ms, CompressionLevel.Optimal, true)) { z.Write(raw, 0, raw.Length); }
            idat = ms.ToArray();
        }
        using (var fs = File.Create(path))
        {
            fs.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, 0, 8);
            byte[] ihdr = new byte[13];
            byte[] wb = BitConverter.GetBytes(w); Array.Reverse(wb); Buffer.BlockCopy(wb, 0, ihdr, 0, 4);
            byte[] hb = BitConverter.GetBytes(h); Array.Reverse(hb); Buffer.BlockCopy(hb, 0, ihdr, 4, 4);
            ihdr[8] = 8; ihdr[9] = 6; ihdr[10] = 0; ihdr[11] = 0; ihdr[12] = 0;
            WriteChunk(fs, "IHDR", ihdr);
            WriteChunk(fs, "IDAT", idat);
            WriteChunk(fs, "IEND", Array.Empty<byte>());
        }
    }
}
