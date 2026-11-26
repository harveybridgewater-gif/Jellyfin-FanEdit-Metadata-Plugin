<#
.SYNOPSIS
    Builds the plugin, packages the release zip and adds the version to manifest.json.

.EXAMPLE
    ./build.ps1 -Changelog "First release."

    Produces release/Jellyfin.Plugin.FaneditMetadata_<version>.zip and updates manifest.json.
    Then create a GitHub release tagged v<version>, attach the zip, and push manifest.json.
#>
param(
    [string]$Changelog = '',
    [string]$Repository = 'harveybridgewater-gif/Jellyfin-FanEdit-Metadata-Plugin',
    [string]$TargetAbi = '12.0.0.0'
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$projectDir = Join-Path $root 'Jellyfin.Plugin.FaneditMetadata'
$project = Join-Path $projectDir 'Jellyfin.Plugin.FaneditMetadata.csproj'

[xml]$csproj = Get-Content $project
$version = ($csproj.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version
if (-not $version) { throw 'No <Version> in the project file.' }
$fullVersion = "$version.0"

# Prefer a per-user .NET 10 SDK if one is installed there, else whatever is on PATH.
$dotnet = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet\dotnet.exe'
if (-not (Test-Path $dotnet)) { $dotnet = 'dotnet' }

Write-Host "Building $version ..."
& $dotnet build $project -c Release --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }

$dll = Join-Path $projectDir 'bin\Release\net10.0\Jellyfin.Plugin.FaneditMetadata.dll'
$releaseDir = Join-Path $root 'release'
$stage = Join-Path $releaseDir 'stage'
if (Test-Path $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
New-Item -ItemType Directory -Force $stage | Out-Null
Copy-Item $dll $stage

$guid = 'fe990eca-e830-4ebd-a624-f74ab6ad613f'
$timestamp = (Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ')
$overview = 'Fanedit metadata from IFDB (fanedit.org) and MoviesRemastered.'
$description = 'Titles, faneditors, synopses, genres, ratings and posters for fanedits from the Internet Fanedit Database and MoviesRemastered, with a matcher page for choosing the right edit.'

$meta = [ordered]@{
    category    = 'Metadata'
    changelog   = $Changelog
    description = $description
    guid        = $guid
    name        = 'Fanedit Metadata'
    overview    = $overview
    owner       = $Repository.Split('/')[0]
    targetAbi   = $TargetAbi
    timestamp   = $timestamp
    version     = $fullVersion
    imagePath   = ''
}
$meta | ConvertTo-Json | Set-Content (Join-Path $stage 'meta.json') -Encoding utf8

$zipName = "Jellyfin.Plugin.FaneditMetadata_$version.zip"
$zip = Join-Path $releaseDir $zipName
if (Test-Path $zip) { Remove-Item -LiteralPath $zip -Force }
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip
Remove-Item -LiteralPath $stage -Recurse -Force
$md5 = (Get-FileHash $zip -Algorithm MD5).Hash.ToLowerInvariant()

# Update manifest.json: newest version first, replacing an entry with the same version.
$manifestPath = Join-Path $root 'manifest.json'
$entry = [ordered]@{
    version   = $fullVersion
    changelog = $Changelog
    targetAbi = $TargetAbi
    sourceUrl = "https://github.com/$Repository/releases/download/v$version/$zipName"
    checksum  = $md5
    timestamp = $timestamp
}

$plugin = [ordered]@{
    guid        = $guid
    name        = 'Fanedit Metadata'
    overview    = $overview
    description = $description
    owner       = $Repository.Split('/')[0]
    category    = 'Metadata'
    imageUrl    = "https://raw.githubusercontent.com/$Repository/main/icon.png"
    versions    = @()
}

$existing = @()
if (Test-Path $manifestPath) {
    $old = Get-Content $manifestPath -Raw | ConvertFrom-Json
    $existing = @($old[0].versions | Where-Object { $_.version -ne $fullVersion })
}

$plugin.versions = @($entry) + $existing
ConvertTo-Json -InputObject @($plugin) -Depth 5 | Set-Content $manifestPath -Encoding utf8

Write-Host ''
Write-Host "Package : $zip"
Write-Host "MD5     : $md5"
Write-Host "Manifest: $manifestPath updated for $fullVersion"
Write-Host ''
Write-Host "Next: create the GitHub release tagged v$version, attach $zipName, then commit and push manifest.json."
