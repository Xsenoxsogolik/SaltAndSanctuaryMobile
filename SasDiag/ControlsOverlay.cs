using System.Globalization;
using System.Reflection;
using System.Text;
using Android.Content;
using Android.Graphics;
using Android.Views;
using Microsoft.Xna.Framework.Input;
using Vector2 = Microsoft.Xna.Framework.Vector2;

namespace SasDiag;

// Экранный оверлей управления: слева аналоговый стик, справа боевые кнопки по PNG-ассетам.
// Нажатия идут в виртуальный геймпад (VirtualGamepad): стик — _leftStick,
// X/Y/Start/RB — _buttons, RT/LT — _rightTrigger/_leftTrigger.
// Дополнительно дублируются клавиши (Keyboard.KeyDown/KeyUp из MonoGame): титульный экран
// «Press A» и меню читают клавиатурную ветку (Enter/Space/WASD), поэтому клавиши нужны
// одновременно с геймпадом.
public class ControlsOverlay : View
{
    enum PadBtn { None, Light, Heavy, Dodge, Block, Jump, Heal, Inventory, Cancel, QuickPrev, QuickNext, TwoHand }

    const long MinHoldMs = 120; // короткий тап короче кадра игры — держим кнопку минимум 120 мс

    static readonly MethodInfo KeyDownMethod = typeof(Keyboard).GetMethod(
        "KeyDown", BindingFlags.NonPublic | BindingFlags.Static, null, new[] { typeof(Keycode) }, null);
    static readonly MethodInfo KeyUpMethod = typeof(Keyboard).GetMethod(
        "KeyUp", BindingFlags.NonPublic | BindingFlags.Static, null, new[] { typeof(Keycode) }, null);

    public static bool KeysOk => KeyDownMethod != null && KeyUpMethod != null;

    static readonly Keycode[] NoKeys = Array.Empty<Keycode>();
    static readonly Keycode[] KeysJump = { Keycode.Space, Keycode.Enter };
    static readonly Keycode[] KeysCancel = { Keycode.Escape };
    static readonly Keycode[] KeysDodge = { Keycode.ShiftLeft };
    static readonly Keycode[] KeysBlock = { Keycode.CtrlLeft };
    static readonly Keycode[] KeysHeal = { Keycode.F };
    static readonly Keycode[] KeysQuickPrev = { Keycode.Q };
    static readonly Keycode[] KeysQuickNext = { Keycode.E };

    static Keycode[] KeysOf(PadBtn b) => b switch
    {
        PadBtn.Jump => KeysJump,
        PadBtn.Cancel => KeysCancel,
        PadBtn.Dodge => KeysDodge,
        PadBtn.Block => KeysBlock,
        PadBtn.Heal => KeysHeal,
        PadBtn.QuickPrev => KeysQuickPrev,
        PadBtn.QuickNext => KeysQuickNext,
        _ => NoKeys,
    };

    static void SendKey(MethodInfo m, Keycode k)
    {
        if (m == null) return;
        try { m.Invoke(null, new object[] { k }); } catch { }
    }

    readonly Context ctx;
    readonly HashSet<Keycode> stickKeys = new();

    readonly Paint fill = new(PaintFlags.AntiAlias);
    readonly Paint stroke = new(PaintFlags.AntiAlias);
    readonly Paint text = new(PaintFlags.AntiAlias);
    readonly Paint bmpPaint = new(PaintFlags.AntiAlias | PaintFlags.FilterBitmap);

    Bitmap bmpStick, bmpLight, bmpHeavy, bmpDodge, bmpBlock, bmpJump, bmpHeal, bmpInventory, bmpCancel;

    float s = 1f;
    // Стик
    float sx, sy, sr, sHit;
    // Кнопки (центр и видимый радиус)
    float lx, ly, lr;
    float hx, hy, hr;
    float dx, dy, dr;
    float bx, by, br;
    float jx, jy, jr;
    float ex, ey, er;
    float ix, iy, ir;
    float px, py, pr;
    float qpx, qpy, qpr;
    float qnx, qny;
    float wx, wy, wr;
    bool wasHidden;
    bool wasInteraction;
    bool wasGamepad;
    bool editMode;
    string dragKey;
    float dragDx, dragDy;
    float editX, editY, editR;
    static readonly string[] LayoutKeys = { "stick", "light", "heavy", "dodge", "block", "jump", "heal", "inventory", "cancel", "quickPrev", "quickNext", "twoHand" };
    readonly Dictionary<string, Vector2> savedLayout = new();

