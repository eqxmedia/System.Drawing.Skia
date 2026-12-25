<#
.SYNOPSIS
    Refreshes tests/System.Drawing.Skia.ParityGate/parity-baselines.json and optionally commits it.

.DESCRIPTION
    Builds System.Drawing.Skia.ParityGate in Release mode, runs all 7 sample suites (52 views)
    side-by-side (Windows GDI+ vs. System.Drawing.Skia) to regenerate parity-baselines.json,
    normalizes CRLF line endings, and commits only parity-baselines.json if it changed.

.PARAMETER TargetFramework
    Target framework moniker passed to DotNetTargetFramework (default: net10.0).

.PARAMETER Iterations
    Number of timed iterations per view for median speed ratios (default: 5).

.PARAMETER Message
    Git commit message used when committing parity-baselines.json.

.PARAMETER NoCommit
    Regenerate parity-baselines.json without staging or committing it.

.PARAMETER Force
    Overwrite parity-baselines.json even if a parity, match-level, or speed regression is detected.

.EXAMPLE
    .\scripts\Update-ParityBaselines.ps1

.EXAMPLE
    .\scripts\Update-ParityBaselines.ps1 -NoCommit
#>
[CmdletBinding()]
param(
    [string]$TargetFramework = "net10.0",
    [int]$Iterations = 5,
    [string]$Message = "chore(parity): refresh parity-baselines.json",
    [switch]$NoCommit,
    [switch]$Force
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

if (-not $IsWindows -and $env:OS -ne "Windows_NT") {
    throw "Update-ParityBaselines.ps1 requires Windows because it compares System.Drawing.Skia against native Windows GDI+ (System.Drawing.Common)."
}

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$projectRel = "tests/System.Drawing.Skia.ParityGate/System.Drawing.Skia.ParityGate.csproj"
$baselineRel = "tests/System.Drawing.Skia.ParityGate/parity-baselines.json"
$projectPath = Join-Path $repoRoot $projectRel
$baselinePath = Join-Path $repoRoot $baselineRel

Push-Location $repoRoot
try {
    Write-Host "Building System.Drawing.Skia.ParityGate (Release, $TargetFramework)..."
    $buildArgs = @(
        "build", $projectPath,
        "-c", "Release",
        "-p:DotNetTargetFramework=$TargetFramework",
        "-warnaserror"
    )
    & dotnet @buildArgs
    if ($LASTEXITCODE -ne 0) {
        exit $LASTEXITCODE
    }

    Write-Host "Running parity gate in --update-baselines mode ($Iterations iterations/view)..."
    $runArgs = @(
        "run", "--no-build",
        "-c", "Release",
        "-p:DotNetTargetFramework=$TargetFramework",
        "--project", $projectPath,
        "--",
        "--update-baselines",
        "--iterations", $Iterations.ToString(),
        "--baselines", $baselinePath
    )
    if ($Force) {
        $runArgs += "--force"
    }
    & dotnet @runArgs
    if ($LASTEXITCODE -ne 0) {
        exit $LASTEXITCODE
    }

    # Normalize CRLF line endings to match repository conventions.
    $raw = [System.IO.File]::ReadAllText($baselinePath)
    $crlf = $raw -replace "`r?`n", "`r`n"
    if ($crlf -ne $raw) {
        [System.IO.File]::WriteAllText($baselinePath, $crlf, (New-Object System.Text.UTF8Encoding($false)))
    }

    $diffStatus = & git status --porcelain -- $baselineRel
    if ([string]::IsNullOrWhiteSpace($diffStatus)) {
        Write-Host "No changes to $baselineRel; nothing to commit."
        exit 0
    }

    if ($NoCommit) {
        Write-Host "Updated $baselineRel (-NoCommit specified; skipping git commit)."
        & git diff --stat -- $baselineRel
        exit 0
    }

    Write-Host "Staging and committing $baselineRel..."
    & git add -- $baselineRel
    if ($LASTEXITCODE -ne 0) {
        exit $LASTEXITCODE
    }

    & git commit -m $Message -- $baselineRel
    if ($LASTEXITCODE -ne 0) {
        exit $LASTEXITCODE
    }

    Write-Host "Committed updated parity baselines."
}
finally {
    Pop-Location
}
