[CmdletBinding()]
param([string]$OutputPath = (Join-Path $env:TEMP 'HandleRelativeNamespaceTests.exe'))
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft\NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw "C# compiler not found: $csc" }
$root = $PSScriptRoot
$fullOutput = [System.IO.Path]::GetFullPath($OutputPath)
$parent = Split-Path -Parent $fullOutput
New-Item -ItemType Directory -Path $parent -Force | Out-Null
$sources = @(
    (Join-Path $root 'HardLinkValidator.cs'),
    (Join-Path $root 'ProtectedPathValidator.cs'),
    (Join-Path $root 'DirectoryProtection.cs'),
    (Join-Path $root 'HandleRelativeNamespace.cs'),
    (Join-Path $root 'HandleRelativeTransactionState.cs'),
    (Join-Path $root 'AuthenticatedTransactionRecord.cs'),
    (Join-Path $root 'LocalTransactionKeyStore.cs'),
    (Join-Path $root 'LocalAuthenticatedRecordStore.cs'),
    (Join-Path $root 'LocalAuthenticatedTransactionAdapter.cs'),
    (Join-Path $root 'HandleRelativeCatalogTransaction.cs'),
    (Join-Path $root 'HandleRelativeCatalogRecovery.cs'),
    (Join-Path $root 'HandleRelativeNamespaceTests.cs')
)
foreach ($source in $sources) {
    if (-not (Test-Path -LiteralPath $source)) { throw "Required source file missing: $source" }
}
& $csc /nologo /target:exe /platform:x64 /main:HandleRelativeNamespaceTests /r:System.Security.dll "/out:$fullOutput" @sources
if ($LASTEXITCODE -ne 0) { throw 'Isolated test harness compilation failed.' }
Get-FileHash -LiteralPath $fullOutput -Algorithm SHA256
Write-Output ("HARNESS_BUILD_PASS: " + $fullOutput)
