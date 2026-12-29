# The café menu scenario from the brief, run against the real app through UI Automation.
param([string]$Exe = "$PSScriptRoot\..\dist\Font Finder\FontFinder.exe", [string]$Data = "$env:TEMP\fontfinder-acceptance", [string]$Shots = '')
. "$PSScriptRoot\drive.ps1"
$ErrorActionPreference = 'Stop'; $script:Failed = 0
$n = [char]0xF1; $e1 = [char]0xE9; $peso = [char]0x20B1; $dash = [char]0x2014
$cafe = "Pe${n}a & Co. $dash Caf$e1 ${peso}250"
function Check([string]$What, [bool]$Ok, [string]$Seen = '') { if (-not $Ok) { $script:Failed++ }; '{0}  {1}{2}' -f $(if ($Ok) { 'pass' } else { 'FAIL' }), $What, $(if ($Seen) { "  [$Seen]" }) }
function Snap([string]$Name) { if ($Shots) { [void](New-Item $Shots -ItemType Directory -Force); Start-Sleep -Milliseconds 400; Shot (Join-Path $Shots "$Name.png") } }
# The window can change while it is being read. That is reported as an error and means the scan is still going.
function Has-Scan { try { [bool]($App.FindAll($TS::Descendants, (New-Object System.Windows.Automation.PropertyCondition $AE::ControlTypeProperty, ([System.Windows.Automation.ControlType]::Text))) | Where-Object { $_.Current.Name -like 'Reading fonts*' }) } catch { $true } }
function Settled { [void](Wait-Until { (Name-Of 'Count') -match '[1-9]' -and -not (Has-Scan) } 80) }
function Items([string]$Like) { @($App.FindAll($TS::Descendants, [System.Windows.Automation.Condition]::TrueCondition) | Where-Object { $_.Current.Name -like $Like }) }
function Open-Font([string]$Family) { Type-In 'Find a font' $Family; [void](Wait-Until { @(Rows)[0] -like "$Family*" } 5); $r = (Find 'Fonts').Current.BoundingRectangle; Click-At ([int]($r.X + 40)) ([int]($r.Y + 50)); [void](Find 'Style') }
try {
  Start-App $Exe $Data; Settled
  Type-In 'Preview text' $cafe; Start-Sleep 1; Snap '1-list'
  Press 'Filters'; Start-Sleep -Milliseconds 700; Snap '2-filters'; Press 'Filter Condensed'; Press 'Filter Bold'; Press 'Show fonts'; Press 'Supports my text'; Start-Sleep 1
  $rows = @(Rows); Check 'Condensed, bold and supports-my-text leaves families' ($rows.Count -gt 0) "$(Name-Of 'Count')"
  Check 'No listed family lacks a character of the text' (-not ($rows -match 'missing')); Snap '3-filtered'
  foreach ($k in 1..3) { $b = (Items 'Add to shortlist*')[0]; $b.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle(); Start-Sleep -Milliseconds 250 }
  Check 'Three families shortlisted' ((Name-Of 'Shortlist count') -eq '3 shortlisted') (Name-Of 'Shortlist count')
  Press 'Reset filters'; Start-Sleep -Milliseconds 500; Check 'Clearing the filters keeps the shortlist' ((Name-Of 'Shortlist count') -eq '3 shortlisted') "$(Name-Of 'Count')"
  Open-Font 'Bahnschrift'; Slide 'Weight slider' 640; Slide 'Width slider' 78
  Check 'Edited instance is marked custom' ((Name-Of 'Style') -like 'Custom*') (Name-Of 'Style'); $a = Name-Of 'Coverage'; Press 'Shortlist this style'; Snap '4-inspector'
  Slide 'Width slider' 96; Start-Sleep -Milliseconds 400; $b = Name-Of 'Coverage'; Press 'Shortlist this style'; Check 'The two widths measure differently' ($a -ne $b) "$a / $b"
  Check 'Two settings of one family sit side by side' ((Name-Of 'Shortlist count') -eq '5 shortlisted') (Name-Of 'Shortlist count')
  Press 'Copy family name'; Start-Sleep -Milliseconds 300; Check 'Family name is on the clipboard' ((Get-Clipboard) -eq 'Bahnschrift')
  Slide 'Width slider' 78; Press 'More actions'; Press 'Save to a project'; Type-In 'New project name' 'Pena cafe'; Type-In (Items 'Name of this choice*')[0].Current.Name 'Headline'; Press 'Save choices'
  Slide 'Size slider' 14; Type-In 'Preview text' "${peso}250"; Snap '5-price'
  Press 'More actions'; Press 'Save to a project'; Type-In (Items 'Name of this choice*')[0].Current.Name 'Price'; Press 'Save choices'
  Type-In 'Preview text' $cafe; Slide 'Size slider' 40; Press 'Back'; Press 'Compare'; Start-Sleep 1; Snap '6-compare'; Press 'Back'
  Press 'Menu'; Press 'Quit Font Finder'; Check 'Quit ends the program' ($Proc.WaitForExit(5000))
  Check 'Unsaved sample text is not on disk' (-not (Get-ChildItem $Data -Recurse -File | Where-Object { [Text.Encoding]::UTF8.GetString([IO.File]::ReadAllBytes($_.FullName)).Contains("Pe${n}a & Co.") }))
  $c = [Environment]::TickCount; Start-App $Exe $Data; [void](Wait-Until { (Name-Of 'Count') -match '[1-9]' } 20); "info  second launch to a filled list: $([Environment]::TickCount - $c) ms, seen from outside"
  Press 'Menu'; Press 'Projects'; Press 'Project Pena cafe'; Start-Sleep 1; Snap '7-project'
  $h = Name-Of 'Saved settings Headline'; $p = Name-Of 'Saved settings Price'
  Check 'Headline came back with exact axes' ($h -match 'wdth 78, wght 640' -and $h -match '32 px') $h
  Check 'Price came back at its own size' ($p -match '^14 px' -and $p -match 'wdth 78') $p
}
catch { $script:Failed++; "FAIL  $_  line $($_.InvocationInfo.ScriptLineNumber)"; Snap 'fail' }
finally { if (Test-Path "$Data\error.txt") { $script:Failed++; 'FAIL  the app logged an error'; Get-Content "$Data\error.txt" }; Stop-App }
if ($Failed) { "$Failed failed"; exit 1 } else { 'All passed' }
