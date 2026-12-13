#Requires -Version 5.1
<#
.SYNOPSIS
    Clean user-mode uninstaller for Windows 11 MD3.
#>
$ErrorActionPreference = "SilentlyContinue"

# Stop running instance if active
Get-Process -Name "Win11Md3" | Stop-Process -Force
Start-Sleep -Milliseconds 300

# Ensure native Windows taskbar is visible even if the app was force-terminated
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class TaskbarRestore {
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern IntPtr FindWindow(string lpClassName, string lpWindowName);
    [DllImport("user32.dll")]
    public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
}
"@ -ErrorAction SilentlyContinue
$tb = [TaskbarRestore]::FindWindow("Shell_TrayWnd", $null)
if ($tb -ne [IntPtr]::Zero) { [TaskbarRestore]::ShowWindow($tb, 5) | Out-Null }

# Remove opt-in HKCU startup key
Remove-ItemProperty -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -Name "Windows11MD3"

# Remove per-user Uninstall registry entry
Remove-Item -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Windows11MD3" -Recurse -Force

# Remove Start Menu shortcut
$shortcutPath = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\Windows 11 MD3.lnk"
if (Test-Path $shortcutPath) {
    Remove-Item $shortcutPath -Force
}

# Remove installed binaries and settings
$installRoot = Join-Path $env:LOCALAPPDATA "Windows11MD3"
$appDir = Join-Path $installRoot "app"
$settingsFile = Join-Path $installRoot "settings.json"
if (Test-Path $appDir) { Remove-Item $appDir -Recurse -Force }
if (Test-Path $settingsFile) { Remove-Item $settingsFile -Force }

Write-Host "Windows 11 MD3 has been cleanly uninstalled and Windows defaults restored." -ForegroundColor Green
