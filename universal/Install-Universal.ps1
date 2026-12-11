[CmdletBinding(SupportsShouldProcess)]
param(
    [Parameter(Mandatory)][string]$InstallDir,
    [switch]$RestorePrevious
)
$ErrorActionPreference = 'Stop'
if (Get-Process -Name 'orca-slicer','OrcaSlicer' -ErrorAction SilentlyContinue) { throw 'Close OrcaSlicer first.' }
$detected = @(& (Join-Path $PSScriptRoot 'Detect-OrcaSlicer.ps1') -InstallDir $InstallDir)
if ($detected.Count -ne 1 -or -not $detected[0].Version) { throw 'Cannot identify a unique stable installation.' }
$d = $detected[0]
$manifest = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'manifest.json') -Raw | ConvertFrom-Json
$target = Join-Path $d.InstallDir 'resources/i18n/en/OrcaSlicer.mo'
if (-not (Test-Path -LiteralPath $target -PathType Leaf)) { throw 'English catalog not found.' }
$backup = "$target.universal-$($d.Version).previous"
$backupHash = "$backup.sha256"
$stage = "$target.universal-$([guid]::NewGuid().ToString('N')).tmp"
if ($RestorePrevious) {
    if (-not (Test-Path -LiteralPath $backup -PathType Leaf)) { throw 'No backup for this version.' }
    $source = $backup
    if (-not (Test-Path -LiteralPath $backupHash -PathType Leaf)) { throw 'Backup checksum missing.' }
    $expected = (Get-Content -LiteralPath $backupHash -Raw).Trim()
    if ($expected -notmatch '^[a-fA-F0-9]{64}
} else {
    $entry = $manifest.versions.PSObject.Properties[$d.Version]
    if (-not $entry -or $entry.Value.status -ne 'ready') { throw 'No audited package for this exact version.' }
    $expected = [string]$entry.Value.sha256
    if ($expected -notmatch '^[a-fA-F0-9]{64}$') { throw 'Invalid package hash.' }
    $source = Join-Path $PSScriptRoot ("payloads/" + $d.Version + "/OrcaSlicer.mo")
    if (-not (Test-Path -LiteralPath $source -PathType Leaf)) { throw 'Offline package missing.' }
}
if ((Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash -ne $expected) { throw 'Source hash mismatch.' }
if (-not $PSCmdlet.ShouldProcess($target, 'Replace English help catalog')) { return }
$rollback = "$target.universal-$([guid]::NewGuid().ToString('N')).rollback"
try {
    Copy-Item -LiteralPath $source -Destination $stage
    if ((Get-FileHash -LiteralPath $stage -Algorithm SHA256).Hash -ne $expected) { throw 'Staging hash mismatch.' }
    if (Get-Process -Name 'orca-slicer','OrcaSlicer' -ErrorAction SilentlyContinue) { throw 'OrcaSlicer is running.' }
    [IO.File]::Replace($stage, $target, $rollback)
    if ((Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -ne $expected) { throw 'Installed hash mismatch.' }
    if (-not $RestorePrevious -and -not (Test-Path -LiteralPath $backup)) {
        Copy-Item -LiteralPath $rollback -Destination $backup
        (Get-FileHash -LiteralPath $backup -Algorithm SHA256).Hash | Set-Content -LiteralPath $backupHash -Encoding ASCII
    }
    Remove-Item -LiteralPath $rollback -ErrorAction SilentlyContinue
    Write-Output 'Catalog operation completed.'
} catch {
    if (Test-Path -LiteralPath $rollback -PathType Leaf) { [IO.File]::Replace($rollback, $target, $null) }
    throw
} finally {
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -ErrorAction SilentlyContinue }
}
) { throw 'Invalid backup checksum.' }
} else {
    $entry = $manifest.versions.PSObject.Properties[$d.Version]
    if (-not $entry -or $entry.Value.status -ne 'ready') { throw 'No audited package for this exact version.' }
    $expected = [string]$entry.Value.sha256
    if ($expected -notmatch '^[a-fA-F0-9]{64}$') { throw 'Invalid package hash.' }
    $source = Join-Path $PSScriptRoot ("payloads/" + $d.Version + "/OrcaSlicer.mo")
    if (-not (Test-Path -LiteralPath $source -PathType Leaf)) { throw 'Offline package missing.' }
}
if ((Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash -ne $expected) { throw 'Source hash mismatch.' }
if (-not $PSCmdlet.ShouldProcess($target, 'Replace English help catalog')) { return }
$rollback = "$target.universal-$([guid]::NewGuid().ToString('N')).rollback"
try {
    Copy-Item -LiteralPath $source -Destination $stage
    if ((Get-FileHash -LiteralPath $stage -Algorithm SHA256).Hash -ne $expected) { throw 'Staging hash mismatch.' }
    if (Get-Process -Name 'orca-slicer','OrcaSlicer' -ErrorAction SilentlyContinue) { throw 'OrcaSlicer is running.' }
    [IO.File]::Replace($stage, $target, $rollback)
    if ((Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -ne $expected) { throw 'Installed hash mismatch.' }
    if (-not $RestorePrevious) { Copy-Item -LiteralPath $rollback -Destination $backup -Force }
    Remove-Item -LiteralPath $rollback -ErrorAction SilentlyContinue
    Write-Output 'Catalog operation completed.'
} catch {
    if (Test-Path -LiteralPath $rollback -PathType Leaf) { [IO.File]::Replace($rollback, $target, $null) }
    throw
} finally {
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -ErrorAction SilentlyContinue }
}
