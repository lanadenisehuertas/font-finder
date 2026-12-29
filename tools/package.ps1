# Builds the runnable Windows package: dist\Font Finder\FontFinder.exe. Nothing needs to be installed to run it.
param([switch]$Zip)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot; $out = Join-Path $root 'dist\Font Finder'
$dotnet = if (Get-Command dotnet -ErrorAction SilentlyContinue) { 'dotnet' } else { "$env:USERPROFILE\.dotnet\dotnet.exe" }
if (& $dotnet --list-sdks | Select-String '^10\.') { } else { $dotnet = "$env:USERPROFILE\.dotnet\dotnet.exe" }
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
& $dotnet publish (Join-Path $root 'src\FontFinder.App') -c Release -r win-x64 --self-contained -p:PublishReadyToRun=true -p:DebugType=none -o $out --nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'The build failed.' }
foreach ($f in 'LICENSE', 'THIRD-PARTY-NOTICES.md', 'docs\USER-GUIDE.md') { $p = Join-Path $root $f; if (Test-Path $p) { Copy-Item $p $out } }
if ($Zip) { $z = Join-Path $root 'dist\FontFinder-win-x64.zip'; if (Test-Path $z) { Remove-Item $z }; Compress-Archive $out $z; Get-FileHash $z | Select-Object Hash }
'{0:N0} MB in {1}' -f ((Get-ChildItem $out -Recurse | Measure-Object Length -Sum).Sum / 1MB), $out
