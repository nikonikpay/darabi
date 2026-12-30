# Publishes the runnable app (the WebView2 edition: Mazesta-Admin.exe for the company, Mazesta.exe for users) in its two editions, without ever losing a Data folder (settings, reports,
# history, logs):
#   artifacts\Mazesta-Admin      Mazesta's own edition (the service number, the link to the site, the reference marks)
#   artifacts\Mazesta-Client   the users' edition (none of those)
#   artifacts\Mazesta-Setup    MazestaTestSetup.exe: the users' installer (carries the users' edition; Start menu, desktop, Installed apps)
#   artifacts\Mazesta-Portable MazestaTest-Portable.zip: the users' edition to unpack and run anywhere, no setup (Data beside the exe, nothing registered in Windows)
#   artifacts\Mazesta-Flash    the technician's flash-drive copy: Mazesta's edition alone (no tray), with the shop's key, working on the installed copy's Data
#   artifacts\Mazesta-Desk     MazestaDesk.exe: the staff program (secretary, assembly, test, warehouse, service: own sign-in, customers, new computers, services, labels, receipts)
# For each folder it
#   1. refuses while the app or MazestaTray is running from it (its files are locked, and deleting around a running app is how its data was
#      lost on 2026-09-26);
#   2. copies Data to a timestamped backup OUTSIDE the repository (next to it, in Mazesta-Data-Backups), keeping the newest $Keep copies
#      (all but Data\ai, the AI models the app downloads again on request);
#   3. deletes everything in the folder except Data, publishes, and checks Data is still there.
# The source code is backed up by git; this protects what the app itself writes, which git never sees (artifacts/ is ignored).
# The WPF edition (MazestaTest.exe, artifacts\Mazesta-Test) was retired on 2026-09-28 (git tag wpf-edition-final); this script no longer
# builds it and never touches that folder, so the Data an older copy left there stays where it is.
#
#   pwsh tools/publish.ps1                      # both editions
#   pwsh tools/publish.ps1 -Only Mazesta        # one of them (Mazesta or Client)
#   pwsh tools/publish.ps1 -Output artifacts/x  # Mazesta's edition somewhere else
param(
    [ValidateSet("web")] [string]$Edition = "web",   # kept so older command lines (-Edition web) still work
    [ValidateSet("Both", "Mazesta", "Client")] [string]$Only = "Both",
    [string]$Output = "artifacts/Mazesta-Admin",
    [string]$ClientOutput = "artifacts/Mazesta-Client",
    [string]$SetupOutput = "artifacts/Mazesta-Setup",
    [string]$PortableOutput = "artifacts/Mazesta-Portable",
    [string]$DeskOutput = "artifacts/Mazesta-Desk",
    [string]$FlashOutput = "artifacts/Mazesta-Flash",
    [string]$BackupRoot = (Join-Path (Split-Path $PSScriptRoot -Parent) "../Mazesta-Data-Backups"),
    [int]$Keep = 20
)
$ErrorActionPreference = "Stop"
$repo = Split-Path $PSScriptRoot -Parent
$project = "src/Mazesta.App"
Set-Location $repo
$backups = [IO.Path]::GetFullPath($BackupRoot)

