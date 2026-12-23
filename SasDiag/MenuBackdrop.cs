using Android.Content;
using Android.Graphics;
using Android.OS;
using Android.Views;

namespace SasDiag;

// Фон меню в духе игры: почти чёрный градиент, большое кольцо-эмблема с древом и «солью» (пылинками).
public class MenuBackdropView : View
{
    readonly Paint bg = new(PaintFlags.AntiAlias);
    readonly Paint ring = new(PaintFlags.AntiAlias);
    readonly Paint ray = new(PaintFlags.AntiAlias);
    readonly Paint tree = new(PaintFlags.AntiAlias);
    readonly Paint vig = new(PaintFlags.AntiAlias);
    readonly Paint dust = new(PaintFlags.AntiAlias);

    float cx, cy, R, d;
    readonly List<(float x, float y, float r, float a, float vx, float vy)> particles = new();
    bool animating;
    long lastMs;
    readonly Handler handler = new(Android.OS.Looper.MainLooper);

    public MenuBackdropView(Context ctx) : base(ctx)
    {
        SetBackgroundColor(Color.Black);
    }

    protected override void OnSizeChanged(int w, int h, int oldw, int oldh)
    {
        base.OnSizeChanged(w, h, oldw, oldh);
        if (w <= 0 || h <= 0) return;
        d = Resources.DisplayMetrics.Density;
        cx = w / 2f;
        cy = h * 0.42f;
        R = Math.Min(w, h) * 0.44f;

        bg.SetShader(new LinearGradient(0, 0, 0, h,
            Color.ParseColor("#101012"), Color.ParseColor("#040405"), Shader.TileMode.Clamp));

        ring.SetStyle(Paint.Style.Stroke);
        ring.Color = Color.Argb(40, 255, 255, 255);
        ring.StrokeWidth = MathF.Max(1f, 1.3f * d);

        ray.SetStyle(Paint.Style.Stroke);
        ray.Color = Color.Argb(20, 255, 255, 255);
        ray.StrokeWidth = MathF.Max(1f, d);

        tree.SetStyle(Paint.Style.Stroke);
        tree.Color = Color.Argb(44, 255, 255, 255);
        tree.StrokeCap = Paint.Cap.Round;

        dust.Color = Color.Argb(90, 255, 255, 255);

        // пылинки «соли»
        particles.Clear();
        var rnd = new Random(777);
        for (int i = 0; i < 26; i++)
        {
            float px = (float)rnd.NextDouble() * w;
            float py = cy - R + (float)rnd.NextDouble() * R * 2.1f;
            particles.Add((px, py, (0.6f + (float)rnd.NextDouble() * 1.4f) * d,
                0.08f + (float)rnd.NextDouble() * 0.4f,
                ((float)rnd.NextDouble() - 0.5f) * 0.008f,
                -(0.004f + (float)rnd.NextDouble() * 0.012f) * d));
        }
    }

    protected override void OnAttachedToWindow()
    {
        base.OnAttachedToWindow();
        animating = true;
        lastMs = Android.OS.SystemClock.UptimeMillis();
        handler.PostDelayed(Tick, 33);
    }

    protected override void OnDetachedFromWindow()
    {
        animating = false;
        handler.RemoveCallbacksAndMessages(null);
        base.OnDetachedFromWindow();
    }

    void Tick()
    {
        if (!animating) return;
        long now = Android.OS.SystemClock.UptimeMillis();
        float dt = Math.Min(50f, now - lastMs);
        lastMs = now;
        int w = Width, h = Height;
        for (int i = 0; i < particles.Count; i++)
        {
            var p = particles[i];
            p.x += p.vx * dt; p.y += p.vy * dt;
            if (p.y < cy - R * 1.05f) { p.y = cy + R * 1.05f; p.x = (i * 97 % Math.Max(1, w)); }
            if (p.x < 0) p.x += w; else if (p.x > w) p.x -= w;
            particles[i] = p;
        }
        Invalidate();
        handler.PostDelayed(Tick, 33);
    }

    protected override void OnDraw(Canvas canvas)
    {
        base.OnDraw(canvas);
        if (canvas == null || R <= 0) return;

        canvas.DrawRect(0, 0, Width, Height, bg);

        // кольца эмблемы
        canvas.DrawCircle(cx, cy, R, ring);
        canvas.DrawCircle(cx, cy, R * 0.94f, ring);
        canvas.DrawCircle(cx, cy, R * 0.70f, ring);
        canvas.DrawCircle(cx, cy, R * 0.36f, ring);

        // лучи
        for (int i = 0; i < 16; i++)
        {
            double a = i * Math.PI * 2 / 16;
            float x1 = cx + (float)Math.Cos(a) * R * 0.36f, y1 = cy + (float)Math.Sin(a) * R * 0.36f;
            float x2 = cx + (float)Math.Cos(a) * R * 0.94f, y2 = cy + (float)Math.Sin(a) * R * 0.94f;
            canvas.DrawLine(x1, y1, x2, y2, ray);
        }

        // древо
        Branch(canvas, cx, cy + R * 0.98f, 0f, R * 0.5f, 2.4f * d, 8);
        canvas.DrawLine(cx - R * 0.30f, cy + R * 0.98f, cx + R * 0.30f, cy + R * 0.98f, ray);

        // пылинки
        foreach (var p in particles)
        {
            dust.Color = Color.Argb((int)(255 * p.a), 255, 255, 255);
            canvas.DrawCircle(p.x, p.y, p.r, dust);
        }

        // виньетка
        vig.SetShader(new RadialGradient(cx, cy, Math.Max(Width, Height) * 0.78f,
            new[] { Color.Transparent.ToArgb(), Color.Argb(120, 0, 0, 0).ToArgb(), Color.Argb(240, 0, 0, 0).ToArgb() },
            new[] { 0.45f, 0.8f, 1f }, Shader.TileMode.Clamp));
        canvas.DrawRect(0, 0, Width, Height, vig);
    }

    void Branch(Canvas c, float x, float y, float ang, float len, float w, int depth)
    {
        if (depth <= 0 || len < 1f) return;
        float x2 = x + MathF.Sin(ang) * len;
        float y2 = y - MathF.Cos(ang) * len;
        tree.StrokeWidth = w;
        c.DrawLine(x, y, x2, y2, tree);
        float nl = len * 0.72f;
        Branch(c, x2, y2, ang - 0.42f, nl, w * 0.72f, depth - 1);
        Branch(c, x2, y2, ang + 0.42f, nl, w * 0.72f, depth - 1);
        if (depth > 3) Branch(c, x2, y2, ang, nl * 0.9f, w * 0.7f, depth - 1);
    }
}
