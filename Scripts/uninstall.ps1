#Requires -Version 5.1
<#
.SYNOPSIS
    Clean user-mode uninstaller for Windows 11 MD3.
#>
$ErrorActionPreference = "SilentlyContinue"

# Stop running instance if active
Get-Process -Name "Win11Md3" | Stop-Process -Force
Start-Sleep -Milliseconds 300

$installRoot = Join-Path $env:LOCALAPPDATA "Windows11MD3"
$stateMarker = Join-Path $installRoot "native_taskbar_state.txt"

# Restore native Windows taskbar auto-hide state and visibility across all monitors
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
using System.Text;

public static class TaskbarRestore {
    private const uint AbmSetState = 0x0000000A;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct APPBARDATA {
        public uint cbSize;
        public IntPtr hWnd;
        public uint uCallbackMessage;
        public uint uEdge;
        public RECT rc;
        public IntPtr lParam;
    }

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowW(string lpClassName, string lpWindowName);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassNameW(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("shell32.dll")]
    private static extern IntPtr SHAppBarMessage(uint dwMessage, ref APPBARDATA pData);

    public static void RestoreAll(long? originalState) {
        IntPtr primary = FindWindowW("Shell_TrayWnd", null);
        if (primary != IntPtr.Zero) {
            if (originalState.HasValue) {
                var abd = new APPBARDATA {
                    cbSize = (uint)Marshal.SizeOf(typeof(APPBARDATA)),
                    hWnd = primary,
                    lParam = new IntPtr(originalState.Value)
                };
                SHAppBarMessage(AbmSetState, ref abd);
            }
            ShowWindow(primary, 5);
        }

        EnumWindows((hwnd, _) => {
            var sb = new StringBuilder(64);
            if (GetClassNameW(hwnd, sb, sb.Capacity) > 0 && sb.ToString() == "Shell_SecondaryTrayWnd") {
                ShowWindow(hwnd, 5);
            }
            return true;
        }, IntPtr.Zero);
    }
}
"@ -ErrorAction SilentlyContinue

[Nullable[long]]$savedState = $null
if (Test-Path $stateMarker) {
    $raw = (Get-Content $stateMarker -Raw).Trim()
    [long]$parsed = 0
    if ([long]::TryParse($raw, [ref]$parsed)) {
        $savedState = $parsed
    }
}
[TaskbarRestore]::RestoreAll($savedState)

# Remove opt-in HKCU startup key
Remove-ItemProperty -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -Name "Windows11MD3"

# Remove per-user Uninstall registry entry
Remove-Item -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Windows11MD3" -Recurse -Force

# Remove Start Menu shortcut
$shortcutPath = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\Windows 11 MD3.lnk"
if (Test-Path $shortcutPath) {
    Remove-Item $shortcutPath -Force
}

# Remove installed binaries, settings, and recovery state
$appDir = Join-Path $installRoot "app"
$settingsFile = Join-Path $installRoot "settings.json"
$settingsBak = Join-Path $installRoot "settings.json.bak"
if (Test-Path $appDir) { Remove-Item $appDir -Recurse -Force }
if (Test-Path $settingsFile) { Remove-Item $settingsFile -Force }
if (Test-Path $settingsBak) { Remove-Item $settingsBak -Force }
if (Test-Path $stateMarker) { Remove-Item $stateMarker -Force }

Write-Host "Windows 11 MD3 has been cleanly uninstalled and Windows defaults restored." -ForegroundColor Green
