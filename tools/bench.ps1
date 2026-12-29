# Benchmarks the packaged app with a folder of fonts: a first run (cold scan), then a second run (everything cached).
# powershell -File tools\bench.ps1 -Fonts C:\bulk -Data C:\bench-data
param([Parameter(Mandatory)][string]$Fonts, [Parameter(Mandatory)][string]$Data, [string]$Exe)
$ErrorActionPreference = 'Stop'
if (-not $Exe) { $Exe = Join-Path (Split-Path $PSScriptRoot) 'dist\Font Finder\FontFinder.exe' }
if (Test-Path $Data) { throw "Give a data folder that does not exist yet: $Data" }
[void](New-Item $Data -ItemType Directory)
python -c "import sqlite3,sys; c=sqlite3.connect(sys.argv[1]); c.execute('CREATE TABLE sources(path TEXT PRIMARY KEY COLLATE NOCASE, recursive INTEGER)'); c.execute('INSERT INTO sources VALUES(?,1)',(sys.argv[2],)); c.commit()" (Join-Path $Data 'library.db') (Resolve-Path $Fonts).Path
$env:FONTFINDER_DATA = $Data
foreach ($run in 'cold', 'cached') {
  $out = Join-Path $Data "$run.txt"; $p = Start-Process $Exe -ArgumentList '--bench', "`"$out`"", $run -PassThru
  if (-not $p.WaitForExit(900000)) { $p.Kill(); "$run run did not finish" }
  "== $run"; Get-Content $out
}
