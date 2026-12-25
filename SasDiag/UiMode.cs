using Android.App;
using Android.OS;
using Android.Views;

namespace SasDiag;

// Issue #21 (P0): скрытие системных панелей (статус-бар + навигация) и
// восстановление immersive-режима после возврата фокуса/из другого приложения.
static class UiMode
{
    public static void ApplyImmersive(Activity a)
    {
        try
        {
            var w = a?.Window;
            if (w == null) return;
            w.AddFlags(WindowManagerFlags.Fullscreen | WindowManagerFlags.LayoutNoLimits);
            if (Build.VERSION.SdkInt >= BuildVersionCodes.R)
            {
                w.SetDecorFitsSystemWindows(false);
                var c = w.InsetsController;
                if (c != null)
                {
                    c.Hide(1 | 2); // WindowInsets.Type.statusBars() | navigationBars()
                    c.SystemBarsBehavior = 2; // BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
                }
            }
            else
            {
#pragma warning disable CS0618
                w.DecorView.SystemUiVisibility = (StatusBarVisibility)(
                    SystemUiFlags.LayoutStable |
                    SystemUiFlags.LayoutHideNavigation |
                    SystemUiFlags.LayoutFullscreen |
                    SystemUiFlags.HideNavigation |
                    SystemUiFlags.Fullscreen |
                    SystemUiFlags.ImmersiveSticky);
#pragma warning restore CS0618
            }
        }
        catch { }
    }

    public static void OnFocusChanged(Activity a, bool hasFocus)
    {
        if (hasFocus) ApplyImmersive(a);
    }
}
