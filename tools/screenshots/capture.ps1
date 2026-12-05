# Captures the README screenshots (docs\screenshots\*.png) of Multi-Screen Calculator.
# Each folder under .\data\<name> holds a settings.json and autosave.json; the app is started with
# MULTISCREENCALC_DATA pointing at a temporary copy of it (so your own data is never touched), its
# client area is captured with PrintWindow, and the window is closed again. Windows briefly appear
# on screen and the mouse pointer is moved while it runs.
#
#   .\tools\screenshots\capture.ps1                  # all screenshots, using dist\MultiScreenCalc.exe
#   .\tools\screenshots\capture.ps1 -Only date,time  # just some of them
param(
    [string] $Exe = (Join-Path $PSScriptRoot '..\..\dist\MultiScreenCalc.exe'),
    [string] $OutDir = (Join-Path $PSScriptRoot '..\..\docs\screenshots'),
    [string[]] $Only
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
Add-Type -ReferencedAssemblies System.Drawing @"
using System;
using System.Drawing;
using System.Runtime.InteropServices;
public static class Cap {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p);
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    public static void Save(IntPtr h, string path) {
        RECT r; GetClientRect(h, out r);
        using (var bmp = new Bitmap(r.R - r.L, r.B - r.T)) {
            using (var g = Graphics.FromImage(bmp)) {
                IntPtr hdc = g.GetHdc();
                PrintWindow(h, hdc, 3); // PW_CLIENTONLY | PW_RENDERFULLCONTENT
                g.ReleaseHdc(hdc);
            }
            bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        }
    }
    public static POINT ClientPoint(IntPtr h, int x, int y) { var p = new POINT { X = x, Y = y }; ClientToScreen(h, ref p); return p; }
}
"@
[Cap]::SetProcessDPIAware() | Out-Null
$UIA = [System.Windows.Automation.AutomationElement]
$Cond = [System.Windows.Automation.PropertyCondition]

function Set-DatePickers($proc, [string[]] $values) {
    $win = $UIA::FromHandle($proc.MainWindowHandle)
    $pickers = $win.FindAll([System.Windows.Automation.TreeScope]::Descendants,
        (New-Object $Cond ($UIA::ClassNameProperty, 'DatePicker')))
    $visible = @($pickers | Where-Object { -not $_.Current.IsOffscreen })
    for ($i = 0; $i -lt $values.Count -and $i -lt $visible.Count; $i++) {
        $vp = $visible[$i].GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
        $vp.SetValue($values[$i])
    }
}

$shots = @{
    'date' = { param($p) Set-DatePickers $p @('Friday, March 13, 2026', 'Thursday, December 24, 2026') }
    'graphing' = {
        param($p)
        # Hover over the graph so the trace readout shows (WPF needs a few real moves).
        foreach ($dx in 0, 2, 4) { $pt = [Cap]::ClientPoint($p.MainWindowHandle, 470 + $dx, 300); [Cap]::SetCursorPos($pt.X, $pt.Y) | Out-Null; Start-Sleep -Milliseconds 150 }
    }
}

New-Item -ItemType Directory -Force $OutDir | Out-Null
$dataRoot = Join-Path $PSScriptRoot 'data'
foreach ($dir in Get-ChildItem $dataRoot -Directory) {
    $name = $dir.Name
    if ($Only -and $Only -notcontains $name) { continue }
    $work = Join-Path $env:TEMP "msc-shot-$name"
    Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
    Copy-Item $dir.FullName $work -Recurse
    $env:MULTISCREENCALC_DATA = $work
    $p = Start-Process $Exe -PassThru
    $deadline = (Get-Date).AddSeconds(20)
    while ($p.MainWindowHandle -eq 0 -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 200; $p.Refresh() }
    if ($p.MainWindowHandle -eq 0) { throw "No window for $name" }
    [Cap]::SetWindowPos($p.MainWindowHandle, [IntPtr]::Zero, 40, 40, 0, 0, 0x0001 -bor 0x0004) | Out-Null  # SWP_NOSIZE | SWP_NOZORDER
    [Cap]::SetCursorPos(5, 900) | Out-Null   # keep the pointer off the window
    Start-Sleep -Milliseconds 1500
    if ($shots.ContainsKey($name)) { & $shots[$name] $p; Start-Sleep -Milliseconds 800 }
    $file = Join-Path $OutDir "$name.png"
    [Cap]::Save($p.MainWindowHandle, $file)
    $img = [System.Drawing.Image]::FromFile($file); "{0,-12} {1}x{2}" -f $name, $img.Width, $img.Height; $img.Dispose()
    [Cap]::SetCursorPos(5, 900) | Out-Null
    $p.CloseMainWindow() | Out-Null
    if (-not $p.WaitForExit(5000)) { $p.Kill() }
    Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
}
