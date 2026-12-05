<#
.SYNOPSIS
    Reads buttons the way Narrator does, from outside the app: UI Automation Name and LocalizedControlType.
    Needs Windows PowerShell 5.1.
#>
param(
    [Parameter(Mandatory)][int]$ProcessId,
    [Parameter(Mandatory)][string]$AutomationIds,
    [Parameter(Mandatory)][string]$OutputPath,
    [int]$TimeoutSeconds = 20
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

$automationElement = [System.Windows.Automation.AutomationElement]
$treeScope = [System.Windows.Automation.TreeScope]
$inProcess = New-Object System.Windows.Automation.PropertyCondition($automationElement::ProcessIdProperty, $ProcessId)

$results = [ordered]@{}
foreach ($id in ($AutomationIds -split ',')) {
    $condition = New-Object System.Windows.Automation.AndCondition($inProcess, (New-Object System.Windows.Automation.PropertyCondition($automationElement::AutomationIdProperty, $id)))
    $found = $null
    $window = $null
    $deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
    do {
        # In full screen the button sits in a windowed popup, which is a separate top-level window of the process.
        foreach ($candidate in $automationElement::RootElement.FindAll($treeScope::Children, $inProcess)) {
            $found = $candidate.FindFirst($treeScope::Descendants, $condition)
            if ($null -ne $found) { $window = $candidate; break }
        }
        if ($null -eq $found) { Start-Sleep -Milliseconds 250 }
    } while ($null -eq $found -and [DateTime]::UtcNow -lt $deadline)

    if ($null -eq $found) { $found = $automationElement::RootElement.FindFirst($treeScope::Descendants, $condition) }

    if ($null -eq $found) {
        $results[$id] = [ordered]@{ found = $false }
    } else {
        $results[$id] = [ordered]@{
            found = $true
            name = $found.Current.Name
            localizedControlType = $found.Current.LocalizedControlType
            controlType = $found.Current.ControlType.ProgrammaticName
            helpText = $found.Current.HelpText
            isOffscreen = $found.Current.IsOffscreen
            isKeyboardFocusable = $found.Current.IsKeyboardFocusable
            narratorReads = (@($found.Current.Name, $found.Current.LocalizedControlType) | Where-Object { $_ }) -join ', '
            windowClassName = if ($null -ne $window) { $window.Current.ClassName } else { '(found from the desktop root)' }
        }
    }
}
$results | ConvertTo-Json -Depth 4 | Set-Content -Path $OutputPath -Encoding utf8
