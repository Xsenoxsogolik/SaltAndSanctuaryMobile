using System.Reflection;
using Android.Content;
using Android.Graphics;
using Android.Views;
using Microsoft.Xna.Framework.Input;

namespace SasDiag;

// Экранный оверлей управления: D-pad (стрелки), A (Enter), B (Esc).
// Нажатия эмулируются через внутренние методы MonoGame Keyboard.KeyDown/KeyUp(Keycode).
public class ControlsOverlay : View
{
    enum Btn { None, Up, Down, Left, Right, A, B }

    static readonly MethodInfo KeyDownMethod = typeof(Keyboard).GetMethod(
        "KeyDown", BindingFlags.NonPublic | BindingFlags.Static, null, new[] { typeof(Keycode) }, null);
    static readonly MethodInfo KeyUpMethod = typeof(Keyboard).GetMethod(
        "KeyUp", BindingFlags.NonPublic | BindingFlags.Static, null, new[] { typeof(Keycode) }, null);

    public static bool KeysOk => KeyDownMethod != null && KeyUpMethod != null;

    // В игре движение по умолчанию привязано к W/A/S/D (InputProfile: up=W, left=A, down=S, right=D),
    // а меню листаются стрелками. Поэтому D-pad шлёт обе клавиши сразу: стрелку и букву.
    static readonly Keycode[] KeysUp = { Keycode.DpadUp, Keycode.W };
    static readonly Keycode[] KeysDown = { Keycode.DpadDown, Keycode.S };
    static readonly Keycode[] KeysLeft = { Keycode.DpadLeft, Keycode.A };
    static readonly Keycode[] KeysRight = { Keycode.DpadRight, Keycode.D };
    static readonly Keycode[] KeysAccept = { Keycode.Enter };
    static readonly Keycode[] KeysCancel = { Keycode.Escape };
    static readonly Keycode[] KeysNone = Array.Empty<Keycode>();

    static Keycode[] KeysOf(Btn b) => b switch
    {
        Btn.Up => KeysUp,
        Btn.Down => KeysDown,
        Btn.Left => KeysLeft,
        Btn.Right => KeysRight,
        Btn.A => KeysAccept,
        Btn.B => KeysCancel,
        _ => KeysNone,
    };

    readonly Paint fill = new(PaintFlags.AntiAlias);
    readonly Paint stroke = new(PaintFlags.AntiAlias);
    readonly Paint glyph = new(PaintFlags.AntiAlias);
    readonly Paint text = new(PaintFlags.AntiAlias);

    float s = 1f, cell, padX, padY;
    float ax, ay, ar;
    float bx, by, br;

    readonly Dictionary<int, Btn> pointerBtn = new();
    readonly Dictionary<Btn, int> held = new();

    // Контекстное сенсорное управление (оригинальные подсказки/диалоги игры).
    public ContextControls Ctx { get; private set; }

    public ControlsOverlay(Context ctx) : base(ctx)
    {
        Focusable = false;
        FocusableInTouchMode = false;
        Clickable = false;
        SetBackgroundColor(Color.Transparent);

        stroke.SetStyle(Paint.Style.Stroke);
        stroke.StrokeWidth = 2f;
        stroke.Color = Color.Argb(170, 255, 255, 255);

        glyph.Color = Color.Argb(235, 255, 255, 255);
        text.Color = Color.Argb(240, 255, 255, 255);
        text.TextAlign = Paint.Align.Center;
        text.SetTypeface(Typeface.DefaultBold);

        VirtualGamepad.Init();
        Ctx = new ContextControls(ctx, () => Invalidate());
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
        s = h / 360f;                 // масштаб от высоты (эталон 640x360)
        cell = 46f * s;               // клетка D-pad
        padX = 22f * s;
        padY = h - 22f * s - cell * 3f; // верх сетки 3x3

        ar = 30f * s;                  // A
        ax = w - ar - 28f * s;
        ay = h - ar - 28f * s;
        br = 24f * s;                  // B
        bx = ax - ar - br - 16f * s;
        by = ay - ar * 0.5f;

        stroke.StrokeWidth = MathF.Max(2f, 2f * s);
        text.TextSize = 30f * s;
    }

    Btn HitTest(float x, float y)
    {
        // D-pad: сетка 3x3
        int col = (int)((x - padX) / cell);
        int row = (int)((y - padY) / cell);
        if (col >= 0 && col <= 2 && row >= 0 && row <= 2)
        {
            if (col == 1 && row == 0) return Btn.Up;
            if (col == 1 && row == 2) return Btn.Down;
            if (col == 0 && row == 1) return Btn.Left;
            if (col == 2 && row == 1) return Btn.Right;
        }
        float dxa = x - ax, dya = y - ay;
        if (dxa * dxa + dya * dya <= ar * ar) return Btn.A;
        float dxb = x - bx, dyb = y - by;
        if (dxb * dxb + dyb * dyb <= br * br) return Btn.B;
        return Btn.None;
    }

    readonly Dictionary<Btn, long> downAt = new();
    const long MinHoldMs = 120; // короткий тап короче кадра игры — держим клавишу минимум 120 мс