    readonly Dictionary<int, PadBtn> pointerBtn = new();
    readonly Dictionary<PadBtn, int> held = new();
    readonly Dictionary<PadBtn, long> downAt = new();
    int stickPointer = -1;
    Vector2 stickVec = Vector2.Zero;

    // Контекстное сенсорное управление (оригинальные подсказки/диалоги игры).
    public ContextControls Ctx { get; private set; }

    public ControlsOverlay(Context ctx) : base(ctx)
    {
        this.ctx = ctx;
        Focusable = false;
        FocusableInTouchMode = false;
        Clickable = false;
        SetBackgroundColor(Color.Transparent);

        stroke.SetStyle(Paint.Style.Stroke);
        stroke.StrokeWidth = 2f;
        stroke.Color = Color.Argb(190, 245, 240, 228);

        text.Color = Color.Argb(235, 255, 255, 255);
        text.TextAlign = Paint.Align.Center;
        text.SetTypeface(Typeface.DefaultBold);

        bmpStick = Load(ctx, "virtual_joystick.png");
        bmpLight = Load(ctx, "button_light_attack.png");
        bmpHeavy = Load(ctx, "button_heavy_attack.png");
        bmpDodge = Load(ctx, "button_dodge.png");
        bmpBlock = Load(ctx, "button_block_shield.png");
        bmpJump = Load(ctx, "button_jump.png");
        bmpHeal = Load(ctx, "button_heal_potion.png");
        bmpInventory = Load(ctx, "button_inventory.png");
        bmpCancel = Load(ctx, "button_pause.png");

        VirtualGamepad.Init();
        Ctx = new ContextControls(ctx, () => Invalidate());
        LoadLayout();
    }

    static Bitmap Load(Context ctx, string name)
    {
        try
        {
            using var st = ctx.Assets.Open("pad/" + name);
            return BitmapFactory.DecodeStream(st);
        }
        catch { return null; }
    }

