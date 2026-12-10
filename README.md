# SteamVR_tools

A small Windows tray tool that switches PICO Connect on and off in SteamVR, so you can move between a Pico headset and a Bigscreen Beyond without editing settings by hand.

日本語: [README/README.jp.md](README/README.jp.md)

## How it works

- **Pico mode**: PICO Connect is enabled and the Beyond drivers (`driver_BeyondEyetracking`, `driver_BeyondSteamVR`) are disabled.
- **Beyond mode**: PICO Connect is disabled (`driver_pico` has `"enable": false` in `steamvr.vrsettings`) and the Beyond drivers are not disabled (their `enable` keys are removed).
- If SteamVR is running when you switch, a dialog offers **Restart** (close SteamVR, change the setting, start it again), **Do it manually** (change the setting only) or **Cancel**.
- Before every change the tool backs up `steamvr.vrsettings` (last 5 copies) and restores it if the write fails.
- The Steam install folder is detected from the registry. If that fails, you are asked to pick it once.

## Build and run

Requires the .NET 10 SDK on Windows.

```
dotnet build
dotnet test
dotnet run --project src/SteamVRTools.App
```

Settings and backups are stored under `%APPDATA%\SteamVRTools\`.

## Single exe for distribution

```
dotnet publish src/SteamVRTools.App -p:PublishProfile=win-x64
```

This writes `publish/win-x64/SteamVRTools.App.exe` (about 50 MB). The .NET runtime and `openvr_api.dll` are bundled inside, so the target PC does not need .NET installed. Upload that one file to GitHub Releases.

## Tracking check (work in progress)

`src/SteamVRTools.Tracking` is a separate measurement window that draws, in 3D, the path each device walked (one colour per device), a red × where tracking dropped out (at the last good position), the base stations with the direction they face, and the SteamVR play area (chaperone boundary, if Room Setup has been done). Right-drag to rotate, scroll to zoom, or use the Angled / Top / Side buttons. It is the first step of [issue #3](https://github.com/takarea-server/SteamVR_tools/issues/3) (a map of where Lighthouse tracking works in the room).

Open it with **Open tracking check** (トラッキング計測を開く) in the main window or the tray menu. Closing it disconnects from SteamVR and discards everything.

- It connects to SteamVR as a background app and never starts SteamVR itself. If SteamVR is not running it retries every 2 seconds.
- A device is **OK** only when it is connected, its pose is valid and its tracking result is `Running_OK`. Positions while NG are never used.
- Recording is started and stopped from this window only. Stopping keeps the paths; **Reset** (with confirmation) clears them. You can record all devices or pick some, and separately choose which devices are shown (hidden devices keep recording).
- The OK rate is shown per device and overall.
- **Save...** writes the recording to CSV (`time_s,event,serial,kind,ok,x,y,z,fx,fy,fz`; positions are left empty while NG). **Load comparison...** overlays one or more saved CSVs as dashed lines, one colour per file. For example, record once with only base station A powered and once with only B, then load both to see which station covers where.
- If there is unsaved data, closing the window (or quitting the app) asks whether to save first.
- It uses Valve's OpenVR v2.15.6 (`openvr_api.cs` and the 64-bit `openvr_api.dll`, BSD-3-Clause), stored in `src/SteamVRTools.Tracking/OpenVR/`. Because of that DLL the app is built as x64 only.

## Credits and third-party notices

- The app has a **Credits** window (the "クレジット" button in the main window, or the tray menu). It shows the MIT license, the third-party notices and the trademark notice.
- The full text of all third-party license notices is in [THIRD_PARTY_NOTICES.txt](THIRD_PARTY_NOTICES.txt). It is also embedded in the exe and shown in the Credits window.
- Bundled components: OpenVR (Valve Corporation, BSD-3-Clause) and the .NET runtime (MIT, .NET Foundation and Contributors), plus the other third-party components listed in the .NET notices.
- When you publish a release, attach `THIRD_PARTY_NOTICES.txt` next to the exe, so the notices are also delivered as a separate file.
- SteamVR, PICO, and Bigscreen Beyond are trademarks of their respective owners. SteamVR Tools is an unofficial tool.

## Status

First stage (mode switching) is implemented. See [docs/design.md](docs/design.md) for the design and what is still unverified (for example, whether anything besides PICO Connect needs switching for the Beyond 2e).