function Publish-Edition([string]$Folder, [string]$Name) {
    $target = [IO.Path]::GetFullPath((Join-Path $repo $Folder))
    $data = Join-Path $target "Data"
    $stamp = $null
    if (Test-Path $data) {
        $stamp = Join-Path $backups ((Get-Date -Format "yyyyMMdd-HHmmss") + $(if ($Name -eq "Client") { "-client" } else { "" }))
        New-Item -ItemType Directory -Force $stamp | Out-Null
        # Data\ai holds the AI benchmark's downloaded models (gigabytes each, fetched again at will): it stays in place but is not copied.
        New-Item -ItemType Directory -Force (Join-Path $stamp "Data") | Out-Null
        Get-ChildItem $data -Force | Where-Object Name -ne "ai" | Copy-Item -Recurse -Force -Destination (Join-Path $stamp "Data")
        Write-Host "Data backed up to $stamp"
        Get-ChildItem $backups -Directory | Sort-Object Name -Descending | Select-Object -Skip $Keep | Remove-Item -Recurse -Force -Confirm:$false
    }
    # Windows keeps our right-click menu loaded in a surrogate after a use; it locks ShellMenu\MazestaShell.dll and the wipe below would stop half-way.
    Get-Process dllhost -ErrorAction SilentlyContinue | Where-Object { try { $_.Modules.FileName -contains (Join-Path $target "ShellMenu\MazestaShell.dll") } catch { $false } } | Stop-Process -Force -Confirm:$false
    if (Test-Path $target) { Get-ChildItem $target -Force | Where-Object Name -ne "Data" | Remove-Item -Recurse -Force -Confirm:$false }
    & (Join-Path $PSScriptRoot "publish-single.ps1") -Output $target -Edition $Name   # three things: the app exe, MazestaTray.exe, wwwroot (+ Redist)
    if ($stamp -and -not (Test-Path $data)) { throw "Data is missing after publishing - restore it from $stamp." }
}

# The users' edition first, Mazesta's own last: what is left in bin/obj afterwards is the edition a plain build makes.
$editions = @()
if ($Only -ne "Mazesta") { $editions += , @($ClientOutput, "Client") }
if ($Only -ne "Client") { $editions += , @($Output, "Mazesta") }

# Mazesta's own edition was published to artifacts\Mazesta-Web until 2026-10-06 (the folder was named for the project, as that was).
# A copy still there is moved, Data and all, to the folder named for its exe - once, and only while nothing runs from it.
$old = [IO.Path]::GetFullPath((Join-Path $repo "artifacts/Mazesta-Web")); $new = [IO.Path]::GetFullPath((Join-Path $repo $Output))
if ($Only -ne "Client" -and $Output -eq "artifacts/Mazesta-Admin" -and (Test-Path $old) -and -not (Test-Path $new)) {
    $running = Get-Process MazestaTest, Mazesta, Mazesta-Admin, MazestaWeb, MazestaTray -ErrorAction SilentlyContinue | Where-Object { -not $_.Path -or $_.Path.StartsWith($old, [StringComparison]::OrdinalIgnoreCase) }
    if ($running) { throw "Close Mazesta / Mazesta Monitor first (running: $($running.Name -join ', ')). Nothing was changed." }
    Move-Item $old $new
    Write-Host "Moved $old to $new (its Data with it)"
}

# Checked for every folder before anything is touched. An elevated app's path cannot be read from a normal shell (Path is empty): then it
# may be ours, so stop as well.
foreach ($e in $editions) {
    $target = [IO.Path]::GetFullPath((Join-Path $repo $e[0]))
    $running = Get-Process MazestaTest, Mazesta, Mazesta-Admin, MazestaTray -ErrorAction SilentlyContinue | Where-Object { -not $_.Path -or $_.Path.StartsWith($target, [StringComparison]::OrdinalIgnoreCase) }
    if ($running) { throw "Close Mazesta / Mazesta Monitor first (running: $($running.Name -join ', ')). Nothing was changed." }
}
foreach ($e in $editions) { Publish-Edition $e[0] $e[1] }

# The two small programs that are not the app. The staff program is one self-contained exe (its wwwroot folder beside it) and keeps its Data (its sign-in) like the app does.
$flags = "-c", "Release", "-r", "win-x64", "--self-contained", "true", "-p:PublishSingleFile=true", "-p:IncludeNativeLibrariesForSelfExtract=true",
         "-p:EnableCompressionInSingleFile=true", "-p:DebugType=none", "-p:DebugSymbols=false", "-p:GenerateDocumentationFile=false"
function Clear-Output([string]$Folder) {
    $t = [IO.Path]::GetFullPath((Join-Path $repo $Folder))
    if (Test-Path $t) { Get-ChildItem $t -Force | Where-Object Name -ne "Data" | Remove-Item -Recurse -Force -Confirm:$false }
    return $t
}

