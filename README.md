# Salt and Sanctuary Mobile — Android ARM64 Cloud Probe

This is **Stage 0**, a minimal native .NET 10 Android ARM64 probe. It is not the game port and does not contain any Salt and Sanctuary binaries/assets.

## What this proves
- GitHub Actions can restore the .NET Android workload.
- A native Android APK can be compiled for `android-arm64`.
- The APK can report the runtime architecture, Android API level, supported device ABIs and .NET runtime version when installed on the target phone.

It does **not** prove that the Windows `salt.exe`, SharpDX, Steamworks, or MonoGame game code already runs on Android. Those require a separate compatibility/rewrite effort.

## Create the repository
1. Create a **private** GitHub repository named `SaltAndSanctuaryMobile`.
2. Upload the contents of this ZIP to the repository root (not the ZIP itself).
3. Open the **Actions** tab and enable Actions if GitHub asks.
4. Run `Build Android ARM64 Probe` from the Actions tab, or push a commit.
5. Download the `android-arm64-probe` artifact from the completed workflow.
6. Extract the APK on Android and install it. If Android blocks installation, allow this file manager/browser to install unknown apps.

## On-device check
Launch `S&S Android Runtime Probe`. A successful report should show:
- `Process architecture: Arm64`
- `Supported ABIs` includes `arm64-v8a`
- Android API and .NET runtime details

Send a screenshot of the report and the GitHub Actions build log if it fails.

## Important security rule
Do not upload `salt.exe`, Steam DLLs, proprietary game assets, save files, Steam credentials, or license data to a public repository. Keep the repository private. Do not put game files in GitHub Actions logs or artifacts. The initial probe does not need any game files.

## Next technical stage
After the ARM64 probe succeeds, inspect the original assemblies locally/offline and map their dependencies. The Windows build shown so far references SharpDX/Direct3D and Steamworks components. These are not Android-compatible drop-in dependencies. We will then choose a realistic route: locate a supported native Linux/FNA build from the user's Steam installation if obtainable, or port/replace platform-specific code. An APK probe is only the first infrastructure check.
