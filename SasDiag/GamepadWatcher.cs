using Android.OS;
using Android.Views;

namespace SasDiag;

// Автоопределение физического геймпада (Bluetooth/USB) по реальным InputDevice.
// Опрос лёгкий (раз в 700 мс), без тяжёлого сканирования и без перезапуска игры.
// Клавиатура/мышь/тачскрин геймпадом не считаются.
static class GamepadWatcher
{
    const int SrcGamepad = 0x401;
    const int SrcJoystick = 0x01000010;
    const int SrcKeyboard = 0x101;
    const int SrcMouse = 0x2002;
    const int SrcTouchscreen = 0x1002;

    static long lastPoll;
    static int activeId;
    public static bool HasGamepad { get; private set; }
    public static bool LastChanged { get; private set; }
    public static string ActiveName { get; private set; } = "";

    static bool IsGamepad(InputDevice d)
    {
        try
        {
            int s = (int)d.Sources;
            bool gamepad = (s & SrcGamepad) == SrcGamepad;
            bool joystick = (s & SrcJoystick) == SrcJoystick &&
                (s & (SrcKeyboard | SrcMouse | SrcTouchscreen)) == 0;
            return gamepad || joystick;
        }
        catch { return false; }
    }

    // Возвращает true при изменении наличия геймпада.
    public static bool Update()
    {
        long now = SystemClock.UptimeMillis();
        if (now - lastPoll < 700)
        {
            LastChanged = false;
            return false;
        }
        lastPoll = now;
        int found = 0;
        string name = "";
        try
        {
            var ids = InputDevice.GetDeviceIds();
            if (ids != null)
            {
                for (int i = 0; i < ids.Length; i++)
                {
                    var d = InputDevice.GetDevice(ids[i]);
                    if (d != null && IsGamepad(d))
                    {
                        found = ids[i];
                        name = d.Name ?? "";
                        break;
                    }
                }
            }
        }
        catch { found = 0; }

        if (found != 0 && (!HasGamepad || activeId != found))
        {
            activeId = found;
            HasGamepad = true;
            ActiveName = name;
            VirtualGamepad.UsePhysical(InputDevice.GetDevice(found));
            LastChanged = true;
            return true;
        }
        if (found == 0 && HasGamepad)
        {
            HasGamepad = false;
            activeId = 0;
            ActiveName = "";
            VirtualGamepad.UseVirtual();
            LastChanged = true;
            return true;
        }
        LastChanged = false;
        return false;
    }
}
