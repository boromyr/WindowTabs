<img src="WtProgram/Resources/Bemo.ico" width="60" height="60" alt="icon" align="left"/>

# WindowTabs
<img width="988" height="108" alt="image" src="https://github.com/user-attachments/assets/95da774a-4c4a-479e-a4b3-80fef1e279f5" />

Browser-style tabbed window management for the Windows desktop. Group any windows into tabs, drag windows onto each other, switch with Ctrl+1…9.

Languages: English, Italiano, Español, Français, Deutsch, 日本語 (automatic, or pick one in Settings → Behavior).

## Install

Download from the [Releases](https://github.com/boromyr/WindowTabs/releases) page:

| File | Use |
|---|---|
| `WindowTabs-x.y.z-Setup.exe` | Installer. Checks for the **.NET 10 Desktop Runtime** and installs it (via `winget`, otherwise from Microsoft) if missing. |
| `WindowTabs-x.y.z-portable.zip` | Portable, self-contained: no runtime, no installation. Unzip anywhere; settings stay in the same folder (`portable.txt`). |

Windows 10/11, x64. The files are not code-signed, so SmartScreen may warn on first run; compare the SHA-256 in `SHA256SUMS.txt`.

Quick install of the runtime only: `winget install Microsoft.DotNet.DesktopRuntime.10`

## Usage

Run `WindowTabs.exe`; it lives in the notification area. Right-click the tray icon or a tab for settings. Settings are in `%APPDATA%\WindowTabs`, or next to the exe in portable mode (a `portable.txt` or `WindowTabsSettings.txt` beside `WindowTabs.exe`).

## Build

Needs the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```
dotnet build                             # build\bin\WtProgram\release_win-x64\
dotnet run --project Tests               # tests
.\installer\release.ps1 -Version 1.0.0   # installer + portable zip in build\dist (needs Inno Setup 6)
```

## Credits

WindowTabs was created by **Maurice Flanagan** (Bemo Software, 2009) and open-sourced under the MIT License: [mauricef/WindowTabs](https://github.com/mauricef/WindowTabs). This repository continues the line [redgis](https://github.com/redgis/WindowTabs) → [payaneco](https://github.com/payaneco/WindowTabs) → [leafOfTree](https://github.com/leafOfTree/WindowTabs) → this fork. See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## License

MIT, see [LICENSE](LICENSE).