    // Синхронизация виртуального геймпада с текущими нажатиями оверлея.
    void SyncPad()
    {
        Microsoft.Xna.Framework.Input.Buttons b = 0;
        if (IsHeld(Btn.Up)) b |= Microsoft.Xna.Framework.Input.Buttons.DPadUp;
        if (IsHeld(Btn.Down)) b |= Microsoft.Xna.Framework.Input.Buttons.DPadDown;
        if (IsHeld(Btn.Left)) b |= Microsoft.Xna.Framework.Input.Buttons.DPadLeft;
        if (IsHeld(Btn.Right)) b |= Microsoft.Xna.Framework.Input.Buttons.DPadRight;
        if (IsHeld(Btn.A)) b |= Microsoft.Xna.Framework.Input.Buttons.A;
        if (IsHeld(Btn.B)) b |= Microsoft.Xna.Framework.Input.Buttons.B;
        VirtualGamepad.SetButtons(b);
        var stick = Microsoft.Xna.Framework.Vector2.Zero;
        if (IsHeld(Btn.Left)) stick.X = -1f;
        if (IsHeld(Btn.Right)) stick.X = 1f;
        if (IsHeld(Btn.Up)) stick.Y = 1f;
        if (IsHeld(Btn.Down)) stick.Y = -1f;
        VirtualGamepad.SetLeftStick(stick);
    }

    void Press(int pointerId, Btn b)
    {
        if (b == Btn.None) return;
        pointerBtn[pointerId] = b;
        held.TryGetValue(b, out int n);
        held[b] = n + 1;
        if (n == 0)
        {
            downAt[b] = Android.OS.SystemClock.UptimeMillis();
            foreach (var k in KeysOf(b)) SendKey(KeyDownMethod, k);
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

    void ReleaseAll()
    {
        foreach (var kv in new List<KeyValuePair<int, Btn>>(pointerBtn)) Release(kv.Key);
    }

    static void SendKey(MethodInfo m, Keycode k)
    {
        if (m == null) return;
        try { m.Invoke(null, new object[] { k }); } catch { }
    }

    public override bool OnTouchEvent(MotionEvent e)
    {
        if (e == null) return true;
        int action = (int)e.ActionMasked;
        if (action == (int)MotionEventActions.Down || action == (int)MotionEventActions.PointerDown)
        {
            int idx = e.ActionIndex;
            int id = e.GetPointerId(idx);
            float x = e.GetX(idx), y = e.GetY(idx);
            if (Ctx == null || !Ctx.TryDown(id, x, y))
                Press(id, HitTest(x, y));
            Invalidate();
        }
        else if (action == (int)MotionEventActions.Move)
        {
            for (int i = 0; i < e.PointerCount; i++)
            {
                int id = e.GetPointerId(i);
                float x = e.GetX(i), y = e.GetY(i);
                if (Ctx != null && Ctx.TryMove(id, x, y)) continue;
                var hit = HitTest(x, y);
                pointerBtn.TryGetValue(id, out var cur);
                if (hit != cur)
                {
                    Release(id);
                    if (hit != Btn.None) Press(id, hit);
                }
            }
        }
        else if (action == (int)MotionEventActions.Up || action == (int)MotionEventActions.PointerUp)
        {
            int idx = e.ActionIndex;
            int id = e.GetPointerId(idx);
            float x = e.GetX(idx), y = e.GetY(idx);
            if (Ctx == null || !Ctx.TryUp(id, x, y))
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

    protected override void OnDraw(Canvas canvas)
    {
        base.OnDraw(canvas);
        if (canvas == null || cell <= 0) return;

        // D-pad
        DrawDpadCell(canvas, padX + cell, padY, Btn.Up);
        DrawDpadCell(canvas, padX, padY + cell, Btn.Left);
        DrawDpadCell(canvas, padX + cell * 2, padY + cell, Btn.Right);
        DrawDpadCell(canvas, padX + cell, padY + cell * 2, Btn.Down);

        DrawRoundButton(canvas, ax, ay, ar, "A", Btn.A);
        DrawRoundButton(canvas, bx, by, br, "Esc", Btn.B);

        Ctx?.Draw(canvas, Width, Height, s);
    }

    bool IsHeld(Btn b) => held.TryGetValue(b, out int n) && n > 0;

    void DrawDpadCell(Canvas canvas, float x, float y, Btn b)
    {
        var r = new RectF(x + 2 * s, y + 2 * s, x + cell - 2 * s, y + cell - 2 * s);
        fill.Color = IsHeld(b) ? Color.Argb(150, 255, 255, 255) : Color.Argb(55, 255, 255, 255);
        float rad = 10f * s;
        canvas.DrawRoundRect(r, rad, rad, fill);
        canvas.DrawRoundRect(r, rad, rad, stroke);

        // стрелка (треугольник)
        float cx = r.CenterX(), cy = r.CenterY();
        float t = cell * 0.22f;
        var path = new Android.Graphics.Path();
        switch (b)
        {
            case Btn.Up:
                path.MoveTo(cx, cy - t); path.LineTo(cx + t, cy + t * 0.8f); path.LineTo(cx - t, cy + t * 0.8f); break;
            case Btn.Down:
                path.MoveTo(cx, cy + t); path.LineTo(cx + t, cy - t * 0.8f); path.LineTo(cx - t, cy - t * 0.8f); break;
            case Btn.Left:
                path.MoveTo(cx - t, cy); path.LineTo(cx + t * 0.8f, cy - t); path.LineTo(cx + t * 0.8f, cy + t); break;
            default:
                path.MoveTo(cx + t, cy); path.LineTo(cx - t * 0.8f, cy - t); path.LineTo(cx - t * 0.8f, cy + t); break;
        }
        path.Close();
        canvas.DrawPath(path, glyph);
    }

    void DrawRoundButton(Canvas canvas, float cx, float cy, float radius, string label, Btn b)
    {
        fill.Color = IsHeld(b) ? Color.Argb(160, 255, 255, 255) : Color.Argb(60, 255, 255, 255);
        canvas.DrawCircle(cx, cy, radius, fill);
        canvas.DrawCircle(cx, cy, radius, stroke);

        text.TextSize = radius * (label.Length > 1 ? 0.72f : 1.0f);
        float baseline = cy + text.TextSize * 0.36f;
        canvas.DrawText(label, cx, baseline, text);
    }
}
