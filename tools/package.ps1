# Builds the download: dist\Font Finder\FontFinder.exe, one file with everything in it. Nothing needs to be installed to run it.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot; $out = Join-Path $root 'dist\Font Finder'
$dotnet = if (Get-Command dotnet -ErrorAction SilentlyContinue) { 'dotnet' } else { "$env:USERPROFILE\.dotnet\dotnet.exe" }
if (& $dotnet --list-sdks | Select-String '^10\.') { } else { $dotnet = "$env:USERPROFILE\.dotnet\dotnet.exe" }
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
# Not compressed: that would more than halve the file, but the app would use 70 MB more memory the whole time it is open.
& $dotnet publish (Join-Path $root 'src\FontFinder.App') -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:PublishReadyToRun=true -p:DebugType=none -o $out --nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'The build failed.' }
$exe = Join-Path $out 'FontFinder.exe'
'{0:N0} MB, {1}' -f ((Get-Item $exe).Length / 1MB), $exe
'SHA256 ' + (Get-FileHash $exe).Hash
