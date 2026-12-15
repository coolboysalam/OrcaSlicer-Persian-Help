[CmdletBinding()]
param([string]$InstallDir)
$ErrorActionPreference = 'Stop'
$manifest = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'manifest.json') -Raw | ConvertFrom-Json
function Get-OrcaRegistryRecords {
    foreach ($key in @('HKLM:/SOFTWARE/Microsoft/Windows/CurrentVersion/Uninstall/*','HKLM:/SOFTWARE/WOW6432Node/Microsoft/Windows/CurrentVersion/Uninstall/*','HKCU:/SOFTWARE/Microsoft/Windows/CurrentVersion/Uninstall/*')) {
        foreach ($record in @(Get-ItemProperty $key -ErrorAction SilentlyContinue | Where-Object { $_.DisplayName -eq 'OrcaSlicer' })) {
            $location = $record.InstallLocation
            if (-not $location -and $record.UninstallString -match '^\s*"([^"]+\\Uninstall\.exe)"(?:\s|$)') { $location = Split-Path $Matches[1] -Parent }
            if ($location) { [pscustomobject]@{ Location=$location.TrimEnd('\'); Version=$record.DisplayVersion } }
        }
    }
}
$registry = @(Get-OrcaRegistryRecords)
$paths = @()
$store = @{}
if (Get-Command Get-AppxPackage -ErrorAction SilentlyContinue) {
    Get-AppxPackage -Name 'OrcaSlicer.OrcaSlicer' -ErrorAction SilentlyContinue | ForEach-Object {
        if ($_.InstallLocation) { $store[$_.InstallLocation.TrimEnd('\')] = [string]$_.Version }
    }
}
if ($InstallDir) { $paths += $InstallDir } else {
    $paths += @($store.Keys)
    $paths += (Join-Path $PSScriptRoot '..')
    foreach ($root in @($env:ProgramFiles, [Environment]::GetEnvironmentVariable('ProgramFiles(x86)'), $env:LOCALAPPDATA)) {
        if ($root) { $paths += (Join-Path $root 'OrcaSlicer'); $paths += (Join-Path $root 'Programs/OrcaSlicer') }
    }
    $paths += @($registry | ForEach-Object { $_.Location })
    Get-Process -Name 'orca-slicer','OrcaSlicer' -ErrorAction SilentlyContinue | ForEach-Object { if ($_.Path) { $paths += (Split-Path $_.Path -Parent) } }
}
$seen = @{}
foreach ($dir in $paths) {
    if (-not (Test-Path -LiteralPath $dir -PathType Container)) { continue }
    foreach ($name in @('orca-slicer.exe','OrcaSlicer.exe')) {
        $exe = Join-Path $dir $name
        if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) { continue }
        $exe = (Resolve-Path -LiteralPath $exe).Path
        if ($seen.ContainsKey($exe)) { continue }; $seen[$exe] = $true
        $info = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($exe)
        $raw = $info.ProductVersion
        $kind = 'desktop'
        $source = 'ProductVersion'
        $parent = Split-Path $exe -Parent
        if ($store.ContainsKey($parent.TrimEnd('\'))) {
            $raw = $store[$parent.TrimEnd('\')]
            $kind = 'store'
            $source = 'AppxPackage'
        } elseif ($parent -match '(?i)[\\/]WindowsApps[\\/]') {
            $kind = 'store'
        } elseif (-not $raw) {
            $raw = $info.FileVersion
            $source = 'FileVersion'
        }
        if (-not $raw -and $kind -eq 'desktop') {
            $records = @($registry | Where-Object { $_.Location -eq $parent.TrimEnd('\') -and $_.Version } | ForEach-Object { $_.Version })
            $records = @($records | Sort-Object -Unique)
            if ($records.Count -eq 1) { $raw = $records[0]; $source = 'UninstallRegistry' }
        }
        $version = $null
        if ($raw -match '^\s*(\d+\.\d+\.\d+)(?:\.0)?\s*$') { $version = $Matches[1] }
        $entry = $null
        if ($version) { $entry = $manifest.versions.PSObject.Properties[$version] }
        $status = 'unknown-version'
        if ($entry) { $status = $entry.Value.status }
        if ($kind -eq 'store') { $status = 'store-read-only' }
        [pscustomobject]@{
            InstallDir = Split-Path $exe -Parent
            Executable = $exe
            ProductVersion = $raw
            Version = $version
            Status = $status
            InstallationType = $kind
            VersionSource = $source
            CanInstall = ($kind -eq 'desktop' -and $status -eq 'ready')
        }
    }
}
