<div align="center">

<img src="docs/images/icon.png" width="72" height="72" alt="WindowTabs icon"/>

# WindowTabs

**Browser-style tabs for every window on your Windows desktop.**

[Download](https://github.com/boromyr/WindowTabs/releases) · [Features](#features) · [Getting started](#getting-started) · [Build](#build)

<img src="docs/images/hero.png" width="900" alt="Four windows grouped into tabs, shown in the title bar"/>

</div>

Put windows of any program together in one group and switch between them with tabs, as in a browser. WindowTabs runs quietly in the notification area and works with the programs you already have.

## Features

### Tabs in the title bar, or above the window

Tabs take the place of the title, so they need no extra room. Prefer them outside? Turn off **Show tabs in the window title bar** and they sit on top of the window.

<img src="docs/images/placement.png" width="900" alt="The same group with tabs in the title bar and above the window"/>

### A color for each tab

Right-click a tab and pick a color to find it at a glance.

<img src="docs/images/tab-colors.png" width="900" alt="Tabs in purple, green, blue and orange"/>

### Everything in the tab menu

Rename a tab, align the tabs, close the others, or choose which programs are grouped automatically.

<img src="docs/images/menu.png" width="560" alt="Tab menu with the color list open"/>

### Your look, your rules

Height, width, margins, spacing, borders, corners and colors, with dark presets ready to use. The settings window follows the Windows 11 style.

<p>
<img src="docs/images/settings-appearance.png" width="49%" alt="Appearance settings"/>
<img src="docs/images/settings-behavior.png" width="49%" alt="Behavior settings"/>
</p>

### And also

- **Auto grouping**: new windows of a program join its group by themselves.
- **Workspaces**: save a layout of windows and groups, and restore it later.
- **Exclusions**: keep chosen windows out of the groups.
- **Task switcher**: an optional Alt+Tab replacement that knows about groups.
- **Six languages**: English, Italiano, Español, Français, Deutsch, 日本語 (automatic, or pick one in Settings → Behavior).

## Install

Download from the [Releases](https://github.com/boromyr/WindowTabs/releases) page:

| File | Use |
|---|---|
| `WindowTabs-x.y.z-Setup.exe` | Installer. Checks for the **.NET 10 Desktop Runtime** and installs it (via `winget`, otherwise from Microsoft) if missing. |
| `WindowTabs-x.y.z-portable.zip` | Portable, self-contained: no runtime, no installation. Unzip anywhere; settings stay in the same folder (`portable.txt`). |

Windows 10/11, x64. The files are not code-signed, so SmartScreen may warn on first run; compare the SHA-256 in `SHA256SUMS.txt`.

Quick install of the runtime only: `winget install Microsoft.DotNet.DesktopRuntime.10`

## Getting started

1. Run `WindowTabs.exe`. Its icon appears in the notification area.
2. Right-click the icon, open the settings and, under **Programs**, tick **Tabs** for the programs you want. To include all of them, turn on **Enable tabs for all programs by default** under **Behavior**.
3. Drag a tab onto another window's tabs to group them, or hold <kbd>Ctrl</kbd> while dragging a window by its title bar and release it over another window.

| Action | How |
|---|---|
| Go to a tab | <kbd>Ctrl</kbd>+<kbd>1</kbd> … <kbd>9</kbd> |
| Next or previous tab | <kbd>Shift</kbd>+mouse wheel, or your own hot keys |
| Group two windows | <kbd>Ctrl</kbd>+drag a window onto another (the key can be changed) |
| Tab menu | Right-click a tab |

Settings are in `%APPDATA%\WindowTabs`, or next to the exe in portable mode (a `portable.txt` or `WindowTabsSettings.txt` beside `WindowTabs.exe`).

## Build

Needs the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```
dotnet build                             # build\bin\WtProgram\release_win-x64\
dotnet run --project Tests               # tests
.\installer\release.ps1 -Version 1.0.0   # installer + portable zip in build\dist (needs Inno Setup 6)
```

To publish a release, push a version tag (`git tag 1.0.1`, then `git push origin 1.0.1`) or run the **Release** workflow from the Actions page. It runs the tests and uploads the installer, the portable zip and the checksums.

## Credits

WindowTabs was created by **Maurice Flanagan** (Bemo Software, 2009) and open-sourced under the MIT License: [mauricef/WindowTabs](https://github.com/mauricef/WindowTabs). This repository continues the line [redgis](https://github.com/redgis/WindowTabs) → [payaneco](https://github.com/payaneco/WindowTabs) → [leafOfTree](https://github.com/leafOfTree/WindowTabs) → this fork. See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## License

MIT, see [LICENSE](LICENSE).
