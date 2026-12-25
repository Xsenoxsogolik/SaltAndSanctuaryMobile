using System.Globalization;
using System.Text;
using Android.App;
using Android.Content;
using Android.Graphics;
using Android.OS;
using Android.Provider;
using Android.Util;
using Android.Views;
using Android.Widget;
using Uri = Android.Net.Uri;
using Path = System.IO.Path;

namespace SasDiag;

// Экран «Сохранения» (issue #11): импорт/экспорт/резервные копии.
// Все действия работают с оригинальным каталогом сохранений игры (SaveManager.SavesDir).
[Activity(Label = "Saves", Exported = false, Theme = "@android:style/Theme.Material.NoActionBar")]
public class SavesActivity : Activity
{
    const int ReqImport = 31, ReqExportTree = 32;

    static readonly Color Ivory = Color.ParseColor("#F1EDE2");
    static readonly Color TextCol = Color.ParseColor("#E4DFD3");
    static readonly Color Dim = Color.ParseColor("#9C978B");

    TextView statusView, backupsView, progressView;
    LinearLayout menuLayout;
    readonly List<TextView> items = new();
    int exportSlot = -1;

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

    protected override void OnResume()
    {
        base.OnResume();
        UiMode.ApplyImmersive(this);
        Refresh();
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

        var title = new TextView(this) { Text = Loc.T("saves.title"), Gravity = GravityFlags.CenterHorizontal };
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

        AddItem(Loc.T("saves.import"), Import);
        AddItem(Loc.T("saves.export"), Export);
        AddItem(Loc.T("saves.backup.create"), CreateBackup);
        AddItem(Loc.T("saves.backup.restore"), RestoreBackup);
        AddItem(Loc.T("saves.backup.delete"), DeleteBackup);
        AddItem(Loc.T("saves.back"), () => Finish());

        backupsView = new TextView(this) { Gravity = GravityFlags.CenterHorizontal };
        backupsView.SetTextSize(ComplexUnitType.Sp, 12);
        backupsView.SetTextColor(Dim);
        backupsView.SetLineSpacing(0, 1.2f);
        var blp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
        blp.TopMargin = (int)Dp(18);
        col.AddView(backupsView, blp);

        progressView = new TextView(this) { Gravity = GravityFlags.CenterHorizontal };
        progressView.SetTextSize(ComplexUnitType.Sp, 12);
        progressView.SetTextColor(Dim);
        var plp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
        plp.TopMargin = (int)Dp(12);
        col.AddView(progressView, plp);

        scroll.AddView(col);
        root.AddView(scroll, new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        SetContentView(root);
    }

    void AddItem(string label, Action action)
    {
        var tv = new TextView(this) { Text = label };
        tv.SetTextSize(ComplexUnitType.Sp, 20);
        tv.SetTextColor(TextCol);
        tv.SetTypeface(Typeface.Create("serif", TypefaceStyle.Normal), TypefaceStyle.Normal);
        tv.SetPadding((int)Dp(16), (int)Dp(5), (int)Dp(16), (int)Dp(5));
        var lp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent);
        lp.LeftMargin = (int)Dp(10);
        lp.TopMargin = (int)Dp(6);
        tv.LayoutParameters = lp;
        tv.Clickable = true;
        tv.Focusable = true;
        tv.Click += (s, e) => action();
        items.Add(tv);
        menuLayout.AddView(tv);
    }

    static string FmtSize(long bytes)
    {
        if (bytes < 1024) return bytes + " B";
        if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0.0", CultureInfo.InvariantCulture) + " KB";
        return (bytes / 1024.0 / 1024.0).ToString("0.00", CultureInfo.InvariantCulture) + " MB";
    }

    string BackupLabel(BackupInfo b)
    {
        string src = b.Source switch
        {
            "manual" => Loc.T("saves.backup.src.manual"),
            "auto_import" => Loc.T("saves.backup.src.auto_import"),
            "auto_restore" => Loc.T("saves.backup.src.auto_restore"),
            _ => b.Source ?? "",
        };
        return Loc.F("saves.backup.line", b.Created.ToString("dd.MM.yyyy HH:mm"), FmtSize(b.Size), src, b.Files, b.Id);
    }

    void Refresh()
    {
        try
        {
            var sb = new StringBuilder();
            var slots = SaveManager.ListSlots();
            bool any = false;
            foreach (var s in slots)
            {
                if (!s.HasSlv && !s.HasRand) continue;
                any = true;
                string name = s.Valid
                    ? (string.IsNullOrEmpty(s.CharName) ? Loc.T("saves.slot.no_name") : s.CharName)
                    : Loc.F("saves.slot.corrupt", s.Error ?? "?");
                string line = Loc.F("saves.slot.line", s.Slot + 1, name, FmtSize(s.Size), s.Modified.ToString("dd.MM.yyyy HH:mm"));
                if (s.HasRand) line += " · " + Loc.T("saves.slot.rand");
                sb.AppendLine(line);
            }
            statusView.Text = any ? sb.ToString().TrimEnd() : Loc.T("saves.status.none");

            var backups = SaveManager.ListBackups(this);
            var bb = new StringBuilder();
            bb.AppendLine(Loc.T("saves.backups.header"));
            if (backups.Count == 0) bb.AppendLine(Loc.T("saves.backups.none"));
            else foreach (var b in backups) bb.AppendLine(BackupLabel(b));
            backupsView.Text = bb.ToString().TrimEnd();
        }
        catch (Exception e) { statusView.Text = e.Message; }
    }

