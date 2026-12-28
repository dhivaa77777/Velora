# Velora - tools/build-android.ps1: builds the Android app with the Android SDK's own tools (no downloads, no Gradle) and signs it.
# Output: dist\velora.apk and app\apk\velora.apk (the laptop hands that one to a phone). The signing key is kept OUTSIDE the project
# (%USERPROFILE%\.velora-signing): every later version must be signed with the same key or phones refuse to update. Keep that folder safe.
param([switch]$NoCopy)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$sdk = if ($env:ANDROID_HOME) { $env:ANDROID_HOME } else { Join-Path $env:LOCALAPPDATA 'Android\Sdk' }
$jdk = if ($env:JAVA_HOME) { $env:JAVA_HOME } else { Join-Path $env:ProgramFiles 'Android\Android Studio\jbr' }
$bt = Get-ChildItem (Join-Path $sdk 'build-tools') | Sort-Object { [version]$_.Name } | Select-Object -Last 1 -ExpandProperty FullName
$jar = Get-ChildItem (Join-Path $sdk 'platforms') | Where-Object Name -match '^android-\d+$' | Sort-Object { [int]($_.Name -replace '\D') } | Select-Object -Last 1 | ForEach-Object { Join-Path $_.FullName 'android.jar' }
$env:JAVA_HOME = $jdk; $env:Path = "$jdk\bin;$env:Path"
function Run([string]$exe, [string[]]$a) { & $exe @a; if ($LASTEXITCODE -ne 0) { throw "$(Split-Path $exe -Leaf) failed ($LASTEXITCODE)" } }

$out = Join-Path $root 'android\build'
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory -Force "$out\assets\web\web\core", "$out\assets\web\web\lib", "$out\res\mipmap-xxxhdpi", "$out\classes", "$out\dex" | Out-Null
Copy-Item "$root\android\res\*" "$out\res" -Recurse -Force
Copy-Item "$root\app\icons\icon-192.png" "$out\res\mipmap-xxxhdpi\ic_launcher.png"
# the full-bleed icon (safe in any launcher shape) is the front layer of the adaptive icon
Copy-Item "$root\app\icons\maskable-512.png" "$out\res\mipmap-xxxhdpi\ic_front.png"
Copy-Item "$root\android\assets\start.*" "$out\assets\web"
Copy-Item "$root\app\icons\icon-192.png" "$out\assets\web\logo.png"
Copy-Item "$root\app\js\core\scanner.js", "$root\app\js\core\dom.js" "$out\assets\web\web\core"
Copy-Item "$root\app\js\lib\veloralink.js", "$root\app\js\lib\qrread.js" "$out\assets\web\web\lib"

Run "$bt\aapt2.exe" @('compile', '--dir', "$out\res", '-o', "$out\res.zip")
Run "$bt\aapt2.exe" @('link', '-o', "$out\base.apk", '-I', $jar, '--manifest', "$root\android\AndroidManifest.xml", "$out\res.zip")
$src = @(Get-ChildItem "$root\android\java" -Recurse -Filter *.java | ForEach-Object FullName)
Run "$jdk\bin\javac.exe" (@('-nowarn', '-source', '11', '-target', '11', '-encoding', 'UTF-8', '-classpath', $jar, '-d', "$out\classes") + $src)
$classes = @(Get-ChildItem "$out\classes" -Recurse -Filter *.class | ForEach-Object FullName)
Run "$bt\d8.bat" (@('--release', '--min-api', '29', '--lib', $jar, '--output', "$out\dex") + $classes)
# the screens go in with jar, not aapt2 -A: on Windows aapt2 writes folder names with a backslash, Android then finds no file and the app
# opens to "not found" (the 1.0 and 1.1 app files had this)
Run "$jdk\bin\jar.exe" @('uf', "$out\base.apk", '-C', "$out\dex", 'classes.dex', '-C', $out, 'assets')
Run "$bt\zipalign.exe" @('-f', '-p', '4', "$out\base.apk", "$out\aligned.apk")

$keys = Join-Path $env:USERPROFILE '.velora-signing'
$ks = Join-Path $keys 'velora.jks'; $pw = Join-Path $keys 'password.txt'
if (-not (Test-Path $ks)) {
    New-Item -ItemType Directory -Force $keys | Out-Null
    $b = New-Object byte[] 24; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b)
    Set-Content -Path $pw -Value ([Convert]::ToBase64String($b)) -NoNewline -Encoding ASCII
    Run "$jdk\bin\keytool.exe" @('-genkeypair', '-keystore', $ks, '-storepass:file', $pw, '-keypass:file', $pw, '-alias', 'velora', '-keyalg', 'RSA', '-keysize', '3072', '-validity', '10000', '-dname', 'CN=Velora')
    Write-Host "A new signing key was made in $keys - keep that folder: later versions must use the same key." -ForegroundColor Yellow
}
New-Item -ItemType Directory -Force "$root\dist" | Out-Null
Run "$bt\apksigner.bat" @('sign', '--ks', $ks, '--ks-pass', "file:$pw", '--ks-key-alias', 'velora', '--out', "$root\dist\velora.apk", "$out\aligned.apk")
Run "$bt\apksigner.bat" @('verify', "$root\dist\velora.apk")
# read the finished file back the way Android will: every screen under its own name, and the resource table stored unpacked (Android 11+
# refuses to install the app otherwise). A bad file is never handed to the laptop.
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [IO.Compression.ZipFile]::OpenRead("$root\dist\velora.apk")
try {
    $names = @($zip.Entries | ForEach-Object FullName)
    $need = @('start.html', 'start.css', 'start.js', 'logo.png', 'web/core/scanner.js', 'web/core/dom.js', 'web/lib/veloralink.js', 'web/lib/qrread.js')
    $missing = @($need | Where-Object { $names -cnotcontains "assets/web/$_" })
    if ($missing.Count) { throw "the app file is missing its screens: $($missing -join ', ')" }
    if (@($names | Where-Object { $_.Contains('\') }).Count) { throw 'the app file has names with a backslash, which Android cannot read' }
    $table = $zip.Entries | Where-Object FullName -eq 'resources.arsc'
    if ($table.CompressedLength -ne $table.Length) { throw 'resources.arsc is packed; Android would refuse to install the app' }
} finally { $zip.Dispose() }
$m = [xml](Get-Content "$root\android\AndroidManifest.xml" -Raw)
$v = $m.manifest.GetAttribute("versionCode", "http://schemas.android.com/apk/res/android"); $n = $m.manifest.GetAttribute("versionName", "http://schemas.android.com/apk/res/android")
if (-not $NoCopy) { New-Item -ItemType Directory -Force "$root\app\apk" | Out-Null; Copy-Item "$root\dist\velora.apk" "$root\app\apk\velora.apk" -Force; Set-Content -Path "$root\app\apk\velora.json" -Value "{`"versionCode`":$v,`"versionName`":`"$n`"}" -Encoding ASCII -NoNewline }
Write-Host ("Built dist\velora.apk ({0:N0} KB)" -f ((Get-Item "$root\dist\velora.apk").Length / 1KB)) -ForegroundColor Green
