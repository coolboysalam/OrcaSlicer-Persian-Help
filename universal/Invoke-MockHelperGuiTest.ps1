[CmdletBinding()]
param(
    [ValidateSet('en','fa')][string]$Language = 'en'
)
$ErrorActionPreference = 'Stop'
$testRunner = Join-Path $PSScriptRoot 'Test-MockNamedPipeTransport.ps1'
if (-not (Test-Path -LiteralPath $testRunner -PathType Leaf)) {
    throw 'Mock transport test runner is missing.'
}

# ASCII-only source keeps this script compatible with Windows PowerShell 5.1
# when Git checkout does not preserve a UTF-8 BOM.
# This is a diagnostic bridge only: no operation/path/executable/elevation input.
$output = @(& $testRunner 2>&1 | ForEach-Object { [string]$_ })
$exitCode = $LASTEXITCODE
if ($exitCode -ne 0) {
    $detail = ($output -join [Environment]::NewLine)
    throw ('Mock helper communication test failed. ' + $detail)
}
if (-not ($output -contains 'MOCK_NAMED_PIPE_TRANSPORT_TESTS_PASS')) {
    throw 'Mock helper did not return the expected success marker.'
}

$message = 'Mock Helper communication passed; no install or restore operation was performed.'
[pscustomobject]@{
    Success = $true
    Mode = 'mock-only'
    Elevated = $false
    ProductionHelperLaunched = $false
    Message = $message
    Output = $output
}