    // ---- Импорт (SAF: выбор файлов, можно несколько) ----

    void Import()
    {
        try
        {
            var i = new Intent(Intent.ActionOpenDocument);
            i.AddCategory(Intent.CategoryOpenable);
            i.SetType("*/*");
            i.PutExtra(Intent.ExtraAllowMultiple, true);
            StartActivityForResult(i, ReqImport);
        }
        catch (Exception e) { Toast.MakeText(this, e.Message, ToastLength.Long).Show(); }
    }

    string NameOf(Uri uri)
    {
        try
        {
            using var c = ContentResolver.Query(uri, new[] { OpenableColumns.DisplayName }, null, null, null);
            if (c != null && c.MoveToFirst()) return c.GetString(0);
        }
        catch { }
        return uri.LastPathSegment ?? "file";
    }

    byte[] ReadUri(Uri uri, int max)
    {
        using var s = ContentResolver.OpenInputStream(uri);
        if (s == null) throw new Exception("openInputStream returned null");
        using var ms = new MemoryStream();
        var buf = new byte[65536];
        int n, total = 0;
        while ((n = s.Read(buf, 0, buf.Length)) > 0)
        {
            total += n;
            if (total > max) throw new Exception("file too large");
            ms.Write(buf, 0, n);
        }
        return ms.ToArray();
    }

    async Task RunImportAsync(List<Uri> uris)
    {
        progressView.Text = Loc.T("saves.import") + "…";
        var files = new List<(string name, byte[] data)>();
        string readErr = null;
        await Task.Run(() =>
        {
            foreach (var u in uris)
            {
                try { files.Add((NameOf(u), ReadUri(u, 64 * 1024 * 1024))); }
                catch (Exception e) { readErr = e.Message; }
            }
        });
        progressView.Text = "";
        if (readErr != null) { ShowError(Loc.F("saves.toast.import_fail", readErr)); return; }

        var plan = SaveManager.ParseImport(files);
        if (!plan.Ok)
        {
            ShowError(Loc.F("saves.toast.import_fail", string.Join("; ", plan.Errors)));
            return;
        }
        var lines = new StringBuilder();
        foreach (var it in plan.Items)
            lines.AppendLine(Loc.F("saves.import.line", it.Slot + 1, string.IsNullOrEmpty(it.Name) ? Loc.T("saves.slot.no_name") : it.Name, FmtSize(it.Slv.Length)));
        new AlertDialog.Builder(this)
            .SetTitle(Loc.T("saves.import"))
            .SetMessage(Loc.F("saves.import.confirm", lines.ToString().TrimEnd()))
            .SetPositiveButton(Loc.T("saves.common.ok"), (s, e) => DoApply(plan))
            .SetNegativeButton(Loc.T("saves.common.cancel"), (s, e) => { })
            .Show();
    }

    void DoApply(ImportPlan plan)
    {
        bool ok = SaveManager.ApplyImport(this, plan, out var msg, out var err);
        Toast.MakeText(this, ok ? Loc.F("saves.toast.import_ok", msg) : Loc.F("saves.toast.import_fail", err), ToastLength.Long).Show();
        Refresh();
    }

    void ShowError(string text)
    {
        new AlertDialog.Builder(this)
            .SetTitle(Loc.T("saves.import"))
            .SetMessage(text)
            .SetPositiveButton(Loc.T("saves.common.ok"), (s, e) => { })
            .Show();
    }

    // ---- Экспорт (zip через SAF: выбор папки -> CreateDocument) ----

    void Export()
    {
        var slots = SaveManager.ListSlots().Where(s => s.HasSlv && s.Valid).ToList();
        if (slots.Count == 0) { Toast.MakeText(this, Loc.T("saves.status.none"), ToastLength.Long).Show(); return; }
        if (slots.Count == 1) { StartExport(slots[0].Slot); return; }
        var labels = slots.Select(s => Loc.F("saves.import.line", s.Slot + 1,
            string.IsNullOrEmpty(s.CharName) ? Loc.T("saves.slot.no_name") : s.CharName, FmtSize(s.Size))).ToArray();
        new AlertDialog.Builder(this)
            .SetTitle(Loc.T("saves.export.choose"))
            .SetItems(labels, (s, e) => StartExport(slots[e.Which].Slot))
            .SetNegativeButton(Loc.T("saves.common.cancel"), (s, e) => { })
            .Show();
    }

    void StartExport(int slot)
    {
        exportSlot = slot;
        try
        {
            var i = new Intent(Intent.ActionOpenDocumentTree);
            StartActivityForResult(i, ReqExportTree);
        }
        catch (Exception e) { Toast.MakeText(this, Loc.F("saves.toast.export_fail", e.Message), ToastLength.Long).Show(); }
    }

