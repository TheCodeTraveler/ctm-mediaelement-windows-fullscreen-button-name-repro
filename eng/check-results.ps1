<#
.SYNOPSIS
    Asserts one scenario. Every value is compared exactly. A missing file or value is UNEXPECTED, so nothing passes vacuously.
    Exit code 1 when anything is unexpected.
#>
param(
    [Parameter(Mandatory)][ValidateSet('bug', 'control', 'workaround')][string]$Scenario
)
$ErrorActionPreference = 'Stop'
$resultsDirectory = Join-Path $PSScriptRoot "..\results\$Scenario"

$rows = New-Object System.Collections.Generic.List[object]
function Check([string]$what, $expected, $observed) {
    $isAsExpected = ($null -ne $observed) -and ([string]$observed -ceq [string]$expected)
    $rows.Add([pscustomobject]@{ What = $what; Expected = [string]$expected; Observed = $(if ($null -eq $observed) { '(missing)' } else { [string]$observed }); IsAsExpected = $isAsExpected })
}

function Read-Json([string]$name) {
    $path = Join-Path $resultsDirectory $name
    if (-not (Test-Path $path)) { return $null }
    return Get-Content $path -Raw -Encoding UTF8 | ConvertFrom-Json
}

$results = Read-Json 'results.json'
if ($null -eq $results) {
    $errorPath = Join-Path $resultsDirectory 'error.txt'
    $detail = if (Test-Path $errorPath) { Get-Content $errorPath -TotalCount 3 } else { 'the app did not run or crashed' }
    $rows.Add([pscustomobject]@{ What = 'results.json exists'; Expected = 'yes'; Observed = "no: $detail"; IsAsExpected = $false })
} else {
    Check 'scenario' $Scenario $results.scenario
    Check 'session language starts with en' $true ([bool]($results.applicationLanguages.Count -gt 0 -and ([string]$results.applicationLanguages[0]).StartsWith('en', [StringComparison]::OrdinalIgnoreCase)))
    Check 'number of states' 3 @($results.states).Count

    $states = @($results.states)
    $firstPresenter = if ($states.Count -ge 1) { $states[0].presenterKind } else { $null }
    $expectedStates = @(
        @{ Presenter = $null; IsFullScreen = $false; Icon = 'FontIcon E740' },
        @{ Presenter = 'FullScreen'; IsFullScreen = $true; Icon = 'SymbolIcon BackToWindow' },
        @{ Presenter = $firstPresenter; IsFullScreen = $false; Icon = 'FontIcon E740' }
    )

    foreach ($number in 1..3) {
        $state = if ($states.Count -ge $number) { $states[$number - 1] } else { $null }
        $uia = Read-Json "uia-state-$number.json"
        $prefix = "state $number"
        if ($null -eq $state) { $rows.Add([pscustomobject]@{ What = "$prefix recorded"; Expected = 'yes'; Observed = '(missing)'; IsAsExpected = $false }); continue }
        $expected = $expectedStates[$number - 1]

        Check "$prefix reached its expected state" $true $state.reachedExpectedState
        if ($number -eq 2) { Check "$prefix presenter" 'FullScreen' $state.presenterKind } else { Check "$prefix presenter is not FullScreen" $true ([bool]($state.presenterKind -cne 'FullScreen')) }
        if ($number -eq 3) { Check "$prefix presenter equals state 1" $firstPresenter $state.presenterKind }
        Check "$prefix element shown full screen" $expected.IsFullScreen $state.isElementShownFullScreen
        Check "$prefix full-screen button icon" $expected.Icon $state.fullWindowButton.icon
        if ($null -eq $uia) { $rows.Add([pscustomobject]@{ What = "$prefix uia-state-$number.json exists"; Expected = 'yes'; Observed = '(missing)'; IsAsExpected = $false }); continue }

        $fullScreenUia = $uia.FullWindowButton
        $playUia = $uia.PlayPauseButton

        switch ($Scenario) {
            'bug' {
                Check "$prefix FullWindowButton peer name" '' $state.fullWindowButton.peerName
                Check "$prefix FullWindowButton AutomationProperties.Name" '' $state.fullWindowButton.automationPropertiesName
                Check "$prefix FullWindowButton tooltip" '(none)' $state.fullWindowButton.toolTip
                Check "$prefix FullWindowButton found by UI Automation" $true $fullScreenUia.found
                Check "$prefix FullWindowButton UI Automation Name" '' $fullScreenUia.name
                Check "$prefix FullWindowButton control type Narrator reads" 'app bar button' $fullScreenUia.localizedControlType
                Check "$prefix PlayPauseButton peer name" 'Play' $state.playPauseButton.peerName
                Check "$prefix PlayPauseButton UI Automation Name" 'Play' $playUia.name
            }
            'control' {
                Check "$prefix PlayPauseButton peer name" 'Play' $state.playPauseButton.peerName
                Check "$prefix PlayPauseButton AutomationProperties.Name" 'Play' $state.playPauseButton.automationPropertiesName
                Check "$prefix PlayPauseButton tooltip" 'ToolTip: Play' $state.playPauseButton.toolTip
                Check "$prefix PlayPauseButton found by UI Automation" $true $playUia.found
                Check "$prefix PlayPauseButton UI Automation Name" 'Play' $playUia.name
                Check "$prefix PlayPauseButton control type Narrator reads" 'app bar button' $playUia.localizedControlType
            }
            'workaround' {
                $text = if ($number -eq 2) { 'Exit Full Screen' } else { 'Full Screen' }
                Check "$prefix FullWindowButton peer name" $text $state.fullWindowButton.peerName
                Check "$prefix FullWindowButton AutomationProperties.Name" $text $state.fullWindowButton.automationPropertiesName
                Check "$prefix FullWindowButton tooltip" $text $state.fullWindowButton.toolTip
                Check "$prefix FullWindowButton found by UI Automation" $true $fullScreenUia.found
                Check "$prefix FullWindowButton UI Automation Name" $text $fullScreenUia.name
            }
        }
    }

    if ($Scenario -eq 'workaround') {
        $strings = $results.workaroundStrings
        Check 'WinUI strings were loaded from Microsoft.ui.xaml.dll' $true $strings.isFromWinUI
        Check 'enter text' 'Full Screen' $strings.enter
        Check 'exit text' 'Exit Full Screen' $strings.exit
        Check 'tr-TR enter text' 'Tam Ekran' $strings.trTR.enter
        Check 'tr-TR exit text' 'Tam Ekrandan Çık' $strings.trTR.exit
        Check 'de-DE enter text' 'Vollbild' $strings.deDE.enter
        Check 'de-DE exit text' 'Vollbildmodus beenden' $strings.deDE.exit
    }
}

$allAsExpected = -not ($rows | Where-Object { -not $_.IsAsExpected })
$summary = @("### Scenario: $Scenario", '', '| Check | Expected | Observed | Result |', '| --- | --- | --- | --- |')
foreach ($row in $rows) {
    $summary += "| $($row.What) | ``$($row.Expected)`` | ``$(($row.Observed) -replace '\|', '/')`` | $(if ($row.IsAsExpected) { 'as expected' } else { 'UNEXPECTED' }) |"
}
$summary += ''
$summary += $(if ($allAsExpected) { "Scenario $Scenario matched every expectation." } else { "Scenario $Scenario did NOT match: see UNEXPECTED rows." })
$summary | Write-Host
if ($env:GITHUB_STEP_SUMMARY) { $summary | Out-File -FilePath $env:GITHUB_STEP_SUMMARY -Append -Encoding utf8 }
if (-not $allAsExpected) { exit 1 }
exit 0
