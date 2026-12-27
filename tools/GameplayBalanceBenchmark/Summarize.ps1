[CmdletBinding()]
param([string]$Path = (Join-Path $PSScriptRoot '../../benchmarks/gameplay-balance-v3.json'))

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$report = Get-Content -Raw -LiteralPath $Path | ConvertFrom-Json
$policies = 'Idle', 'Random', 'Burnup', 'Zones', 'Mixed', 'Wait', 'Pair'
$survival = $report.format -eq 'crs-survival-v1'
if ($survival) {
    $allowed = $policies + @('Delay1', 'Delay2', 'Budget288', 'Budget304', 'Budget320')
    $policies = @($report.policies)
    if ($report.cadence -ne 'practice-demo-single-3h-v1' -or !$policies.Count -or
        @($policies | Where-Object { $_ -notin $allowed }).Count -or
        @($policies | Sort-Object -Unique).Count -ne $policies.Count -or
        @($report.seeds | Sort-Object -Unique).Count -ne $report.seeds.Count) {
        throw 'Invalid survival settings.'
    }
    $days = @(10, 15, 20, 30, 50, 100, $report.days) | Where-Object { $_ -le $report.days } | Sort-Object -Unique
}
$batch = $report.cadence -eq 'practice-demo-batch-refuelling-v1'
$ticksPerDay = switch ($report.cadence) {
    'practice-demo-batch-refuelling-v1' { 2 }
    'practice-demo-single-12h-v1' { 2 }
    'practice-demo-single-3h-v1' { 8 }
    default { throw 'Unknown gameplay cadence.' }
}
$format = if ($survival) { 'crs-survival-v1' } elseif ($batch) { 'crs-gameplay-balance-v3' } else { 'crs-gameplay-balance-v4' }
if ($report.format -ne $format -or !$report.seeds.Count -or
    $report.runs.Count -ne $report.seeds.Count * $policies.Count) {
    throw 'Expected a report with a complete seed and strategy matrix.'
}

$byCase = @{}
foreach ($run in $report.runs) {
    $key = "$($run.seed)/$($run.policy)"
    if ($byCase.ContainsKey($key) -or $run.seed -notin $report.seeds -or $run.policy -notin $policies) {
        throw "Unexpected or duplicate case $key"
    }
    $byCase[$key] = $run
    if ($run.days -lt 0 -or $run.days -gt $report.days -or $run.days * $ticksPerDay % 1 -ne 0 -or
        !$run.end -or ($run.end -eq 'horizon' -and $run.days -ne $report.days)) {
        throw "Invalid endpoint for $key"
    }
    if ([Math]::Abs($run.score - $run.operating - $run.burnup - $run.zones) -gt 1e-7 -or
        $run.operating -gt $run.days * 24 + 1e-7 -or $run.operating -lt -1e-7) {
        throw "Invalid score accounting for $key"
    }
    $previous = -1
    $width = if ($batch -and $run.policy -eq 'Pair') { 2 } else { 1 }
    foreach ($entry in $run.orders) {
        $step, $channels = $entry.Split(':')
        $ids = $channels.Split(',')
        if ([int]$step -le $previous -or [int]$step -gt $run.days * $ticksPerDay -or [int]$step -ge $report.days * $ticksPerDay -or
            $ids.Count -ne $width -or ($width -eq 2 -and $ids[0] -eq $ids[1])) {
            throw "Invalid order $entry for $key"
        }
        $previous = [int]$step
    }
    if ($survival) {
        if ($run.policy -match '^Budget(\d+)$' -and $run.bundles -gt [int]$Matches[1]) {
            throw "Exceeded budget for $key"
        }
        $expected = @($days | Where-Object { $_ -lt $run.days -or
            ($_ -eq $run.days -and ($run.end -eq 'horizon' -or $previous -eq $_ * 8)) })
        if (($expected -join ',') -ne (($run.milestones | ForEach-Object day) -join ',')) {
            throw "Missing or unexpected milestone for $key"
        }
        foreach ($m in $run.milestones) {
            $moves = @($run.orders | Where-Object { [int]$_.Split(':')[0] -lt 8 * $m.day })
            if ($m.bundles -ne $moves.Count * 8 -or $m.fill -lt .1 -or $m.fill -gt .9 -or
                [Math]::Abs($m.score - $m.operating - $m.burnup - $m.zones) -gt 1e-7 -or
                ($m.day -eq $report.days -and $m.score -ne $run.score)) {
                throw "Invalid day $($m.day) for $key"
            }
        }
    }
    $first = if ($run.orders.Count) { [int]$run.orders[0].Split(':')[0] / $ticksPerDay } else { $null }
    if ($first -ne $run.firstOrderDay -or $run.bundles -ne $run.orders.Count * $width * 8 -or
        ($run.policy -eq 'Idle' -and $run.bundles)) {
        throw "Inconsistent order history for $key"
    }
}

function Get-BalanceMean($Runs, $Property) {
    [Math]::Round(($Runs | Measure-Object -Property $Property -Average).Average, 2)
}

foreach ($policy in $policies) {
    $runs = @($report.runs | Where-Object policy -eq $policy)
    if ($survival) {
        foreach ($day in $days) {
            $alive = @($runs | ForEach-Object { $_.milestones } | Where-Object day -eq $day)
            $sorted = @($alive | ForEach-Object score | Sort-Object)
            $n = $sorted.Count
            [pscustomobject]@{
                Policy = $policy
                Day = $day
                Alive = $n
                Seeds = $runs.Count
                Percent = [Math]::Round(100 * $n / $runs.Count, 1)
                MedianScore = if ($n) { [Math]::Round(($sorted[($n-1) -shr 1] + $sorted[$n -shr 1]) / 2, 1) }
                MeanBundles = if ($n) { Get-BalanceMean $alive bundles }
                MeanOperating = if ($n) { Get-BalanceMean $alive operating }
                MeanBurnup = if ($n) { Get-BalanceMean $alive burnup }
                MeanZones = if ($n) { Get-BalanceMean $alive zones }
            }
        }
        continue
    }
    $ends = $runs | Group-Object end | ForEach-Object { "$($_.Count) $($_.Name)" }
    $scores = @($runs.score | Sort-Object)
    $lower = [int][Math]::Floor(($scores.Count - 1) / 2)
    $upper = [int][Math]::Floor($scores.Count / 2)
    $repeats = 0
    foreach ($run in $runs) {
        $seen = @{}
        foreach ($entry in $run.orders) {
            foreach ($id in $entry.Split(':')[1].Split(',')) {
                if ($seen.ContainsKey($id)) { $repeats++ }
                $seen[$id] = $true
            }
        }
    }
    [pscustomobject]@{
        Policy = $policy
        Days = Get-BalanceMean $runs days
        Finished = @($runs | Where-Object end -eq 'horizon').Count
        Score = Get-BalanceMean $runs score
        MedianScore = [Math]::Round(($scores[$lower] + $scores[$upper]) / 2, 2)
        Repeats = $repeats
        Operating = Get-BalanceMean $runs operating
        Burnup = Get-BalanceMean $runs burnup
        Zones = Get-BalanceMean $runs zones
        Bundles = Get-BalanceMean $runs bundles
        BeatIdleScore = @($runs | Where-Object { $_.score -gt $byCase["$($_.seed)/Idle"].score }).Count
        OutlivedIdle = @($runs | Where-Object { $_.days -gt $byCase["$($_.seed)/Idle"].days }).Count
        Ends = $ends -join ', '
    }
}
