using System.Reflection;
using System.Runtime.CompilerServices;
using Android.Views;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace SasDiag;

// Виртуальный геймпад: подсовывает в MonoGame.GamePad.GamePads[0] объект AndroidGamePad,
// поля которого (_buttons, _leftStick, _rightStick, _isConnected) заполняет наш экранный оверлей.
// Игра сама читает геймпад-ветку InputProfile.Update()/Player.UpdateGamepad(), если у игрока
// gamepadIdx = 0: A засчитывается, X — атака, Y — сильная атака, B — использование, крест — DPad.
static class VirtualGamepad
{
    public const int PadIndex = 0;

    static bool inited, ready;
    public static string Err;
    public static bool Ready => ready;

    static object pad;                // AndroidGamePad (виртуальный тач-пад)
    static Type tPadType;
    static Array gamePadsArr;
    static bool physicalActive;
    static FieldInfo fButtons, fLeft, fRight, fConnected, fDPadButtons, fDeviceId, fLTrig, fRTrig;

    public static void Init()
    {
        if (inited) return;
        inited = true;
        try
        {
            var asm = typeof(GamePad).Assembly;
            var tPad = asm.GetType("Microsoft.Xna.Framework.Input.AndroidGamePad", false);
            var tGP = asm.GetType("Microsoft.Xna.Framework.Input.GamePad", false);
            if (tPad == null || tGP == null) { Err = "AndroidGamePad/GamePad not found"; return; }
            tPadType = tPad;

            fButtons = tPad.GetField("_buttons", BindingFlags.Public | BindingFlags.Instance);
            fLeft = tPad.GetField("_leftStick", BindingFlags.Public | BindingFlags.Instance);
            fRight = tPad.GetField("_rightStick", BindingFlags.Public | BindingFlags.Instance);
            fConnected = tPad.GetField("_isConnected", BindingFlags.Public | BindingFlags.Instance);
            fDPadButtons = tPad.GetField("DPadButtons", BindingFlags.Public | BindingFlags.Instance);
            fDeviceId = tPad.GetField("_deviceId", BindingFlags.Public | BindingFlags.Instance);
            fLTrig = tPad.GetField("_leftTrigger", BindingFlags.Public | BindingFlags.Instance);
            fRTrig = tPad.GetField("_rightTrigger", BindingFlags.Public | BindingFlags.Instance);

            pad = RuntimeHelpers.GetUninitializedObject(tPad);
            fButtons.SetValue(pad, (Buttons)0);
            fLeft.SetValue(pad, Vector2.Zero);
            fRight.SetValue(pad, Vector2.Zero);
            fLTrig?.SetValue(pad, 0f);
            fRTrig?.SetValue(pad, 0f);
            fConnected.SetValue(pad, true);
            fDPadButtons?.SetValue(pad, false);
            // PlatformGetState проверяет InputDevice.GetDevice(_deviceId) — подставляем id существующего устройства,
            // иначе MonoGame сочтёт геймпад отключённым.
            try { var ids = Android.Views.InputDevice.GetDeviceIds(); if (ids != null && ids.Length > 0 && fDeviceId != null) fDeviceId.SetValue(pad, ids[0]); } catch { }
            // PlatformSetVibration (Player.UpdateVibration) лезет в _device — даём реальный InputDevice,
            // иначе игра падает с NRE при вибрации/геймпаде.
            try { var fDev = tPad.GetField("_device", BindingFlags.Public | BindingFlags.Instance); var ids2 = Android.Views.InputDevice.GetDeviceIds(); if (fDev != null && ids2 != null && ids2.Length > 0) fDev.SetValue(pad, Android.Views.InputDevice.GetDevice(ids2[0])); } catch { }

            var gamePadsField = tGP.GetField("GamePads", BindingFlags.NonPublic | BindingFlags.Static);
            var arr = gamePadsField?.GetValue(null) as Array;
            if (arr == null) { Err = "GamePads field not found"; return; }
            gamePadsArr = arr;
            arr.SetValue(pad, PadIndex);

            ready = true;
            Err = null;
        }
        catch (Exception e) { Err = e.GetType().Name + ": " + e.Message; ready = false; }
    }

    // Физический геймпад: отдаём слот GamePads[0] реальному AndroidGamePad,
    // чтобы оригинальная геймпад-ветка игры получала его события.
    public static void UsePhysical(Android.Views.InputDevice device)
    {
        if (!ready || device == null) return;
        try
        {
            var ctor = tPadType.GetConstructor(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null, new[] { typeof(Android.Views.InputDevice) }, null);
            if (ctor == null) { Err = "AndroidGamePad ctor not found"; return; }
            var real = ctor.Invoke(new object[] { device });
            gamePadsArr.SetValue(real, PadIndex);
            physicalActive = true;
            Err = null;
        }
        catch (Exception e) { Err = e.GetType().Name + ": " + (e.InnerException?.Message ?? e.Message); }
    }

    // Возврат тач-управления после отключения физического геймпада.
    public static void UseVirtual()
    {
        if (!ready || !physicalActive) return;
        try
        {
            fConnected.SetValue(pad, true);
            fButtons.SetValue(pad, (Buttons)0);
            fLeft.SetValue(pad, Vector2.Zero);
            fRight.SetValue(pad, Vector2.Zero);
            fLTrig?.SetValue(pad, 0f);
            fRTrig?.SetValue(pad, 0f);
            fDPadButtons?.SetValue(pad, false);
            gamePadsArr.SetValue(pad, PadIndex);
            physicalActive = false;
            BindToPlayer();
        }
        catch { }
    }

    public static void SetButtons(Buttons b)
    {
        if (!ready || physicalActive) return;
        try
        {
            fConnected.SetValue(pad, true);
            fButtons.SetValue(pad, b);
            if (fDPadButtons != null)
                fDPadButtons.SetValue(pad, (b & (Buttons.DPadUp | Buttons.DPadDown | Buttons.DPadLeft | Buttons.DPadRight)) != 0);
        }
        catch { }
    }

    public static void SetTriggers(float left, float right)
    {
        if (!ready || physicalActive) return;
        try
        {
            fLTrig?.SetValue(pad, left);
            fRTrig?.SetValue(pad, right);
        }
        catch { }
    }

    public static void SetLeftStick(Vector2 v)
    {
        if (!ready || physicalActive) return;
        try { fLeft.SetValue(pad, v); } catch { }
    }

    // Привязываем геймпад к главному игроку, чтобы игра пошла по геймпадной ветке ввода.
    public static void BindToPlayer()
    {
        if (!ready) return;
        try
        {
            var p = GameBridge.MainPlayer();
            if (p == null) return;
            var f = GameBridge.FindField(p.GetType(), "gamepadIdx");
            if (f != null && (f.GetValue(p) is int idx) && idx != PadIndex) f.SetValue(p, PadIndex);
        }
        catch { }
    }
}
