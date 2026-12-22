
using Android.App;
using Android.OS;
using Android.Widget;
using System.Runtime.InteropServices;

namespace RuntimeProbe;

[Activity(
    Label = "RuntimeProbe",
    MainLauncher = true,
    Exported = true,
    Theme = "@android:style/Theme.Material.Light.NoActionBar"
)]
public class MainActivity : Activity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        string[] abis = Build.SupportedAbis ?? Array.Empty<string>();

        var info =
            "Salt & Sanctuary Mobile\n\n" +
            "Android ARM64 Compatibility Test\n\n" +
            "Architecture: " + RuntimeInformation.ProcessArchitecture + "\n" +
            "64-bit: " + System.Environment.Is64BitProcess + "\n" +
            "Runtime: " + RuntimeInformation.FrameworkDescription + "\n" +
            "Android API: " + (int)Build.VERSION.SdkInt + "\n" +
            "ABIs: " + string.Join(", ", abis);

        var text = new TextView(this)
        {
            Text = info,
            TextSize = 18
        };

        text.SetPadding(32, 48, 32, 32);
        SetContentView(text);
    }
}
