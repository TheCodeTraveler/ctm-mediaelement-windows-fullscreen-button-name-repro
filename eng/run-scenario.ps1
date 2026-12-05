<#
.SYNOPSIS
    Starts the app for one scenario and, at each of the 3 states, reads the buttons from outside the app with UI Automation.
    The app writes state-<n>.ready, this script runs read-uia.ps1 and answers with state-<n>.read.
#>
param(
    [Parameter(Mandatory)][ValidateSet('bug', 'control', 'workaround')][string]$Scenario,
    [int]$StepTimeoutSeconds = 60
)
$ErrorActionPreference = 'Stop'

$exe = Get-ChildItem -Path (Join-Path $PSScriptRoot '..\bin\Release') -Recurse -Filter 'FullScreenButtonNameRepro.exe' | Select-Object -First 1
if ($null -eq $exe) { throw 'FullScreenButtonNameRepro.exe was not built.' }

$resultsDirectory = Join-Path $PSScriptRoot "..\results\$Scenario"
New-Item -ItemType Directory -Force -Path $resultsDirectory | Out-Null
$resultsDirectory = (Resolve-Path $resultsDirectory).Path
Remove-Item -Force -ErrorAction SilentlyContinue (Join-Path $resultsDirectory '*')

$env:REPRO_SCENARIO = $Scenario
$env:REPRO_RESULTS_DIR = $resultsDirectory
$process = Start-Process -FilePath $exe.FullName -WorkingDirectory $exe.DirectoryName -PassThru

function Write-AppOutput {
    foreach ($name in 'marker.txt', 'error.txt') {
        $path = Join-Path $resultsDirectory $name
        if (Test-Path $path) { Get-Content $path }
    }
}

try {
    foreach ($number in 1..3) {
        $readyPath = Join-Path $resultsDirectory "state-$number.ready"
        $deadline = [DateTime]::UtcNow.AddSeconds($StepTimeoutSeconds)
        while (-not (Test-Path $readyPath)) {
            if ($process.HasExited) { Write-AppOutput; throw "The app exited (code $($process.ExitCode)) before state $number was ready." }
            if ([DateTime]::UtcNow -gt $deadline) { Write-AppOutput; throw "State $number was not ready within $StepTimeoutSeconds seconds." }
            Start-Sleep -Milliseconds 250
        }

        $ready = Get-Content $readyPath -Raw -Encoding UTF8 | ConvertFrom-Json
        & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'read-uia.ps1') `
            -ProcessId $ready.processId -AutomationIds ($ready.automationIds -join ',') -OutputPath (Join-Path $resultsDirectory "uia-state-$number.json")
        if ($LASTEXITCODE -ne 0) { throw "read-uia.ps1 failed for state $number with exit code $LASTEXITCODE" }

        Set-Content -Path (Join-Path $resultsDirectory "state-$number.read") -Value 'read'
    }

    if (-not $process.WaitForExit($StepTimeoutSeconds * 1000)) {
        Write-Output "::error::The $Scenario scenario did not finish within $StepTimeoutSeconds seconds after state 3."
    } else {
        Write-Output "app exit code: $($process.ExitCode)"
    }
}
finally {
    if (-not $process.HasExited) { $process.Kill() }
    Write-AppOutput
}
