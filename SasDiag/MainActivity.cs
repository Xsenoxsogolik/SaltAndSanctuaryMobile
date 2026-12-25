using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.OS;
using Android.Provider;
using Android.Views;
using Android.Widget;
using Android.Util;
using Uri = Android.Net.Uri;
using Path = System.IO.Path;
using Environment = System.Environment;

namespace SasDiag;

[Activity(Label = "Salt and Sanctuary", MainLauncher = true, Exported = true,
    Icon = "@mipmap/ic_launcher", Theme = "@android:style/Theme.Material.NoActionBar")]
public class MainActivity : Activity
{
    const int ReqImportTree = 21, ReqSaveReport = 22;
    const string TelegramUrl = "https://t.me/imasodaMewgenics";

    static readonly Color Ivory = Color.ParseColor("#F1EDE2");
    static readonly Color TextCol = Color.ParseColor("#E4DFD3");
    static readonly Color Dim = Color.ParseColor("#9C978B");

    TextView statusView, progressView, resolutionItem;
    LinearLayout menuLayout;
    readonly List<TextView> items = new();
    int selected;
    bool importing;

    float Dp(float v) => v * Resources.DisplayMetrics.Density;

    protected override void OnCreate(Bundle state)
    {
        base.OnCreate(state);
        Loc.Init(this);
        if (Window != null)
        {
            Window.SetFlags(WindowManagerFlags.Fullscreen, WindowManagerFlags.Fullscreen);
            Window.SetFlags(WindowManagerFlags.LayoutNoLimits, WindowManagerFlags.LayoutNoLimits);
            Window.SetStatusBarColor(Color.ParseColor("#050506"));
        }
        BuildUi();
        UiMode.ApplyImmersive(this);
    }

    public override void OnWindowFocusChanged(bool hasFocus)
    {
        base.OnWindowFocusChanged(hasFocus);
        UiMode.OnFocusChanged(this, hasFocus);
    }

    void BuildUi()
    {
        var root = new FrameLayout(this);
        root.AddView(new MenuBackdropView(this), new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));

        var scroll = new ScrollView(this) { FillViewport = true };
        var col = new LinearLayout(this) { Orientation = Orientation.Vertical };
        col.SetPadding((int)Dp(22), (int)Dp(24), (int)Dp(22), (int)Dp(16));

        var cap = new TextView(this) { Text = "ANDROID PORT", Gravity = GravityFlags.CenterHorizontal };
        cap.SetTextSize(ComplexUnitType.Sp, 11);
        cap.SetTextColor(Dim);
        cap.LetterSpacing = 0.35f;
        cap.SetTypeface(Typeface.Create("serif", TypefaceStyle.Normal), TypefaceStyle.Normal);
        col.AddView(cap);

        var title = new TextView(this) { Text = "SALT AND SANCTUARY", Gravity = GravityFlags.CenterHorizontal };
        title.SetTextSize(ComplexUnitType.Sp, 26);
        title.SetTextColor(Ivory);
        title.LetterSpacing = 0.10f;
        title.SetTypeface(Typeface.Create("serif", TypefaceStyle.Bold), TypefaceStyle.Bold);
        var tlp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
        tlp.TopMargin = (int)Dp(4);
        col.AddView(title, tlp);

        var orn = new TextView(this) { Text = "—  ✦  —", Gravity = GravityFlags.CenterHorizontal };
        orn.SetTextSize(ComplexUnitType.Sp, 13);
        orn.SetTextColor(Dim);
        col.AddView(orn);

        statusView = new TextView(this) { Gravity = GravityFlags.CenterHorizontal };
        statusView.SetTextSize(ComplexUnitType.Sp, 13);
        statusView.SetTextColor(TextCol);
        statusView.SetLineSpacing(0, 1.2f);
        var slp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
        slp.TopMargin = (int)Dp(12);
        col.AddView(statusView, slp);

        menuLayout = new LinearLayout(this) { Orientation = Orientation.Vertical };
        var mlp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
        mlp.TopMargin = (int)Dp(12);
        col.AddView(menuLayout, mlp);

