[CmdletBinding()]
param([string]$OutputPath = (Join-Path $env:TEMP 'HelperProtocolResponseContractTests.exe'))
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw "C# compiler not found: $csc" }
$root = $PSScriptRoot
$exe = [System.IO.Path]::GetFullPath($OutputPath)
New-Item -ItemType Directory -Path (Split-Path -Parent $exe) -Force | Out-Null
$sources = @(
    (Join-Path $root 'HelperProtocolContract.cs'),
    (Join-Path $root 'HelperProtocolResponseContract.cs'),
    (Join-Path $root 'HelperProtocolResponseContractTests.cs')
)
& $csc /nologo /target:exe /platform:x64 /main:HelperProtocolResponseContractTests /reference:System.Web.Extensions.dll "/out:$exe" $sources
if ($LASTEXITCODE -ne 0) { throw 'Response contract test compilation failed.' }
Get-FileHash -LiteralPath $exe -Algorithm SHA256
& $exe
if ($LASTEXITCODE -ne 0) { throw 'Response contract tests failed.' }
Write-Output 'HELPER_PROTOCOL_RESPONSE_TESTS_PASS'
