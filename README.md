# Windows 11 MD3

[![Build & Release](https://github.com/oliver-lebaigue-bright-bench/win11-MD3/actions/workflows/ci-release.yml/badge.svg)](https://github.com/oliver-lebaigue-bright-bench/win11-MD3/actions/workflows/ci-release.yml)
[![Release](https://img.shields.io/github/v/release/oliver-lebaigue-bright-bench/win11-MD3?display_name=tag)](https://github.com/oliver-lebaigue-bright-bench/win11-MD3/releases)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)
[![.NET 10](https://img.shields.io/badge/.NET-10.0%20WPF-512BD4)](https://dotnet.microsoft.com/download/dotnet/10.0)

A safe, user-mode **Windows 11 desktop companion** built in **C# / .NET 10 (WPF)** that reimagines everyday Windows 11 shell surfaces with **Material Design 3**, **Material 3 Expressive shapes & spring motion**, fully customizable **4-edge floating taskbars**, and live **Material You** wallpaper theming.

---

## Highlights

- **4-Edge Floating Taskbar (Bottom, Top, Left, Right)**:
  - Three independently togglable floating shell pills — **Weather**, **App Dock**, and **System Tray & Clock** — with transparent pass-through gaps between pills.
  - Real Windows desktop work-area reservation via native `SHAppBarMessage` (`PerMonitorV2` DPI-aware across mixed-DPI multi-monitor setups) so maximized and tiled apps fit cleanly around your custom taskbar with zero flicker.
  - Safely hides the native Windows taskbar (`Shell_TrayWnd` + `Shell_SecondaryTrayWnd`) and releases its bottom reserved spacing while active (no phantom gap in Top, Left, or Right layouts), unconditionally restoring your exact original taskbar state on exit, sign-out, crash recovery, or **Restore Windows Defaults**.
- **Material 3 Expressive Shapes & Motion**:
  - 17 custom DPI-independent vector shapes (`Squircle`, `Cookie4/6/7/9/12`, `Sunny`, `VerySunny`, `Clover4Leaf`, `Clover8Leaf`, `Flower`, `SoftBurst`, `Gem`, `Arch`, `Slanted`, `Pill`, `Circle`) across Weather, Widgets, Calendar, Start Menu, Settings, Onboarding, and File Explorer.
  - Expressive button corner-radius morphing on press, pill-morphing active Quick Settings tiles, thick-track vertical-handle M3 sliders, and edge-aware spring animations (with full Reduced Motion support).
- **Dynamic Material You HCT Engine + 12 Curated Color Schemes**:
  - Watches your active Windows wallpaper (`SPI_GETDESKWALLPAPER` + `TranscodedWallpaper`), extracts dominant and accent seed colors in CAM16 / CIE L* HCT color space, and generates full Light and Dark MD3 palettes.
  - Includes **12 built-in manual MD3 color schemes** (*Lavender Bloom*, *Ocean Sapphire*, *Emerald Grove*, *Sunset Coral*, *Rose Quartz*, *Amber Gold*, *Teal Lagoon*, *Crimson Velvet*, *Indigo Night*, *Sage Moss*, *Magenta Pulse*, and *Slate Graphite*) as one-click overrides.
- **Complete Customizable Shell Suite**:
  - **Taskbar Layout Studio**: Live interactive desktop preview, edge placement, dock alignment, corner styles (`Pill` / `Rounded` / `Sharp`), pill thickness/margin/spacing sliders, dock section reordering, and individual visibility toggles for every taskbar pill, flyout panel, and inner element — persisted atomically in `%LOCALAPPDATA%\Windows11MD3\settings.json`.
  - **Start Menu**: Instant search across real installed UWP + Win32 apps, 6×3 Pinned grid with pager, A–Z All Apps list with pin/unpin controls, Recommended real recent files, and real account/settings/power footer.
  - **Quick Settings, Calendar & Widgets**: Live Wi-Fi/Bluetooth toggles & inline sub-pages, Dark Mode toggle, Battery Saver, Core Audio master volume slider & mute, DDC/CI display brightness slider, monthly Calendar with Focus countdown timer, Notifications card (`Win+N` handoff), and live Weather + System Snapshot widgets.
  - **Optional MD3 File Explorer**: Multi-tab file manager with breadcrumbs, live search, M3-shaped Quick Access cards, Recent files, Recycle Bin delete with confirmation, and one-click handoff to native Windows Explorer.
- **Zero-Risk User-Mode Architecture**:
  - Zero Administrator rights, zero Explorer DLL injection, zero system file patching, and zero third-party NuGet dependencies.

---

## Installation

### Option 1: Download Prebuilt Release (Recommended)
1. Go to the [Releases](https://github.com/oliver-lebaigue-bright-bench/win11-MD3/releases) page.
2. Download either:
   - `Win11Md3-v*-win-x64-self-contained.zip` — **No prerequisites** (includes .NET runtime), or
   - `Win11Md3-v*-win-x64.zip` — Smaller download (requires [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)).
3. Extract the ZIP and run `Win11Md3.exe`.

### Option 2: Build & Install from Source (User-Mode, No Admin Rights)

#### Prerequisites
- Windows 11 (x64)
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)

#### Quick Build & Run
```powershell
git clone https://github.com/oliver-lebaigue-bright-bench/win11-MD3.git
cd win11-MD3
dotnet build Win11Md3.csproj -c Release
.\bin\Release\net10.0-windows\Win11Md3.exe
```

#### Per-User Install (Start Menu + Settings → Installed Apps)
```powershell
powershell -ExecutionPolicy Bypass -File .\Scripts\install.ps1
```
Add `-SelfContained` to publish a standalone bundle with no runtime dependency:
```powershell
powershell -ExecutionPolicy Bypass -File .\Scripts\install.ps1 -SelfContained
```
Installs to `%LOCALAPPDATA%\Windows11MD3\app`, creates a **Windows 11 MD3** Start Menu shortcut, and registers a per-user entry in **Settings → Apps → Installed apps**.

---

## Safe Exit & Uninstall
- **Exit or toggle panels anytime**: Use the taskbar overflow chevron or the Windows Notification Area icon → **Settings**, **Panels**, **Restore Windows Defaults**, or **Exit Windows 11 MD3**.
- **Uninstall completely**: Remove **Windows 11 MD3** from **Settings → Apps → Installed apps**, or run:
  ```powershell
  powershell -ExecutionPolicy Bypass -File .\Scripts\uninstall.ps1
  ```

---

## Typography
Configured for `Google Sans Flex` with automatic fallback to `Segoe UI Variable Text` / `Segoe UI` if `Google Sans Flex` is not installed locally. System glyphs use Windows 11's native `Segoe Fluent Icons`.

## License
Released under the [MIT License](LICENSE).
