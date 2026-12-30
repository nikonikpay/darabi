# The compact build every published copy uses: self-contained (no .NET to install, Windows 10 and 11, x64), the app and the tray one exe each, so
# the folder holds three things - the app exe (Mazesta.exe, or Mazesta-Admin.exe for the Mazesta edition), MazestaTray.exe and what must stay real files: wwwroot (the page) and Redist (the PawnIO setup
# is run from disk). Called by publish.ps1 and publish-release.ps1; it only adds files to $Output (they clear the folder first, keeping Data).
#   pwsh tools/publish-single.ps1 -Output <folder> -Edition Mazesta|Client
param([Parameter(Mandatory)][string]$Output, [ValidateSet("Mazesta", "Client")][string]$Edition = "Mazesta")
$ErrorActionPreference = "Stop"
$repo = Split-Path $PSScriptRoot -Parent
Set-Location $repo
$target = [IO.Path]::GetFullPath($Output, $repo)
$flags = "-c", "Release", "-r", "win-x64", "--self-contained", "true", "-p:PublishSingleFile=true", "-p:IncludeNativeLibrariesForSelfExtract=true",
         "-p:EnableCompressionInSingleFile=true", "-p:DebugType=none", "-p:DebugSymbols=false", "-p:GenerateDocumentationFile=false"
