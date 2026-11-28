# MyDesktopMenu

**English** | [中文](README.md)

[![Platform](https://img.shields.io/badge/platform-Windows_11_x64-blue)](#-introduction)
[![License](https://img.shields.io/badge/license-MIT-green)](#-license)

A Windows desktop organizer built with **WinUI3 + C#**: your desktop icons live in a Start-menu-style panel while the desktop keeps only the wallpaper. A real pinned taskbar button toggles the panel; desktop icons are restored on exit.

## Table of Contents

- [🎯 Introduction](#-introduction)
- [✨ Features](#-features)
- [🖼️ Screenshots](#-screenshots)
- [🚀 Installation](#-installation)
- [🛠️ Build from source](#-build-from-source)
- [🤝 Contributing](#-contributing)
- [📄 License](#-license)

## 🎯 Introduction

| Basic info | |
| --- | --- |
| Project name | MyDesktopMenu |
| Summary | A WinUI3 / C# Windows desktop organizer: takes over desktop icons in place and hosts them in a Start-menu-style panel with native shell interactions identical to the desktop |
| Tech stack | C# (82.3%), WinUI3 (Windows App SDK 2.7), Inno Setup (installer) |
| Supported OS | Windows 11 x64 (22H2+, tested on 25H2); requires .NET 8 Desktop Runtime and Windows App SDK 2.7 Runtime |

Desktop files are never moved or copied: takeover only hides the desktop icon view while files stay in the Desktop folder; disabling takeover or exiting restores them. The panel is toggled by a pinned taskbar button (single-instance IPC) and behaves like the Start menu: clicking outside, other taskbar buttons, or Esc dismisses it.

## ✨ Features

- **Desktop takeover & restore**: hide/show desktop icons, files stay in place; special icons (This PC, Recycle Bin, …) follow the system "Desktop Icon Settings" checkboxes.
- **Start-menu-style panel**: native acrylic/mica material and rounded corners; search filtering; small/medium/large icon views; name/size/type/date/manual sorting.
- **Desktop-identical icons**: folder content thumbnails, image previews, shortcut overlay badges; crisp type icons for non-thumbnail kinds.
- **Native shell context menus**: per-file menus match the desktop item-for-item (Open with / Cut / Copy / Delete / Properties …); background menu offers View / Sort / Refresh / Paste / New.
- **Desktop-sourced New submenu**: includes Office/WPS registered entries; created files and naming rules (`New <type name>`, `(2)` collision suffix) match Explorer.
- **Drag-to-reorder**: live drag ghost; drop intent by halves — left half inserts before the target, right half after; order persisted.
- **Settings panel**: draggable title strip, centered on open; native Win11 toggle switches; panel size/material/color/opacity/preview toggles; taskbar pinning; custom app icon (ico/png/jpg/bmp, one-click restore to default); update check.
- **Silent updates**: GitHub Releases channel; downloads and installs over the previous install directory, then relaunches.
- **About window**: tray menu entry with version and project info.

## 🖼️ Screenshots

| Panel | Settings |
| --- | --- |
| ![Panel](screenshots/panel.png) | ![Settings](screenshots/settings.png) |

| Background menu & New | Search |
| --- | --- |
| ![Background menu](screenshots/context-blank.png) | ![Search](screenshots/search.png) |

| Taken over | Restored |
| --- | --- |
| ![Takeover](screenshots/desktop-takeover.png) | ![Restored](screenshots/desktop-restored.png) |

| Taskbar button | Update check |
| --- | --- |
| ![Taskbar button](screenshots/taskbar-button.png) | ![Update](screenshots/update.png) |

| About |
| --- |
| ![About](screenshots/about.png) |

## 🚀 Installation

**End users**: download `MyDesktopMenu-Setup-<version>.exe` from [Releases](https://github.com/StimedX/MyDesktopMenu/releases) and run it. Missing runtimes (.NET 8 Desktop / Windows App SDK 2.7) are offered for download by the installer. Default install location is `{localappdata}\Programs\MyDesktopMenu`; updates install back into the previous directory.

After install, a pinned MyDesktopMenu taskbar button appears (confirm pinning in Settings on first run); clicking it toggles the panel. The tray icon double-click opens the panel; its right-click menu offers Open panel / Settings / About / Exit.

**Developers**: see below; the output is an unpackaged WinUI3 app that runs directly.

## 🛠️ Build from source

Prerequisites:

- Windows 11 x64 + .NET 8 SDK
- Windows App SDK 2.7 NuGet restore (automatic on first build)
- Optional: Inno Setup 6 portable in `tools\is6\` (installer packaging, not committed)

`build.bat` at the repository root wraps the current WinUI3 Release build:

```bat
build.bat
:: equivalent to:
dotnet build winui\MyDesktopMenu.csproj -c Release
```

Output: `winui\bin\Release\net8.0-windows10.0.19041.0\win-x64\MyDesktopMenu.exe`.

Optional installer packaging:

```bat
tools\is6\ISCC.exe setup.iss
:: output: dist\MyDesktopMenu-Setup-<version>.exe
```

Notes: `src/` holds an early WPF prototype kept for reference only; the legacy csc/WPF path in old `build.bat` is retired. Maintainer flow: changes are verified in the development workspace, then synced to this mirror and pushed via `publish-to-git.ps1`; Release assets are uploaded separately.

## 🤝 Contributing

1. Open an [Issue](https://github.com/StimedX/MyDesktopMenu/issues) with reproduction steps and OS version.
2. Fork and branch from `main`.
3. Make sure `build.bat` passes and verify interactions on a real machine (panel / context menus / drag / update).
4. Submit a focused PR describing motivation and verification.

Style: match existing files (4-space indent, explicit types, Chinese UI strings); code-only WinUI3 windows are hidden and reused — never `Close()`.

## 📄 License

[MIT](LICENSE).