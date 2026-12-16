# Builds results/SUMMARY.md from the result.json file of every run under results/.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$order = @{ off = 0; on = 1; tuned = 2 }

function Format-Rate($value) { if ($null -eq $value) { '-' } else { '{0:0.00}%' -f ($value * 100) } }
function Format-Ms($value) { if ($null -eq $value) { '-' } else { '{0:N0}' -f $value } }

$runs = Get-ChildItem (Join-Path $root 'results') -Directory | ForEach-Object {
    $file = Join-Path $_.FullName 'result.json'
    if (Test-Path $file) {
        $result = Get-Content $file -Raw | ConvertFrom-Json
        $result | Add-Member -NotePropertyName Folder -NotePropertyValue $_.Name -PassThru
    }
} | Sort-Object experiment, { $order[$_.resilience] }

$rows = foreach ($run in $runs) {
    $fault = $run.phases | Where-Object phase -eq 'fault'
    $recovery = $run.phases | Where-Object phase -eq 'recovery'
    $links = "[report]($($run.Folder)/report.md)"
    if (Test-Path (Join-Path $root "results/$($run.Folder)/recording.mp4")) { $links += " · [video]($($run.Folder)/recording.mp4)" }
    if (Test-Path (Join-Path $root "results/$($run.Folder)/dashboard.png")) { $links += " · [dashboard]($($run.Folder)/dashboard.png)" }
    '| {0} {1} | {2} | {3} | {4} | {5} | {6} | {7} | {8} | **{9}** | {10} |' -f $run.experiment, $run.title, $run.resilience,
        (Format-Rate $fault.failedRate), (Format-Ms $fault.p95), (Format-Rate $fault.cacheRate),
        (Format-Rate $recovery.failedRate), (Format-Ms $recovery.p95), $run.tenantIsolationViolations, $run.verdict, $links
}

$content = @(
    '# Results summary',
    '',
    "Generated $(Get-Date -Format 'yyyy-MM-dd HH:mm') from results/*/result.json.",
    '',
    '| Experiment | Resilience | Fault: failed reads | Fault: p(95) ms | Fault: from cache | Recovery: failed reads | Recovery: p(95) ms | Isolation violations | Verdict | Evidence |',
    '|---|---|---|---|---|---|---|---|---|---|'
) + $rows
Set-Content -Path (Join-Path $root 'results/SUMMARY.md') -Value $content -Encoding utf8
Write-Host "Wrote results/SUMMARY.md ($(@($runs).Count) runs)"
