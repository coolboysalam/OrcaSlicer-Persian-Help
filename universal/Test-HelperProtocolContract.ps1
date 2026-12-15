[CmdletBinding()]
param([string]$OutputPath = (Join-Path $env:TEMP 'HelperProtocolContractTests.exe'))
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw "C# compiler not found: $csc" }
$root = $PSScriptRoot
$fullOutput = [System.IO.Path]::GetFullPath($OutputPath)
$parent = Split-Path -Parent $fullOutput
New-Item -ItemType Directory -Path $parent -Force | Out-Null
$contract = Join-Path $root 'HelperProtocolContract.cs'
$tests = Join-Path $root 'HelperProtocolContractTests.cs'
foreach ($source in @($contract,$tests)) {
    if (-not (Test-Path -LiteralPath $source)) { throw "Required source file missing: $source" }
}
& $csc /nologo /target:exe /platform:x64 /main:HelperProtocolContractTests /reference:System.Web.Extensions.dll "/out:$fullOutput" $contract $tests
if ($LASTEXITCODE -ne 0) { throw 'Protocol contract test compilation failed.' }
Get-FileHash -LiteralPath $fullOutput -Algorithm SHA256
& $fullOutput
if ($LASTEXITCODE -ne 0) { throw 'Protocol contract tests failed.' }
Write-Output 'HELPER_PROTOCOL_CONTRACT_TESTS_PASS'
