<#
.SYNOPSIS
Runs one chaos experiment against the local lab and saves the evidence under results/.

.DESCRIPTION
1. Starts the chaos agent (which starts the stops API behind its proxy) and the gateway.
2. Runs the k6 steady load: baseline, fault, recovery. k6 injects the fault at the start of the fault phase and
   removes it at its end, through the control API of the agent or the gateway.
3. Shows a live view every second: active fault, a probe read, circuit breaker state, stops API reachability.
4. Stops only the processes it started and prints the verdict.

.EXAMPLE
./run-experiment.ps1 -Experiment E2 -Resilience off
./run-experiment.ps1 -Experiment E2 -Resilience on
./run-experiment.ps1 -Experiment E2 -Resilience tuned

.PARAMETER Resilience
off   : plain HTTP client, 10 s timeout, no fallback.
on    : first design - 500 ms attempt timeout, 2 retries, circuit breaker, 2 s total timeout, fallback cache.
tuned : after learning from E2 - 300 ms attempt timeout, 1 retry, circuit breaker, 1 s total timeout, fallback cache.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [ValidateSet('E1', 'E2', 'E3', 'E4', 'E5')] [string] $Experiment,
    [ValidateSet('off', 'on', 'tuned')] [string] $Resilience = 'on',
    [ValidateRange(1, 200)] [int] $Rate = 20,
    [ValidateRange(10, 600)] [int] $BaselineSeconds = 30,
    [ValidateRange(10, 600)] [int] $FaultSeconds = 45,
    [ValidateRange(10, 600)] [int] $RecoverySeconds = 45,
    [switch] $NoBuild,
    [string] $WindowTitle,
    [int] $HoldSeconds = 0
)

Set-StrictMode -Version 1.0
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$root = $PSScriptRoot
$agentUrl = 'http://127.0.0.1:5199'
$gatewayUrl = 'http://127.0.0.1:5200'

if ($WindowTitle) {
    . (Join-Path $root 'tools/console-window.ps1')
    Set-ConsoleWindow -Title $WindowTitle
}

function Write-Line {
    param([string] $Text, [string] $Color = 'Gray')
    Write-Host $Text -ForegroundColor $Color
    if ($script:liveLog) { Add-Content -Path $script:liveLog -Value $Text }
}

function Get-JsonOrNull {
    param([string] $Uri, [int] $TimeoutSeconds = 2)
    try { Invoke-RestMethod -Uri $Uri -TimeoutSec $TimeoutSeconds } catch { $null }
}

function Invoke-Probe {
    param([int] $StopId)
    $watch = [Diagnostics.Stopwatch]::StartNew()
    try {
        $response = Invoke-WebRequest "$gatewayUrl/api/stops/$StopId" -Headers @{ 'X-Tenant-Id' = 'tenant-a' } -SkipHttpErrorCheck -TimeoutSec 3
        [pscustomobject]@{ Status = "$($response.StatusCode)"; Source = "$($response.Headers['X-Data-Source'])"; Milliseconds = $watch.ElapsedMilliseconds }
    }
    catch {
        [pscustomobject]@{ Status = 'no answer'; Source = '-'; Milliseconds = $watch.ElapsedMilliseconds }
    }
}

