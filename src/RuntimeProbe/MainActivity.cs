
using Android.App;
using Android.OS;
using Android.Widget;
using System;
using System.Runtime.InteropServices;

namespace RuntimeProbe;

[Activity(
    Label = "Salt and Sanctuary Mobile",
    MainLauncher = true,
    Exported = true,
    Theme = "@android:style/Theme.Material.Light.NoActionBar"
)]
public class MainActivity : Activity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        var abis = Build.SupportedAbis;

        string info =
            "SALT AND SANCTUARY MOBILE\n\n" +
            "ANDROID ARM64 COMPATIBILITY TEST\n\n" +
            "Architecture: " +
            RuntimeInformation.ProcessArchitecture + "\n\n" +
            "64-bit: " +
            System.Environment.Is64BitProcess + "\n\n" +
            "Runtime: " +
            RuntimeInformation.FrameworkDescription + "\n\n" +
            "Android API: " +
            (int)Build.VERSION.SdkInt + "\n\n" +
            "Supported ABIs: " +
            string.Join(", ", abis);

        var text = new TextView(this)
        {
            Text = info,
            TextSize = 18
        };

        text.SetTextColor(Android.Graphics.Color.Black);
        text.SetPadding(32, 48, 32, 32);

        var layout = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical
        };

        layout.SetPadding(20, 20, 20, 20);
        layout.AddView(text);

        SetContentView(layout);
    }
}
