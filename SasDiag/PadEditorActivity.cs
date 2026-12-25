using System.Globalization;
using System.Text;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.OS;
using Android.Views;
using Vector2 = Microsoft.Xna.Framework.Vector2;

namespace SasDiag;

[Activity(Label = "Настройка управления", Exported = false,
    Theme = "@android:style/Theme.Material.NoActionBar",
    ScreenOrientation = ScreenOrientation.SensorLandscape,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize |
        ConfigChanges.ScreenLayout | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden)]
public class PadEditorActivity : Activity
{
    protected override void OnCreate(Bundle state)
    {
        base.OnCreate(state);
        if (Window != null)
            Window.SetFlags(WindowManagerFlags.Fullscreen | WindowManagerFlags.LayoutNoLimits,
                WindowManagerFlags.Fullscreen | WindowManagerFlags.LayoutNoLimits);
        UiMode.ApplyImmersive(this);
        SetContentView(new PadEditorView(this));
    }

    protected override void OnResume()
    {
        base.OnResume();
        UiMode.ApplyImmersive(this);
    }

    public override void OnWindowFocusChanged(bool hasFocus)
    {
        base.OnWindowFocusChanged(hasFocus);
        UiMode.OnFocusChanged(this, hasFocus);
    }
}

class PadEditorView : View
{
    const string PrefFile = "pad_layout";
    const string PrefV2 = "layout_v2";
    const string PrefV1 = "layout_v1";
    const float MinScale = 0.5f, MaxScale = 2.0f, ScaleStep = 0.1f;
    static readonly string[] Keys = { "stick", "light", "heavy", "dodge", "block", "jump", "heal", "inventory", "cancel", "quickPrev", "quickNext", "twoHand", "weapon" };
    static readonly Dictionary<string, string> BmpFiles = new()
    {
        ["stick"] = "virtual_joystick.png", ["light"] = "button_light_attack.png", ["heavy"] = "button_heavy_attack.png",
        ["dodge"] = "button_dodge.png", ["block"] = "button_block_shield.png", ["jump"] = "button_jump.png",
        ["heal"] = "button_heal_potion.png", ["inventory"] = "button_inventory.png", ["cancel"] = "button_pause.png"
    };
    static readonly Dictionary<string, string> Labels = new()
    {
        ["quickPrev"] = "Q", ["quickNext"] = "E", ["twoHand"] = "2H", ["weapon"] = "СЛ"
    };

    readonly Context ctx;
    readonly Dictionary<string, Vector2> pos = new();
    readonly Dictionary<string, Vector2> saved = new();
    readonly Dictionary<string, float> scale = new();
    readonly Dictionary<string, float> savedScale = new();
    readonly Dictionary<string, Bitmap> bmp = new();
    readonly Paint fill = new(PaintFlags.AntiAlias);
    readonly Paint stroke = new(PaintFlags.AntiAlias);
    readonly Paint text = new(PaintFlags.AntiAlias);
    readonly Paint bmpPaint = new(PaintFlags.AntiAlias | PaintFlags.FilterBitmap);
    float s = 1f;
    string dragKey, selectedKey;
    float dragDx, dragDy;
    RectF saveR, cancelR, resetR, minusR, plusR;

    public PadEditorView(Context ctx) : base(ctx)
    {
        this.ctx = ctx;
        SetBackgroundColor(Color.ParseColor("#0D0D12"));
        stroke.SetStyle(Paint.Style.Stroke);
        stroke.StrokeWidth = 2f;
        stroke.Color = Color.Argb(190, 245, 240, 228);
        text.Color = Color.Argb(235, 255, 255, 255);
        text.TextAlign = Paint.Align.Center;
        text.SetTypeface(Typeface.DefaultBold);
        foreach (var kv in BmpFiles)
        {
            try { using var st = ctx.Assets.Open("pad/" + kv.Value); bmp[kv.Key] = BitmapFactory.DecodeStream(st); }
            catch { }
        }
        LoadSaved();
    }