dotnet publish src/Mazesta.App @flags "-p:MazestaEdition=$Edition" -o $target
if ($LASTEXITCODE -ne 0) { throw "publishing the app failed ($LASTEXITCODE)." }
$tray = Join-Path ([IO.Path]::GetTempPath()) "mazesta-tray-publish"
if (Test-Path $tray) { Remove-Item $tray -Recurse -Force }
dotnet publish src/Mazesta.Tray @flags -o $tray
if ($LASTEXITCODE -ne 0) { throw "publishing the tray failed ($LASTEXITCODE)." }
Copy-Item (Join-Path $tray "MazestaTray.exe") $target
$pawn = Get-ChildItem src/Mazesta.Hardware/obj/redist -Recurse -Filter PawnIO_setup.exe | Select-Object -First 1
New-Item -ItemType Directory -Force (Join-Path $target "Redist") | Out-Null
Copy-Item $pawn.FullName (Join-Path $target "Redist")
# 7-Zip's command-line program (LGPL), for its benchmark on a machine without 7-Zip; fetched and checked by Mazesta.Diagnostics' build.
$sevenZip = "src/Mazesta.Diagnostics/obj/redist/7zip-26.04"
Copy-Item "$sevenZip/x64/7za.exe" (Join-Path $target "Redist")
Copy-Item "$sevenZip/License.txt" (Join-Path $target "Redist/7-Zip-License.txt")
# Intel's Embree 4.5.0 (Apache-2.0) and its threading library: the reference engine of the CPU render benchmark, loaded from Redist (Render/Embree.cs);
# fetched and checked by Mazesta.Diagnostics.Gpu's build. Without them the Embree column only says "unavailable".
$embree = "src/Mazesta.Diagnostics.Gpu/obj/redist/embree-4.5.0"
foreach ($f in @("bin/embree4.dll", "bin/tbb12.dll")) { if (-not (Test-Path "$embree/$f")) { throw "$embree/$f is missing: build src/Mazesta.Diagnostics.Gpu first." }; Copy-Item "$embree/$f" (Join-Path $target "Redist") }
Copy-Item "$embree/share/doc/Embree_superbuild/LICENSE.txt" (Join-Path $target "Redist/Embree-License.txt")
# OpenRGB (GPL-2.0, a separate program the app only talks to over a socket) rides along as its own folder. It is fetched once from the project's
# release page into a cache outside the repository and checked against a pinned hash; its source is at the address in the NOTICE file.
# The pipeline build (OpenRGB's own development build of master, commit 5239a531, 2026-12-01) rather than release 1.1: it lists the newest boards and lighting controllers.
$cache = [IO.Path]::GetFullPath("../Mazesta-Redist/OpenRGB-5239a531", $repo)
if (-not (Test-Path (Join-Path $cache "OpenRGB.exe"))) {
    $zip = Join-Path ([IO.Path]::GetTempPath()) "openrgb-5239a531.zip"
    # The pipeline's files expire on GitLab (this one on 2026-12-31), so a machine that never built before gets the cache copied from one that did.
    try { Invoke-WebRequest "https://gitlab.com/CalcProgrammer1/OpenRGB/-/jobs/18531989642/artifacts/download" -OutFile $zip }
    catch { throw "OpenRGB 5239a531 could not be downloaded ($($_.Exception.Message)). Copy the OpenRGB-5239a531 folder from a machine that has built before to $cache (docs/HANDOFF-CPU-TEMP-RGB.md)." }
    if ((Get-FileHash $zip -Algorithm SHA256).Hash -ne "723C62AF0F54642E185B76D87088CCC6CF968E59C5B6DAB918DA5C6188FD95E5") { Remove-Item $zip -Force; throw "The OpenRGB download does not match the pinned hash." }
    $tmp = Join-Path ([IO.Path]::GetTempPath()) "openrgb-unpack"
    if (Test-Path $tmp) { Remove-Item $tmp -Recurse -Force }
    Expand-Archive $zip $tmp
    New-Item -ItemType Directory -Force $cache | Out-Null
    Copy-Item (Join-Path (Get-ChildItem $tmp -Directory | Select-Object -First 1).FullName "*") $cache -Recurse -Force
    Remove-Item $tmp -Recurse -Force; Remove-Item $zip -Force
}
$rgb = Join-Path $target "OpenRGB"
Copy-Item $cache $rgb -Recurse -Force
Set-Content (Join-Path $rgb "NOTICE.txt") "OpenRGB pipeline build 5239a531 (development version of 1.1), GPL-2.0-only, https://openrgb.org - source code: https://gitlab.com/CalcProgrammer1/OpenRGB (commit 5239a531). Run as a separate program by Mazesta Test; not modified."
# OpenRGB and its Qt need Microsoft's C++ runtime, which a freshly installed Windows does not have: its server then does not start and no light is found.
# The redistributable files go beside it (app-local), from Visual Studio's redist folder, else from this machine's System32; only Microsoft-signed ones.
$redist = Get-ChildItem "$env:ProgramFiles\Microsoft Visual Studio\*\*\VC\Redist\MSVC\*\x64\Microsoft.VC*.CRT" -Directory -ErrorAction SilentlyContinue | Sort-Object FullName | Select-Object -Last 1
$crtFrom = if ($redist) { $redist.FullName } else { [Environment]::SystemDirectory }
foreach ($dll in "msvcp140.dll", "msvcp140_1.dll", "msvcp140_2.dll", "msvcp140_codecvt_ids.dll", "vcruntime140.dll", "vcruntime140_1.dll") {
    $from = Join-Path $crtFrom $dll
    $sig = Get-AuthenticodeSignature $from
    if ($sig.Status -ne "Valid" -or $sig.SignerCertificate.Subject -notlike "*O=Microsoft Corporation*") { throw "$from is not signed by Microsoft." }
    Copy-Item $from $rgb -Force
    if ($dll -in "msvcp140.dll", "vcruntime140.dll", "vcruntime140_1.dll") { Copy-Item $from (Join-Path $target "Redist") -Force }   # Embree and its threading library need these three
}
Get-ChildItem $target -File | Where-Object { $_.Extension -in ".xml", ".json", ".pdb" } | Remove-Item -Force
Remove-Item $tray -Recurse -Force
$exe = if ($Edition -eq "Client") { "Mazesta.exe" } else { "Mazesta-Admin.exe" }
Write-Host "Ready ($Edition): $(Join-Path $target $exe)"
