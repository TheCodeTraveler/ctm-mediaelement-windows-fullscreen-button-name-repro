<#
.SYNOPSIS
    One command: builds the app, runs the three scenarios (bug, control, workaround) and checks each one.
    Needs Windows 10 or 11 x64, Windows PowerShell 5.1 or PowerShell 7, the .NET SDK from global.json and the MAUI workload (dotnet workload install maui).
    Run it in a desktop session, because it drives a real window and reads it with UI Automation.
#>
$ErrorActionPreference = 'Stop'

& (Join-Path $PSScriptRoot 'build.ps1')

$allAsExpected = $true
foreach ($scenario in 'bug', 'control', 'workaround') {
    try {
        & (Join-Path $PSScriptRoot 'run-scenario.ps1') -Scenario $scenario
    } catch {
        Write-Host "The $scenario run failed: $_"
        $allAsExpected = $false
    }
    & (Join-Path $PSScriptRoot 'check-results.ps1') -Scenario $scenario
    if ($LASTEXITCODE -ne 0) { $allAsExpected = $false }
}

if (-not $allAsExpected) { exit 1 }
Write-Host 'Green: the bug scenario shows the bug, and the control and workaround scenarios are clean.'
