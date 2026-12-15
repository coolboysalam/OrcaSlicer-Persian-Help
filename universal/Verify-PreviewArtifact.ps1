[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$InventoryPath,
    [Parameter(Mandatory)][string]$ArtifactRoot
)
$ErrorActionPreference = 'Stop'
$inventory = Get-Content -LiteralPath $InventoryPath -Raw | ConvertFrom-Json
$root = (Resolve-Path -LiteralPath $ArtifactRoot).Path
if ($inventory.schema -ne 1) { throw 'Unsupported inventory schema.' }
if ($inventory.releaseStatus -ne 'preview-not-approved') { throw 'Preview artifact must remain explicitly unapproved.' }
if ($inventory.completeSBOM -ne $false) { throw 'Incomplete SBOM must not be represented as complete.' }
if (-not $inventory.artifacts -or $inventory.artifacts.Count -lt 1) { throw 'Inventory has no executable entries.' }
$seen = @{}
foreach ($entry in $inventory.artifacts) {
    $relative = [string]$entry.path
    if ([string]::IsNullOrWhiteSpace($relative) -or [IO.Path]::IsPathRooted($relative) -or $relative -match '(^|[\\/])\.\.([\\/]|$)') {
        throw "Unsafe artifact inventory path: $relative"
    }
    $candidate = Join-Path $root ($relative -replace '/', [IO.Path]::DirectorySeparatorChar)
    $resolved = (Resolve-Path -LiteralPath $candidate -ErrorAction Stop).Path
    if (-not $resolved.StartsWith($root + [IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)) {
        throw "Artifact escaped inventory root: $relative"
    }
    $file = Get-Item -LiteralPath $resolved -Force
    if ($file.PSIsContainer -or $file.Extension -ne '.exe' -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Unexpected artifact type: $relative"
    }
    if ($file.Length -ne [long]$entry.sizeBytes) { throw "Size mismatch: $relative" }
    $hash = (Get-FileHash -LiteralPath $resolved -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($hash -ne ([string]$entry.sha256).ToLowerInvariant()) { throw "SHA-256 mismatch: $relative" }
    if ($entry.signatureStatus -ne 'not-verified') { throw "Unsigned preview signature state must remain not-verified: $relative" }
    if ($entry.licenseStatus -ne 'review-required') { throw "License review status must remain explicit: $relative" }
    $seen[$relative] = $true
}
$beta6 = @($inventory.artifacts | Where-Object { $_.path -match 'OrcaSlicer-Persian-Help-V4-beta6-prototype\.exe$' })
if ($beta6.Count -ne 1) { throw 'Expected exactly one Beta 6 prototype executable in inventory.' }
Write-Output ("PREVIEW_ARTIFACT_INTEGRITY_PASS: {0} executable artifacts; unsigned and unapproved status preserved." -f $inventory.artifacts.Count)
