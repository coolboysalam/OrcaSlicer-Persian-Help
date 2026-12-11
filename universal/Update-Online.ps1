[CmdletBinding()]
param([Parameter(Mandatory)][string]$InstallDir,[switch]$Apply)
$ErrorActionPreference = 'Stop'
$d = @(& "$PSScriptRoot/Detect-OrcaSlicer.ps1" -InstallDir $InstallDir)
if ($d.Count -ne 1 -or $d[0].Version -notmatch '^\d+\.\d+\.\d+$') { throw 'Unknown OrcaSlicer version.' }
$v = $d[0].Version
$repo = 'coolboysalam/OrcaSlicer-Persian-Help'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$release = Invoke-RestMethod -Uri "https://api.github.com/repos/$repo/releases/latest" -Headers @{'User-Agent'='OrcaPersianHelp-V4'} -TimeoutSec 30
if ($release.draft -or $release.prerelease -or $release.tag_name -notmatch '^v4\.\d+\.\d+$') { throw 'No stable Universal V4 release.' }
function Get-Asset([string]$name,[long]$limit) {
    $a = @($release.assets | Where-Object { $_.name -ceq $name -and $_.state -eq 'uploaded' })
    if ($a.Count -ne 1 -or $a[0].size -le 0 -or $a[0].size -gt $limit) { throw "Missing or invalid asset: $name" }
    $expected = "https://github.com/$repo/releases/download/$($release.tag_name)/$name"
    if ($a[0].browser_download_url -cne $expected) { throw 'Unexpected asset URL.' }
    return $a[0]
}
$tmp = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString('N'))
try {
    New-Item -ItemType Directory -Path $tmp | Out-Null
    $ma = Get-Asset 'manifest.json' 1048576
    Invoke-WebRequest -UseBasicParsing -Uri $ma.browser_download_url -OutFile "$tmp/manifest.json" -TimeoutSec 30
    $trustPath = Join-Path $PSScriptRoot 'trusted-manifest.json'
    if (-not (Test-Path -LiteralPath $trustPath)) { throw 'Production signing trust is not configured.' }
    $trust = Get-Content -LiteralPath $trustPath -Raw | ConvertFrom-Json
    $local = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'manifest.json') -Raw | ConvertFrom-Json
    $floor = [version]$trust.minimumRelease
    $localVersion = [version]($local.installerVersion -replace '-.* "$tmp/manifest.json" -Raw | ConvertFrom-Json
    if ($m.schema -ne 1 -or $m.installerVersion -ne $release.tag_name.Substring(1) -or $m.policy.exactVersionOnly -ne $true -or $m.policy.requireSha256 -ne $true -or $m.policy.allowUnknownVersion -ne $false) { throw 'Unsupported manifest.' }
    $e = $m.versions.PSObject.Properties[$v]
    if (-not $e -or $e.Value.status -ne 'ready' -or $e.Value.sha256 -notmatch '^[a-fA-F0-9]{64}$') { throw 'No approved package for this version.' }
    $a = Get-Asset "OrcaSlicer-$v.mo" 33554432
    if ($a.size -ne $e.Value.sizeBytes) { throw 'Asset size mismatch.' }
    $target = Join-Path $d[0].InstallDir 'resources/i18n/en/OrcaSlicer.mo'
    $current = if (Test-Path -LiteralPath $target -PathType Leaf) { (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash } else { '' }
    if ($current -eq $e.Value.sha256) { Write-Output 'Already up to date.'; return }
    if (-not $Apply) { Write-Output "Available: $($release.tag_name) for OrcaSlicer $v"; return }
    $folder = "$tmp/payloads/$v"
    New-Item -ItemType Directory -Path $folder -Force | Out-Null
    $file = "$folder/OrcaSlicer.mo"
    Invoke-WebRequest -UseBasicParsing -Uri $a.browser_download_url -OutFile $file -TimeoutSec 120
    if ((Get-Item $file).Length -ne $a.size -or (Get-FileHash $file -Algorithm SHA256).Hash -ne $e.Value.sha256) { throw 'Downloaded catalog verification failed.' }
    foreach ($script in @('Detect-OrcaSlicer.ps1','Install-Universal.ps1')) { Copy-Item -LiteralPath (Join-Path $PSScriptRoot $script) -Destination $tmp }
    & "$tmp/Install-Universal.ps1" -InstallDir $InstallDir
} finally {
    if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Recurse -Force }
}
,'')
    if ($localVersion -gt $floor) { $floor = $localVersion }
    if ([version]$release.tag_name.Substring(1) -lt $floor) { throw 'Release downgrade rejected.' }
    $sa = Get-Asset 'manifest.sig' 16384
    Invoke-WebRequest -UseBasicParsing -Uri $sa.browser_download_url -OutFile "$tmp/manifest.sig" -TimeoutSec 30
    & "$PSScriptRoot/Test-ManifestSignature.ps1" -Manifest "$tmp/manifest.json" -Signature "$tmp/manifest.sig" -TrustedCertificate (Join-Path $PSScriptRoot 'manifest-signing.cer') -PinnedSha256 $trust.certificateSha256 | Out-Null
    $m = Get-Content "$tmp/manifest.json" -Raw | ConvertFrom-Json
    if ($m.schema -ne 1 -or $m.installerVersion -ne $release.tag_name.Substring(1) -or $m.policy.exactVersionOnly -ne $true -or $m.policy.requireSha256 -ne $true -or $m.policy.allowUnknownVersion -ne $false) { throw 'Unsupported manifest.' }
    $e = $m.versions.PSObject.Properties[$v]
    if (-not $e -or $e.Value.status -ne 'ready' -or $e.Value.sha256 -notmatch '^[a-fA-F0-9]{64}$') { throw 'No approved package for this version.' }
    $a = Get-Asset "OrcaSlicer-$v.mo" 33554432
    if ($a.size -ne $e.Value.sizeBytes) { throw 'Asset size mismatch.' }
    $target = Join-Path $d[0].InstallDir 'resources/i18n/en/OrcaSlicer.mo'
    $current = if (Test-Path -LiteralPath $target -PathType Leaf) { (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash } else { '' }
    if ($current -eq $e.Value.sha256) { Write-Output 'Already up to date.'; return }
    if (-not $Apply) { Write-Output "Available: $($release.tag_name) for OrcaSlicer $v"; return }
    $folder = "$tmp/payloads/$v"
    New-Item -ItemType Directory -Path $folder -Force | Out-Null
    $file = "$folder/OrcaSlicer.mo"
    Invoke-WebRequest -UseBasicParsing -Uri $a.browser_download_url -OutFile $file -TimeoutSec 120
    if ((Get-Item $file).Length -ne $a.size -or (Get-FileHash $file -Algorithm SHA256).Hash -ne $e.Value.sha256) { throw 'Downloaded catalog verification failed.' }
    foreach ($script in @('Detect-OrcaSlicer.ps1','Install-Universal.ps1')) { Copy-Item -LiteralPath (Join-Path $PSScriptRoot $script) -Destination $tmp }
    & "$tmp/Install-Universal.ps1" -InstallDir $InstallDir
} finally {
    if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Recurse -Force }
}
