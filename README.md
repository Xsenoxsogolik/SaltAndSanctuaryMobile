# Salt and Sanctuary Mobile — Android ARM64 native port (in progress)

Native Android ARM64 launcher that runs the user's own Steam copy of **Salt and Sanctuary**
(`salt.exe` + `Content/`) on Android through **.NET 10 + MonoGame.Framework.Android 3.8.6.1**.
No game binaries or assets are stored in this repository or in the APK — the user imports
their own purchased copy of the game.

## Repository layout

- `SasDiag/` — current Android project source (package `local.sas.diag`, label "Salt and Sanctuary"):
  - `MainActivity.cs` — game-style launcher menu: **Играть / Импортировать данные игры / Отчёт / Выход**
    (Play / Import game data via SAF folder picker / Report / Exit), status line with file count.
  - `MenuBackdrop.cs` — custom-drawn menu background (dark gradient, emblem rings, salt-dust particles).
  - `ProbeActivity.cs`, `Probe.cs` — the game host: loads `salt.exe` (IL) against MonoGame Android,
    `SteamServiceMgr.Init()` workaround, diagnostics written to `report.txt`.
  - `ControlsOverlay.cs` — on-screen touch controls (D-pad, A = Enter, Esc) feeding MonoGame keyboard.
  - `FsContentProvider.cs` — file-based `ContentManager` provider (game data from `files/input`).
  - `Report.cs` — paths + report writer.
  - `GameBridge.cs`, `ContextControls.cs` — contextual touch controls: reads the original
    `PlayerPrompts` / `PlayerDialog` / dialog-menu state via reflection, shows an action button
    (or a list / Yes-No / Continue buttons for dialogs), performs the original
    `CharCols.CheckInteraction`, pickup notifications from `Player.pickup`.
  - `Assets/context/*.png` — contextual UI art (from the user's UI asset pack).
  - `Properties/AndroidManifest.xml` — adds `<queries>` so Android 11+ lets the app open the
    system folder picker (`ACTION_OPEN_DOCUMENT_TREE`) and save dialog (`ACTION_CREATE_DOCUMENT`).
  - `Assets/fx/*.fixed`, `Assets/fx/bloom/*.fixed` — OpenGL-recompiled effects. On start the app
    copies them over `Content/fx/*.xnb` (and `fx/bloom/*.xnb`) in the game data dir, because the
    original PC XNB effects fail in MonoGame Android with "This MGFX effect is for an older
    release of MonoGame and needs to be rebuilt".
- `SasDiag.zip` — the same `SasDiag/` sources packed for the GitHub Actions workflow.
- `.github/workflows/sas-diag.yml` — builds the diagnostic APK from `SasDiag.zip` (Release, arm64).
- `.github/workflows/build-android-arm64.yml` — early Stage 0 runtime probe (kept for history).
- `src/RuntimeProbe/` — Stage 0 runtime architecture probe app.

## How the port works

- `salt.exe` (IL-only) is loaded on the device by the app; platform assemblies are replaced by the
  app's .NET 10 + MonoGame Android build (`Resolving` handler).
- Content is read through a custom `IContentProvider`; `Content/fx` and `Content/fx/bloom`
  XNB effects were recompiled for OpenGL with `mgfxc`.
- Game data lives in the app's external files dir (`/sdcard/Android/data/local.sas.diag/files/input`)
  or internal `files/input`. It can be imported from inside the app (SAF folder picker) or pushed
  with `adb`.

## Build

GitHub Actions: run **SaS diagnostic APK** workflow (uses `SasDiag.zip`) and download the `SasDiag-apk`
artifact. Locally:

```
dotnet publish SasDiag/SasDiag.csproj -c Release -p:AndroidSdkDirectory=<android-sdk> -o out
```

## Verification status (emulator x86_64 with arm64 translation, GLES 3.0)

- `salt.exe` loads, `Game1` runs, all 33 fx effects load; full path to New Game works
  (title → main menu → character creation → «Venture Forth?» → gameplay HUD), no exceptions.
- Touch overlay works; menu renders all four items on 640×360.
- Import via SAF folder picker copies files recursively into `input` with progress and skips
  already-copied files; Report dialog shows `report.txt` and saves it via `CREATE_DOCUMENT`.
- Not yet verified on real hardware (Helio G99 / Mali-G57): performance, audio, saves.

## Important security rule

Do not upload `salt.exe`, Steam DLLs, proprietary game assets (XNB, textures, audio), save files,
Steam credentials or license data to the repository. Keep the repository private. Do not put game
files in GitHub Actions logs or artifacts.
