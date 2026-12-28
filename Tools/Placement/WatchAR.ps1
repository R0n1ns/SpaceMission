param(
    [string]$Adb = "C:/Program Files/Unity/Hub/Editor/6000.6.8f1/Editor/Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb.exe",
    [ValidateRange(10,900)][int]$Seconds = 120
)
$ErrorActionPreference = 'Stop'
$app = 'com.r0n1ns.spacemission'
$gamePid = (& $Adb shell pidof -s $app)
if (!$gamePid -or $LASTEXITCODE) { throw 'Start SpaceMission on one authorized USB device first.' }
$path = Join-Path $env:TEMP ("SpaceMission-" + [guid]::NewGuid() + ".txt")
Write-Output "Local AR diagnostics: $path"
& $Adb shell dumpsys package com.google.ar.core | Select-String 'versionName=' | ForEach-Object { $_.Line.Trim() } | Tee-Object -FilePath $path
$deadline = (Get-Date).AddSeconds($Seconds)
$last = ''
while ((Get-Date) -lt $deadline) {
    $current = (& $Adb shell pidof -s $app)
    if ($gamePid -ne $current) {
        & $Adb shell dumpsys activity exit-info $app | Select-Object -First 9 | Tee-Object -FilePath $path -Append
        break
    }
    # Keep only application diagnostic lines. Logcat timestamps have millisecond resolution.
    $lines = & $Adb logcat -d --pid=$gamePid -v epoch -t 1500 |
        Where-Object { $_ -match '\[SpaceMission\]|VIO frequency low|FEATURE_DSP_CAM_IMU_DESYNC|IMU buffer|InputUpdateType.None|OutOfMemory|FATAL EXCEPTION' }
    $previous = $last
    $fresh = foreach ($line in $lines) {
        $stamp = ($line.Trim() -split '\s+',2)[0]
        if ($stamp -gt $previous) {
            $last = $stamp
            $line
        }
    }
    if ($fresh) {
        $fresh | Add-Content -LiteralPath $path
        $fresh | Where-Object { $_ -match '\[SpaceMission\]' } | Select-Object -Last 2
    }
    Start-Sleep -Seconds 2
}
Get-Content -LiteralPath $path | Select-String 'mode=|anchor cell=|pause rssMB=|VIO frequency low|FEATURE_DSP_CAM_IMU_DESYNC|IMU buffer|InputUpdateType.None' |
    Group-Object { $_.Matches[0].Value } | Select-Object Name,Count