    void LoadSaved()
    {
        try
        {
            var prefs = ctx.GetSharedPreferences(PrefFile, FileCreationMode.Private);
            string raw = prefs.GetString(PrefV2, null);
            bool isV2 = !string.IsNullOrEmpty(raw);
            if (!isV2) raw = prefs.GetString(PrefV1, null);
            if (string.IsNullOrEmpty(raw)) return;
            foreach (var part in raw.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = part.IndexOf('=');
                if (eq <= 0) continue;
                string key = part.Substring(0, eq);
                var vals = part.Substring(eq + 1).Split(',');
                if (vals.Length >= 2
                    && float.TryParse(vals[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float nx)
                    && float.TryParse(vals[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float ny))
                    saved[key] = new Vector2(nx, ny);
                if (isV2 && vals.Length >= 3
                    && float.TryParse(vals[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float sc))
                    savedScale[key] = Math.Clamp(sc, MinScale, MaxScale);
            }
        }
        catch { }
    }

    void SaveLayout()
    {
        try
        {
            var sb = new StringBuilder();
            foreach (var k in Keys)
            {
                if (!pos.TryGetValue(k, out var n)) continue;
                if (sb.Length > 0) sb.Append(';');
                sb.Append(k).Append('=')
                  .Append(n.X.ToString("R", CultureInfo.InvariantCulture)).Append(',')
                  .Append(n.Y.ToString("R", CultureInfo.InvariantCulture)).Append(',')
                  .Append(ScaleOf(k).ToString("R", CultureInfo.InvariantCulture));
            }
            var edit = ctx.GetSharedPreferences(PrefFile, FileCreationMode.Private).Edit();
            edit.PutString(PrefV2, sb.ToString());
            edit.Remove(PrefV1);
            edit.Apply();
        }
        catch { }
    }

    float ScaleOf(string k) => scale.TryGetValue(k, out float v) ? Math.Clamp(v, MinScale, MaxScale) : 1f;

    float BaseRadiusOf(string k) => k switch
    {
        "stick" => 60f * s, "light" => 34f * s, "heavy" => 31f * s, "dodge" => 27f * s,
        "block" => 25f * s, "jump" => 26f * s, "heal" => 21f * s, "inventory" => 21f * s,
        "cancel" => 17f * s, _ => MathF.Max(12f, 17f * s)
    };

    float RadiusOf(string k) => BaseRadiusOf(k) * ScaleOf(k);

    PointF PosOf(string k)
    {
        if (!pos.TryGetValue(k, out var n)) n = new Vector2(0.5f, 0.5f);
        float r = RadiusOf(k) + 4f * s;
        float x = Math.Clamp(n.X * Width, r, Math.Max(r, Width - r));
        float y = Math.Clamp(n.Y * Height, r, Math.Max(r, Height - r));
        return new PointF(x, y);
    }

    void FillDefaults()
    {
        pos.Clear();
        scale.Clear();
        foreach (var kv in savedScale)
            if (kv.Value >= MinScale && kv.Value <= MaxScale) scale[kv.Key] = kv.Value;
        float w = Width, h = Height;
        s = MathF.Max(0.35f, MathF.Min(w / 640f, h / 360f));
        float sx = 86f * s, sy = h - 92f * s;
        pos["stick"] = new Vector2(sx / w, sy / h);
        pos["light"] = new Vector2((w - 64f * s) / w, (h - 68f * s) / h);
        pos["heavy"] = new Vector2((w - 136f * s) / w, (h - 124f * s) / h);
        pos["dodge"] = new Vector2((w - 134f * s) / w, (h - 58f * s) / h);
        pos["block"] = new Vector2((w - 72f * s) / w, (h - 142f * s) / h);
        pos["jump"] = new Vector2((w - 202f * s) / w, (h - 88f * s) / h);
        pos["heal"] = new Vector2((w - 26f * s) / w, (h - 118f * s) / h);
        pos["inventory"] = new Vector2((w - 30f * s) / w, 30f * s / h);
        pos["cancel"] = new Vector2((w - 86f * s) / w, 30f * s / h);
        pos["quickPrev"] = new Vector2((sx - 46f * s) / w, (sy - 86f * s) / h);
        pos["quickNext"] = new Vector2((sx + 46f * s) / w, (sy - 86f * s) / h);
        pos["twoHand"] = new Vector2((w - 146f * s) / w, 30f * s / h);
        pos["weapon"] = new Vector2((w - 206f * s) / w, 30f * s / h);
        foreach (var kv in saved)
            if (pos.ContainsKey(kv.Key)) pos[kv.Key] = kv.Value;

        float margin = 16f * s, gap = 10f * s, bh = 42f * s;
        float bw = Math.Min(150f * s, (w - 2f * margin - 2f * gap) / 3f);
        float x0 = (w - (bw * 3f + gap * 2f)) / 2f, y0 = h - margin - bh;
        saveR = new RectF(x0, y0, x0 + bw, y0 + bh);
        cancelR = new RectF(x0 + bw + gap, y0, x0 + bw * 2f + gap, y0 + bh);
        resetR = new RectF(x0 + bw * 2f + gap * 2f, y0, x0 + bw * 3f + gap * 2f, y0 + bh);

        float cw = 44f * s, ch = 38f * s, cy = 44f * s;
        minusR = new RectF(16f * s, cy, 16f * s + cw, cy + ch);
        plusR = new RectF(16f * s + cw + 6f * s, cy, 16f * s + cw * 2f + 6f * s, cy + ch);
    }

    protected override void OnSizeChanged(int w, int h, int oldw, int oldh)
    {
        base.OnSizeChanged(w, h, oldw, oldh);
        if (w <= 0 || h <= 0) return;
        FillDefaults();
        stroke.StrokeWidth = MathF.Max(2f, 1.8f * s);
    }

    void ResetLayout()
    {
        saved.Clear();
        savedScale.Clear();
        scale.Clear();
        pos.Clear();
        selectedKey = null;
        try
        {
            var edit = ctx.GetSharedPreferences(PrefFile, FileCreationMode.Private).Edit();
            edit.Remove(PrefV2);
            edit.Remove(PrefV1);
            edit.Apply();
        }
        catch { }
        FillDefaults();
        Invalidate();
    }

    void ChangeScale(string k, float delta)
    {
        if (string.IsNullOrEmpty(k)) return;
        scale[k] = Math.Clamp(ScaleOf(k) + delta, MinScale, MaxScale);
        Invalidate();
    }

    string SelText()
    {
        if (string.IsNullOrEmpty(selectedKey)) return "Выберите кнопку  •  − / + меняют размер";
        string nm = Labels.TryGetValue(selectedKey, out var lb) ? lb : selectedKey;
        return $"Выбрано: {nm}  •  {MathF.Round(ScaleOf(selectedKey) * 100f)}%  •  − / +";
    }

    protected override void OnDraw(Canvas canvas)
    {
        base.OnDraw(canvas);
        if (canvas == null || Width <= 0 || Height <= 0) return;
        canvas.DrawColor(Color.ParseColor("#0D0D12"));
        for (float x = 0; x <= Width; x += 80f * s) { fill.Color = Color.Argb(22, 255, 255, 255); canvas.DrawRect(x, 0, x + 1f, Height, fill); }
        for (float y = 0; y <= Height; y += 80f * s) { fill.Color = Color.Argb(22, 255, 255, 255); canvas.DrawRect(0, y, Width, y + 1f, fill); }

        text.TextAlign = Paint.Align.Center;
        text.Color = Color.Argb(235, 240, 235, 220);
        text.TextSize = 13f * s;
        canvas.DrawText("Тяните кнопки. Коснитесь кнопки и меняйте размер −/+.", Width / 2f, 22f * s, text);

        foreach (var k in Keys)
        {
            var p = PosOf(k);
            float r = RadiusOf(k);
            if (k == "stick")
            {
                if (bmp.TryGetValue(k, out var sb) && sb != null)
                {
                    bmpPaint.Alpha = 220;
                    canvas.DrawBitmap(sb, null, new RectF(p.X - r, p.Y - r, p.X + r, p.Y + r), bmpPaint);
                }
                else
                {
                    fill.Color = Color.Argb(60, 255, 255, 255);
                    canvas.DrawCircle(p.X, p.Y, r, fill);
                    canvas.DrawCircle(p.X, p.Y, r, stroke);
                }
                fill.Color = Color.Argb(150, 235, 230, 218);
                canvas.DrawCircle(p.X, p.Y, r * 0.28f, fill);
            }
            else if (bmp.TryGetValue(k, out var bit) && bit != null)
            {
                bmpPaint.Alpha = 230;
                canvas.DrawBitmap(bit, null, new RectF(p.X - r, p.Y - r, p.X + r, p.Y + r), bmpPaint);
            }
            else
            {
                fill.Color = Color.Argb(60, 255, 255, 255);
                canvas.DrawCircle(p.X, p.Y, r, fill);
                canvas.DrawCircle(p.X, p.Y, r, stroke);
                text.Color = Color.Argb(240, 255, 255, 255);
                string label = Labels.TryGetValue(k, out var lb) ? lb : k;
                text.TextSize = r * (label.Length > 1 ? 0.72f : 1.0f);
                canvas.DrawText(label, p.X, p.Y + text.TextSize * 0.36f, text);
            }
        }

        if (!string.IsNullOrEmpty(selectedKey) && pos.ContainsKey(selectedKey))
        {
            var sp = PosOf(selectedKey);
            float sr = RadiusOf(selectedKey);
            stroke.Color = Color.ParseColor("#E8C56A");
            stroke.StrokeWidth = MathF.Max(2f, 2.6f * s);
            canvas.DrawCircle(sp.X, sp.Y, sr + 3.5f * s, stroke);
            stroke.Color = Color.Argb(190, 245, 240, 228);
            stroke.StrokeWidth = MathF.Max(2f, 1.8f * s);
        }

        DrawAction(canvas, minusR, "−", Color.Argb(205, 64, 64, 78));
        DrawAction(canvas, plusR, "+", Color.Argb(205, 64, 64, 78));
        text.TextAlign = Paint.Align.Left;
        text.Color = Color.Argb(230, 235, 230, 218);
        text.TextSize = 11.5f * s;
        canvas.DrawText(SelText(), plusR.Right + 10f * s, minusR.CenterY() + text.TextSize * 0.35f, text);

        DrawAction(canvas, saveR, "Сохранить", Color.Argb(210, 36, 96, 62));
        DrawAction(canvas, cancelR, "Отмена", Color.Argb(205, 80, 40, 42));
        DrawAction(canvas, resetR, "Сброс", Color.Argb(205, 60, 60, 70));
    }

    void DrawAction(Canvas canvas, RectF r, string label, Color bg)
    {
        fill.Color = bg;
        canvas.DrawRoundRect(r, 8f * s, 8f * s, fill);
        stroke.Color = Color.Argb(220, 240, 235, 222);
        canvas.DrawRoundRect(r, 8f * s, 8f * s, stroke);
        text.TextAlign = Paint.Align.Center;
        text.Color = Color.Argb(248, 255, 255, 255);
        text.TextSize = 13f * s;
        canvas.DrawText(label, r.CenterX(), r.CenterY() + text.TextSize * 0.36f, text);
    }

    bool InCircle(float x, float y, PointF c, float r)
    {
        float dx = x - c.X, dy = y - c.Y;
        return dx * dx + dy * dy <= r * r;
    }

    public override bool OnTouchEvent(MotionEvent e)
    {
        if (e == null) return true;
        int action = (int)e.ActionMasked;
        if (action == (int)MotionEventActions.Down || action == (int)MotionEventActions.PointerDown)
        {
            int idx = e.ActionIndex;
            float x = e.GetX(idx), y = e.GetY(idx);
            if (saveR != null && saveR.Contains(x, y)) { SaveLayout(); ((Activity)ctx).Finish(); return true; }
            if (cancelR != null && cancelR.Contains(x, y)) { ((Activity)ctx).Finish(); return true; }
            if (resetR != null && resetR.Contains(x, y)) { ResetLayout(); return true; }
            if (minusR != null && minusR.Contains(x, y)) { ChangeScale(selectedKey, -ScaleStep); return true; }
            if (plusR != null && plusR.Contains(x, y)) { ChangeScale(selectedKey, ScaleStep); return true; }
            for (int i = Keys.Length - 1; i >= 0; i--)
            {
                string k = Keys[i];
                var c = PosOf(k);
                if (!InCircle(x, y, c, RadiusOf(k) * (k == "stick" ? 1.32f : 1.25f))) continue;
                selectedKey = k;
                dragKey = k;
                dragDx = c.X - x;
                dragDy = c.Y - y;
                Invalidate();
                break;
            }
        }
        else if (action == (int)MotionEventActions.Move)
        {
            if (dragKey != null && e.PointerCount > 0)
            {
                float r = RadiusOf(dragKey) + 4f * s;
                float x = Math.Clamp(e.GetX(0) + dragDx, r, Math.Max(r, Width - r));
                float y = Math.Clamp(e.GetY(0) + dragDy, r, Math.Max(r, Height - r));
                pos[dragKey] = new Vector2(x / Math.Max(1, Width), y / Math.Max(1, Height));
                Invalidate();
            }
        }
        else if (action == (int)MotionEventActions.Up || action == (int)MotionEventActions.PointerUp || action == (int)MotionEventActions.Cancel)
        {
            dragKey = null;
        }
        return true;
    }
}
