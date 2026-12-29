# Installs a test font for this user while the app runs, waits for the app to notice, then deletes it through the app.
param([Parameter(Mandatory)][string]$Font, [string]$Exe, [string]$Data = "$env:TEMP\fontfinder-delete", [string]$Shots = '')
if (-not $Exe) { $Exe = Join-Path (Split-Path $PSScriptRoot) 'dist\Font Finder\FontFinder.exe' }
. "$PSScriptRoot\drive.ps1"
$ErrorActionPreference = 'Stop'; $bad = 0
function Check($what, $ok, $seen) { if (-not $ok) { $script:bad++ }; "$(if ($ok) {'pass'} else {'FAIL'})  $what  [$seen]" }
Add-Type -Namespace W -Name F -MemberDefinition '[DllImport("gdi32.dll", CharSet=CharSet.Unicode)] public static extern int AddFontResourceW(string p);'
$key = 'HKCU:\Software\Microsoft\Windows NT\CurrentVersion\Fonts'; $to = Join-Path "$env:LOCALAPPDATA\Microsoft\Windows\Fonts" 'FFX-DeleteTest.ttf'
if (Test-Path $to) { throw "$to is already there" }
try {
  Start-App $Exe $Data; [void](Wait-Until { (Name-Of 'Count') -match '[1-9]' } 25); Type-In 'Find a font' 'FFX Solo'; Start-Sleep 1
  Check 'The test font is not listed yet' (@(Rows).Count -eq 0) (Name-Of 'Count')
  Copy-Item $Font $to; New-ItemProperty $key 'FFX Solo (TrueType)' -Value $to -Force | Out-Null; [void][W.F]::AddFontResourceW($to); $t = [Environment]::TickCount
  $came = Wait-Until { @(Rows)[0] -like 'FFX Solo*Installed*' } 40; Check 'It appears by itself' $came "$([Environment]::TickCount - $t) ms, $(@(Rows)[0])"
  $r = (Find 'Fonts').Current.BoundingRectangle; Click-At ([int]($r.X + 40)) ([int]($r.Y + 50)); [void](Find 'Style'); Press 'More actions'; Press 'Delete this font'; Start-Sleep 1; if ($Shots) { Shot "$Shots\delete.png" }
  Press 'Move to the Recycle Bin'; $t = [Environment]::TickCount
  Check 'The file is gone' (Wait-Until { -not (Test-Path $to) } 15) $to
  Check 'Windows no longer lists it' (Wait-Until { -not (Get-ItemProperty $key).'FFX Solo (TrueType)' } 5) 'registry'
  Check 'The list updates by itself' (Wait-Until { @(Rows).Count -eq 0 } 30) "$([Environment]::TickCount - $t) ms, $(Name-Of 'Notice')"
  $bin = (New-Object -ComObject Shell.Application).Namespace(10).Items() | Where-Object { $_.Name -like 'FFX-DeleteTest*' }; Check 'It is in the Recycle Bin' ([bool]$bin) $bin.Name
} catch { $bad++; "FAIL  $_"; if ($Shots) { Shot "$Shots\delete-fail.png" } }
finally { Stop-App; if (Test-Path $to) { Remove-ItemProperty $key 'FFX Solo (TrueType)' -ErrorAction SilentlyContinue; Remove-Item $to -ErrorAction SilentlyContinue } }
exit $bad
