<#
.SYNOPSIS
  Runs the add-in setup.exe on a CI runner and saves PNG screenshots of its
  wizard pages, in the Windows light and dark modes. Installs nothing: it stops
  at the "Select components" page and closes Setup.

.EXAMPLE
  ./tools/release/screenshot_installer.ps1 -Setup installer/addin/output/AnonGee-Addin-Setup-3.0.0.exe -OutDir shots

  Version 1.0.0. Windows PowerShell 5.1 or PowerShell 7.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Setup,
    [Parameter(Mandatory)] [string] $OutDir,
    [string] $WindowTitle = 'Setup - AnonGee Revit Add-in'
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class Win32 {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] public static extern IntPtr FindWindow(string cls, string title);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
}
"@
[Win32]::SetProcessDPIAware() | Out-Null
New-Item -ItemType Directory -Force $OutDir | Out-Null
$shell = New-Object -ComObject WScript.Shell

function Wait-Window {
    for ($i = 0; $i -lt 60; $i++) {
        $hwnd = [Win32]::FindWindow($null, $WindowTitle)
        if ($hwnd -ne [IntPtr]::Zero) { Start-Sleep -Milliseconds 800; return $hwnd }
        Start-Sleep -Milliseconds 500
    }
    throw "Setup window '$WindowTitle' did not appear"
}

function Save-Window([IntPtr] $hwnd, [string] $name) {
    [Win32]::SetForegroundWindow($hwnd) | Out-Null
    Start-Sleep -Milliseconds 600
    $r = New-Object Win32+RECT
    [Win32]::GetWindowRect($hwnd, [ref] $r) | Out-Null
    $w = $r.Right - $r.Left; $h = $r.Bottom - $r.Top
    $bmp = New-Object System.Drawing.Bitmap $w, $h
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($r.Left, $r.Top, 0, 0, $bmp.Size)
    $path = Join-Path $OutDir "$name.png"
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose()
    Write-Host "saved $path ($w x $h)"
}

function Stop-Setup {
    Get-Process | Where-Object { $_.Path -and ($_.Path -like '*AnonGee-Addin-Setup*' -or $_.Path -like '*\is-*.tmp\*') } |
        Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Seconds 1
}

function Capture-Pages([string] $mode) {
    Start-Process -FilePath $Setup | Out-Null
    try {
        $hwnd = Wait-Window
        Save-Window $hwnd "$mode-1-welcome"
        $shell.SendKeys('{ENTER}')           # Next -> License
        Start-Sleep -Seconds 1
        Save-Window $hwnd "$mode-2-license"
        $shell.SendKeys('%a')                # "I accept the agreement"
        $shell.SendKeys('{ENTER}')           # Next -> Select components
        Start-Sleep -Seconds 1
        Save-Window $hwnd "$mode-3-components"
    }
    finally { Stop-Setup }
}

$personalize = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize'
New-Item -Force $personalize | Out-Null
foreach ($mode in 'light', 'dark') {
    $value = if ($mode -eq 'light') { 1 } else { 0 }
    Set-ItemProperty $personalize -Name AppsUseLightTheme -Value $value -Type DWord
    Capture-Pages $mode
}
Set-ItemProperty $personalize -Name AppsUseLightTheme -Value 1 -Type DWord
