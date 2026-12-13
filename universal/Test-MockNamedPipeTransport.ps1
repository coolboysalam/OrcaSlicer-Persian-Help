[CmdletBinding()]
param([string]$OutputPath = (Join-Path $env:TEMP 'MockNamedPipeTransportTests.exe'))
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw "C# compiler not found: $csc" }
$root = $PSScriptRoot
$fullOutput = [System.IO.Path]::GetFullPath($OutputPath)
New-Item -ItemType Directory -Path (Split-Path -Parent $fullOutput) -Force | Out-Null
$contract = Join-Path $root 'HelperProtocolContract.cs'
$tests = Join-Path $root 'MockNamedPipeTransportTests.cs'
$responseContract = Join-Path $root 'HelperProtocolResponseContract.cs'
foreach ($source in @($contract,$responseContract,$tests)) {
    if (-not (Test-Path -LiteralPath $source)) { throw "Required source file missing: $source" }
}
& $csc /nologo /target:exe /platform:x64 /main:MockNamedPipeTransportTests /reference:System.Core.dll /reference:System.Web.Extensions.dll "/out:$fullOutput" $contract $responseContract $tests
if ($LASTEXITCODE -ne 0) { throw 'Mock named-pipe test compilation failed.' }
Get-FileHash -LiteralPath $fullOutput -Algorithm SHA256
& $fullOutput
if ($LASTEXITCODE -ne 0) { throw 'Mock named-pipe transport tests failed.' }
Write-Output 'MOCK_NAMED_PIPE_TRANSPORT_TESTS_PASS'
