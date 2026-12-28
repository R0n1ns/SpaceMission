[CmdletBinding()]
param(
    [string]$Editor
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot/../..").Path
$homeFolder = Split-Path $root
if (!$Editor) {
    $Editor = Join-Path $homeFolder 'Unity/6000.6.8f1/Editor/Unity.exe'
    if (!(Test-Path -LiteralPath $Editor)) { $Editor = 'C:/Program Files/Unity/Hub/Editor/6000.6.8f1/Editor/Unity.exe' }
}
if (!(Test-Path -LiteralPath $Editor)) { throw 'Set -Editor to the path of Unity.exe 6000.6.8f1' }
if (Test-Path -LiteralPath "$root/Temp/UnityLockfile") { throw 'Close this Unity project before a batch build.' }
if ($root -match '[^\x00-\x7f]') { throw 'Use an ASCII path to this project for the Android tools.' }
$target = 'Android'
$method = 'SpaceMissionAndroidBuild.Build'
if (Test-Path -LiteralPath "$homeFolder/Cache/UPM") {
    $env:UPM_CACHE_ROOT = "$homeFolder/Cache/UPM"
    $env:GRADLE_USER_HOME = "$homeFolder/Cache/Gradle"
}
New-Item -ItemType Directory -Force -Path "$root/Logs" | Out-Null
$log = "$root/Logs/FirstCrew-$target.log"
$argsUnity = @('-batchmode','-quit','-projectPath',('"{0}"' -f $root),'-buildTarget',$target,'-executeMethod',$method,'-logFile',('"{0}"' -f $log))
$proc = Start-Process -FilePath $Editor -ArgumentList $argsUnity -WindowStyle Hidden -PassThru
$proc.WaitForExit()
if ($proc.ExitCode -ne 0) { throw "Build failed. See $log" }
$android = Join-Path (Split-Path $Editor) 'Data/PlaybackEngines/AndroidPlayer'
$env:JAVA_HOME = "$android/OpenJDK"
$apk = "$root/Builds/Android/SpaceMission-FirstCrew.apk"
& "$android/SDK/build-tools/36.0.0/apksigner.bat" verify --verbose $apk
if ($LASTEXITCODE) { throw 'APK signature check failed.' }
Get-FileHash -LiteralPath $apk -Algorithm SHA256
