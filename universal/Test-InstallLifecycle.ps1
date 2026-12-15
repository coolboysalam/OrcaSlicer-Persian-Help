$ErrorActionPreference = 'Stop'
$tmp = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString('N'))
try {
    $app = Join-Path $tmp 'app'
    $engine = Join-Path $tmp 'engine'
    $targetDir = Join-Path $app 'resources/i18n/en'
    $payloadDir = Join-Path $engine 'payloads/2.5.3'
    New-Item -ItemType Directory -Path $targetDir,$payloadDir -Force | Out-Null
    Copy-Item "$PSScriptRoot/Install-Universal.ps1" $engine
    @'
param([string]$InstallDir)
[pscustomobject]@{InstallDir=$InstallDir;Version='2.5.3'}
'@ | Set-Content "$engine/Detect-OrcaSlicer.ps1"
    $target = Join-Path $targetDir 'OrcaSlicer.mo'
    $payload = Join-Path $payloadDir 'OrcaSlicer.mo'
    [IO.File]::WriteAllText($target,'original')
    [IO.File]::WriteAllText($payload,'translated')
    $original = (Get-FileHash $target).Hash
    $manifest = @{versions=@{'2.5.3'=@{status='ready';sha256=(Get-FileHash $payload).Hash}}}
    function Save-Manifest { $manifest | ConvertTo-Json -Depth 5 | Set-Content "$engine/manifest.json" }
    function Assert-Hash($file,$hash) { if ((Get-FileHash $file).Hash -ne $hash) { throw "Unexpected hash: $file" } }
    function Assert-Rejected([scriptblock]$action) { $failed=$false; try { & $action | Out-Null } catch { $failed=$true }; if (-not $failed) { throw 'Unsafe operation accepted' } }
    Save-Manifest
    & "$engine/Install-Universal.ps1" -InstallDir $app
    Assert-Hash $target $manifest.versions['2.5.3'].sha256
    $backup = "$target.universal-2.5.3.previous"
    Assert-Hash $backup $original
    [IO.File]::WriteAllText($payload,'translated again')
    $manifest.versions['2.5.3'].sha256 = (Get-FileHash $payload).Hash
    Save-Manifest
    & "$engine/Install-Universal.ps1" -InstallDir $app
    Assert-Hash $backup $original
    Assert-Hash $target $manifest.versions['2.5.3'].sha256
    [IO.File]::WriteAllText($payload,'corrupted')
    Assert-Rejected { & "$engine/Install-Universal.ps1" -InstallDir $app }
    Assert-Hash $target $manifest.versions['2.5.3'].sha256
    $manifest.versions['2.5.3'].status = 'preview-not-approved'
    Save-Manifest
    Assert-Rejected { & "$engine/Install-Universal.ps1" -InstallDir $app }
    & "$engine/Install-Universal.ps1" -InstallDir $app -RestorePrevious
    Assert-Hash $target $original
    Copy-Item "$PSScriptRoot/payloads/2.5.3/OrcaSlicer.mo" $payload -Force
    $manifest.versions['2.5.3'].status = 'beta-test'
    $manifest.versions['2.5.3'].sha256 = (Get-FileHash $payload).Hash
    Save-Manifest
    Assert-Rejected { & "$engine/Install-Universal.ps1" -InstallDir $app }
    & "$engine/Install-Universal.ps1" -InstallDir $app -AllowBeta
    Assert-Hash $target $manifest.versions['2.5.3'].sha256
    & "$engine/Install-Universal.ps1" -InstallDir $app -RestorePrevious
    Assert-Hash $target $original
    Write-Output 'Actual Beta MO payload install and restore passed in temporary fixture.'
    # Simulate incomplete backup metadata and concurrent operation.
    $hashFile = "$backup.sha256"
    $savedHash = Get-Content -LiteralPath $hashFile -Raw
    Remove-Item -LiteralPath $hashFile
    Assert-Rejected { & "$engine/Install-Universal.ps1" -InstallDir $app -AllowBeta }
    Assert-Rejected { & "$engine/Install-Universal.ps1" -InstallDir $app -RestorePrevious }
    Assert-Hash $target $original
    Assert-Hash $backup $original
    [IO.File]::WriteAllText($hashFile,$savedHash)
    $lock = [IO.File]::Open("$target.universal.lock",[IO.FileMode]::OpenOrCreate,[IO.FileAccess]::ReadWrite,[IO.FileShare]::None)
    try {
        Assert-Rejected { & "$engine/Install-Universal.ps1" -InstallDir $app -AllowBeta }
        Assert-Rejected { & "$engine/Install-Universal.ps1" -InstallDir $app -RestorePrevious }
        Assert-Hash $target $original
    } finally { $lock.Dispose() }
    Write-Output 'Incomplete backup and concurrent operation rejection passed.'
    [IO.File]::WriteAllText($backup,'corrupted backup')
    Assert-Rejected { & "$engine/Install-Universal.ps1" -InstallDir $app -AllowBeta }
    Assert-Hash $target $original
    Assert-Rejected { & "$engine/Install-Universal.ps1" -InstallDir $app -RestorePrevious }
    Assert-Hash $target $original
    Write-Output 'Synthetic install and restore tests passed.'
    foreach ($v in @('2.4.2','2.5.0','2.5.1','2.5.2','2.5.3')) {
        $case = Join-Path $tmp "case-$v"
        $caseEngine = Join-Path $case 'engine'
        $caseApp = Join-Path $case 'app'
        $casePayloadDir = Join-Path $caseEngine "payloads/$v"
        $caseTargetDir = Join-Path $caseApp 'resources/i18n/en'
        New-Item -ItemType Directory -Path $casePayloadDir,$caseTargetDir -Force | Out-Null
        Copy-Item "$PSScriptRoot/Install-Universal.ps1" $caseEngine
        Copy-Item "$PSScriptRoot/manifest-preview.json" "$caseEngine/manifest.json"
        Copy-Item "$PSScriptRoot/payloads/$v/OrcaSlicer.mo" $casePayloadDir
        ('param([string]$InstallDir)' + "`n" + '[pscustomobject]@{InstallDir=$InstallDir;Version=' + "'$v'" + ';InstallationType="desktop"}') | Set-Content "$caseEngine/Detect-OrcaSlicer.ps1"
        $caseTarget = Join-Path $caseTargetDir 'OrcaSlicer.mo'
        [IO.File]::WriteAllText($caseTarget,"original-$v")
        $before = (Get-FileHash $caseTarget).Hash
        $expected = (Get-FileHash (Join-Path $casePayloadDir 'OrcaSlicer.mo')).Hash
        Assert-Rejected { & "$caseEngine/Install-Universal.ps1" -InstallDir $caseApp }
        & "$caseEngine/Install-Universal.ps1" -InstallDir $caseApp -AllowBeta
        Assert-Hash $caseTarget $expected
        & "$caseEngine/Install-Universal.ps1" -InstallDir $caseApp -RestorePrevious
        Assert-Hash $caseTarget $before
        Write-Output "EXACT_VERSION_LIFECYCLE_PASS $v"
    }
} finally { if (Test-Path $tmp) { Remove-Item $tmp -Recurse -Force } }