    void FinishExport(Uri treeUri)
    {
        try
        {
            if (exportSlot < 0) return;
            var zip = SaveManager.BuildExportZip(exportSlot, out var name, out var err);
            if (zip == null) { Toast.MakeText(this, Loc.F("saves.toast.export_fail", err), ToastLength.Long).Show(); return; }
            string parentId = DocumentsContract.GetTreeDocumentId(treeUri);
            var parent = DocumentsContract.BuildDocumentUriUsingTree(treeUri, parentId);
            var doc = DocumentsContract.CreateDocument(ContentResolver, parent, "application/zip", name);
            if (doc == null) { Toast.MakeText(this, Loc.F("saves.toast.export_fail", "createDocument returned null"), ToastLength.Long).Show(); return; }
            using (var os = ContentResolver.OpenOutputStream(doc))
            {
                if (os == null) { Toast.MakeText(this, Loc.F("saves.toast.export_fail", "openOutputStream returned null"), ToastLength.Long).Show(); return; }
                os.Write(zip, 0, zip.Length);
                os.Flush();
            }
            Toast.MakeText(this, Loc.F("saves.toast.exported", name), ToastLength.Long).Show();
        }
        catch (Exception e) { Toast.MakeText(this, Loc.F("saves.toast.export_fail", e.Message), ToastLength.Long).Show(); }
        finally { exportSlot = -1; }
    }

    // ---- Резервные копии ----

    void CreateBackup()
    {
        var id = SaveManager.CreateBackup(this, "manual", out var err);
        Toast.MakeText(this, id != null ? Loc.F("saves.toast.created", id) : Loc.F("saves.toast.import_fail", err), ToastLength.Long).Show();
        Refresh();
    }

    void RestoreBackup()
    {
        var list = SaveManager.ListBackups(this);
        if (list.Count == 0) { Toast.MakeText(this, Loc.T("saves.backups.none"), ToastLength.Short).Show(); return; }
        var labels = list.Select(BackupLabel).ToArray();
        new AlertDialog.Builder(this)
            .SetTitle(Loc.T("saves.restore.choose"))
            .SetItems(labels, (s, e) =>
            {
                var b = list[e.Which];
                new AlertDialog.Builder(this)
                    .SetTitle(Loc.T("saves.backup.restore"))
                    .SetMessage(Loc.F("saves.restore.confirm", b.Created.ToString("dd.MM.yyyy HH:mm")))
                    .SetPositiveButton(Loc.T("saves.common.ok"), (s2, e2) =>
                    {
                        bool ok = SaveManager.RestoreBackup(this, b, out var err);
                        Toast.MakeText(this, ok ? Loc.F("saves.toast.restored", b.Id) : Loc.F("saves.toast.restore_fail", err), ToastLength.Long).Show();
                        Refresh();
                    })
                    .SetNegativeButton(Loc.T("saves.common.cancel"), (s2, e2) => { })
                    .Show();
            })
            .SetNegativeButton(Loc.T("saves.common.cancel"), (s, e) => { })
            .Show();
    }

    void DeleteBackup()
    {
        var list = SaveManager.ListBackups(this);
        if (list.Count == 0) { Toast.MakeText(this, Loc.T("saves.backups.none"), ToastLength.Short).Show(); return; }
        var labels = list.Select(BackupLabel).ToArray();
        new AlertDialog.Builder(this)
            .SetTitle(Loc.T("saves.delete.choose"))
            .SetItems(labels, (s, e) =>
            {
                var b = list[e.Which];
                new AlertDialog.Builder(this)
                    .SetTitle(Loc.T("saves.backup.delete"))
                    .SetMessage(Loc.F("saves.delete.confirm", b.Created.ToString("dd.MM.yyyy HH:mm")))
                    .SetPositiveButton(Loc.T("saves.common.ok"), (s2, e2) =>
                    {
                        bool ok = SaveManager.DeleteBackup(b, out var err);
                        Toast.MakeText(this, ok ? Loc.F("saves.toast.deleted", b.Id) : Loc.F("saves.toast.import_fail", err), ToastLength.Long).Show();
                        Refresh();
                    })
                    .SetNegativeButton(Loc.T("saves.common.cancel"), (s2, e2) => { })
                    .Show();
            })
            .SetNegativeButton(Loc.T("saves.common.cancel"), (s, e) => { })
            .Show();
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (resultCode != Result.Ok || data == null) return;
        if (requestCode == ReqImport)
        {
            var uris = new List<Uri>();
            if (data.Data != null) uris.Add(data.Data);
            try
            {
                if (data.ClipData != null)
                    for (int k = 0; k < data.ClipData.ItemCount; k++)
                    {
                        var u = data.ClipData.GetItemAt(k)?.Uri;
                        if (u != null && !uris.Contains(u)) uris.Add(u);
                    }
            }
            catch { }
            if (uris.Count > 0) _ = RunImportAsync(uris);
        }
        else if (requestCode == ReqExportTree && data.Data != null)
        {
            FinishExport(data.Data);
        }
    }
}