function Start-LabProcess {
    param([string] $Name, [string] $Arguments, [hashtable] $Environment)
    foreach ($key in $Environment.Keys) { Set-Item "env:$key" $Environment[$key] }
    try {
        $process = Start-Process (Get-Command dotnet).Source -ArgumentList $Arguments -WorkingDirectory $root -NoNewWindow -PassThru `
            -RedirectStandardOutput (Join-Path $out "$Name.log") -RedirectStandardError (Join-Path $out "$Name.err.log")
    }
    finally {
        foreach ($key in $Environment.Keys) { Remove-Item "env:$key" -ErrorAction SilentlyContinue }
    }
    $script:started += $process
    $process
}

# ---------------------------------------------------------------- setup
$definitionFile = Get-ChildItem (Join-Path $root 'experiments') -Filter "$Experiment-*.json" | Select-Object -First 1
$definition = Get-Content $definitionFile.FullName -Raw | ConvertFrom-Json
$runName = "$($definition.slug)-resilience-$Resilience"
$outRelative = "results/$runName"
$out = Join-Path $root $outRelative
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory $out | Out-Null
$script:liveLog = Join-Path $out 'live.log'
$script:started = @()

$busy = 5100, 5101, 5199, 5200, 5665 | Where-Object { Get-NetTCPConnection -LocalPort $_ -State Listen -ErrorAction SilentlyContinue }
if ($busy) { throw "Port(s) $($busy -join ', ') already in use. Stop the program that holds them and run again." }

if (-not $NoBuild) {
    Write-Host 'Building the lab...' -ForegroundColor DarkGray
    dotnet build (Join-Path $root 'ChaosLab.sln') -c Release --nologo -v q | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Build failed: run "dotnet build ChaosLab.sln -c Release" to see the errors.' }
}

$bin = Join-Path $root 'src/{0}/bin/Release/net9.0/{0}.dll'
$dotnet = (Get-Command dotnet).Source
$gatewaySettings = @{
    off   = @{ Gateway__Resilience = 'off' }
    on    = @{ Gateway__Resilience = 'on' }
    tuned = @{
        Gateway__Resilience                = 'on'
        Gateway__AttemptTimeoutMilliseconds = '300'
        Gateway__MaxRetryAttempts          = '1'
        Gateway__TotalTimeoutMilliseconds  = '1000'
    }
}[$Resilience]
$resilienceDescription = @{
    off   = 'off: plain HTTP client, 10 s timeout, no fallback'
    on    = 'on (first design): 500 ms attempt timeout, 2 retries with backoff, circuit breaker, 2 s total timeout, fallback to the last good answer of the same tenant'
    tuned = 'tuned (after E2): 300 ms attempt timeout, 1 retry with backoff, circuit breaker, 1 s total timeout, fallback to the last good answer of the same tenant'
}[$Resilience]
$serviceProcessId = $null
$k6ExitCode = $null

try {
    $null = Start-LabProcess -Name 'agent' -Arguments "`"$($bin -f 'ChaosAgent')`"" -Environment @{
        Agent__ServiceFileName  = $dotnet
        Agent__ServiceArguments = "`"$($bin -f 'StopsApi')`" --urls http://127.0.0.1:5100"
    }
    $null = Start-LabProcess -Name 'gateway' -Arguments "`"$($bin -f 'StopsGateway')`" --urls $gatewayUrl" -Environment $gatewaySettings

    $deadline = (Get-Date).AddSeconds(30)
    do {
        Start-Sleep -Milliseconds 500
        $ready = Get-JsonOrNull "$gatewayUrl/health/ready"
    } until (($ready -and $ready.upstream -eq 'up') -or (Get-Date) -gt $deadline)
    if (-not $ready -or $ready.upstream -ne 'up') { throw "The lab did not become ready in 30 s. See $outRelative/*.log" }

    $runConfig = [ordered]@{
        experiment = $definition
        resilience = $Resilience
        resilienceDescription = $resilienceDescription
        gateway    = $gatewayUrl
        rate       = $Rate
        phases     = [ordered]@{ baseline = $BaselineSeconds; fault = $FaultSeconds; recovery = $RecoverySeconds }
        outDir     = $outRelative
    }
    $runConfigFile = Join-Path $out 'run-config.json'
    $runConfig | ConvertTo-Json -Depth 10 | Set-Content $runConfigFile -Encoding utf8

    Write-Line ('=' * 120) 'DarkGray'
    Write-Line "CHAOS EXPERIMENT $($definition.id) - $($definition.title)   [gateway resilience: $Resilience]" 'White'
    Write-Line "Gateway    : resilience $resilienceDescription" 'Gray'
    Write-Line "Fault      : $($definition.fault.description)" 'Gray'
    Write-Line "Hypothesis : $($definition.hypothesis)" 'Gray'
    Write-Line "Load       : k6, $Rate requests/s. Baseline $BaselineSeconds s, fault $FaultSeconds s, recovery $RecoverySeconds s." 'Gray'
    Write-Line ('=' * 120) 'DarkGray'
    Write-Line 'time      elapsed phase     fault                          probe (tenant-a)        circuit   stops API' 'DarkGray'

    $env:K6_WEB_DASHBOARD = 'true'
    $env:K6_WEB_DASHBOARD_PORT = '5665'
    $env:K6_WEB_DASHBOARD_PERIOD = '2s'
    $env:K6_WEB_DASHBOARD_EXPORT = "$outRelative/dashboard.html"
    try {
        $k6 = Start-Process (Get-Command k6).Source -WorkingDirectory $root -NoNewWindow -PassThru `
            -ArgumentList @('run', '--quiet', '-e', "RUN_CONFIG=../$outRelative/run-config.json", 'k6/chaos-experiment.js') `
            -RedirectStandardOutput (Join-Path $out 'k6.log') -RedirectStandardError (Join-Path $out 'k6.err.log')
        $null = $k6.Handle
    }
    finally {
        Remove-Item env:K6_WEB_DASHBOARD, env:K6_WEB_DASHBOARD_PORT, env:K6_WEB_DASHBOARD_PERIOD, env:K6_WEB_DASHBOARD_EXPORT -ErrorAction SilentlyContinue
    }

    $start = Get-Date
    $faultSeen = $false
    $tick = 0
    while (-not $k6.HasExited) {
        $agent = Get-JsonOrNull "$agentUrl/faults"
        $ready = Get-JsonOrNull "$gatewayUrl/health/ready"
        if ($agent -and $agent.serviceProcessId) { $serviceProcessId = $agent.serviceProcessId }
        $fault = 'none'
        if ($agent -and $agent.fault -ne 'none') { $fault = $agent.fault }
        elseif ($ready -and $ready.chaos.fault -ne 'none') { $fault = $ready.chaos.fault }

        $phase = if ($fault -ne 'none') { 'FAULT' } elseif ($faultSeen) { 'recovery' } else { 'baseline' }
        if ($fault -ne 'none') { $faultSeen = $true }
        $color = @{ baseline = 'Green'; FAULT = 'Red'; recovery = 'Cyan' }[$phase]

        $probe = Invoke-Probe -StopId (($tick % 20) + 1)
        $elapsed = [int]((Get-Date) - $start).TotalSeconds
        $circuit = if ($ready) { $ready.circuit } else { '?' }
        $upstream = if ($ready) { $ready.upstream } else { '?' }
        $line = '{0:HH:mm:ss}  t+{1,4}s  {2,-8}  {3,-30} {4,-9} {5,-6} {6,5} ms   {7,-8}  {8}' -f `
            (Get-Date), $elapsed, $phase, $fault, $probe.Status, $probe.Source, $probe.Milliseconds, $circuit, $upstream
        Write-Line $line $color

        $tick++
        $sleep = 1000 - (((Get-Date) - $start).TotalMilliseconds % 1000)
        Start-Sleep -Milliseconds ([int]$sleep)
    }
    $k6.WaitForExit()
    $k6ExitCode = $k6.ExitCode
    $lastAgent = Get-JsonOrNull "$agentUrl/faults"
    if ($lastAgent -and $lastAgent.serviceProcessId) { $serviceProcessId = $lastAgent.serviceProcessId }
}
finally {
    foreach ($process in $script:started) {
        if (-not $process.HasExited) { Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue }
        $null = $process.WaitForExit(5000)
    }
    if ($serviceProcessId) {
        Stop-Process -Id $serviceProcessId -Force -ErrorAction SilentlyContinue
        Wait-Process -Id $serviceProcessId -Timeout 5 -ErrorAction SilentlyContinue
    }
}

# ---------------------------------------------------------------- result
Start-Sleep -Milliseconds 500
Get-ChildItem $out -Filter '*.err.log' | Where-Object Length -eq 0 | Remove-Item -ErrorAction SilentlyContinue
$resultFile = Join-Path $out 'result.json'
if (-not (Test-Path $resultFile)) {
    Write-Line "k6 ended with exit code $k6ExitCode and wrote no result. See $outRelative/k6.log and k6.err.log." 'Yellow'
    exit 1
}

$result = Get-Content $resultFile -Raw | ConvertFrom-Json
Write-Line ('=' * 120) 'DarkGray'
Write-Line ('{0,-10} {1,8} {2,8} {3,9} {4,9} {5,11}' -f 'Phase', 'Reads', 'Failed', 'p(50) ms', 'p(95) ms', 'From cache') 'White'
foreach ($phase in $result.phases) {
    $failed = if ($null -ne $phase.failedRate) { '{0:P2}' -f $phase.failedRate } else { '-' }
    $cache = if ($null -ne $phase.cacheRate) { '{0:P1}' -f $phase.cacheRate } else { '-' }
    $p50 = if ($null -ne $phase.p50) { '{0:N0}' -f $phase.p50 } else { '-' }
    $p95 = if ($null -ne $phase.p95) { '{0:N0}' -f $phase.p95 } else { '-' }
    Write-Line ('{0,-10} {1,8} {2,8} {3,9} {4,9} {5,11}' -f $phase.phase, $phase.reads, $failed, $p50, $p95, $cache) 'Gray'
}
Write-Line '' 'Gray'
foreach ($check in $result.hypothesis) {
    $state = if ($check.ok) { 'PASS' } else { 'FAIL' }
    Write-Line ("Hypothesis   {0,-36} {1,-12} actual {2,-10} {3}" -f $check.name, $check.condition, $check.actual, $state) ($(if ($check.ok) { 'Green' } else { 'Red' }))
}
Write-Line ("Tenant isolation violations: {0}" -f $result.tenantIsolationViolations) ($(if ($result.tenantIsolationViolations -eq 0) { 'Green' } else { 'Red' }))
$verdictColor = if ($result.verdict -eq 'HYPOTHESIS HELD') { 'Green' } elseif ($result.verdict -like 'INVALID*') { 'Yellow' } else { 'Red' }
Write-Line '' 'Gray'
Write-Line "VERDICT: $($result.verdict)" $verdictColor
Write-Line "Evidence: $outRelative/ (report.md, dashboard.html, live.log, k6.log, agent.log, gateway.log)" 'DarkGray'

if ($HoldSeconds -gt 0) { Start-Sleep -Seconds $HoldSeconds }
