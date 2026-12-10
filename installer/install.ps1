<#
.SYNOPSIS
  Installs n2adr with winget into C:\Tools\Kaalenco\n2adr (adds that folder to the PATH).

.PARAMETER Manifest
  Manifest folder to install from. Default: the 'manifests' folder next to this script (the released
  version); if that folder is missing, the winget source is used. Use installer\dist\manifests for a
  fresh local build. A local manifest needs 'winget settings --enable LocalManifestFiles' (run once, as administrator),
  and the release asset the manifest points at must already be uploaded.

.PARAMETER Location
  Target folder. Default C:\Tools\Kaalenco\n2adr.

  Run with:  powershell -ExecutionPolicy Bypass -File installer\install.ps1
#>
[CmdletBinding()]
param(
    [string]$Manifest,
    [string]$Location = 'C:\Tools\Kaalenco\n2adr'
)
$ErrorActionPreference = 'Stop'
if (-not (Get-Command winget -ErrorAction SilentlyContinue)) { throw 'winget was not found. Install "App Installer" from the Microsoft Store.' }

New-Item -ItemType Directory -Force $Location | Out-Null
$common = @('--location', $Location, '--accept-package-agreements', '--accept-source-agreements')
if (-not $Manifest) {
    $released = Join-Path $PSScriptRoot 'manifests'
    if (Test-Path $released) { $Manifest = $released }
}
if ($Manifest) {
    winget install --manifest $Manifest @common
} else {
    winget install --id Kaalenco.n2adr --exact @common
}
if ($LASTEXITCODE -ne 0) { throw "winget install failed with exit code $LASTEXITCODE" }
Write-Host "n2adr installed in $Location. Open a new terminal to use it."
