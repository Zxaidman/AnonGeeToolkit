<#
.SYNOPSIS
  Runs the add-in setup.exe on a CI runner and saves PNG screenshots of its
  wizard pages, in the Windows light and dark modes. Installs nothing: it stops
  at the "Select components" page and closes Setup.

.EXAMPLE
  ./tools/release/screenshot_installer.ps1 -Setup installer/addin/output/AnonGee-Addin-Setup-3.0.0.exe -OutDir shots

  Version 1.0.1. Windows PowerShell 5.1 or PowerShell 7.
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

function Save-Screen([string] $name) {
    $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($b.Location, [System.Drawing.Point]::Empty, $b.Size)
    $bmp.Save((Join-Path $OutDir "$name.png"), [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose()
}

# The wizard belongs to the unpacked "<name>.tmp" process, not setup.exe, so
# look for any Setup process with a visible window; the title is a fallback.
function Wait-Window {
    for ($i = 0; $i -lt 60; $i++) {
        $proc = Get-Process | Where-Object {
            $_.ProcessName -like 'AnonGee-Addin-Setup*' -and $_.MainWindowHandle -ne [IntPtr]::Zero
        } | Select-Object -First 1
        if ($proc) { Start-Sleep -Milliseconds 800; Write-Host "window: '$($proc.MainWindowTitle)'"; return $proc.MainWindowHandle }
        $hwnd = [Win32]::FindWindow($null, $WindowTitle)
        if ($hwnd -ne [IntPtr]::Zero) { Start-Sleep -Milliseconds 800; return $hwnd }
        Start-Sleep -Milliseconds 500
    }
    Save-Screen 'no-window-desktop'
    Get-Process | Where-Object { $_.MainWindowTitle } | ForEach-Object { Write-Host "visible: $($_.ProcessName) '$($_.MainWindowTitle)'" }
    throw "Setup window did not appear"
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
Write-Host "session: $([Environment]::UserInteractive) user=$env:USERNAME"
foreach ($mode in 'light', 'dark') {
    $value = if ($mode -eq 'light') { 1 } else { 0 }
    Set-ItemProperty $personalize -Name AppsUseLightTheme -Value $value -Type DWord
    Capture-Pages $mode
}
Set-ItemProperty $personalize -Name AppsUseLightTheme -Value 1 -Type DWord
