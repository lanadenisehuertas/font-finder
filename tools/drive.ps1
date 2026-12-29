# Drives the real app through Windows UI Automation, the same interface screen readers use. Dot-source this file.
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
Add-Type @'
using System; using System.Runtime.InteropServices; using System.Text;
public static class W {
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out R r);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint f);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern bool GetCursorPos(out P p);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, int x, int y, int d, IntPtr e);
  [DllImport("user32.dll")] public static extern void keybd_event(byte k, byte s, uint f, IntPtr e);
  [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr c);
  [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int w, int t, uint f);
  [StructLayout(LayoutKind.Sequential)] public struct R { public int L, T, Rt, B; }
  [StructLayout(LayoutKind.Sequential)] public struct P { public int X, Y; }
}
'@
[void][W]::SetProcessDpiAwarenessContext([IntPtr]-4)
$AE = [System.Windows.Automation.AutomationElement]; $TS = [System.Windows.Automation.TreeScope]
function Start-App([string]$Exe, [string]$Data, [string]$More = '') {
  $i = New-Object Diagnostics.ProcessStartInfo $Exe, $More; $i.UseShellExecute = $false; $i.EnvironmentVariables['FONTFINDER_DATA'] = $Data
  if (Test-Path "$env:USERPROFILE\.dotnet") { $i.EnvironmentVariables['DOTNET_ROOT'] = "$env:USERPROFILE\.dotnet" }
  $script:Proc = [Diagnostics.Process]::Start($i)
  foreach ($n in 1..120) { Start-Sleep -Milliseconds 250; $Proc.Refresh(); if ($Proc.HasExited) { throw "App exited with $($Proc.ExitCode)" }; if ($Proc.MainWindowHandle -ne 0) { break } }
  $script:Hwnd = $Proc.MainWindowHandle; $script:App = $AE::FromHandle($Hwnd)
}
function Find([string]$Id, [int]$Wait = 6000, $In = $App) {
  $byId = New-Object System.Windows.Automation.PropertyCondition $AE::AutomationIdProperty, $Id; $byName = New-Object System.Windows.Automation.PropertyCondition $AE::NameProperty, $Id
  $end = [Environment]::TickCount + $Wait
  do { foreach ($c in $byId, $byName) { $e = $In.FindFirst($TS::Descendants, $c); if ($e) { return $e } }; Start-Sleep -Milliseconds 80 } while ([Environment]::TickCount -lt $end)
  throw "Not found: $Id"
}
function Has([string]$Id) { try { [void](Find $Id 400); $true } catch { $false } }
function Press([string]$Id) {
  $e = Find $Id; $p = $null
  if ($e.TryGetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern, [ref]$p)) { $p.Toggle() }
  elseif ($e.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern, [ref]$p)) { $p.Invoke() }
  else { throw "Cannot press $Id" }
  Start-Sleep -Milliseconds 350
}
function Type-In([string]$Id, [string]$Text) { $e = Find $Id; $e.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($Text); Start-Sleep -Milliseconds 500 }
function Slide([string]$Id, [double]$V) { (Find $Id).GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).SetValue($V); Start-Sleep -Milliseconds 350 }
function Name-Of([string]$Id) { (Find $Id).Current.Name }
function Rows { $l = Find 'Fonts'; @($l.FindAll($TS::Children, [System.Windows.Automation.Condition]::TrueCondition) | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.ListItem' } | ForEach-Object { $_.Current.Name }) }
function Shot([string]$File) {
  $r = New-Object W+R; [void][W]::GetWindowRect($Hwnd, [ref]$r); $b = New-Object Drawing.Bitmap ($r.Rt - $r.L), ($r.B - $r.T); $g = [Drawing.Graphics]::FromImage($b); $dc = $g.GetHdc(); [void][W]::PrintWindow($Hwnd, $dc, 2); $g.ReleaseHdc($dc); $b.Save($File); $g.Dispose(); $b.Dispose()
}
function Click-At([int]$X, [int]$Y) { $p = New-Object W+P; [void][W]::GetCursorPos([ref]$p); [void][W]::SetCursorPos($X, $Y); Start-Sleep -Milliseconds 60; [W]::mouse_event(2, 0, 0, 0, 0); [W]::mouse_event(4, 0, 0, 0, 0); Start-Sleep -Milliseconds 250; [void][W]::SetCursorPos($p.X, $p.Y) }
function Click-On([string]$Id) { $r = (Find $Id).Current.BoundingRectangle; Click-At ([int]($r.X + $r.Width / 2)) ([int]($r.Y + $r.Height / 2)) }
function Keys([byte[]]$Codes) { foreach ($k in $Codes) { [W]::keybd_event($k, 0, 0, 0) }; [array]::Reverse($Codes); foreach ($k in $Codes) { [W]::keybd_event($k, 0, 2, 0) }; Start-Sleep -Milliseconds 300 }
function Stop-App { if (-not $Proc.HasExited) { $Proc.Kill(); $Proc.WaitForExit() } }
function Wait-Until([scriptblock]$Test, [int]$Seconds = 15) { $end = [Environment]::TickCount + $Seconds * 1000; while ([Environment]::TickCount -lt $end) { if (& $Test) { return $true }; Start-Sleep -Milliseconds 100 }; $false }
