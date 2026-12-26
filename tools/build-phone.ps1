# Makes the staff's Android app: artifacts/Mazesta-Phone/mazesta-staff-<version>.apk. No Gradle: aapt2, javac, d8, zipalign and apksigner, in that order.
# Needs, unpacked under -Tools: jdk-17*/, build-tools/35.0.0/, platforms/android-35/ and zxing-core-3.5.3.jar (addresses in docs/BUILD.md).
# -DebugBuild also lets the app talk to a test site at http://10.0.2.2 (the PC, as the emulator sees it).
param([string]$Version = '1.0.7', [int]$Code = 8, [string]$Tools = "$env:LOCALAPPDATA\mazesta-devtools\android", [switch]$DebugBuild)
$ErrorActionPreference = 'Stop'; $repo = Split-Path $PSScriptRoot; $phone = "$repo\src\Mazesta.Phone"; $out = "$repo\artifacts\Mazesta-Phone"; $work = "$out\work"
$jdk = "$Tools\" + (Get-ChildItem $Tools -Directory -Filter 'jdk-17*' -ErrorAction SilentlyContinue | Select-Object -First 1).Name; $bt = "$Tools\build-tools\35.0.0"; $sdk = "$Tools\platforms\android-35\android.jar"; $zxing = "$Tools\zxing-core-3.5.3.jar"
foreach ($f in "$jdk\bin\javac.exe", "$bt\aapt2.exe", $sdk, $zxing) { if (-not (Test-Path $f)) { throw "Missing build tool: $f (see docs/BUILD.md, the staff's Android app)" } }
function Invoke-Tool([string]$exe) { & $exe @args; if ($LASTEXITCODE) { throw "$(Split-Path $exe -Leaf) failed with $LASTEXITCODE" } }

if (Test-Path $work) { Remove-Item $work -Recurse -Force }
$www = "$work\assets\www"; New-Item -ItemType Directory -Force "$www\shared", "$www\fonts", "$work\gen", "$work\classes", "$work\test", "$work\dex" | Out-Null
Copy-Item "$phone\www\*" $www -Recurse; Copy-Item "$repo\src\Mazesta.Desk\wwwroot\js\ui.js", "$repo\src\Mazesta.Desk\wwwroot\js\dates.js" "$www\shared"; Copy-Item "$repo\src\Mazesta.App\wwwroot\fonts\Vazirmatn-Variable.woff2", "$repo\src\Mazesta.App\wwwroot\fonts\Vazirmatn-OFL.txt", "$repo\src\Mazesta.App\wwwroot\fonts\Archivo-Variable.ttf", "$repo\src\Mazesta.App\wwwroot\fonts\Archivo-OFL.txt" "$www\fonts"

$dbg = $DebugBuild ? @('--debug-mode') : @()
Invoke-Tool "$bt\aapt2.exe" compile --dir "$phone\android\res" -o "$work\res.zip"
Invoke-Tool "$bt\aapt2.exe" link -o "$work\base.apk" -I $sdk --manifest "$phone\android\AndroidManifest.xml" --java "$work\gen" --min-sdk-version 26 --target-sdk-version 35 --version-code $Code --version-name $Version @dbg "$work\res.zip"
$src = (Get-ChildItem "$phone\android\java", "$work\gen" -Recurse -Filter *.java).FullName
Invoke-Tool "$jdk\bin\javac.exe" -nowarn -encoding UTF-8 -source 11 -target 11 -cp "$sdk;$zxing" -d "$work\classes" @src
Invoke-Tool "$jdk\bin\javac.exe" -encoding UTF-8 -cp "$work\classes;$zxing" -d "$work\test" "$phone\android\test\DecoderTest.java"
Invoke-Tool "$jdk\bin\java.exe" -cp "$work\test;$work\classes;$zxing" com.mazesta.staff.DecoderTest
Invoke-Tool "$jdk\bin\jar.exe" --create --file "$work\classes.jar" -C "$work\classes" .
Invoke-Tool "$jdk\bin\java.exe" -cp "$bt\lib\d8.jar" com.android.tools.r8.D8 --release --lib $sdk --min-api 26 --output "$work\dex" "$work\classes.jar" $zxing
Add-Type -AssemblyName System.IO.Compression.FileSystem; $zip = [IO.Compression.ZipFile]::Open("$work\base.apk", 'Update')
try {
    [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, "$work\dex\classes.dex", 'classes.dex')
    # not aapt2 -A: on Windows it names the pages assets/www\index.html, which a phone does not find
    Get-ChildItem $www -Recurse -File | ForEach-Object { [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $_.FullName, [IO.Path]::GetRelativePath($work, $_.FullName).Replace('\', '/')) }
    if (-not $zip.GetEntry('assets/www/index.html') -or ($zip.Entries.FullName -match '\\')) { throw 'The pages are not where the phone looks for them.' }
} finally { $zip.Dispose() }

# The key is made once and kept out of git. Lose it and phones refuse the next version until the app is removed: keep a copy elsewhere.
$keys = "$out\Keys"; $store = "$keys\mazesta-staff.p12"; $pass = "$keys\password.txt"
if (-not (Test-Path $store)) {
    New-Item -ItemType Directory -Force $keys | Out-Null; [IO.File]::WriteAllText($pass, [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24)))
    Invoke-Tool "$jdk\bin\keytool.exe" -genkeypair -keystore $store -storetype PKCS12 '-storepass:file' $pass -alias staff -keyalg RSA -keysize 3072 -validity 10950 -dname 'CN=Mazesta'
    Write-Host "A new signing key was made in $keys - keep a copy of that folder elsewhere."
}
$apk = "$out\mazesta-staff-$Version$($DebugBuild ? '-debug' : '').apk"
Invoke-Tool "$bt\zipalign.exe" -f -P 16 4 "$work\base.apk" "$work\aligned.apk"
Invoke-Tool "$jdk\bin\java.exe" -jar "$bt\lib\apksigner.jar" sign --ks $store --ks-pass "file:$pass" --out $apk "$work\aligned.apk"
Invoke-Tool "$jdk\bin\java.exe" -jar "$bt\lib\apksigner.jar" verify --min-sdk-version 26 $apk
Remove-Item $work -Recurse -Force; Remove-Item "$apk.idsig" -ErrorAction SilentlyContinue
Write-Host ("{0}  {1:n0} KB" -f $apk, ((Get-Item $apk).Length / 1KB))
