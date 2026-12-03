# Outpost Roster build script (PowerShell 5 compatible, ASCII only)
# Supports RimWorld 1.7 layout (Waylith engine: assemblies in game root,
# UnityStubs.dll + Waylith.UnityCompat.dll) and legacy 1.6 layout
# (RimWorldWin64_Data\Managed).
#
# Usage:
#   .\build.ps1
#   .\build.ps1 -GameDir "E:\steam\steamapps\common\RimWorld" -DeployTo "E:\steam\steamapps\common\RimWorld\Mods\OutpostRoster"
#
# No installation needed: uses the portable SDK under %TEMP%\dotnet-sdk.
param(
    [string]$GameDir = "E:\steam\steamapps\common\RimWorld",
    [string]$Dotnet = "",
    [string]$Csc = "",
    [string]$DeployTo = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$modRoot = Split-Path -Parent $root
$outDir = Join-Path $modRoot "Assemblies"
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
$outDll = Join-Path $outDir "OutpostRoster.dll"

if ([string]::IsNullOrEmpty($Dotnet)) {
    $Dotnet = Join-Path $env:TEMP "dotnet-sdk\dotnet.exe"
}

# ---------- managed assembly folder ----------
$managed = $GameDir
$legacy = Join-Path $GameDir "RimWorldWin64_Data\Managed"
if (Test-Path (Join-Path $legacy "Assembly-CSharp.dll")) { $managed = $legacy }
if (-not (Test-Path (Join-Path $managed "Assembly-CSharp.dll"))) {
    throw "Assembly-CSharp.dll not found in $managed. Pass -GameDir with your RimWorld install path."
}

# ---------- locate compiler ----------
if ([string]::IsNullOrEmpty($Csc)) {
    if (Test-Path $Dotnet) {
        $sdkParent = Join-Path (Split-Path -Parent $Dotnet) "sdk"
        if (Test-Path $sdkParent) {
            $sdkDir = Get-ChildItem $sdkParent -Directory | Sort-Object Name -Descending | Select-Object -First 1
            if ($sdkDir) {
                $candidate = Join-Path $sdkDir.FullName "Roslyn\bincore\csc.dll"
                if (Test-Path $candidate) { $Csc = $candidate }
            }
        }
    }
}
if ([string]::IsNullOrEmpty($Csc)) {
    $candidate = Join-Path $env:TEMP "roslyn\tools\csc.exe"
    if (Test-Path $candidate) { $Csc = $candidate }
}
if ([string]::IsNullOrEmpty($Csc) -or -not (Test-Path $Csc)) {
    throw "No Roslyn compiler found. Expected %TEMP%\dotnet-sdk\sdk\*\Roslyn\bincore\csc.dll or %TEMP%\roslyn\tools\csc.exe. Pass -Csc explicitly."
}

# ---------- references ----------
$references = New-Object System.Collections.Generic.List[string]

$explicit = @(
    "System.Private.CoreLib.dll",
    "Assembly-CSharp.dll",
    "RimWorld.dll",
    "UnityStubs.dll",
    "Waylith.UnityCompat.dll",
    "netstandard.dll",
    "mscorlib.dll"
)
foreach ($name in $explicit) {
    $path = Join-Path $managed $name
    if (Test-Path $path) { $references.Add($path) }
}

# 1.6 layout: UnityEngine modules
Get-ChildItem $managed -Filter "UnityEngine*.dll" -ErrorAction SilentlyContinue |
    ForEach-Object { $references.Add($_.FullName) }

# runtime assemblies (skip native libs)
Get-ChildItem $managed -Filter "System*.dll" -ErrorAction SilentlyContinue |
    Where-Object { $_.Name -notmatch "Native" } |
    ForEach-Object { $references.Add($_.FullName) }

if ($references.Count -le 2) { throw "Reference set looks wrong; check $managed" }

# ---------- sources ----------
$sources = Get-ChildItem -Path $root -Recurse -Filter *.cs | ForEach-Object { $_.FullName }
if ($sources.Count -eq 0) { throw "No .cs files found under Source." }

# ---------- response file ----------
$rsp = Join-Path $env:TEMP "opr_build.rsp"
$lines = @("/nologo", "/target:library", "/langversion:9.0", "/nostdlib+", "/optimize+", "/out:`"$outDll`"")
$lines += $references | ForEach-Object { "/reference:`"$_`"" }
$lines += $sources | ForEach-Object { "`"$_`"" }
$lines | Set-Content -Path $rsp -Encoding UTF8

Write-Host "Compiler : $Csc" -ForegroundColor DarkGray
Write-Host "Managed  : $managed ($($references.Count) refs)" -ForegroundColor DarkGray
Write-Host "Compiling $($sources.Count) source file(s)..." -ForegroundColor Cyan

if ($Csc -like "*.dll") {
    & $Dotnet $Csc "@$rsp"
} else {
    & $Csc "@$rsp"
}
if ($LASTEXITCODE -ne 0) { throw "Build failed (exit=$LASTEXITCODE)" }

$sizeKb = [Math]::Round((Get-Item $outDll).Length / 1KB, 1)
Write-Host "Build OK: $outDll ($sizeKb KB)" -ForegroundColor Green

# ---------- deploy ----------
if (-not [string]::IsNullOrEmpty($DeployTo)) {
    $deployDir = Join-Path $DeployTo "Assemblies"
    New-Item -ItemType Directory -Force -Path $deployDir | Out-Null
    Copy-Item $outDll (Join-Path $deployDir "OutpostRoster.dll") -Force
    Write-Host "Deployed to: $deployDir" -ForegroundColor Green
}
