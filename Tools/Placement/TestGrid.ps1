param([string]$Data = "C:/Program Files/Unity/Hub/Editor/6000.6.8f1/Editor/Data")
$ErrorActionPreference = 'Stop'
$root = Resolve-Path "$PSScriptRoot/../.."
$temp = Join-Path $env:TEMP ("MissionGrid-" + [guid]::NewGuid())
New-Item -ItemType Directory -Path $temp | Out-Null
$mono = "$Data/MonoBleedingEdge"
$csc = (Get-ChildItem "$Data/DotNetSdk/sdk/*/Roslyn/bincore/csc.dll" | Select-Object -First 1).FullName
Copy-Item "$Data/Managed/UnityEngine/UnityEngine.CoreModule.dll","$Data/Managed/UnityEngine/UnityEngine.ScriptingModule.dll" $temp
& "$Data/DotNetSdk/dotnet.exe" $csc /nologo /nostdlib "/r:$mono/lib/mono/4.5/System.Core.dll" "/r:$mono/lib/mono/4.5/mscorlib.dll" "/r:$mono/lib/mono/4.5/Facades/netstandard.dll" "/r:$temp/UnityEngine.CoreModule.dll" "/out:$temp/GridChecks.exe" "$root/Assets/_SpaceMission/Scripts/MissionGridData.cs" "$root/Assets/_SpaceMission/Scripts/SurfaceFootprint.cs" "$root/Assets/_SpaceMission/Scripts/PaperCalibration.cs" "$root/Assets/_SpaceMission/Scripts/StationField.cs" "$PSScriptRoot/GridChecks.cs"
if ($LASTEXITCODE) { throw 'Compilation failed' }
& "$mono/bin/mono.exe" "$temp/GridChecks.exe"
if ($LASTEXITCODE) { throw 'Grid checks failed' }
Remove-Item -LiteralPath "$temp/GridChecks.exe","$temp/UnityEngine.CoreModule.dll","$temp/UnityEngine.ScriptingModule.dll"
Remove-Item -LiteralPath $temp

