# Records frames of the real app while a variable font's width slider moves, for the landing page.
#   tools\web-film.ps1 -Data FOLDER_USED_BY_web-shots -Out FRAMES_FOLDER
param([Parameter(Mandatory)][string]$Data, [Parameter(Mandatory)][string]$Out, [string]$Exe = '')
. "$PSScriptRoot\drive.ps1"
$ErrorActionPreference = 'Stop'; if (-not $Exe) { $Exe = "$PSScriptRoot\..\dist\Font Finder\FontFinder.exe" }; [void](New-Item $Out -ItemType Directory -Force)
try {
  Start-App $Exe $Data; [void](Wait-Until { (Name-Of 'Count') -match '[1-9]' } 60); Type-In 'Preview text' ("Caf" + [char]0xE9 + " Luna, from " + [char]0x20B1 + "250")
  Type-In 'Find a font' 'Anybody'; [void](Wait-Until { @(Rows)[0] -like 'Anybody*' } 8); $r = (Find 'Fonts').Current.BoundingRectangle; Click-At ([int]($r.X + 40)) ([int]($r.Y + 50)); [void](Find 'Style'); Slide 'Weight slider' 800
  $bar = (Find 'Width slider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
  foreach ($i in 0..47) { $k = (1 + [Math]::Cos($i / 47 * [Math]::PI)) / 2; $bar.SetValue([Math]::Round(58 + 82 * $k)); Start-Sleep -Milliseconds 160; Shot (Join-Path $Out ('f{0:00}.png' -f $i)) }
}
finally { Stop-App }
