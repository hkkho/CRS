# One simulated day exercises selection, waiting, scoring, and parallel reproducibility.
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$temp = [IO.Path]::GetTempPath()
$serial = Join-Path $temp ([IO.Path]::GetRandomFileName())
$parallel = Join-Path $temp ([IO.Path]::GetRandomFileName())
try {
    dotnet run --project $PSScriptRoot -c Release -- $serial 1 1001 1
    if ($LASTEXITCODE) { throw 'Serial benchmark failed' }
    dotnet run --project $PSScriptRoot -c Release --no-build -- $parallel 1 1001 3
    if ($LASTEXITCODE) { throw 'Parallel benchmark failed' }
    if ((Get-FileHash $serial).Hash -ne (Get-FileHash $parallel).Hash) {
        throw 'Results changed with worker count'
    }
    $summary = & "$PSScriptRoot/Summarize.ps1" -Path $serial
    $runs = (Get-Content -Raw $serial | ConvertFrom-Json).runs
    $idle = $runs | Where-Object policy -eq Idle
    foreach ($run in $runs) {
        if ($run.policy -in 'Random', 'Burnup', 'Mixed') {
            if ($run.firstOrderDay -ne 0 -or $run.bundles -ne 16) { throw "Expected two orders for $($run.policy)" }
        } elseif ($run.bundles -ne 0 -or $run.score -ne $idle.score) {
            throw "Unexpected early intervention for $($run.policy)"
        }
    }
    $summary | Format-Table
    # Survival samples are captured on accepted endpoints. Each queued decision waits
    # for its configured number of empty steps, without issuing duplicate orders.
    $policies = 'Wait,Delay1,Delay2,Pair,Budget288,Idle'
    dotnet run --project $PSScriptRoot -c Release --no-build -- $serial 4 1001 4 survival $policies
    if ($LASTEXITCODE) { throw 'Survival benchmark failed' }
    $milestones = @(& "$PSScriptRoot/Summarize.ps1" -Path $serial)
    $runs = (Get-Content -LiteralPath $serial -Raw | ConvertFrom-Json).runs
    if ($milestones.Count -ne 6 -or @($milestones | Where-Object Alive -ne 1).Count) {
        throw 'Expected a day-four checkpoint for each policy'
    }
    $byPolicy = @{}
    foreach ($run in $runs) { $byPolicy[$run.policy] = $run }
    $step, $channel = $byPolicy.Wait.orders[0].Split(':')
    foreach ($delay in 1, 2) {
        if ($byPolicy["Delay$delay"].orders[0] -ne "$([int]$step + $delay):$channel") {
            throw "Delayed decision differs for Delay$delay"
        }
    }
    if ($byPolicy.Budget288.score -ne $byPolicy.Wait.score -or $byPolicy.Idle.bundles -ne 0 -or
        $byPolicy.Pair.orders[0] -ne $byPolicy.Wait.orders[0]) {
        throw 'Unexpected early policy divergence'
    }
} finally {
    Remove-Item -LiteralPath $serial, $parallel -ErrorAction SilentlyContinue
}