$desk = [IO.Path]::GetFullPath((Join-Path $repo $DeskOutput))
$running = Get-Process MazestaDesk -ErrorAction SilentlyContinue | Where-Object { -not $_.Path -or $_.Path.StartsWith($desk, [StringComparison]::OrdinalIgnoreCase) }
if ($running) { Write-Warning "MazestaDesk is running from $desk; it was not republished." }   # checked before anything is deleted: a running exe is locked
else {
    $desk = Clear-Output $DeskOutput
    dotnet publish src/Mazesta.Desk @flags -o $desk
    if ($LASTEXITCODE -ne 0) { throw "publishing the staff program failed ($LASTEXITCODE)." }
    Get-ChildItem $desk -File | Where-Object { $_.Extension -in ".xml", ".json", ".pdb" } | Remove-Item -Force
    Write-Host "Ready (desk): $(Join-Path $desk 'MazestaDesk.exe')"
}

# The installer carries the users' edition just built (everything in its folder but Data) as a solid 7z, unpacked by the 7za.exe it also carries.
if ($Only -ne "Mazesta") {
    $client = [IO.Path]::GetFullPath((Join-Path $repo $ClientOutput))
    $sevenZip = [IO.Path]::GetFullPath("src/Mazesta.Diagnostics/obj/redist/7zip-26.04/x64/7za.exe", $repo)
    if (-not (Test-Path $sevenZip)) { throw "7za.exe is missing ($sevenZip): build src/Mazesta.Diagnostics first." }
    $zip = Join-Path ([IO.Path]::GetTempPath()) "mazesta-setup-payload.7z"
    if (Test-Path $zip) { Remove-Item $zip -Force }
    Push-Location $client
    # The app and the tray carry the same .NET files some 150 MB apart: the dictionary must reach that far to store them once (64m did not: +51 MB). Unpacking takes as much memory.
    try { & $sevenZip a -t7z -mx=9 -m0=lzma2 -md=192m -mfb=273 -ms=on "-xr!Data" $zip * | Out-Null; if ($LASTEXITCODE -ne 0) { throw "7za failed ($LASTEXITCODE)." } } finally { Pop-Location }
    # Microsoft's WebView2 bootstrapper rides inside the installer for PCs without the runtime. It changes with Microsoft's releases, so it is checked by its
    # Authenticode signature (Microsoft's), not a pinned hash; the cache outside the repository is fetched again when that check fails.
    $webview = [IO.Path]::GetFullPath("../Mazesta-Redist/WebView2/MicrosoftEdgeWebview2Setup.exe", $repo)
    $signed = { param($f) (Test-Path $f) -and ($s = Get-AuthenticodeSignature $f).Status -eq "Valid" -and $s.SignerCertificate.Subject -like "*O=Microsoft Corporation*" }
    if (-not (& $signed $webview)) {
        New-Item -ItemType Directory -Force (Split-Path $webview) | Out-Null
        Invoke-WebRequest "https://go.microsoft.com/fwlink/p/?LinkId=2124703" -OutFile $webview
        if (-not (& $signed $webview)) { Remove-Item $webview -Force; throw "The WebView2 bootstrapper download is not signed by Microsoft." }
    }
    $setup = Clear-Output $SetupOutput
    # The installer runs on the .NET Framework that is part of Windows, so it is built, not published self-contained: it adds a few hundred
    # kilobytes to the zip it carries, where a runtime of its own added some 46 MB.
    dotnet build src/Mazesta.Setup -c Release "-p:Payload7z=$zip" "-p:SevenZip=$sevenZip" "-p:WebViewSetup=$webview" -p:DebugType=none -p:DebugSymbols=false -p:GenerateDocumentationFile=false -o $setup
    if ($LASTEXITCODE -ne 0) { throw "building the installer failed ($LASTEXITCODE)." }
    Get-ChildItem $setup -File | Where-Object { $_.Extension -in ".xml", ".json", ".pdb", ".config" } | Remove-Item -Force
    Remove-Item $zip -Force
    Write-Host "Ready (installer): $(Join-Path $setup 'MazestaTestSetup.exe')"

    # The portable package: the same users' edition with portable.flag (AppPaths.Portable) in one folder. A zip, as Windows opens it by itself; no live folder is kept here, so no Data can be lost.
    $stage = Join-Path ([IO.Path]::GetTempPath()) "mazesta-portable"
    if (Test-Path $stage) { Remove-Item $stage -Recurse -Force -Confirm:$false }
    $inner = New-Item -ItemType Directory -Force (Join-Path $stage "Mazesta Test Portable")
    Get-ChildItem $client -Force | Where-Object Name -ne "Data" | Copy-Item -Destination $inner -Recurse -Force
    New-Item -ItemType File (Join-Path $inner "portable.flag") | Out-Null
    # Nothing is left to download: Microsoft's offline WebView2 installer (~295 MB) rides along for a PC without the runtime. Checked by its signature, like the bootstrapper above.
    $offline = Join-Path (Split-Path $webview) "MicrosoftEdgeWebView2RuntimeInstallerX64.exe"
    if (-not (& $signed $offline)) {
        curl.exe -fL --retry 5 --retry-all-errors -o $offline "https://go.microsoft.com/fwlink/p/?LinkId=2124701"
        if (-not (& $signed $offline)) { Remove-Item $offline -Force -ErrorAction SilentlyContinue; throw "The offline WebView2 installer could not be downloaded, or is not signed by Microsoft." }
    }
    Copy-Item $offline (New-Item -ItemType Directory (Join-Path $inner "WebView2"))
    $portable = Join-Path (Clear-Output $PortableOutput) "MazestaTest-Portable.zip"
    & $sevenZip a -tzip -mx=9 $portable $inner.FullName | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "zipping the portable package failed ($LASTEXITCODE)." }
    Remove-Item $stage -Recurse -Force -Confirm:$false
    Write-Host "Ready (portable): $portable"
}

