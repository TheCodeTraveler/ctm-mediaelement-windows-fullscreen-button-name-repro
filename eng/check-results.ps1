<#
.SYNOPSIS
    Asserts one scenario. Every value is compared exactly. A missing file or value is UNEXPECTED, so nothing passes vacuously.
    Prints the evidence table first, even when files are missing. Exit code 1 when anything is unexpected.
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

function Show([object]$value) { if ($null -eq $value) { '(missing)' } else { [string]$value } }

$results = Read-Json 'results.json'
$stateFiles = @{}
$uiaFiles = @{}
foreach ($number in 1..3) {
    $stateFiles[$number] = Read-Json "state-$number.json"
    $uiaFiles[$number] = Read-Json "uia-state-$number.json"
}

$evidence = @('### Evidence: ' + $Scenario, '')
$evidence += '| State | presenterKind | isElementShownFullScreen | openPopupCount | FullWindowButton icon |'
$evidence += '| --- | --- | --- | --- | --- |'
foreach ($number in 1..3) {
    $state = $stateFiles[$number]
    $evidence += "| $number | $(Show $state.presenterKind) | $(Show $state.isElementShownFullScreen) | $(Show $state.openPopupCount) | $(Show $state.fullWindowButton.icon) |"
}
$evidence += ''
$evidence += '| State | Button | peerName | AutomationProperties.Name | toolTip | isEnabled | UIA Name | UIA LocalizedControlType | UIA isKeyboardFocusable | UIA window class |'
$evidence += '| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |'
foreach ($number in 1..3) {
    $state = $stateFiles[$number]
    $uia = $uiaFiles[$number]
    foreach ($button in 'FullWindowButton', 'PlayPauseButton', 'VolumeMuteButton') {
        $inProcess = switch ($button) { 'FullWindowButton' { $state.fullWindowButton } 'PlayPauseButton' { $state.playPauseButton } default { $state.volumeMuteButton } }
        $outOfProcess = $uia.$button
        $evidence += "| $number | $button | ``$(Show $inProcess.peerName)`` | ``$(Show $inProcess.automationPropertiesName)`` | ``$(Show $inProcess.toolTip)`` | $(Show $inProcess.isEnabled) | ``$(Show $outOfProcess.name)`` | ``$(Show $outOfProcess.localizedControlType)`` | $(Show $outOfProcess.isKeyboardFocusable) | $(Show $outOfProcess.windowClassName) |"
    }
}
$evidence += ''
foreach ($number in 1..3) {
    $visibleButtons = $stateFiles[$number].visibleButtons
    $evidence += "Visible buttons in state ${number}: " + $(if ($visibleButtons -is [string]) { $visibleButtons } else { (@($visibleButtons) | ForEach-Object { "$($_.name) (peer '$($_.peerName)', tooltip '$($_.toolTip)', enabled $($_.isEnabled))" }) -join '; ' })
    $evidence += ''
}
$evidence += ''
$evidence += "WinUI module: $(($results.modules.winUI | ConvertTo-Json -Compress)); Windows App Runtime module: $(($results.modules.windowsAppRuntime | ConvertTo-Json -Compress))"
$evidence += "WinUI translation files (.mui): $(($results.winUITranslationFiles | ConvertTo-Json -Compress))"
$evidence += "MediaElement $(Show $results.versions.mediaElement); MAUI Controls $(Show $results.versions.mauiControls); UI culture $(Show $results.uiCulture); application languages $(($results.applicationLanguages | ConvertTo-Json -Compress))"
if ($Scenario -eq 'workaround') {
    $evidence += "Workaround strings: $(($results.workaroundStrings | ConvertTo-Json -Compress -Depth 4))"
    $workaroundFile = Read-Json 'workaround-strings.json'
    $evidence += "workaround-strings.json: $(($workaroundFile | ConvertTo-Json -Compress -Depth 4)); isFromWinUI: $(Show $results.workaroundStrings.isFromWinUI)"
}
$evidence | Write-Host
if ($env:GITHUB_STEP_SUMMARY) { $evidence | Out-File -FilePath $env:GITHUB_STEP_SUMMARY -Append -Encoding utf8 }

$errorPath = Join-Path $resultsDirectory 'error.txt'
$markerPath = Join-Path $resultsDirectory 'marker.txt'
Check 'error.txt does not exist' $true (-not (Test-Path $errorPath))
if (Test-Path $errorPath) { Get-Content $errorPath -TotalCount 5 | Write-Host }
Check 'marker.txt contains states=3' $true ((Test-Path $markerPath) -and ((Get-Content $markerPath -Raw) -like '*states=3*'))
Check 'results.json exists' $true ($null -ne $results)

if ($null -ne $results) {
    Check 'scenario' $Scenario $results.scenario
    Check 'session language starts with en' $true ([bool](@($results.applicationLanguages).Count -gt 0 -and ([string]@($results.applicationLanguages)[0]).StartsWith('en', [StringComparison]::OrdinalIgnoreCase)))
}

