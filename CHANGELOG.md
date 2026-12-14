# Changelog

All notable changes to **Windows 11 MD3** are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [1.2.0] - 2026-12-14

### Added
- **Material 3 Expressive Shape System**: Added 17 cached vector shapes (`Squircle`, `Cookie4/6/7/9/12`, `Sunny`, `VerySunny`, `Clover4Leaf`, `Clover8Leaf`, `Flower`, `SoftBurst`, `Gem`, `Arch`, `Slanted`, `Pill`, `Circle`), full M3 shape scale tokens, reusable `Md3ShapeBadge` control, press corner-radius morphing on buttons, pill-morphing active Quick Settings tiles, and M3 Expressive vertical-handle sliders across all windows and flyouts.
- **4-Edge Floating Taskbar**: Full support for placing the floating Weather, Dock, and System Tray pills along the **Bottom**, **Top**, **Left**, or **Right** edges across single and mixed-DPI multi-monitor setups.
- **Native AppBar Desktop Work-Area Reservation**: Cooperates directly with Windows Explorer via `SHAppBarMessage` (`ABM_NEW` / `ABM_QUERYPOS` / `ABM_SETPOS` / `ABM_REMOVE` + `ABN_POSCHANGED`) under `PerMonitorV2` DPI awareness so maximized and tiled windows fit cleanly without flicker.
- **Native Taskbar Spacing Release & Crash-Safe Recovery**: Releases the hidden Windows taskbar's reserved bottom work area via `ABM_SETSTATE(ABS_AUTOHIDE)` so Top/Left/Right layouts have zero bottom gap, and unconditionally restores the user's original taskbar visibility and state on exit, sign-out, or crash recovery.
- **Taskbar Layout Studio & Per-Panel Toggles**: Dedicated Settings screen with live desktop preview, dimensions/spacing sliders, dock reordering, and independent toggles for every taskbar pill, flyout panel, and inner element with atomic local persistence (`settings.json` + `.bak`).
- **12 Curated Manual MD3 Color Schemes**: Instant manual color overrides alongside live Dynamic Material You HCT wallpaper theming.
- **Expressive Edge-Aware Animations**: Spring entrance, directional flyout open/close, staggered children, and playful hover micro-interactions with Reduced Motion support.
- **GitHub Actions CI & Automated Releases**: Automated `.NET 10` Release builds, framework-dependent and self-contained `win-x64` release ZIPs, and `SHA256SUMS.txt` generation.

### Fixed
- Fixed misaligned folder icon vector on the floating App Dock.
- Fixed VS Code process icon matching collision with similarly named apps.
- Fixed Settings window activation and overlap when the taskbar is docked on the Left or Right edge.
- Fixed Quick Settings overflow chevron direction across all four taskbar edges.
- Fixed mixed-DPI dual-monitor window tiling and edge-to-edge AppBar transitions.