# The flash-drive copy: Mazesta's edition just built, without the tray and without Data. flash.json beside the exe makes it use the installed copy's Data on the
# customer's PC (see AppPaths.CreateFlash) and carries the shop's key (taken from this machine's Mazesta-Admin settings), so nothing of ours is left on that PC.
if ($Only -ne "Client") {
    $admin = [IO.Path]::GetFullPath((Join-Path $repo $Output)); $flash = [IO.Path]::GetFullPath((Join-Path $repo $FlashOutput))
    $running = Get-Process Mazesta-Admin -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith($flash, [StringComparison]::OrdinalIgnoreCase) }
    if ($running) { Write-Warning "The flash copy is running from $flash; it was not rebuilt." }
    else {
        if (Test-Path $flash) { Get-ChildItem $flash -Force | Remove-Item -Recurse -Force -Confirm:$false }
        New-Item -ItemType Directory -Force $flash | Out-Null
        Get-ChildItem $admin -Force | Where-Object { $_.Name -notin "Data", "MazestaTray.exe" } | Copy-Item -Destination $flash -Recurse -Force
        $key = ""
        $cfg = Join-Path $admin "Data/config/appconfig.json"
        if (Test-Path $cfg) { try { $key = [string](Get-Content $cfg -Raw | ConvertFrom-Json).siteKey } catch { } }
        if (-not $key) { Write-Warning "No site key in ${cfg}: the flash copy has none. Put it in flash.json (siteKey) by hand." }
        @{ siteKey = $key } | ConvertTo-Json | Set-Content (Join-Path $flash "flash.json") -Encoding utf8
        Write-Host "Ready (flash): $(Join-Path $flash 'Mazesta-Admin.exe') - copy the whole folder to the drive"
    }
}

# Windows 11's top-level right-click entries for the file tools (tools/win11-menu): rebuilt and registered for Mazesta's own folder, as the folder was just wiped.
# Needs an elevated shell (the package's certificate is trusted machine-wide); otherwise the classic menu entries (Show more options) still work.
if ($Only -ne "Client") {
    $isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    if ($isAdmin) { try { & (Join-Path $repo "tools/win11-menu/build.ps1") -AppDir ([IO.Path]::GetFullPath((Join-Path $repo $Output))) | Select-Object -Last 1 } catch { Write-Warning "Windows 11 menu entries were not set up: $($_.Exception.Message)" } }
    else { Write-Warning "Not elevated: the Windows 11 top-level menu entries were not set up (run tools/win11-menu/build.ps1 -AppDir <folder> elevated)." }
}