    void LoadLayout()
    {
        try
        {
            var prefs = ctx.GetSharedPreferences("pad_layout", FileCreationMode.Private);
            string raw = prefs.GetString("layout_v1", null);
            if (string.IsNullOrEmpty(raw)) return;
            foreach (var part in raw.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = part.IndexOf('=');
                int cm = eq > 0 ? part.IndexOf(',', eq + 1) : -1;
                if (eq <= 0 || cm < 0) continue;
                if (float.TryParse(part.Substring(eq + 1, cm - eq - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out float nx)
                    && float.TryParse(part.Substring(cm + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out float ny))
                    savedLayout[part.Substring(0, eq)] = new Vector2(nx, ny);
            }
        }
        catch { }
    }

    void SaveLayout()
    {
        try
        {
            var sb = new StringBuilder();
            float w = Math.Max(1, Width), h = Math.Max(1, Height);
            foreach (var k in LayoutKeys)
            {
                if (!TryGetPosition(k, out float x, out float y)) continue;
                if (sb.Length > 0) sb.Append(';');
                sb.Append(k).Append('=')
                  .Append((x / w).ToString("R", CultureInfo.InvariantCulture)).Append(',')
                  .Append((y / h).ToString("R", CultureInfo.InvariantCulture));
            }
            ctx.GetSharedPreferences("pad_layout", FileCreationMode.Private).Edit()
                .PutString("layout_v1", sb.ToString()).Apply();
        }
        catch { }
    }

    float RadiusOf(string k) => k switch
    {
        "stick" => sr,
        "light" => lr,
        "heavy" => hr,
        "dodge" => dr,
        "block" => br,
        "jump" => jr,
        "heal" => er,
        "inventory" => ir,
        "cancel" => pr,
        "quickPrev" => qpr,
        "quickNext" => qpr,
        "twoHand" => wr,
        _ => 18f * s
    };

    bool TryGetPosition(string k, out float x, out float y)
    {
        switch (k)
        {
            case "stick": x = sx; y = sy; return true;
            case "light": x = lx; y = ly; return true;
            case "heavy": x = hx; y = hy; return true;
            case "dodge": x = dx; y = dy; return true;
            case "block": x = bx; y = by; return true;
            case "jump": x = jx; y = jy; return true;
            case "heal": x = ex; y = ey; return true;
            case "inventory": x = ix; y = iy; return true;
            case "cancel": x = px; y = py; return true;
            case "quickPrev": x = qpx; y = qpy; return true;
            case "quickNext": x = qnx; y = qny; return true;
            case "twoHand": x = wx; y = wy; return true;
        }
        x = 0f; y = 0f; return false;
    }

    void SetPosition(string k, float x, float y)
    {
        switch (k)
        {
            case "stick": sx = x; sy = y; break;
            case "light": lx = x; ly = y; break;
            case "heavy": hx = x; hy = y; break;
            case "dodge": dx = x; dy = y; break;
            case "block": bx = x; by = y; break;
            case "jump": jx = x; jy = y; break;
            case "heal": ex = x; ey = y; break;
            case "inventory": ix = x; iy = y; break;
            case "cancel": px = x; py = y; break;
            case "quickPrev": qpx = x; qpy = y; break;
            case "quickNext": qnx = x; qny = y; break;
            case "twoHand": wx = x; wy = y; break;
        }
    }

    Vector2 ClampPos(string k, float x, float y)
    {
        float r = RadiusOf(k) + 4f * s;
        return new Vector2(
            Math.Clamp(x, r, Math.Max(r, Width - r)),
            Math.Clamp(y, r, Math.Max(r, Height - r)));
    }

    string HitLayout(float x, float y)
    {
        for (int i = LayoutKeys.Length - 1; i >= 0; i--)
        {
            string k = LayoutKeys[i];
            if (!TryGetPosition(k, out float cx, out float cy)) continue;
            if (InCircle(x, y, cx, cy, RadiusOf(k) * (k == "stick" ? 1.32f : 1.25f))) return k;
        }
        return null;
    }

    float ResetLeft => editX + editR * 2.3f;
    float ResetRight => ResetLeft + 78f * s;
    float ResetTop => editY - editR * 0.82f;
    float ResetBottom => editY + editR * 0.82f;

    bool HitEditButton(float x, float y) => InCircle(x, y, editX, editY, editR * 1.35f);
    bool HitResetButton(float x, float y) => x >= ResetLeft && x <= ResetRight && y >= ResetTop && y <= ResetBottom;

    void EnterEditMode()
    {
        editMode = true;
        dragKey = null;
        ReleaseAll();
        Ctx?.CancelAll();
        Invalidate();
    }

    void ExitEditMode()
    {
        editMode = false;
        dragKey = null;
        SaveLayout();
        Invalidate();
    }

    void ResetLayout()
    {
        savedLayout.Clear();
        try { ctx.GetSharedPreferences("pad_layout", FileCreationMode.Private).Edit().Remove("layout_v1").Apply(); } catch { }
        editMode = false;
        dragKey = null;
        OnSizeChanged(Width, Height, Width, Height);
        Invalidate();
    }

    void HandleEditTouch(MotionEvent e)
    {
        int action = (int)e.ActionMasked;
        if (action == (int)MotionEventActions.Down || action == (int)MotionEventActions.PointerDown)
        {
            int idx = e.ActionIndex;
            float x = e.GetX(idx), y = e.GetY(idx);
            if (HitEditButton(x, y)) { ExitEditMode(); return; }
            if (HitResetButton(x, y)) { ResetLayout(); return; }
            string k = HitLayout(x, y);
            if (k != null && TryGetPosition(k, out float cx, out float cy))
            {
                dragKey = k;
                dragDx = cx - x;
                dragDy = cy - y;
            }
        }
        else if (action == (int)MotionEventActions.Move)
        {
            if (dragKey != null && e.PointerCount > 0)
            {
                float x = e.GetX(0), y = e.GetY(0);
                var p = ClampPos(dragKey, x + dragDx, y + dragDy);
                SetPosition(dragKey, p.X, p.Y);
                Invalidate();
            }
        }
        else if (action == (int)MotionEventActions.Up || action == (int)MotionEventActions.PointerUp || action == (int)MotionEventActions.Cancel)
        {
            if (dragKey != null)
            {
                dragKey = null;
                SaveLayout();
                Invalidate();
            }
        }
    }

    protected override void OnAttachedToWindow()
    {
        base.OnAttachedToWindow();
        Ctx?.Start();
    }

    protected override void OnDetachedFromWindow()
    {
        Ctx?.Stop();
        base.OnDetachedFromWindow();
    }

    protected override void OnSizeChanged(int w, int h, int oldw, int oldh)
    {
        base.OnSizeChanged(w, h, oldw, oldh);
        if (w <= 0 || h <= 0) return;
        s = MathF.Max(0.35f, MathF.Min(w / 640f, h / 360f)); // вписываем в экран по обеим осям

        // Стик снизу слева
        sx = 86f * s;
        sy = h - 92f * s;
        sr = 60f * s;
        sHit = sr * 1.32f;

        // Правая боевая группа
        lx = w - 64f * s; ly = h - 68f * s; lr = 34f * s;      // X — лёгкая атака
        hx = w - 136f * s; hy = h - 124f * s; hr = 31f * s;     // Y — тяжёлая атака
        dx = w - 134f * s; dy = h - 58f * s; dr = 27f * s;      // RT — перекат
        bx = w - 72f * s; by = h - 142f * s; br = 25f * s;      // LT — блок
        jx = w - 202f * s; jy = h - 88f * s; jr = 26f * s;      // A — прыжок
        ex = w - 26f * s; ey = h - 118f * s; er = 21f * s;      // RB — лечение (использовать предмет)

        // Сверху справа
        ix = w - 30f * s; iy = 30f * s; ir = 21f * s;           // Start — инвентарь
        px = w - 86f * s; py = 30f * s; pr = 17f * s;           // B — отмена/пауза

        // Быстрый слот (Q/E) и переключатель хвата над стиком / справа сверху
        qpx = sx - 46f * s; qpy = sy - 86f * s; qpr = MathF.Max(12f, 17f * s);
        qnx = sx + 46f * s; qny = qpy;
        wx = w - 146f * s; wy = 30f * s; wr = MathF.Max(12f, 17f * s);

        editR = 18f * s;
        editX = 28f * s;
        editY = 28f * s;
        if (savedLayout.Count > 0)
        {
            foreach (var k in LayoutKeys)
            {
                if (!savedLayout.TryGetValue(k, out var n)) continue;
                var p = ClampPos(k, n.X * w, n.Y * h);
                SetPosition(k, p.X, p.Y);
            }
        }

        stroke.StrokeWidth = MathF.Max(2f, 1.8f * s);
    }

    PadBtn HitTest(float x, float y)
    {
        if (Ctx != null && Ctx.IsMenuNav)
        {
            if (InCircle(x, y, jx, jy, jr * 1.2f)) return PadBtn.Jump;   // A
            if (InCircle(x, y, px, py, pr * 1.2f)) return PadBtn.Cancel; // B
            return PadBtn.None;
        }
        if (InCircle(x, y, qpx, qpy, qpr * 1.25f)) return PadBtn.QuickPrev;
        if (InCircle(x, y, qnx, qny, qpr * 1.25f)) return PadBtn.QuickNext;
        if (InCircle(x, y, wx, wy, wr * 1.25f)) return PadBtn.TwoHand;
        if (InCircle(x, y, lx, ly, lr * 1.16f)) return PadBtn.Light;
        if (InCircle(x, y, hx, hy, hr * 1.16f)) return PadBtn.Heavy;
        if (InCircle(x, y, dx, dy, dr * 1.16f)) return PadBtn.Dodge;
        if (InCircle(x, y, bx, by, br * 1.16f)) return PadBtn.Block;
        if (InCircle(x, y, jx, jy, jr * 1.16f)) return PadBtn.Jump;
        if (InCircle(x, y, ex, ey, er * 1.16f)) return PadBtn.Heal;
        if (InCircle(x, y, ix, iy, ir * 1.16f)) return PadBtn.Inventory;
        if (InCircle(x, y, px, py, pr * 1.16f)) return PadBtn.Cancel;
        return PadBtn.None;
    }

    static bool InCircle(float x, float y, float cx, float cy, float r)
    {
        float ddx = x - cx, ddy = y - cy;
        return ddx * ddx + ddy * ddy <= r * r;
    }

    bool InStick(float x, float y) => InCircle(x, y, sx, sy, sHit);

    void UpdateStick(float x, float y)
    {
        float vx = (x - sx) / (sr * 0.62f);
        float vy = -(y - sy) / (sr * 0.62f);
        float len = MathF.Sqrt(vx * vx + vy * vy);
        if (len > 1f) { vx /= len; vy /= len; }
        if (len < 0.18f) { vx = 0f; vy = 0f; }
        stickVec = new Vector2(vx, vy);
        SyncStickKeys();
        SyncPad();
        Invalidate();
    }

    void ReleaseStick()
    {
        if (stickPointer < 0) return;
        stickPointer = -1;
        stickVec = Vector2.Zero;
        SyncStickKeys();
        SyncPad();
        Invalidate();
    }

    // Дублирует стик клавишами WASD: титульный экран/меню читают клавиатуру.
    void SyncStickKeys()
    {
        var want = new List<Keycode>();
        if (stickVec.X < -0.35f) want.Add(Keycode.A);
        if (stickVec.X > 0.35f) want.Add(Keycode.D);
        if (stickVec.Y > 0.35f) want.Add(Keycode.W);
        if (stickVec.Y < -0.35f) want.Add(Keycode.S);

        foreach (var k in new List<Keycode>(stickKeys))
        {
            if (want.Contains(k)) continue;
            SendKey(KeyUpMethod, k);
            stickKeys.Remove(k);
        }
        foreach (var k in want)
        {
            if (stickKeys.Contains(k)) continue;
            SendKey(KeyDownMethod, k);
            stickKeys.Add(k);
        }
    }

    // Синхронизация виртуального геймпада с текущими нажатиями оверлея.
    void SyncPad()
    {
        Microsoft.Xna.Framework.Input.Buttons b = 0;
        if (IsHeld(PadBtn.Jump)) b |= Microsoft.Xna.Framework.Input.Buttons.A;
        if (IsHeld(PadBtn.Cancel)) b |= Microsoft.Xna.Framework.Input.Buttons.B;
        if (IsHeld(PadBtn.Light)) b |= Microsoft.Xna.Framework.Input.Buttons.X;
        if (IsHeld(PadBtn.Heavy)) b |= Microsoft.Xna.Framework.Input.Buttons.Y;
        if (IsHeld(PadBtn.Heal)) b |= Microsoft.Xna.Framework.Input.Buttons.RightShoulder;
        if (IsHeld(PadBtn.Inventory)) b |= Microsoft.Xna.Framework.Input.Buttons.Start;
        VirtualGamepad.SetButtons(b);
        VirtualGamepad.SetTriggers(IsHeld(PadBtn.Block) ? 1f : 0f, IsHeld(PadBtn.Dodge) ? 1f : 0f);
        VirtualGamepad.SetLeftStick(stickVec);
    }

    void Press(int pointerId, PadBtn b)
    {
        if (b == PadBtn.None) return;
        pointerBtn[pointerId] = b;
        held.TryGetValue(b, out int n);
        held[b] = n + 1;
        if (n == 0)
        {
            downAt[b] = Android.OS.SystemClock.UptimeMillis();
            foreach (var k in KeysOf(b)) SendKey(KeyDownMethod, k);
            if (b == PadBtn.TwoHand)
            {
                bool ok = GameBridge.ToggleTwoHanded();
                Report.Add(ctx, "[pad] хват: " + (ok ? "переключён" : (GameBridge.LastError ?? "недоступно")));
            }
            Report.Add(ctx, "[pad] нажата " + b);
        }
        SyncPad();
        Invalidate();
    }

    void Release(int pointerId)
    {
        if (!pointerBtn.Remove(pointerId, out var b)) return;
        held.TryGetValue(b, out int n);
        if (n <= 1)
        {
            held.Remove(b);
            if (downAt.TryGetValue(b, out long t0))
            {
                long elapsed = Android.OS.SystemClock.UptimeMillis() - t0;
                if (elapsed < MinHoldMs)
                {
                    try { System.Threading.Thread.Sleep((int)(MinHoldMs - elapsed)); } catch { }
                }
                downAt.Remove(b);
            }
            foreach (var k in KeysOf(b)) SendKey(KeyUpMethod, k);
        }
        else held[b] = n - 1;
        SyncPad();
        Invalidate();
    }

    void ReleaseButtons()
    {
        foreach (var kv in new List<KeyValuePair<int, PadBtn>>(pointerBtn)) Release(kv.Key);
    }

    void ReleaseAll()
    {
        ReleaseButtons();
        ReleaseStick();
    }

    public override bool OnTouchEvent(MotionEvent e)
    {
        if (e == null) return true;
        if (Ctx != null && Ctx.IsLoading)
        {
            Ctx.CancelAll();
            ReleaseAll();
            return true;
        }
        if (editMode)
        {
            HandleEditTouch(e);
            return true;
        }
        if (GamepadWatcher.HasGamepad)
        {
            Ctx?.CancelAll();
            ReleaseAll();
            return true;
        }
        int action = (int)e.ActionMasked;
        if (action == (int)MotionEventActions.Down
            && (Ctx == null || !Ctx.HidesGameplay)
            && HitEditButton(e.GetX(0), e.GetY(0)))
        {
            EnterEditMode();
            return true;
        }
        // Диалог/подтверждение: обычные кнопки скрыты, касания не уходят персонажу.
        if (Ctx != null && Ctx.HidesGameplay)
        {
            if (action == (int)MotionEventActions.Down || action == (int)MotionEventActions.PointerDown)
            {
                int i0 = e.ActionIndex;
                Ctx.TryDown(e.GetPointerId(i0), e.GetX(i0), e.GetY(i0));
                Invalidate();
            }
            else if (action == (int)MotionEventActions.Move)
            {
                for (int i = 0; i < e.PointerCount; i++)
                    Ctx.TryMove(e.GetPointerId(i), e.GetX(i), e.GetY(i));
            }
            else if (action == (int)MotionEventActions.Up || action == (int)MotionEventActions.PointerUp)
            {
                int i1 = e.ActionIndex;
                Ctx.TryUp(e.GetPointerId(i1), e.GetX(i1), e.GetY(i1));
                Invalidate();
            }
            else if (action == (int)MotionEventActions.Cancel)
            {
                Ctx.CancelAll();
                Invalidate();
            }
            return true;
        }
        if (action == (int)MotionEventActions.Down || action == (int)MotionEventActions.PointerDown)
        {
            int idx = e.ActionIndex;
            int id = e.GetPointerId(idx);
            float x = e.GetX(idx), y = e.GetY(idx);
            if (Ctx != null && Ctx.TryDown(id, x, y))
            {
                // контекстная кнопка
            }
            else if (stickPointer < 0 && InStick(x, y))
            {
                stickPointer = id;
                UpdateStick(x, y);
            }
            else if (Ctx == null || !Ctx.HidesCombat
                || (Ctx.IsInteraction && InCircle(x, y, dx, dy, dr * 1.16f)))
            {
                Press(id, HitTest(x, y));
            }
            Invalidate();
        }
        else if (action == (int)MotionEventActions.Move)
        {
            for (int i = 0; i < e.PointerCount; i++)
            {
                int id = e.GetPointerId(i);
                float x = e.GetX(i), y = e.GetY(i);
                if (id == stickPointer) { UpdateStick(x, y); continue; }
                if (Ctx != null && Ctx.TryMove(id, x, y)) continue;
                if (pointerBtn.ContainsKey(id))
                {
                    pointerBtn.TryGetValue(id, out var cur);
                    PadBtn hit;
                    if (Ctx != null && Ctx.HidesCombat)
                        hit = (cur == PadBtn.Dodge && Ctx.IsInteraction && InCircle(x, y, dx, dy, dr * 1.16f))
                            ? PadBtn.Dodge : PadBtn.None;
                    else
                        hit = HitTest(x, y);
                    if (hit != cur)
                    {
                        Release(id);
                        if (hit != PadBtn.None) Press(id, hit);
                    }
                }
            }
        }
        else if (action == (int)MotionEventActions.Up || action == (int)MotionEventActions.PointerUp)
        {
            int idx = e.ActionIndex;
            int id = e.GetPointerId(idx);
            if (id == stickPointer)
                ReleaseStick();
            else if (Ctx == null || !Ctx.TryUp(id, e.GetX(idx), e.GetY(idx)))
                Release(id);
            Invalidate();
        }
        else if (action == (int)MotionEventActions.Cancel)
        {
            ReleaseAll();
            Ctx?.CancelAll();
        }
        return true;
    }

    bool IsHeld(PadBtn b) => held.TryGetValue(b, out int n) && n > 0;

    protected override void OnDraw(Canvas canvas)
    {
        base.OnDraw(canvas);
        if (canvas == null || sr <= 0) return;

        if (GamepadWatcher.HasGamepad)
        {
            if (!wasGamepad)
            {
                wasGamepad = true;
                ReleaseAll();
                Ctx?.CancelAll();
                Report.Add(ctx, "[pad] физический геймпад подключён: " + GamepadWatcher.ActiveName + " — тач-оверлей скрыт");
            }
            return;
        }
        if (wasGamepad)
        {
            wasGamepad = false;
            Ctx?.CancelAll();
            Report.Add(ctx, "[pad] физический геймпад отключён — возвращено сенсорное управление");
        }

        bool loading = Ctx != null && Ctx.IsLoading;
        bool hidden = Ctx != null && Ctx.HidesGameplay;
        bool interaction = !loading && !hidden && Ctx != null && Ctx.IsInteraction;
        if (interaction && !wasInteraction)
        {
            ReleaseButtons();
            Ctx?.CancelAll();
        }
        wasInteraction = interaction;
        bool menuOnly = !loading && Ctx != null && !hidden && !interaction && Ctx.IsMenuNav;
        bool restricted = loading || hidden || menuOnly;
        if (restricted != wasHidden)
        {
            wasHidden = restricted;
            if (restricted) ReleaseAll();
            Ctx?.CancelAll();
        }
        if (loading) return;
        if (editMode)
        {
            canvas.DrawColor(Color.Argb(70, 0, 0, 0));
            DrawStick(canvas);
            DrawCombatButtons(canvas);
            DrawEditButton(canvas, true);
            return;
        }
        if (hidden)
        {
            Ctx?.Draw(canvas, Width, Height, s);
            return;
        }
        if (interaction)
        {
            // Interaction: джойстик и перекат остаются, остальные боевые кнопки скрыты.
            DrawStick(canvas);
            DrawIcon(canvas, bmpDodge, dx, dy, dr, PadBtn.Dodge, "RT");
            DrawEditButton(canvas, false);
            Ctx?.Draw(canvas, Width, Height, s);
            return;
        }
        if (menuOnly)
        {
            // Титульный экран, главное меню или игровое меню: только стик и A/B (подтвердить/назад).
            DrawStick(canvas);
            DrawIcon(canvas, bmpJump, jx, jy, jr, PadBtn.Jump, "A");
            DrawIcon(canvas, bmpCancel, px, py, pr, PadBtn.Cancel, "B");
            DrawEditButton(canvas, false);
            Ctx?.Draw(canvas, Width, Height, s);
            return;
        }

        DrawStick(canvas);
        DrawCombatButtons(canvas);
        DrawQuickHud(canvas);
        DrawEditButton(canvas, false);
        Ctx?.Draw(canvas, Width, Height, s);
    }

    void DrawCombatButtons(Canvas canvas)
    {
        DrawIcon(canvas, bmpLight, lx, ly, lr, PadBtn.Light, "X");
        DrawIcon(canvas, bmpHeavy, hx, hy, hr, PadBtn.Heavy, "Y");
        DrawIcon(canvas, bmpDodge, dx, dy, dr, PadBtn.Dodge, "RT");
        DrawIcon(canvas, bmpBlock, bx, by, br, PadBtn.Block, "LT");
        DrawIcon(canvas, bmpJump, jx, jy, jr, PadBtn.Jump, "A");
        DrawIcon(canvas, bmpHeal, ex, ey, er, PadBtn.Heal, "RB");
        DrawIcon(canvas, bmpInventory, ix, iy, ir, PadBtn.Inventory, "≡");
        DrawIcon(canvas, bmpCancel, px, py, pr, PadBtn.Cancel, "B");
        DrawIcon(canvas, null, qpx, qpy, qpr, PadBtn.QuickPrev, "Q");
        DrawIcon(canvas, null, qnx, qny, qpr, PadBtn.QuickNext, "E");
        DrawIcon(canvas, null, wx, wy, wr, PadBtn.TwoHand, "2H");
    }

    void DrawEditButton(Canvas canvas, bool active)
    {
        DrawIcon(canvas, null, editX, editY, editR, PadBtn.None, active ? "OK" : "EDIT");
        if (!active) return;
        fill.Color = Color.Argb(95, 15, 15, 18);
        var rr = new RectF(ResetLeft, ResetTop, ResetRight, ResetBottom);
        canvas.DrawRoundRect(rr, 6f * s, 6f * s, fill);
        stroke.Color = Color.Argb(205, 235, 230, 218);
        canvas.DrawRoundRect(rr, 6f * s, 6f * s, stroke);
        stroke.Color = Color.Argb(190, 245, 240, 228);
        text.Color = Color.Argb(245, 255, 255, 255);
        text.TextSize = 10.5f * s;
        canvas.DrawText("RESET", (ResetLeft + ResetRight) / 2f, (ResetTop + ResetBottom) / 2f + 3.6f * s, text);
    }

    void DrawQuickHud(Canvas canvas)
    {
        string hud = Ctx?.QuickHud;
        if (string.IsNullOrEmpty(hud) || s <= 0) return;
        float maxW = Width - 24f * s;
        text.TextAlign = Paint.Align.Left;
        float size = 10.5f * s;
        text.TextSize = size;
        float tw = text.MeasureText(hud);
        if (tw > maxW && tw > 0)
        {
            size = MathF.Max(7f, size * maxW / tw);
            text.TextSize = size;
            tw = maxW;
        }
        float x = 12f * s;
        float y = MathF.Max(14f * s, qpy - qpr - 5f * s);
        var r = new RectF(x - 5f * s, y - size, x + tw + 5f * s, y + size * 0.45f);
        fill.Color = Color.Argb(135, 10, 10, 12);
        canvas.DrawRoundRect(r, 4f * s, 4f * s, fill);
        text.Color = Color.Argb(240, 240, 235, 222);
        canvas.DrawText(hud, x, y, text);
        text.TextAlign = Paint.Align.Center;
        text.Color = Color.Argb(235, 255, 255, 255);
    }

    void DrawStick(Canvas canvas)
    {
        bool active = stickPointer >= 0;
        bmpPaint.Alpha = active ? 235 : 190;
        if (bmpStick != null)
        {
            var dst = new RectF(sx - sr, sy - sr, sx + sr, sy + sr);
            canvas.DrawBitmap(bmpStick, null, dst, bmpPaint);
        }
        else
        {
            fill.Color = Color.Argb(active ? 90 : 45, 20, 20, 24);
            canvas.DrawCircle(sx, sy, sr, fill);
            canvas.DrawCircle(sx, sy, sr, stroke);
        }

        // Бегунок стика: смещается по вектору.
        float kx = sx + stickVec.X * sr * 0.52f;
        float ky = sy - stickVec.Y * sr * 0.52f;
        float kr = sr * 0.30f;
        fill.Color = Color.Argb(active ? 200 : 140, 235, 230, 218);
        canvas.DrawCircle(kx, ky, kr, fill);
        stroke.Color = Color.Argb(220, 70, 68, 62);
        canvas.DrawCircle(kx, ky, kr, stroke);
        stroke.Color = Color.Argb(190, 245, 240, 228);
    }

    void DrawIcon(Canvas canvas, Bitmap bmp, float cx, float cy, float r, PadBtn b, string label)
    {
        bool pressed = IsHeld(b);
        if (bmp != null)
        {
            float sc = pressed ? 0.92f : 1f;
            float rr = r * sc;
            var dst = new RectF(cx - rr, cy - rr, cx + rr, cy + rr);
            bmpPaint.Alpha = pressed ? 255 : 215;
            canvas.DrawBitmap(bmp, null, dst, bmpPaint);
            if (pressed)
            {
                fill.Color = Color.Argb(70, 255, 255, 255);
                canvas.DrawCircle(cx, cy, r * 1.05f, fill);
            }
        }
        else
        {
            fill.Color = pressed ? Color.Argb(160, 255, 255, 255) : Color.Argb(60, 255, 255, 255);
            canvas.DrawCircle(cx, cy, r, fill);
            canvas.DrawCircle(cx, cy, r, stroke);
            text.TextSize = r * (label.Length > 1 ? 0.72f : 1.0f);
            canvas.DrawText(label, cx, cy + text.TextSize * 0.36f, text);
        }
    }
}
