<#
.SYNOPSIS
    Builds the release zip: artifacts/DeepReplaySync-<version>.zip with DeepReplaySync.exe, README.md and LICENSE.

.EXAMPLE
    ./scripts/release.ps1 -Version 1.0.0

    The exe needs the .NET 10 Desktop Runtime (x64) on the user's PC. GitHub Actions runs this script for every
    pushed tag v<version> (.github/workflows/release.yml).
#>
param(
    [Parameter(Mandatory)]
    [ValidatePattern('^\d+\.\d+\.\d+$')]
    [string]$Version
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$artifacts = Join-Path $root 'artifacts'
$publish = Join-Path $artifacts 'publish'
$zip = Join-Path $artifacts "DeepReplaySync-$Version.zip"

if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
if (Test-Path $zip) { Remove-Item $zip -Force }

dotnet publish (Join-Path $root 'src/ReplaySync.App') -p:PublishProfile=Release -p:Version=$Version
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)" }

$exe = Join-Path $publish 'DeepReplaySync.exe'
if (-not (Test-Path $exe)) { throw "$exe was not built" }

# Only the app: the publish folder also holds the console's files
Compress-Archive -Path $exe, (Join-Path $root 'README.md'), (Join-Path $root 'LICENSE') -DestinationPath $zip
Write-Host "Built $zip"
