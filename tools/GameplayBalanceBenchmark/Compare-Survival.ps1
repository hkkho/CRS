[CmdletBinding()]
param([string]$Directory = (Join-Path $PSScriptRoot '../../benchmarks'))
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$cases = @{}
$summary = foreach ($name in 'wait','controls','pair','delay1','delay2','budgets') {
    $path = Join-Path $Directory "survival-$name-v1.json"
    $report = Get-Content -Raw -LiteralPath $path | ConvertFrom-Json
    if ($name -eq 'wait') { $reference = $report }
    if ($report.format -ne 'crs-survival-v1' -or $report.pack -ne $reference.pack -or
        $report.scoring -ne $reference.scoring -or $report.days -ne 100 -or
        ($report.seeds -join ',') -ne ((1001..1050) -join ',')) {
        throw "Incompatible survival report $name"
    }
    foreach ($run in $report.runs) {
        $key = "$($run.seed)/$($run.policy)"
        if ($cases.ContainsKey($key)) { throw "Duplicate case $key" }
        $cases[$key] = $run
    }
    & "$PSScriptRoot/Summarize.ps1" -Path $path
}
if ($cases.Count -ne 600) { throw 'Expected 12 policies on each of 50 cores.' }
foreach ($seed in 1001..1050) {
    $wait = $cases["$seed/Wait"]
    foreach ($cap in 288,304,320) {
        $capped = $cases["$seed/Budget$cap"]
        $prefix = @($wait.orders | Select-Object -First ($cap / 8))
        if (($prefix -join ',') -ne ($capped.orders -join ',')) {
            throw "Budget policy diverged before exhausting stock on seed $seed with $cap bundles."
        }
    }
    foreach ($delay in 1,2) {
        $tick, $channel = $wait.orders[0].Split(':')
        if ($cases["$seed/Delay$delay"].orders[0] -ne "$([int]$tick + $delay):$channel") {
            throw "Unexpected first delayed decision on seed $seed"
        }
    }
}
$original = Get-Content -Raw -LiteralPath (Join-Path $Directory 'gameplay-three-v4.json') | ConvertFrom-Json
foreach ($old in $original.runs) {
    $run = $cases["$($old.seed)/$($old.policy)"]
    $orders = @($run.orders | Where-Object { [int]$_.Split(':')[0] -lt 160 })
    $endpoint = if ($old.end -eq 'horizon') {
        $run.milestones | Where-Object day -eq 20
    } else {
        if ($run.days -ne $old.days -or $run.end -ne $old.end) {
            throw "Prior loss changed on seed $($old.seed) for $($old.policy)"
        }
        $run
    }
    if (($orders -join ',') -ne ($old.orders -join ',') -or $endpoint.bundles -ne $old.bundles -or
        $endpoint.score -ne $old.score -or $endpoint.operating -ne $old.operating -or
        $endpoint.burnup -ne $old.burnup -or $endpoint.zones -ne $old.zones) {
        throw "Prior history changed on seed $($old.seed) for $($old.policy)"
    }
}
$summary