        AddItem(Loc.T("launcher.play"), Play);
        AddItem(Loc.T("launcher.import_data"), Import);
        AddItem(Loc.T("launcher.saves"), OpenSaves);
        AddItem(Loc.Lang == "ru" ? "Настроить управление" : "Edit controls", OpenPadEditor);
        resolutionItem = AddItem(ResolutionMenuText(), PickResolution);
        AddItem(Loc.T("launcher.report"), ShowReport);
        AddItem(Loc.T("launcher.language") + ": " + (Loc.Lang == "ru" ? "Русский" : "English"), ToggleLanguage);
        AddItem(Loc.T("launcher.exit"), () => Finish());

        progressView = new TextView(this) { Gravity = GravityFlags.CenterHorizontal };
        progressView.SetTextSize(ComplexUnitType.Sp, 12);
        progressView.SetTextColor(Dim);
        progressView.SetLineSpacing(0, 1.15f);
        var plp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
        plp.TopMargin = (int)Dp(26);
        col.AddView(progressView, plp);

        var tg = new TextView(this) { Gravity = GravityFlags.CenterHorizontal };
        tg.Text = "Telegram: t.me/imasodaMewgenics";
        tg.SetTextSize(ComplexUnitType.Sp, 12);
        tg.SetTextColor(Color.ParseColor("#C9B37E"));
        tg.Clickable = true;
        tg.Focusable = false;
        tg.Click += (s, e) => OpenTelegram();
        var glp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent);
        glp.Gravity = GravityFlags.CenterHorizontal;
        glp.TopMargin = (int)Dp(14);
        col.AddView(tg, glp);

        var footer = new TextView(this) { Gravity = GravityFlags.CenterHorizontal };
        footer.Text = Loc.T("launcher.footer");
        footer.SetTextSize(ComplexUnitType.Sp, 10);
        footer.SetTextColor(Color.ParseColor("#6F6B62"));
        var flp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
        flp.TopMargin = (int)Dp(8);
        col.AddView(footer, flp);

        scroll.AddView(col);
        root.AddView(scroll, new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));

        SetContentView(root);
        SelectItem(0);
    }

    TextView AddItem(string label, Action action)
    {
        var tv = new TextView(this) { Text = label };
        tv.SetTextSize(ComplexUnitType.Sp, 21);
        tv.SetTextColor(TextCol);
        tv.SetTypeface(Typeface.Create("serif", TypefaceStyle.Normal), TypefaceStyle.Normal);
        tv.SetPadding((int)Dp(16), (int)Dp(5), (int)Dp(16), (int)Dp(5));
        var lp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent);
        lp.LeftMargin = (int)Dp(10);
        lp.TopMargin = (int)Dp(8);
        tv.LayoutParameters = lp;
        tv.Clickable = true;
        tv.Focusable = true;
        tv.FocusableInTouchMode = false;
        int idx = items.Count;
        tv.Click += (s, e) => { SelectItem(idx); action(); };
        tv.FocusChange += (s, e) => { if (e.HasFocus) SelectItem(idx); };
        items.Add(tv);
        menuLayout.AddView(tv);
        return tv;
    }

    Drawable MakeBox()
    {
        var d = new GradientDrawable();
        d.SetColor(Color.Transparent);
        d.SetStroke((int)MathF.Max(2f, Dp(1.6f)), Ivory);
        d.SetCornerRadius(Dp(1));
        return d;
    }

    void SelectItem(int i)
    {
        selected = i;
        for (int j = 0; j < items.Count; j++)
        {
            items[j].Background = (j == i) ? MakeBox() : null;
            items[j].SetTextColor(j == i ? Ivory : TextCol);
        }
    }

    protected override void OnResume()
    {
        base.OnResume();
        UiMode.ApplyImmersive(this);
        RefreshStatus();
        if (resolutionItem != null) resolutionItem.Text = ResolutionMenuText();
    }

    string ResolutionMenuText() =>
        (Loc.Lang == "ru" ? "Разрешение рендеринга: " : "Render resolution: ") + DisplaySettings.Label(this);

    void PickResolution()
    {
        var labels = new[]
        {
            Loc.Lang == "ru" ? "Нативное (как экран)" : "Native (screen)",
            "1920×1080", "1600×900", "1280×720"
        };
        var values = DisplaySettings.Values;
        int cur = Array.IndexOf(values, DisplaySettings.Get(this));
        if (cur < 0) cur = 0;
        new AlertDialog.Builder(this)
            .SetTitle(Loc.Lang == "ru" ? "Разрешение рендеринга" : "Render resolution")
            .SetSingleChoiceItems(labels, cur, (s, e) =>
            {
                DisplaySettings.Set(this, values[e.Which]);
                if (resolutionItem != null) resolutionItem.Text = ResolutionMenuText();
                Toast.MakeText(this, Loc.Lang == "ru"
                    ? "Применится при следующем запуске игры"
                    : "Applies on next game launch", ToastLength.Short).Show();
                (s as Android.Content.IDialogInterface)?.Dismiss();
            })
            .SetNegativeButton(Loc.Lang == "ru" ? "Отмена" : "Cancel", (s, e) => { })
            .Show();
    }

    void RefreshStatus()
    {
        if (statusView == null) return;
        try
        {
            var dir = Report.Input(this);
            if (File.Exists(Path.Combine(dir, "salt.exe")))
            {
                int files = Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Length;
                statusView.Text = Loc.F("launcher.status.data_ready", files);
            }
            else
            {
                statusView.Text = Loc.T("launcher.status.no_data");
            }
        }
        catch (Exception e) { statusView.Text = Loc.T("launcher.status.error") + e.Message; }
    }

    // ---- Пункты меню ----

    void OpenSaves()
    {
        try { StartActivity(new Intent(this, typeof(SavesActivity))); }
        catch (Exception e) { Toast.MakeText(this, e.Message, ToastLength.Long).Show(); }
    }

    void OpenPadEditor()
    {
        try { StartActivity(new Intent(this, typeof(PadEditorActivity))); }
        catch (Exception e) { Toast.MakeText(this, e.Message, ToastLength.Long).Show(); }
    }

    void ToggleLanguage()
    {
        Loc.Toggle(this);
        Recreate();
    }

    void Play()
    {
        if (importing) { Toast.MakeText(this, Loc.T("launcher.toast.importing"), ToastLength.Short).Show(); return; }
        var input = Report.Input(this);
        if (!File.Exists(Path.Combine(input, "salt.exe")))
        {
            Toast.MakeText(this, Loc.T("launcher.toast.import_first"), ToastLength.Long).Show();
            return;
        }
        try { if (File.Exists(Report.File_(this))) File.Delete(Report.File_(this)); } catch { }
        Report.Add(this, "== СТАРТ ==");
        Report.Add(this, "Запускается процесс проверки...");
        StartActivity(new Intent(this, typeof(ProbeActivity)));
    }

    void Import()
    {
        if (importing) { Toast.MakeText(this, Loc.T("launcher.toast.import_running"), ToastLength.Short).Show(); return; }
        try
        {
            var intent = new Intent(Intent.ActionOpenDocumentTree);
            StartActivityForResult(intent, ReqImportTree);
        }
        catch (Exception e)
        {
            Toast.MakeText(this, Loc.T("launcher.toast.folder_err") + e.Message, ToastLength.Long).Show();
        }
    }

    void OpenTelegram()
    {
        try
        {
            var i = new Intent(Intent.ActionView, Uri.Parse(TelegramUrl));
            i.AddFlags(ActivityFlags.NewTask);
            StartActivity(i);
        }
        catch
        {
            try
            {
                var i = new Intent(Intent.ActionView, Uri.Parse("tg://resolve?domain=imasodaMewgenics"));
                i.AddFlags(ActivityFlags.NewTask);
                StartActivity(i);
            }
            catch
            {
                Toast.MakeText(this, Loc.T("launcher.link") + TelegramUrl, ToastLength.Long).Show();
            }
        }
    }

    void ShowReport()
    {
        var path = Report.File_(this);
        string text = File.Exists(path) ? File.ReadAllText(path) : Loc.T("launcher.report.none");
        var tv = new TextView(this) { Text = text };
        tv.SetTextSize(ComplexUnitType.Sp, 11);
        tv.SetTextColor(Color.ParseColor("#DDD8CC"));
        tv.SetTypeface(Typeface.Monospace, TypefaceStyle.Normal);
        tv.SetTextIsSelectable(true);
        tv.SetPadding((int)Dp(18), (int)Dp(12), (int)Dp(18), (int)Dp(12));
        var sv = new ScrollView(this);
        sv.AddView(tv);
        new AlertDialog.Builder(this)
            .SetTitle(Loc.T("launcher.report.title"))
            .SetView(sv)
            .SetPositiveButton(Loc.T("launcher.report.close"), (s, e) => { })
            .SetNeutralButton(Loc.T("launcher.report.save"), (s, e) => SaveReport())
            .Show();
    }

    void SaveReport()
    {
        var i = new Intent(Intent.ActionCreateDocument);
        i.AddCategory(Intent.CategoryOpenable);
        i.SetType("text/plain");
        i.PutExtra(Intent.ExtraTitle, "sas_report.txt");
        StartActivityForResult(i, ReqSaveReport);
    }

    // ---- Импорт данных игры через SAF (выбор папки) ----

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (resultCode != Result.Ok || data == null || data.Data == null) return;

        if (requestCode == ReqImportTree)
        {
            try { ContentResolver.TakePersistableUriPermission(data.Data, ActivityFlags.GrantReadUriPermission); } catch { }
            RunImport(data.Data);
        }
        else if (requestCode == ReqSaveReport)
        {
            try
            {
                using var o = ContentResolver.OpenOutputStream(data.Data, "wt");
                using var w = new StreamWriter(o);
                w.Write(File.Exists(Report.File_(this)) ? File.ReadAllText(Report.File_(this)) : Loc.T("launcher.report.no_text"));
                Toast.MakeText(this, Loc.T("launcher.report.saved"), ToastLength.Short).Show();
            }
            catch (Exception e) { Toast.MakeText(this, e.Message, ToastLength.Long).Show(); }
        }
    }

    async void RunImport(Uri treeUri)
    {
        if (importing) return;
        importing = true;
        progressView.Text = Loc.T("launcher.import.progress_title");
        string dst = Report.Input(this);
        int copied = 0, skipped = 0;
        long last = 0;
        try
        {
            string rootId = DocumentsContract.GetTreeDocumentId(treeUri);
            var docs = new List<(string id, string rel, long size)>();
            await Task.Run(() => CollectDocs(treeUri, rootId, "", docs));
            if (docs.Count == 0)
            {
                progressView.Text = Loc.T("launcher.import.empty");
                return;
            }
            await Task.Run(() =>
            {
                foreach (var doc in docs)
                {
                    string target = Path.Combine(dst, doc.rel);
                    string parent = Path.GetDirectoryName(target);
                    if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                    if (File.Exists(target) && doc.size >= 0 && new FileInfo(target).Length == doc.size)
                    {
                        skipped++;
                    }
                    else
                    {
                        using var src = ContentResolver.OpenInputStream(
                            DocumentsContract.BuildDocumentUriUsingTree(treeUri, doc.id));
                        if (src == null) continue;
                        using var outFs = File.Create(target);
                        src.CopyTo(outFs);
                        copied++;
                    }
                    long now = Environment.TickCount64;
                    if (now - last > 200)
                    {
                        last = now;
                        string msg = Loc.F("launcher.import.progress", copied + skipped, docs.Count, Path.GetFileName(doc.rel));
                        RunOnUiThread(() => { if (progressView != null) progressView.Text = msg; });
                    }
                }
            });
            progressView.Text = Loc.F("launcher.import.done", copied, skipped, docs.Count);
        }
        catch (Exception e)
        {
            progressView.Text = Loc.T("launcher.import.error") + e.Message;
        }
        finally
        {
            importing = false;
            RefreshStatus();
        }
    }

    void CollectDocs(Uri treeUri, string parentId, string rel, List<(string id, string rel, long size)> list)
    {
        var childrenUri = DocumentsContract.BuildChildDocumentsUriUsingTree(treeUri, parentId);
        string[] cols =
        {
            DocumentsContract.Document.ColumnDocumentId,
            DocumentsContract.Document.ColumnDisplayName,
            DocumentsContract.Document.ColumnMimeType,
            DocumentsContract.Document.ColumnSize,
        };
        using var c = ContentResolver.Query(childrenUri, cols, null, null, null);
        if (c == null) return;
        while (c.MoveToNext())
        {
            string id = c.GetString(0);
            string name = c.GetString(1) ?? "";
            string mime = c.GetString(2) ?? "";
            long size = c.IsNull(3) ? -1 : c.GetLong(3);
            name = Path.GetFileName(name.Replace('\\', '/').Trim('/'));
            if (string.IsNullOrEmpty(name) || name == "." || name == "..") continue;
            string childRel = string.IsNullOrEmpty(rel) ? name : rel + "/" + name;
            if (mime == DocumentsContract.Document.MimeTypeDir)
                CollectDocs(treeUri, id, childRel, list);
            else
                list.Add((id, childRel, size));
        }
    }
}