$firstPresenter = $stateFiles[1].presenterKind
$expectedStates = @(
    @{ IsFullScreen = $false; Icon = 'FontIcon E740' },
    @{ IsFullScreen = $true; Icon = 'SymbolIcon BackToWindow' },
    @{ IsFullScreen = $false; Icon = 'FontIcon E740' }
)

foreach ($number in 1..3) {
    $state = $stateFiles[$number]
    $uia = $uiaFiles[$number]
    $prefix = "state $number"
    if ($null -eq $state) { Check "$prefix state-$number.json exists" 'yes' $null; continue }
    $expected = $expectedStates[$number - 1]

    Check "$prefix reached its expected state" $true $state.reachedExpectedState
    if ($number -eq 2) {
        Check "$prefix presenter" 'FullScreen' $state.presenterKind
    } else {
        Check "$prefix presenter is not FullScreen and not empty" $true ([bool](-not [string]::IsNullOrEmpty($state.presenterKind) -and $state.presenterKind -cne 'FullScreen'))
    }
    if ($number -eq 3) { Check "$prefix presenter equals state 1" $firstPresenter $state.presenterKind }
    Check "$prefix element shown full screen" $expected.IsFullScreen $state.isElementShownFullScreen
    Check "$prefix full-screen button icon" $expected.Icon $state.fullWindowButton.icon
    if ($null -eq $uia) { Check "$prefix uia-state-$number.json exists" 'yes' $null; continue }

    $fullScreenUia = $uia.FullWindowButton
    $playUia = $uia.PlayPauseButton
    $muteUia = $uia.VolumeMuteButton
    $visibleNames = @(@($state.visibleButtons) | ForEach-Object { $_.name })
    Check "$prefix FullWindowButton is laid out" $true ([bool]([double]$state.fullWindowButton.actualWidth -gt 0))
    Check "$prefix visible buttons include FullWindowButton and PlayPauseButton" $true ([bool](($visibleNames -ccontains 'FullWindowButton') -and ($visibleNames -ccontains 'PlayPauseButton')))

    switch ($Scenario) {
        'bug' {
            Check "$prefix FullWindowButton peer name" '' $state.fullWindowButton.peerName
            Check "$prefix FullWindowButton AutomationProperties.Name" '' $state.fullWindowButton.automationPropertiesName
            Check "$prefix FullWindowButton tooltip" '(none)' $state.fullWindowButton.toolTip
            Check "$prefix FullWindowButton isEnabled" $true $state.fullWindowButton.isEnabled
            Check "$prefix FullWindowButton visibility" 'Visible' $state.fullWindowButton.visibility
            Check "$prefix FullWindowButton found by UI Automation" $true $fullScreenUia.found
            Check "$prefix FullWindowButton UI Automation Name" '' $fullScreenUia.name
            Check "$prefix FullWindowButton control type Narrator reads" 'app bar button' $fullScreenUia.localizedControlType
            Check "$prefix FullWindowButton UI Automation isKeyboardFocusable" $true $fullScreenUia.isKeyboardFocusable
            $unnamedButtons = @($state.visibleButtons | Where-Object { $_.peerName -ceq '' } | ForEach-Object { $_.name })
            Check "$prefix only visible button without a peer name" 'FullWindowButton' ($unnamedButtons -join ',')
            Check "$prefix PlayPauseButton peer name" 'Play' $state.playPauseButton.peerName
            Check "$prefix PlayPauseButton UI Automation Name" 'Play' $playUia.name
            Check "$prefix VolumeMuteButton UI Automation Name" 'Mute' $muteUia.name
            $untooltippedButtons = @($state.visibleButtons | Where-Object { $_.toolTip -ceq '(none)' } | ForEach-Object { $_.name })
            Check "$prefix only visible button without a tooltip" 'FullWindowButton' ($untooltippedButtons -join ',')
        }
        'control' {
            Check "$prefix PlayPauseButton peer name" 'Play' $state.playPauseButton.peerName
            Check "$prefix PlayPauseButton AutomationProperties.Name" 'Play' $state.playPauseButton.automationPropertiesName
            Check "$prefix PlayPauseButton tooltip" 'ToolTip: Play' $state.playPauseButton.toolTip
            Check "$prefix PlayPauseButton found by UI Automation" $true $playUia.found
            Check "$prefix PlayPauseButton UI Automation Name" 'Play' $playUia.name
            Check "$prefix PlayPauseButton control type Narrator reads" 'app bar button' $playUia.localizedControlType
            Check "$prefix VolumeMuteButton peer name" 'Mute' $state.volumeMuteButton.peerName
            Check "$prefix VolumeMuteButton tooltip" 'ToolTip: Mute' $state.volumeMuteButton.toolTip
            Check "$prefix VolumeMuteButton isEnabled" $true $state.volumeMuteButton.isEnabled
            Check "$prefix VolumeMuteButton found by UI Automation" $true $muteUia.found
            Check "$prefix VolumeMuteButton UI Automation Name" 'Mute' $muteUia.name
            Check "$prefix VolumeMuteButton control type Narrator reads" 'app bar button' $muteUia.localizedControlType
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
