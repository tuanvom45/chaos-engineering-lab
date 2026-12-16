<#
.SYNOPSIS
Runs every experiment in every planned gateway mode (about 30 minutes), then writes results/SUMMARY.md.

.EXAMPLE
./run-all.ps1
./run-all.ps1 -Record -Ffmpeg C:\tools\ffmpeg.exe
#>
[CmdletBinding()]
param(
    [switch] $Record,
    [string] $Ffmpeg = 'ffmpeg'
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$plan = @(
    @('E1', 'off'), @('E1', 'on'), @('E1', 'tuned'),
    @('E2', 'off'), @('E2', 'on'), @('E2', 'tuned'),
    @('E3', 'off'), @('E3', 'on'),
    @('E4', 'on'),
    @('E5', 'off'), @('E5', 'on'), @('E5', 'tuned')
)

dotnet build (Join-Path $root 'ChaosLab.sln') -c Release --nologo -v q | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }

foreach ($step in $plan) {
    $experiment, $mode = $step
    Write-Host "`n>>> $experiment, resilience $mode" -ForegroundColor White
    if ($Record) {
        & (Join-Path $root 'tools/record-experiment.ps1') -Experiment $experiment -Resilience $mode -Ffmpeg $Ffmpeg -NoBuild
    }
    else {
        & (Join-Path $root 'run-experiment.ps1') -Experiment $experiment -Resilience $mode -NoBuild
    }

    $definition = Get-ChildItem (Join-Path $root 'experiments') -Filter "$experiment-*.json" |
        Select-Object -First 1 | Get-Content -Raw | ConvertFrom-Json
    $dashboard = Join-Path $root "results/$($definition.slug)-resilience-$mode/dashboard.html"
    if (Test-Path $dashboard) { & (Join-Path $root 'tools/screenshot-dashboard.ps1') -Html $dashboard }
    Start-Sleep -Seconds 3
}

& (Join-Path $root 'tools/summarize.ps1')
