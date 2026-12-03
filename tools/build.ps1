param(
    [Parameter(Mandatory = $true)]
    [string]$GameDir,
    [ValidateSet("All", "V1", "V2", "V3", "V4")]
    [string]$Stage = "All",
    [string]$WorkDir = (Join-Path $PSScriptRoot "..\build")
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$mgd = Join-Path $GameDir "睦头大冒险_Data\Managed"
$backup = Join-Path $WorkDir "backup"
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'

if (-not (Test-Path $csc)) {
    throw "Cannot find .NET 4.0 csc.exe at $csc"
}
if (-not (Test-Path $mgd)) {
    throw "Cannot find Managed directory at $mgd"
}

New-Item -ItemType Directory -Path $WorkDir -Force | Out-Null
New-Item -ItemType Directory -Path $backup -Force | Out-Null

# Backup clean Assembly-CSharp.dll on first run
$origAsm = Join-Path $backup "Assembly-CSharp.dll"
if (-not (Test-Path $origAsm)) {
    Copy-Item (Join-Path $mgd "Assembly-CSharp.dll") $origAsm
    Write-Host "Backed up original Assembly-CSharp.dll -> $origAsm"
}

# 1. Fetch Mono.Cecil 0.11.5
$cecilOut = Join-Path $WorkDir "cecil"
python -u (Join-Path $repoRoot "tools\fetch_cecil.py") --out-dir $cecilOut
if ($LASTEXITCODE -ne 0) { throw "fetch_cecil.py failed!" }

$cecilDll = Get-ChildItem $cecilOut -Recurse -Filter "Mono.Cecil.dll" |
    Where-Object { $_.FullName -match 'net40|netstandard' } |
    Select-Object -First 1 -ExpandProperty FullName
$localCecil = Join-Path $WorkDir "Mono.Cecil.dll"
Copy-Item $cecilDll $localCecil -Force

# 2. Compile MutouPCPort.dll
$mscorlib = Join-Path $GameDir "睦头大冒险_Data\MonoBleedingEdge\lib\mono\4.5\mscorlib.dll"
if (-not (Test-Path $mscorlib)) { $mscorlib = Join-Path $mgd "mscorlib.dll" }

$refs = @(
    "/r:$mscorlib",
    "/r:$(Join-Path $mgd 'System.dll')",
    "/r:$(Join-Path $mgd 'System.Core.dll')",
    "/r:$(Join-Path $mgd 'UnityEngine.CoreModule.dll')",
    "/r:$(Join-Path $mgd 'UnityEngine.AudioModule.dll')",
    "/r:$(Join-Path $mgd 'UnityEngine.ScreenCaptureModule.dll')",
    "/r:$origAsm"
)
$inputMod = Join-Path $mgd "UnityEngine.InputModule.dll"
if (Test-Path $inputMod) { $refs += "/r:$inputMod" }

$portDll = Join-Path $mgd "MutouPCPort.dll"
& $csc /nologo /target:library /nostdlib /noconfig /optimize+ "/out:$portDll" @refs (Join-Path $repoRoot "src\MutouPCPort.cs")
if ($LASTEXITCODE -ne 0) { throw "MutouPCPort.cs compile failed!" }
Write-Host "Compiled MutouPCPort.dll OK"

# 3. Compile & run selected Mono.Cecil patcher stages
$stageMap = @{
    "V1" = "PatchAssembly.cs"
    "V2" = "PatchAssemblyV2.cs"
    "V3" = "PatchAssemblyV3.cs"
    "V4" = "PatchAssemblyV4.cs"
}
$stagesToRun = if ($Stage -eq "All") { @("V1", "V2", "V3", "V4") } else { @($Stage) }

$currentAsm = if ($Stage -eq "All") { $origAsm } else { Join-Path $mgd "Assembly-CSharp.dll" }
foreach ($st in $stagesToRun) {
    $srcCs = Join-Path $repoRoot ("patcher\" + $stageMap[$st])
    $exeOut = Join-Path $WorkDir ("Patch" + $st + ".exe")
    $dllOut = Join-Path $WorkDir ("Assembly-CSharp." + $st + ".dll")

    & $csc /nologo /target:exe /optimize+ "/out:$exeOut" "/r:$localCecil" $srcCs
    if ($LASTEXITCODE -ne 0) { throw "$($stageMap[$st]) compile failed!" }

    & $exeOut $currentAsm $portDll $dllOut
    if ($LASTEXITCODE -ne 0) { throw "$st patcher execution failed!" }

    $currentAsm = $dllOut
    Write-Host "Applied stage $st OK"
}

Copy-Item $currentAsm (Join-Path $mgd "Assembly-CSharp.dll") -Force
Write-Host "Deployed patched Assembly-CSharp.dll to $mgd OK"
