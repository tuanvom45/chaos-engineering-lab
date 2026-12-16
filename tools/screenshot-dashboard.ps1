<#
.SYNOPSIS
Saves a PNG of an exported k6 web dashboard (dashboard.html) with headless Microsoft Edge.
.EXAMPLE
./tools/screenshot-dashboard.ps1 -Html results/e2-latency-resilience-on/dashboard.html
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Html,
    [string] $Out,
    [int] $Width = 1440,
    [int] $Height = 1400
)

$ErrorActionPreference = 'Stop'
$edge = @(
    "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe",
    "$env:ProgramFiles\Microsoft\Edge\Application\msedge.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $edge) { throw 'Microsoft Edge was not found.' }

$htmlPath = (Resolve-Path $Html).Path
if (-not $Out) { $Out = [IO.Path]::ChangeExtension($htmlPath, '.png') }
$userData = Join-Path ([IO.Path]::GetTempPath()) ('chaoslab-edge-' + [guid]::NewGuid().ToString('N'))
$uri = ([Uri]$htmlPath).AbsoluteUri
$process = Start-Process $edge -PassThru -WindowStyle Hidden -ArgumentList @(
    '--headless=new', '--disable-gpu', '--hide-scrollbars', '--no-first-run',
    "--user-data-dir=`"$userData`"", "--window-size=$Width,$Height", '--virtual-time-budget=15000',
    "--screenshot=`"$Out`"", $uri)
$process.WaitForExit(60000) | Out-Null
Remove-Item $userData -Recurse -Force -ErrorAction SilentlyContinue
if (-not (Test-Path $Out)) { throw "Edge did not write $Out" }
Write-Host "Dashboard screenshot: $Out"
