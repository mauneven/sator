param(
    [switch]$NoLaunch
)

$ErrorActionPreference = "Stop"

$repoRoot   = Split-Path -Parent $PSScriptRoot
$releaseDir = Join-Path $repoRoot "app\bin\x64\Release\net8.0-windows10.0.22621.0\win-x64"
$installDir = Join-Path $env:LOCALAPPDATA "Programs\Sator"
$startMenu  = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs"
$shortcut   = Join-Path $startMenu "Sator.lnk"

if (-not (Test-Path (Join-Path $releaseDir "Sator.exe"))) {
    throw "Release build not found at $releaseDir. Run scripts\build-release.ps1 first."
}

Get-Process -Name "Sator" -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 300

New-Item -ItemType Directory -Force -Path $installDir | Out-Null
$robocopyArgs = @($releaseDir, $installDir, "/MIR", "/NFL", "/NDL", "/NJH", "/NJS", "/NP", "/R:3", "/W:1")
& robocopy @robocopyArgs | Out-Null
if ($LASTEXITCODE -ge 8) {
    throw "robocopy failed with exit code $LASTEXITCODE"
}

$exePath = Join-Path $installDir "Sator.exe"
$icoPath = Join-Path $installDir "Assets\Sator.ico"
$wsh = New-Object -ComObject WScript.Shell
$lnk = $wsh.CreateShortcut($shortcut)
$lnk.TargetPath = $exePath
$lnk.WorkingDirectory = $installDir
$lnk.IconLocation = "$icoPath,0"
$lnk.Description = "Sator — Native Windows 11 BitTorrent Client"
$lnk.Save()

# Register magnet: protocol and .torrent file association immediately for current user (zero UAC)
$cmd = "`"$exePath`" `"%1`""
$ico = "`"$exePath`",0"

$paths = @(
    "HKCU:\Software\Classes\magnet",
    "HKCU:\Software\Classes\magnet\DefaultIcon",
    "HKCU:\Software\Classes\magnet\shell\open\command",
    "HKCU:\Software\Classes\Sator.Magnet",
    "HKCU:\Software\Classes\Sator.Magnet\DefaultIcon",
    "HKCU:\Software\Classes\Sator.Magnet\shell\open\command",
    "HKCU:\Software\Classes\.torrent",
    "HKCU:\Software\Classes\.torrent\OpenWithProgids",
    "HKCU:\Software\Classes\Sator.Torrent",
    "HKCU:\Software\Classes\Sator.Torrent\DefaultIcon",
    "HKCU:\Software\Classes\Sator.Torrent\shell\open\command",
    "HKCU:\Software\Sator\Capabilities",
    "HKCU:\Software\Sator\Capabilities\URLAssociations",
    "HKCU:\Software\Sator\Capabilities\FileAssociations",
    "HKCU:\Software\RegisteredApplications"
)
foreach ($p in $paths) { New-Item -Path $p -Force | Out-Null }

Set-ItemProperty -Path "HKCU:\Software\Classes\magnet" -Name "(Default)" -Value "URL:Magnet Protocol"
Set-ItemProperty -Path "HKCU:\Software\Classes\magnet" -Name "URL Protocol" -Value ""
Set-ItemProperty -Path "HKCU:\Software\Classes\magnet\DefaultIcon" -Name "(Default)" -Value $ico
Set-ItemProperty -Path "HKCU:\Software\Classes\magnet\shell\open\command" -Name "(Default)" -Value $cmd

Set-ItemProperty -Path "HKCU:\Software\Classes\Sator.Magnet" -Name "(Default)" -Value "URL:Magnet Protocol"
Set-ItemProperty -Path "HKCU:\Software\Classes\Sator.Magnet" -Name "URL Protocol" -Value ""
Set-ItemProperty -Path "HKCU:\Software\Classes\Sator.Magnet\DefaultIcon" -Name "(Default)" -Value $ico
Set-ItemProperty -Path "HKCU:\Software\Classes\Sator.Magnet\shell\open\command" -Name "(Default)" -Value $cmd

Set-ItemProperty -Path "HKCU:\Software\Classes\.torrent" -Name "(Default)" -Value "Sator.Torrent"
Set-ItemProperty -Path "HKCU:\Software\Classes\Sator.Torrent" -Name "(Default)" -Value "BitTorrent File"
Set-ItemProperty -Path "HKCU:\Software\Classes\Sator.Torrent\DefaultIcon" -Name "(Default)" -Value $ico
Set-ItemProperty -Path "HKCU:\Software\Classes\Sator.Torrent\shell\open\command" -Name "(Default)" -Value $cmd

Set-ItemProperty -Path "HKCU:\Software\Sator\Capabilities" -Name "ApplicationName" -Value "Sator"
Set-ItemProperty -Path "HKCU:\Software\Sator\Capabilities" -Name "ApplicationDescription" -Value "Native Windows 11 BitTorrent Client"
Set-ItemProperty -Path "HKCU:\Software\Sator\Capabilities\URLAssociations" -Name "magnet" -Value "Sator.Magnet"
Set-ItemProperty -Path "HKCU:\Software\Sator\Capabilities\FileAssociations" -Name ".torrent" -Value "Sator.Torrent"
Set-ItemProperty -Path "HKCU:\Software\RegisteredApplications" -Name "Sator" -Value "Software\Sator\Capabilities"

# Notify Windows shell & browsers immediately
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class ShellAssoc {
    [DllImport("shell32.dll")]
    public static extern void SHChangeNotify(int wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);
}
"@
[ShellAssoc]::SHChangeNotify(0x08000000, 0x0000, [IntPtr]::Zero, [IntPtr]::Zero)

Write-Host "Installed Sator to $installDir and registered magnet: / .torrent associations." -ForegroundColor Green
if (-not $NoLaunch) {
    Start-Process -FilePath $exePath -WorkingDirectory $installDir
}
