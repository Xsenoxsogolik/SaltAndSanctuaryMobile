using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using Microsoft.Xna.Framework;

namespace SasDiag;

// Отдельный процесс: падение проверки не закрывает главный экран.
[Activity(Process = ":probe", Theme = "@android:style/Theme.NoTitleBar.Fullscreen",
    ScreenOrientation = ScreenOrientation.SensorLandscape,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize |
        ConfigChanges.ScreenLayout | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden)]
public class ProbeActivity : AndroidGameActivity
{
    bool started;
    int statusCount;

    protected override void OnCreate(Bundle state)
    {
        Report.Add(this, "ProbeActivity: вход в OnCreate");
        base.OnCreate(state);
        if (Window != null)
        {
            Window.SetFlags(WindowManagerFlags.Fullscreen, WindowManagerFlags.Fullscreen);
            Window.SetFlags(WindowManagerFlags.LayoutNoLimits, WindowManagerFlags.LayoutNoLimits);
        }
        Report.Add(this, "ProbeActivity: OnCreate(base) пройден; Game.Activity==this: " + (Game.Activity == this));
        try { Probe.Run(this); }
        catch (Exception e) { Report.Add(this, "FAIL ошибка диагностики: " + e); }
        Report.Add(this, "ProbeActivity: Probe.Run завершён (до OnResume)");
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
        if (started) return;
        started = true;
        Report.Add(this, "ProbeActivity: OnResume (base.OnResume поднял Resumed)");
        var handler = new Handler(Looper.MainLooper);
        for (int i = 1; i <= 60; i++)
        {
            int n = i;
            handler.PostDelayed(() => WriteStatus(n * 30), n * 30000);
        }
    }

    void WriteStatus(int seconds)
    {
        statusCount++;
        try
        {
            var g = Probe.GameObj;
            if (g == null) Report.Add(this, $"Статус через {seconds} с: Game1 не создан");
            else Report.Add(this, $"Статус через {seconds} с: IsActive=" + g.IsActive +
                ", GraphicsDevice=" + (g.GraphicsDevice == null ? "null" : "есть") +
                ", Content=" + (g.Content == null ? "null" : g.Content.RootDirectory));
            if (Probe.Provider != null) Report.Add(this, Probe.Provider.Summary);
        }
        catch (Exception e) { Report.Add(this, "Ошибка чтения статуса: " + e.GetType().Name + ": " + e.Message); }

        // Игра не закрывается автоматически: пользователь выходит из неё сам.
        if (statusCount == 60) Report.Add(this, "== ПРОВЕРКА ЗАВЕРШЕНА, ИГРА ПРОДОЛЖАЕТ РАБОТАТЬ ==");
    }
}
