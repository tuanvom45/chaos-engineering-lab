<#
.SYNOPSIS
Runs one experiment in its own console window and records that window as results/<run>/recording.mp4.

.DESCRIPTION
The console window opens on screen; other windows may cover it, but do not minimise it while it runs.
Needs ffmpeg with libx264 (for example "winget install Gyan.FFmpeg", or pass the path with -Ffmpeg).

.EXAMPLE
./tools/record-experiment.ps1 -Experiment E2 -Resilience on -Ffmpeg C:\tools\ffmpeg.exe
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [ValidateSet('E1', 'E2', 'E3', 'E4', 'E5')] [string] $Experiment,
    [ValidateSet('off', 'on', 'tuned')] [string] $Resilience = 'on',
    [string] $Ffmpeg = 'ffmpeg',
    [int] $IntervalMilliseconds = 500,
    [switch] $NoBuild
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$ffmpegPath = (Get-Command $Ffmpeg).Source
$definition = Get-ChildItem (Join-Path $root 'experiments') -Filter "$Experiment-*.json" |
    Select-Object -First 1 | Get-Content -Raw | ConvertFrom-Json
$out = Join-Path $root "results/$($definition.slug)-resilience-$Resilience"
$title = "Chaos Lab - $Experiment $($definition.title) - resilience $Resilience"
$frames = Join-Path ([IO.Path]::GetTempPath()) ('chaoslab-frames-' + [guid]::NewGuid().ToString('N'))

$capture = Start-Process powershell.exe -WindowStyle Hidden -PassThru -ArgumentList @(
    '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$root\tools\capture-window.ps1`"",
    '-Title', "`"$title`"", '-OutDir', "`"$frames`"", '-IntervalMilliseconds', $IntervalMilliseconds)

$runArguments = "`"$((Get-Command pwsh).Source)`" -NoProfile -ExecutionPolicy Bypass -File `"$root\run-experiment.ps1`" " +
    "-Experiment $Experiment -Resilience $Resilience -WindowTitle `"$title`" -HoldSeconds 6"
if ($NoBuild) { $runArguments += ' -NoBuild' }
$run = Start-Process conhost.exe -ArgumentList $runArguments -PassThru
$run.WaitForExit()
$capture.WaitForExit()

$frameFiles = @(Get-ChildItem $frames -Filter 'frame_*.png' -ErrorAction SilentlyContinue | Sort-Object Name)
if ($frameFiles.Count -eq 0) { throw "No frames were captured; see $out for the run itself." }
if (-not (Test-Path $out)) { New-Item -ItemType Directory $out | Out-Null }

$framesPerSecond = 1000 / $IntervalMilliseconds
& $ffmpegPath -y -loglevel error -framerate $framesPerSecond -i (Join-Path $frames 'frame_%05d.png') `
    -c:v libx264 -preset veryfast -tune stillimage -crf 26 -pix_fmt yuv420p -vf 'pad=ceil(iw/2)*2:ceil(ih/2)*2' `
    (Join-Path $out 'recording.mp4')
if ($LASTEXITCODE -ne 0) { throw 'ffmpeg failed to encode the recording.' }
Copy-Item $frameFiles[-1].FullName (Join-Path $out 'console.png')
Remove-Item $frames -Recurse -Force
Write-Host "Recording: $out\recording.mp4 ($($frameFiles.Count) frames, $([Math]::Round($frameFiles.Count / $framesPerSecond)) s)"
