# Contributing to Windows 11 MD3

Thank you for your interest in contributing to **Windows 11 MD3**!

## Core Design Principles
1. **Strictly User-Mode & Reversible**: Never require Administrator privileges, inject DLLs into `explorer.exe`, patch system files, or leave permanent system changes behind on exit.
2. **Zero External Dependencies**: Keep the project lean on stock .NET 10 WPF + Win32/COM interop unless a dependency is clearly justified.
3. **Mixed-DPI Multi-Monitor Safe**: Always position shell windows in physical pixels via `WindowHelper.PlaceWindowPhysical` under `PerMonitorV2` DPI awareness.
4. **Authentic Material Design 3 & M3 Expressive**: Use the HCT color engine tokens (`Md3Primary`, `Md3SurfaceContainer*`, etc.), M3 shape scale / `Md3ShapeBadge`, and reduced-motion-aware `Md3Animations`.

## Local Development

### Prerequisites
- Windows 11 (x64)
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)

### Build & Run
```powershell
dotnet build Win11Md3.csproj -c Release
.\bin\Release\net10.0-windows\Win11Md3.exe
```

### Pull Request Checklist
- `dotnet build Win11Md3.csproj -c Release /p:TreatWarningsAsErrors=true` succeeds with 0 warnings and 0 errors.
- Any taskbar/work-area change restores stock Windows defaults cleanly on exit and across `Top`, `Bottom`, `Left`, and `Right` positions.
- Keep `bin/` and `obj/` out of commits.
