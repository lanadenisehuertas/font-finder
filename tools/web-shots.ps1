# Takes the landing page's pictures of the real app, showing only the open source fonts in one folder.
#   tools\web-shots.ps1 -Fonts C:\Fonts\Open -Data NEW_FOLDER -Out site\img
param([Parameter(Mandatory)][string]$Fonts, [Parameter(Mandatory)][string]$Data, [Parameter(Mandatory)][string]$Out, [string]$Exe = '')
. "$PSScriptRoot\drive.ps1"
$ErrorActionPreference = 'Stop'; if (-not $Exe) { $Exe = "$PSScriptRoot\..\dist\Font Finder\FontFinder.exe" }
$e1 = [char]0xE9; $peso = [char]0x20B1
function Snap([string]$Name) { Start-Sleep -Milliseconds 700; Shot (Join-Path $Out "$Name.png") }
try {
  Start-App $Exe $Data; [void](Wait-Until { (Name-Of 'Count') -match '[1-9]' } 60)
  Type-In 'Preview text' "Caf$e1 Luna, from ${peso}250"
  Press 'Filters'; if (-not (Has "Filter $Fonts")) { Press 'Folder' }; Press "Filter $Fonts"; Press 'Show fonts'; Start-Sleep 1
  Snap 'list'; "listed: $(Name-Of 'Count')"
  Type-In 'Find a font' 'Anybody'; [void](Wait-Until { @(Rows)[0] -like 'Anybody*' } 8); $r = (Find 'Fonts').Current.BoundingRectangle; Click-At ([int]($r.X + 40)) ([int]($r.Y + 50)); [void](Find 'Style')
  Slide 'Weight slider' 800; Slide 'Width slider' 92; Snap 'inspector'
}
catch { "FAIL  $_  line $($_.InvocationInfo.ScriptLineNumber)"; Snap 'fail' }
finally { Stop-App }
