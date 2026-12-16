<#
.SYNOPSIS
Runs every experiment in every planned gateway mode, one after the other (about 30 minutes).

.EXAMPLE
./run-all.ps1
#>
[CmdletBinding()]
param()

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
    & (Join-Path $root 'run-experiment.ps1') -Experiment $experiment -Resilience $mode -NoBuild
    Start-Sleep -Seconds 3
}
