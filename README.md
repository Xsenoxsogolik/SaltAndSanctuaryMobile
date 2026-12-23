# Salt and Sanctuary Mobile — Android ARM64 native port

Native Android ARM64 launcher that runs the user's own Steam copy of **Salt and Sanctuary**
(`salt.exe` + `Content/`) on Android through **.NET 10 + MonoGame.Framework.Android 3.8.6.1**.
No game binaries or assets are stored in this repository or in the APK — the user imports
their own purchased copy of the game.

Current state and known issues: [`STATUS.md`](STATUS.md).

## Repository layout

- `SasDiag/` — current Android project source (package `local.sas.diag`, label "Salt and Sanctuary"):
  - `MainActivity.cs` — game-style launcher menu: **Играть / Импортировать данные игры / Отчёт / Выход**
    (Play / Import game data via SAF folder picker / Report / Exit), status line with file count.
  - `MenuBackdrop.cs` — custom-drawn menu background (dark gradient, emblem rings, salt-dust particles).
  - `ProbeActivity.cs`, `Probe.cs` — the game host: loads `salt.exe` (IL) against MonoGame Android,
    `SteamServiceMgr.Init()` workaround, diagnostics written to `report.txt`, patches `Content/fx`.
  - `ControlsOverlay.cs` — on-screen touch controls (D-pad, A = Enter, Esc) feeding both keyboard
    and the virtual gamepad.
  - `VirtualGamepad.cs` — fake `AndroidGamePad` placed into MonoGame `GamePad.GamePads[0]`;
    player gets `gamepadIdx = 0` so the game uses its own gamepad input branch.
  - `GameBridge.cs`, `ContextControls.cs` — contextual touch controls: reads the original
    `PlayerPrompts` / `PlayerDialog` / dialog-menu state via reflection, shows an action button
    (or a list / Yes-No / Continue buttons for dialogs), performs the original
    `CharCols.CheckInteraction`, pickup notifications from `Player.pickup`.
  - `MusicFix.cs` — patches `Song._filePath` to `file://…input/Content/sfx/music/*.wma`
    (MonoGame Android can only play songs from APK assets otherwise).
  - `FsContentProvider.cs` — file-based `ContentManager` provider (game data from `files/input`).
  - `Report.cs` — paths + report writer.
  - `Assets/context/*.png` — contextual UI art (from the user's UI asset pack).
  - `Assets/fx/*.fixed`, `Assets/fx/bloom/*.fixed` — OpenGL-recompiled effects, copied over
    `Content/fx/*.xnb` on start.
  - `Properties/AndroidManifest.xml` — `<queries>` for the SAF folder picker / save dialog.
- `SasDiag.zip` — the same `SasDiag/` sources packed for the GitHub Actions workflow.
- `.github/workflows/sas-diag.yml` — builds the diagnostic APK from `SasDiag.zip`.
- `.github/workflows/build-android-arm64.yml` — early Stage 0 runtime probe (kept for history).
- `src/RuntimeProbe/` — Stage 0 runtime architecture probe app.
- `docs/screenshots/` — emulator and phone screenshots (launcher, gameplay, HUD).

## Build

GitHub Actions: run **SaS diagnostic APK** workflow (uses `SasDiag.zip`) and download the `SasDiag-apk`
artifact. Locally:

```
dotnet publish SasDiag/SasDiag.csproj -c Release -p:AndroidSdkDirectory=<android-sdk> -o out
```

## Important security rule

Do not upload `salt.exe`, Steam DLLs, proprietary game assets (XNB, textures, audio), save files,
Steam credentials or license data to the repository. Keep the repository private. Do not put game
files in GitHub Actions logs or artifacts.
