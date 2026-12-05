$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent

dotnet build (Join-Path $root 'FullScreenButtonNameRepro.csproj') -c Release -r win-x64 -o (Join-Path $root 'bin/Release/app')
if ($LASTEXITCODE -ne 0) { throw "dotnet build failed with exit code $LASTEXITCODE" }

$assets = Get-Content (Join-Path $root 'obj/project.assets.json') -Raw | ConvertFrom-Json
$resolved = $assets.libraries.PSObject.Properties.Name | Where-Object { $_ -match '^(CommunityToolkit\.Maui\.MediaElement|Microsoft\.Maui\.Controls|Microsoft\.Maui\.Core|Microsoft\.WindowsAppSDK|Microsoft\.WindowsAppSDK\.WinUI)/' }
$versions = @("dotnet $(dotnet --version)", 'workloads:') + (dotnet workload list) + @('packages:') + $resolved + @("runner image: $env:ImageOS $env:ImageVersion")
New-Item -ItemType Directory -Force -Path (Join-Path $root 'results') | Out-Null
$versions | Set-Content (Join-Path $root 'results/versions.txt')
$versions | Write-Host
if ($env:GITHUB_STEP_SUMMARY) { @('### Versions', '```') + $versions + '```' | Out-File -FilePath $env:GITHUB_STEP_SUMMARY -Append -Encoding utf8 }
