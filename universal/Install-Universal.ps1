[CmdletBinding(SupportsShouldProcess)]
param(
    [Parameter(Mandatory)][string]$InstallDir,
    [switch]$RestorePrevious,
    [switch]$AllowBeta
)
$ErrorActionPreference = 'Stop'
if (Get-Process -Name 'orca-slicer','OrcaSlicer' -ErrorAction SilentlyContinue) { throw 'Close OrcaSlicer first.' }
$detected = @(& (Join-Path $PSScriptRoot 'Detect-OrcaSlicer.ps1') -InstallDir $InstallDir)
if ($detected.Count -ne 1 -or -not $detected[0].Version) { throw 'Cannot identify a unique stable installation.' }
$d = $detected[0]
if ($d.InstallationType -eq 'store' -or $d.InstallDir -match '(?i)[\\/]WindowsApps[\\/]') { throw 'Microsoft Store installations are read-only.' }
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
    if ($expected -notmatch '^[a-fA-F0-9]{64}$') { throw 'Invalid backup checksum.' }
} else {
    $entry = $manifest.versions.PSObject.Properties[$d.Version]
    if (-not $entry -or ($entry.Value.status -ne 'ready' -and -not ($AllowBeta -and $d.Version -in @('2.4.2','2.5.0','2.5.1','2.5.2','2.5.3') -and $entry.Value.status -eq 'beta-test'))) { throw 'No audited package for this exact version.' }
    $expected = [string]$entry.Value.sha256
    if ($expected -notmatch '^[a-fA-F0-9]{64}$') { throw 'Invalid package hash.' }
    $source = Join-Path $PSScriptRoot ("payloads/" + $d.Version + "/OrcaSlicer.mo")
    if (-not (Test-Path -LiteralPath $source -PathType Leaf)) { throw 'Offline package missing.' }
}
if ((Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash -ne $expected) { throw 'Source hash mismatch.' }
if (-not $PSCmdlet.ShouldProcess($target, 'Replace English help catalog')) { return }
$lockPath = "$target.universal.lock"
$lock = [IO.File]::Open($lockPath,[IO.FileMode]::OpenOrCreate,[IO.FileAccess]::ReadWrite,[IO.FileShare]::None)
try {
$rollback = "$target.universal-$([guid]::NewGuid().ToString('N')).rollback"
$backupStage = "$backup.$([guid]::NewGuid().ToString('N')).tmp"
$hashStage = "$backupStage.sha256"
try {
    if (-not $RestorePrevious) {
        $hasBackup = Test-Path -LiteralPath $backup -PathType Leaf
        $hasHash = Test-Path -LiteralPath $backupHash -PathType Leaf
        if ($hasBackup -ne $hasHash) { throw 'Incomplete backup pair; preserve files for manual recovery.' }
        if ($hasBackup) {
            $saved = (Get-Content -LiteralPath $backupHash -Raw).Trim()
            if ($saved -notmatch '^[a-fA-F0-9]{64}$' -or (Get-FileHash -LiteralPath $backup).Hash -ne $saved) { throw 'Existing backup is invalid; installation blocked.' }
        } else {
            $original = (Get-FileHash -LiteralPath $target).Hash
            Copy-Item -LiteralPath $target -Destination $backupStage
            if ((Get-FileHash -LiteralPath $backupStage).Hash -ne $original) { throw 'Backup staging mismatch.' }
            [IO.File]::WriteAllText($hashStage,$original,[Text.Encoding]::ASCII)
            foreach ($file in @($backupStage,$hashStage)) {
                $stream = [IO.File]::Open($file,[IO.FileMode]::Open,[IO.FileAccess]::ReadWrite,[IO.FileShare]::None)
                try { $stream.Flush($true) } finally { $stream.Dispose() }
            }
            [IO.File]::Move($backupStage,$backup)
            [IO.File]::Move($hashStage,$backupHash)
        }
    }
    Copy-Item -LiteralPath $source -Destination $stage
    if ((Get-FileHash -LiteralPath $stage -Algorithm SHA256).Hash -ne $expected) { throw 'Staging hash mismatch.' }
    if (Get-Process -Name 'orca-slicer','OrcaSlicer' -ErrorAction SilentlyContinue) { throw 'OrcaSlicer is running.' }
    [IO.File]::Replace($stage, $target, $rollback)
    if ((Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -ne $expected) { throw 'Installed hash mismatch.' }
    Remove-Item -LiteralPath $rollback -ErrorAction SilentlyContinue
    Write-Output 'Catalog operation completed.'
} catch {
    if (Test-Path -LiteralPath $rollback -PathType Leaf) { [IO.File]::Replace($rollback, $target, $null) }
    throw
} finally {
    foreach ($file in @($stage,$backupStage,$hashStage)) {
        if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file -ErrorAction SilentlyContinue }
    }
}
} finally { $lock.Dispose() }

