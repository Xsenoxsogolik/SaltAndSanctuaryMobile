using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using System.Security.Cryptography;
using Microsoft.Xna.Framework;

namespace SasDiag;

static class Probe
{
    public static Game GameObj;
    public static FsContentProvider Provider;
    public static void Run(ProbeActivity ctx)
    {
        void Log(string s) => Report.Add(ctx, s);
        Android.Runtime.AndroidEnvironment.UnhandledExceptionRaiser += (_, e) =>
        {
            try { Report.Add(ctx, "\nНЕОБРАБОТАННОЕ ИСКЛЮЧЕНИЕ (Android): " + e.Exception); } catch { }
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            try { Report.Add(ctx, "\nНЕОБРАБОТАННОЕ ИСКЛЮЧЕНИЕ (AppDomain): " + e.ExceptionObject); } catch { }
        };
        var dir = Report.Input(ctx);
        var exe = Path.Combine(dir, "salt.exe");
        if (!File.Exists(exe))
        {
            Log("Нет файлов игры: " + exe);
            Log("Скопируйте папку игры (salt.exe, Content, dialog, character, map, loot, skilltree, monsters, texturesheet, hud, audio, smash) в:");
            Log(dir);
            return;
        }
        // ВАЖНО: оригинальные PC-XNB эффектов (Content/fx) не грузятся в MonoGame Android
        // («This MGFX effect is for an older release of MonoGame and needs to be rebuilt»).
        // Подменяем Content/fx и Content/fx/bloom на пересобранные под OpenGL из ассетов APK.
        try
        {
            int fxFixed = ApplyFxFix(ctx, dir);
            Log(fxFixed > 0
                ? $"fx-фикс: обновлено {fxFixed} файлов Content/fx (OpenGL-версии из APK)"
                : "fx-фикс: файлы Content/fx уже актуальны");
        }
        catch (Exception e) { Log("fx-фикс: ошибка " + e.GetType().Name + ": " + e.Message); }

        DisplaySettings.ApplyToGameConfig(ctx, Log);

        var bytes = File.ReadAllBytes(exe);
        var hash = Convert.ToHexString(SHA256.HashData(bytes));
        var mg = typeof(Game).Assembly;

        Log($"Android {Android.OS.Build.VERSION.Release} (API {(int)Android.OS.Build.VERSION.SdkInt}), {Android.OS.Build.Model}");
        Log($"Процесс: {RuntimeInformation.ProcessArchitecture}; {RuntimeInformation.FrameworkDescription}");
        Log("MonoGame в APK: " + mg.FullName);
        Log("Lifecycle: Game.Activity задан AndroidGameActivity: " + ReferenceEquals(Game.Activity, ctx));
        Log("salt.exe SHA-256: " + hash);

        AssemblyLoadContext.Default.Resolving += (alc, name) =>
        {
            if (name.Name.EndsWith(".resources")) return null;
            if (name.Name == "MonoGame.Framework") { Log("resolve: MonoGame -> версия из APK"); return mg; }
            var path = Path.Combine(dir, name.Name + ".dll");
            Log($"resolve: {name.FullName} -> {(File.Exists(path) ? "выбранный файл" : "НЕТ ФАЙЛА")}");
            return File.Exists(path) ? alc.LoadFromStream(new MemoryStream(File.ReadAllBytes(path))) : null;
        };

        using var pe = new PEReader(new MemoryStream(bytes));
        var md = pe.GetMetadataReader();
        Log($"CorFlags: {pe.PEHeaders.CorHeader.Flags}; Machine: {pe.PEHeaders.CoffHeader.Machine}");

        Log("\n-- 1. Загрузка salt.exe --");
        var loadBytes = Test7Fix.PatchAssembly(bytes, Log);
        loadBytes = AudioFix.PatchAssembly(loadBytes, Log);
        loadBytes = VibrationFix.PatchAssembly(loadBytes, Log);
        Assembly game;
        try { game = AssemblyLoadContext.Default.LoadFromStream(new MemoryStream(loadBytes)); Log("PASS " + game.FullName); }
        catch (Exception e) { Log("FAIL " + e); return; }

        Log("\n-- 2. Зависимости --");
        foreach (var h in md.AssemblyReferences)
        {
            var r = md.GetAssemblyReference(h);
            var an = new AssemblyName(md.GetString(r.Name)) { Version = r.Version };
            try { Log($"OK   {an.Name} {r.Version} -> {Assembly.Load(an).GetName().Version}"); }
            catch (Exception e) { Log($"FAIL {an.Name} {r.Version}: {e.GetType().Name}"); }
        }

        Log("\n-- 3. Типы и сигнатуры --");
        var types = new List<Type>();
        foreach (var h in md.TypeDefinitions)
        {
            var def = md.GetTypeDefinition(h);
            var label = md.GetString(def.Namespace) + "." + md.GetString(def.Name);
            if (label == ".<Module>") continue;
            try { types.Add(game.ManifestModule.ResolveType(MetadataTokens.GetToken(h))); }
            catch (Exception e) { Log($"FAIL тип игры {label}: {e.GetType().Name}: {e.Message.Split('\n')[0]}"); }
        }
        int badSig = 0;
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        foreach (var t in types)
        {
            try
            {
                foreach (var f in t.GetFields(all)) _ = f.FieldType;
                foreach (var m in t.GetMethods(all)) { _ = m.ReturnType; _ = m.GetParameters(); }
            }
            catch (Exception e) { badSig++; Log($"FAIL {t.FullName}: {e.Message}"); }
        }
        Log($"Типов загружено: {types.Count}; с ошибками сигнатур: {badSig}");

        Log("\n-- 4. Внешние типы и члены --");
        string TypeName(EntityHandle h)
        {
            if (h.Kind != HandleKind.TypeReference) return "(generic/другое)";
            var t = md.GetTypeReference((TypeReferenceHandle)h);
            var scope = t.ResolutionScope.Kind == HandleKind.AssemblyReference
                ? "[" + md.GetString(md.GetAssemblyReference((AssemblyReferenceHandle)t.ResolutionScope).Name) + "] " : "";
            return scope + md.GetString(t.Namespace) + "." + md.GetString(t.Name);
        }
        int ok = 0, fail = 0, unknown = 0;
        var module = game.ManifestModule;
        foreach (var h in md.TypeReferences)
        {
            try { module.ResolveType(MetadataTokens.GetToken(h)); ok++; }
            catch (Exception e) { fail++; Log($"FAIL тип {TypeName(h)}: {e.GetType().Name}: {e.Message}"); }
        }
        foreach (var h in md.MemberReferences)
        {
            var m = md.GetMemberReference(h);
            try { module.ResolveMember(MetadataTokens.GetToken(h)); ok++; }
            catch (Exception e)
            {
                bool generic = m.Parent.Kind == HandleKind.TypeSpecification;
                if (generic) unknown++; else fail++;
                Log($"{(generic ? "НЕ ПРОВЕРЕНО" : "FAIL")} {TypeName(m.Parent)}::{md.GetString(m.Name)}: {e.GetType().Name}");
            }
        }
        Log($"Ссылки: OK={ok}, FAIL={fail}, не проверено={unknown}");
        Log("(Ожидаемо могут не найтись System.Windows.Forms и System.ServiceModel.)");
        Log("Тела методов не компилировались: ошибки внутри них возможны позже.");

        Log("\n-- 5. Класс ProjectTower.Game1 --");
        var type = game.GetType("ProjectTower.Game1", false);
        if (type == null) { Log("FAIL класс не найден"); return; }
        Log($"Найден. Наследник Game из APK: {type.IsSubclassOf(typeof(Game))}");
        Log("Это ещё НЕ означает, что объект создаётся.");

        Log("\n-- 6. Создание объекта Game1 (без Run) --");
        Directory.SetCurrentDirectory(dir);
        // Program.Main в оригинале сначала вызывает SteamServiceMgr.Init() и GameLog.Init(); без них
        // WorldValuesMgr.worldValue == null и New Game падает с NullReferenceException в InitFromMap.
        try
        {
            var steamType = game.GetType("ProjectTower.steam.SteamServiceMgr", false);
            var steamInit = steamType?.GetMethod("Init", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);
            if (steamInit != null)
            {
                steamInit.Invoke(null, null);
                Log("SteamServiceMgr.Init() выполнен (как в Program.Main)");
            }
            else Log("FAIL SteamServiceMgr.Init не найден");

            var logType = game.GetType("ProjectTower.GameLog", false);
            var logInit = logType?.GetMethod("Init", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string) }, null);
            if (logInit != null)
            {
                var logDir = Path.Combine(dir, "logs");
                logInit.Invoke(null, new object[] { logDir });
                logType.GetMethod("WriteLog", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string) }, null)
                    ?.Invoke(null, new object[] { "Logs Started" });
                Log("GameLog.Init() выполнен, логи игры: " + logDir);
            }
        }
        catch (Exception e) { Log("FAIL инициализация сервисов: " + (e.InnerException ?? e)); }
        Game gameObj = null;
        try
        {
            TestD.Init(ctx);
            var obj = TestD.CreateGameObject(type, out string diagProxyInfo);
            Log("[testD] Game1 proxy: " + diagProxyInfo);
            Log(obj is Game ? "PASS объект Game1 создан (конструктор отработал)" : "FAIL объект не является Game");
            gameObj = obj as Game;
            GameObj = gameObj;
        }
        catch (Exception e) { Log("FAIL " + (e.InnerException ?? e)); }

        if (gameObj != null)
        {
            Log("\n-- 7. Инициализация графики / Game.Run --");
            try
            {
                var view = gameObj.Services.GetService(typeof(Android.Views.View)) as Android.Views.View;
                Log("GameView из Services: " + (view == null ? "null" : view.GetType().FullName));
                if (view != null)
                {
                    try
                    {
                        var root = new Android.Widget.FrameLayout(ctx);
                        var lp = new Android.Widget.FrameLayout.LayoutParams(
                            Android.Views.ViewGroup.LayoutParams.MatchParent,
                            Android.Views.ViewGroup.LayoutParams.MatchParent);
                        root.AddView(view, lp);
                        var overlay = new ControlsOverlay(ctx);
                        root.AddView(overlay, new Android.Widget.FrameLayout.LayoutParams(
                            Android.Views.ViewGroup.LayoutParams.MatchParent,
                            Android.Views.ViewGroup.LayoutParams.MatchParent));
                        ctx.SetContentView(root);
                        Log("Тач-оверлей управления: " + (ControlsOverlay.KeysOk
                            ? "добавлен, Keyboard.KeyDown/KeyUp найдены"
                            : "добавлен, но методы Keyboard НЕ найдены"));
                    }
                    catch (Exception e)
                    {
                        Log("FAIL оверлей: " + e.GetType().Name + ": " + e.Message);
                        ctx.SetContentView(view);
                    }
                }
                var provider = new FsContentProvider(dir, Path.Combine(Report.Dir(ctx), "content_trace.txt"));
                Provider = provider;
                TitleContainer.ContentProvider = provider;
                Log("ContentProvider установлен, корень: " + dir);
                // Диагностика (ветка graphics-debug): музыка WMA на эмуляторе роняет MediaPlayer.Prepare
                // (status=0x1) при входе в мир. Глушим Music.Update через Music.isInited=false —
                // игровые данные и логика не меняются, звук SFX остаётся.
                try
                {
                    new System.Threading.Thread(() =>
                    {
                        System.Reflection.FieldInfo f = null;
                        while (true)
                        {
                            try
                            {
                                if (f == null)
                                {
                                    var tm = GameBridge.FindGameType("ProjectTower.audio.Music");
                                    if (tm != null) f = tm.GetField("isInited", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                                }
                                if (f != null) f.SetValue(null, false);
                            }
                            catch { }
                            System.Threading.Thread.Sleep(25);
                        }
                    }) { IsBackground = true }.Start();
                }
                catch { }
                Log("Вызываю Game.Run()...");
                gameObj.Run();
                Log("Game.Run() вернулся");
                Log(provider.Summary);
            }
            catch (Exception e) { Log("FAIL Run: " + (e.InnerException ?? e)); }
        }

        var after = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(exe)));
        Log("salt.exe не изменён: " + (after == hash));
    }

    // Копирует из APK (assets/fx) в Content/fx игры все XNB с именами <файл>.fixed:
    // в APK контейнера лежат main.fixed (верх Content/fx) и bloom/BloomExtract.fixed и т.д.
    // Ничего не удаляет: заменяет только одноимённые .xnb, если содержимое отличается.
    static int ApplyFxFix(ProbeActivity ctx, string dir)
    {
        var assets = ctx.Assets;
        var fxDir = Path.Combine(dir, "Content", "fx");
        Directory.CreateDirectory(Path.Combine(fxDir, "bloom"));
        int updated = 0;
        // AssetManager.List возвращает имена с расширением (например "main.fixed") и отдельно
        // подпапку "bloom". В игре файлы называются без ".fixed": Content/fx/main.xnb и т.д.
        foreach (var asset in assets.List("fx") ?? Array.Empty<string>())
        {
            if (!asset.EndsWith(".fixed", StringComparison.OrdinalIgnoreCase)) continue;
            string name = asset.Substring(0, asset.Length - ".fixed".Length);
            string target = Path.Combine(fxDir, name + ".xnb");
            if (CopyIfDifferent(assets, "fx/" + asset, target)) updated++;
        }
        foreach (var asset in assets.List("fx/bloom") ?? Array.Empty<string>())
        {
            if (!asset.EndsWith(".fixed", StringComparison.OrdinalIgnoreCase)) continue;
            string name = asset.Substring(0, asset.Length - ".fixed".Length);
            string target = Path.Combine(fxDir, "bloom", name + ".xnb");
            if (CopyIfDifferent(assets, "fx/bloom/" + asset, target)) updated++;
        }
        return updated;
    }

    static bool CopyIfDifferent(Android.Content.Res.AssetManager assets, string asset, string target)
    {
        try
        {
            using var src = assets.Open(asset);
            using var ms = new MemoryStream();
            src.CopyTo(ms);
            var data = ms.ToArray();
            if (File.Exists(target))
            {
                var old = File.ReadAllBytes(target);
                if (old.Length == data.Length)
                {
                    bool same = true;
                    for (int i = 0; i < data.Length; i++) if (old[i] != data[i]) { same = false; break; }
                    if (same) return false;
                }
            }
            File.WriteAllBytes(target, data);
            return true;
        }
        catch { return false; }
    }
}
