# Windows 11 MD3

A safe, user-mode **Windows 11 desktop companion** built in **C# / .NET 10 (WPF)** that reimagines everyday Windows 11 shell surfaces with **Material Design 3**, customizable floating taskbars, and live **Material You** wallpaper theming.

## Why WPF (.NET 10 / `net10.0-windows`)?
- **Per-pixel transparent floating shell surfaces**: WPF natively supports `AllowsTransparency="True"`, `WindowStyle="None"`, and soft elevation shadows across **three genuinely separate floating taskbar windows** (Weather, centered App Dock, System Tray/Clock), so clicks in the transparent gaps pass directly through to your real desktop and application windows.
- **Direct Win32/COM shell interop**: Clean `HwndSource` hooks for `WM_SETTINGCHANGE` / `WM_DISPLAYCHANGE`, Core Audio (`IAudioEndpointVolume`), `FOLDERID_AppsFolder` (`IShellItemImageFactory`), `EnumWindows`, `GetSystemPowerStatus`, `dxva2.dll` DDC/CI brightness, and `SHFileOperation` (Recycle Bin).
- **Safe user-mode installability**: Zero admin rights, zero Explorer DLL injection, zero system file patching, zero external NuGet packages, and clean per-user install/uninstall.

## Features
- **Dynamic Material You HCT Color Engine + Manual Schemes**: Reads your active Windows desktop wallpaper (`SPI_GETDESKWALLPAPER` + `TranscodedWallpaper` live watcher), extracts dominant & accent seeds in CAM16/CIE L* HCT color space, and generates full Light and Dark MD3 tonal palettes. Includes **12 curated manual Material Design 3 color schemes** (Lavender Bloom, Ocean Sapphire, Emerald Grove, Sunset Coral, Rose Quartz, Amber Gold, Teal Lagoon, Crimson Velvet, Indigo Night, Sage Moss, Magenta Pulse, and Slate Graphite) as instant manual overrides.
- **Three Floating Taskbar Pills**: Bottom-left live Weather pill, bottom-center App Dock pill (Start, Search, Task Switcher, MD3 File Manager, real pinned & running Windows apps with active/open indicator bars), and bottom-right System Tray & Clock pill. Automatically hides the normal Windows taskbar (`Shell_TrayWnd` + multi-monitor `Shell_SecondaryTrayWnd`) while active via safe user-mode `ShowWindow` calls and restores it automatically on exit, crash, sign-out, or Restore Windows Defaults (toggleable in Settings).
- **Start Menu**: Pill search across real installed UWP + Win32 apps, 6×3 Pinned grid with pips pager, A–Z All Apps view with pin/unpin controls, two-column Recommended real recent files, and real user/settings/power footer.
- **Quick Settings & Calendar**: Two rows of rounded MD3 tiles (real network status, Dynamic You / Manual Scheme toggle, real Dark Mode toggle, Battery Saver state, Bluetooth & Accessibility handoffs), real Core Audio master volume slider & mute, DDC/CI brightness slider (with honest fallback to Windows Display Settings when unsupported), live monthly Calendar with working Focus countdown timer, and Notifications card with `Win+N` handoff.
- **Optional MD3 File Manager**: Multi-tab file manager with breadcrumbs, real-time search, Quick Access cards, Recent files, folder/file operations, Recycle Bin delete with confirmation, and one-click handoff to native Windows Explorer.
- **Onboarding & Theme Studio**: Welcome + Theme onboarding wizard with live extracted wallpaper color swatches, plus full recovery via **Restore Windows Defaults** or **Exit Windows 11 MD3**.

## Typography
- Configured for `Google Sans Flex` with automatic fallback to `Segoe UI Variable Text` / `Segoe UI` if `Google Sans Flex` is not installed locally. System glyphs use Windows 11's native `Segoe Fluent Icons`.

## Build, Run & Install

### Prerequisites
- Windows 11 (x64)
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (Desktop Runtime)

### Quick Build & Run
```powershell
dotnet build Win11Md3.csproj -c Release
.\bin\Release\net10.0-windows\Win11Md3.exe
```

### User-Mode Install (No Admin Rights)
```powershell
powershell -ExecutionPolicy Bypass -File .\Scripts\install.ps1
```
Installs to `%LOCALAPPDATA%\Windows11MD3\app`, creates a **Windows 11 MD3** Start Menu shortcut, and registers a per-user entry in **Settings → Apps → Installed apps**.

### Clean Uninstall / Restore Defaults
- Inside the app: click the bottom-right overflow chevron (`^`) or system tray icon → **Restore Windows Defaults** or **Exit Windows 11 MD3**.
- Uninstall completely: remove **Windows 11 MD3** from **Settings → Apps → Installed apps**, or run:
```powershell
powershell -ExecutionPolicy Bypass -File .\Scripts\uninstall.ps1
```
