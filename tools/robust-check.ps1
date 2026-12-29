# Checks the real app beside another program: shortcut conflict, showing without taking focus, a huge paste, a damaged cache, no network use, unchanged fonts.
#   tools\robust-check.ps1 -Data NEW_FOLDER -Fonts FOLDER_IT_READS -Shots FOLDER
param([Parameter(Mandatory)][string]$Data, [Parameter(Mandatory)][string]$Fonts, [string]$Shots = '', [string]$Exe = '')
. "$PSScriptRoot\drive.ps1"
Add-Type 'using System; using System.Runtime.InteropServices; public static class HK { [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int i, uint m, uint k); [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int i); }'
$ErrorActionPreference = 'Stop'; if (Test-Path $Data) { throw "Give a data folder that does not exist yet: $Data" }; $script:Failed = 0; if (-not $Exe) { $Exe = "$PSScriptRoot\..\dist\Font Finder\FontFinder.exe" }
function Check([string]$What, [bool]$Ok, [string]$Seen = '') { if (-not $Ok) { $script:Failed++ }; '{0}  {1}{2}' -f $(if ($Ok) { 'pass' } else { 'FAIL' }), $What, $(if ($Seen) { "  [$Seen]" }) }
function Snap([string]$Name) { if ($Shots) { Start-Sleep -Milliseconds 500; Shot (Join-Path $Shots "$Name.png") } }
function Shortcut { Keys @(0x11, 0x12, 0x10, 0x46) }
function Ready { [void](Wait-Until { (Name-Of 'Count') -match '[1-9]' } 30) }
function Quit-App { Press 'Menu'; Press 'Quit Font Finder'; [void]$Proc.WaitForExit(6000); Stop-App }
function Hashes { (Get-ChildItem $Fonts -File | Sort-Object Name | ForEach-Object { "$($_.Name) $((Get-FileHash $_.FullName).Hash) $($_.LastWriteTimeUtc.Ticks)" }) -join "`n" }
$before = Hashes; $note = $null
try {
  $held = [HK]::RegisterHotKey(0, 77, 7, 0x46); Start-App $Exe $Data; Ready
  $said = @(); [void](Wait-Until { try { $script:found = @($App.FindAll($TS::Descendants, [System.Windows.Automation.Condition]::TrueCondition) | Where-Object { $_.Current.Name -like '*already used*' }) } catch { $script:found = @() }; $script:found.Count -gt 0 } 8); $said = $script:found
  Check 'A shortcut another program owns is reported' ($held -and $said.Count -gt 0) $(if ($said) { $said[0].Current.Name }); Snap 'conflict'; [void][HK]::UnregisterHotKey(0, 77); Quit-App

  Start-App $Exe $Data; Ready
  $note = Start-Process charmap -PassThru; Start-Sleep 3; $front = [W]::GetForegroundWindow(); $own = 0; [void][W]::GetWindowThreadProcessId($front, [ref]$own); Check 'Another program is in front' ($own -ne $Proc.Id)
  Shortcut; $a = [W]::IsWindowVisible($Hwnd); Shortcut; Start-Sleep -Milliseconds 300; $b = [W]::IsWindowVisible($Hwnd)
  Check 'The shortcut toggles the palette' ($a -ne $b) "$a then $b"
  if (-not $b) { Shortcut }; Start-Sleep -Milliseconds 300
  Check 'Showing it leaves the other program focused' (([W]::IsWindowVisible($Hwnd)) -and ([W]::GetForegroundWindow() -eq $front))
  Check 'It stays above the other program' (([W]::GetWindowLong($Hwnd, -20) -band 8) -ne 0)

  $long = ('Caf' + [char]0xE9 + ' Luna, from ' + [char]0x20B1 + "250. ") * 500; $long = $long.Substring(0, 10000); $t = [Environment]::TickCount; Type-In 'Preview text' $long
  [void](Name-Of 'Count'); $ms = [Environment]::TickCount - $t; $kept = (Find 'Preview text').GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value.Length
  Check 'A 10,000 character paste is kept whole' ($kept -eq 10000) "$kept characters"; Check 'The palette still answers after it' ($ms -lt 3000) "$ms ms including a 500 ms pause"; Snap 'long'
  $label = @(Rows)[0]; "info  first row says: $($label.Substring(0, [Math]::Min(160, $label.Length)))"
  $net = @(Get-NetTCPConnection -OwningProcess $Proc.Id -ErrorAction SilentlyContinue) + @(Get-NetUDPEndpoint -OwningProcess $Proc.Id -ErrorAction SilentlyContinue); Check 'No network connection is open' ($net.Count -eq 0) "$($net.Count) sockets"
  Quit-App

  foreach ($x in '-wal', '-shm') { $p = "$Data\index.db$x"; if (Test-Path $p) { [IO.File]::WriteAllText($p, '') } }; [IO.File]::WriteAllText("$Data\index.db", 'not a database at all')
  $t = [Environment]::TickCount; Start-App $Exe $Data; $ok = Wait-Until { (Name-Of 'Count') -match '[1-9]' } 60; Check 'A damaged cache is rebuilt' $ok "first fonts after $([Environment]::TickCount - $t) ms"; Quit-App
  Check 'Font files are byte for byte unchanged' ((Hashes) -eq $before)
}
catch { $script:Failed++; "FAIL  $_  line $($_.InvocationInfo.ScriptLineNumber)"; Snap 'robust-fail' }
finally { Stop-App; if ($note -and -not $note.HasExited) { Stop-Process $note.Id -Force }; if (Test-Path "$Data\error.txt") { $script:Failed++; 'FAIL  the app logged an error'; Get-Content "$Data\error.txt" } }
if ($Failed) { "$Failed failed"; exit 1 } else { 'All passed' }
