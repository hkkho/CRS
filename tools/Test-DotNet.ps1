[CmdletBinding()]
param(
    [ValidateSet('Core', 'Game', 'Browser', 'Lattice', 'All')]
    [string]$Suite = 'All',
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug',
    [switch]$ExcludeCustomPhysicsSandbox
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$projects = @{
    Core = Join-Path $repoRoot 'tests\ReactorSim.Core.Tests\ReactorSim.Core.Tests.csproj'
    Game = Join-Path $repoRoot 'tests\ReactorSim.Game.Tests\ReactorSim.Game.Tests.csproj'
    Browser = Join-Path $repoRoot 'tests\ReactorSim.Browser.Tests\ReactorSim.Browser.Tests.csproj'
    Lattice = Join-Path $repoRoot 'tests\LatticeGenerator.Tests\LatticeGenerator.Tests.csproj'
}

$selectedSuites = if ($Suite -eq 'All') { @('Core', 'Game', 'Browser', 'Lattice') } else { @($Suite) }

foreach ($selectedSuite in $selectedSuites) {
    $projectPath = $projects[$selectedSuite]
    if (-not (Test-Path -LiteralPath $projectPath -PathType Leaf)) {
        throw "Test project not found: $projectPath"
    }

    $resolvedProjectPath = (Resolve-Path -LiteralPath $projectPath).Path
    $testArguments = @($resolvedProjectPath, '--configuration', $Configuration, '--nologo', '--verbosity', 'minimal')
    if ($ExcludeCustomPhysicsSandbox -and $selectedSuite -eq 'Browser') {
        $testArguments += @('--filter', 'Category!=CustomPhysicsSandbox')
    }
    & dotnet test @testArguments
    $exitCode = $LASTEXITCODE
    if ($exitCode -ne 0) {
        throw "dotnet test failed for $selectedSuite (exit code $exitCode)."
    }
}
