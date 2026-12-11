[CmdletBinding()]
param([string]$InstallDir)
$ErrorActionPreference = 'Stop'
$manifest = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'manifest.json') -Raw | ConvertFrom-Json
$paths = @()
if ($InstallDir) { $paths += $InstallDir } else {
    $paths += (Join-Path $PSScriptRoot '..')
    foreach ($root in @($env:ProgramFiles, [Environment]::GetEnvironmentVariable('ProgramFiles(x86)'), $env:LOCALAPPDATA)) {
        if ($root) { $paths += (Join-Path $root 'OrcaSlicer'); $paths += (Join-Path $root 'Programs/OrcaSlicer') }
    }
    foreach ($key in @('HKLM:/SOFTWARE/Microsoft/Windows/CurrentVersion/Uninstall/*','HKLM:/SOFTWARE/WOW6432Node/Microsoft/Windows/CurrentVersion/Uninstall/*','HKCU:/SOFTWARE/Microsoft/Windows/CurrentVersion/Uninstall/*')) {
        Get-ItemProperty $key -ErrorAction SilentlyContinue | Where-Object { $_.DisplayName -like 'OrcaSlicer*' -and $_.InstallLocation } | ForEach-Object { $paths += $_.InstallLocation }
    }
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
        $raw = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($exe).ProductVersion
        $version = $null
        if ($raw -match '^\s*(\d+\.\d+\.\d+)(?:\.0)?\s*$') { $version = $Matches[1] }
        $entry = $null
        if ($version) { $entry = $manifest.versions.PSObject.Properties[$version] }
        $status = 'unknown-version'
        if ($entry) { $status = $entry.Value.status }
        [pscustomobject]@{
            InstallDir = Split-Path $exe -Parent
            Executable = $exe
            ProductVersion = $raw
            Version = $version
            Status = $status
            CanInstall = $false
        }
    }
}
