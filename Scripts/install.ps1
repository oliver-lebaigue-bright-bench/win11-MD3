#Requires -Version 5.1
<#
.SYNOPSIS
    Safe user-mode build and installer for Windows 11 MD3 (no admin rights required).
.DESCRIPTION
    Publishes Win11Md3 to %LOCALAPPDATA%\Windows11MD3\app, creates a Start Menu shortcut,
    and registers a clean per-user Add/Remove Programs uninstall entry.
#>
param(
    [switch]$SelfContained
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$installRoot = Join-Path $env:LOCALAPPDATA "Windows11MD3"
$appDir = Join-Path $installRoot "app"
$startMenuDir = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs"
$shortcutPath = Join-Path $startMenuDir "Windows 11 MD3.lnk"
$uninstallScriptDest = Join-Path $installRoot "uninstall.ps1"

Write-Host "Building Windows 11 MD3..." -ForegroundColor Cyan
$publishArgs = @(
    "publish",
    (Join-Path $repoRoot "Win11Md3.csproj"),
    "-c", "Release",
    "-r", "win-x64",
    "-o", $appDir
)
if ($SelfContained) {
    $publishArgs += @("--self-contained", "true", "-p:PublishSingleFile=false")
} else {
    $publishArgs += @("--self-contained", "false")
}

& dotnet @publishArgs
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE"
}

Copy-Item (Join-Path $PSScriptRoot "uninstall.ps1") $uninstallScriptDest -Force

# Create Start Menu shortcut
$exePath = Join-Path $appDir "Win11Md3.exe"
$wsh = New-Object -ComObject WScript.Shell
$lnk = $wsh.CreateShortcut($shortcutPath)
$lnk.TargetPath = $exePath
$lnk.WorkingDirectory = $appDir
$lnk.Description = "Windows 11 MD3 - Material You Desktop Companion"
$lnk.Save()

# Read semantic version directly from Win11Md3.csproj (single source of truth)
[xml]$csprojXml = Get-Content (Join-Path $repoRoot "Win11Md3.csproj")
$appVersion = ($csprojXml.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1)
if ([string]::IsNullOrWhiteSpace($appVersion)) { $appVersion = "1.0.0" }

# Register per-user Add/Remove Programs entry (HKCU only - no admin rights)
$uninstallKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Windows11MD3"
New-Item -Path $uninstallKey -Force | Out-Null
Set-ItemProperty -Path $uninstallKey -Name "DisplayName" -Value "Windows 11 MD3"
Set-ItemProperty -Path $uninstallKey -Name "DisplayVersion" -Value $appVersion
Set-ItemProperty -Path $uninstallKey -Name "Publisher" -Value "Windows 11 MD3 Project"
Set-ItemProperty -Path $uninstallKey -Name "InstallLocation" -Value $appDir
Set-ItemProperty -Path $uninstallKey -Name "UninstallString" -Value "powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$uninstallScriptDest`""
Set-ItemProperty -Path $uninstallKey -Name "NoModify" -Value 1 -Type DWord
Set-ItemProperty -Path $uninstallKey -Name "NoRepair" -Value 1 -Type DWord

Write-Host ""
Write-Host "Installed Windows 11 MD3 successfully!" -ForegroundColor Green
Write-Host "  Executable : $exePath"
Write-Host "  Start Menu : $shortcutPath"
Write-Host "  Uninstall  : Settings -> Installed apps -> Windows 11 MD3 (or run $uninstallScriptDest)"
