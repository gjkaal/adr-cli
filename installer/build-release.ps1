<#
.SYNOPSIS
  Builds the single-file n2adr.exe and generates the winget manifests for it.

.DESCRIPTION
  Output goes to installer\dist:
    n2adr.exe                       upload this as the asset of GitHub release v<Version>
    manifests\Kaalenco.n2adr.*.yaml winget manifests (version, installer, defaultLocale)

  The installer URL points at the GitHub release asset, so publish the release before installing:
    gh release create v<Version> installer\dist\n2adr.exe --title "n2adr <Version>"

  Run with:  powershell -ExecutionPolicy Bypass -File installer\build-release.ps1
#>
[CmdletBinding()]
param(
    [string]$Repository = 'gjkaal/adr-cli',
    [string]$Runtime = 'win-x64'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root 'src\Adr.Cli\Adr.Cli.csproj'
$dist = Join-Path $PSScriptRoot 'dist'
$manifests = Join-Path $dist 'manifests'

$version = ([xml](Get-Content $project)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if (-not $version) { throw "No <Version> found in $project" }

Remove-Item $dist -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $manifests | Out-Null

dotnet publish $project -c Release -r $Runtime --self-contained `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o $dist
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }
Get-ChildItem $dist -File | Where-Object Name -ne 'n2adr.exe' | Remove-Item

$exe = Join-Path $dist 'n2adr.exe'
$sha = (Get-FileHash $exe -Algorithm SHA256).Hash
$url = "https://github.com/$Repository/releases/download/v$version/n2adr.exe"
$schema = 'https://aka.ms/winget-manifest.{0}.1.6.0.schema.json'
$id = 'Kaalenco.n2adr'

function Write-Manifest($suffix, $type, $body) {
    $header = "# yaml-language-server: `$schema=$($schema -f $type)`n"
    $text = $header + $body.TrimStart() + "`nManifestType: $type`nManifestVersion: 1.6.0`n"
    [IO.File]::WriteAllText((Join-Path $manifests "$id$suffix.yaml"), $text, (New-Object Text.UTF8Encoding($false)))
}

Write-Manifest '' 'version' @"
PackageIdentifier: $id
PackageVersion: $version
DefaultLocale: en-US
"@

Write-Manifest '.installer' 'installer' @"
PackageIdentifier: $id
PackageVersion: $version
InstallerType: portable
Commands:
- n2adr
Installers:
- Architecture: x64
  InstallerUrl: $url
  InstallerSha256: $sha
"@

Write-Manifest '.locale.en-US' 'defaultLocale' @"
PackageIdentifier: $id
PackageVersion: $version
PackageLocale: en-US
Publisher: Kaalenco
PackageName: n2adr
PackageUrl: https://github.com/$Repository
License: MIT
LicenseUrl: https://github.com/$Repository/blob/trunk/LICENSE
ShortDescription: Command-line tool and MCP server for Architecture Decision Records and project tasks.
Tags:
- adr
- architecture
- mcp
- cli
"@

& winget validate --manifest $manifests
Write-Host "Built n2adr $version, sha256 $sha"
Write-Host "Installer URL: $url"
