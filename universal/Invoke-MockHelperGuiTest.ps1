[CmdletBinding()]
param(
    [ValidateSet('en','fa')][string]$Language = 'en'
)
$ErrorActionPreference = 'Stop'
$testRunner = Join-Path $PSScriptRoot 'Test-MockNamedPipeTransport.ps1'
if (-not (Test-Path -LiteralPath $testRunner -PathType Leaf)) {
    throw 'Mock transport test runner is missing.'
}

# Test-only GUI bridge. It runs the isolated, non-privileged mock transport
# harness in this same user context. It accepts no operation, path, URL,
# executable, or elevation arguments and never loads PrivilegedHelper.exe.
$output = @(& $testRunner 2>&1 | ForEach-Object { "$_" })
$exitCode = $LASTEXITCODE
if ($exitCode -ne 0) {
    $detail = ($output -join [Environment]::NewLine)
    throw ("Mock helper communication test failed. " + $detail)
}
if (-not ($output -contains 'MOCK_NAMED_PIPE_TRANSPORT_TESTS_PASS')) {
    throw 'Mock helper did not return the expected success marker.'
}
[pscustomobject]@{
    Success = $true
    Mode = 'mock-only'
    Elevated = $false
    ProductionHelperLaunched = $false
    Message = if ($Language -eq 'fa') {
        'ارتباط آزمایشی با Mock Helper موفق بود؛ هیچ عملیات نصب یا بازیابی اجرا نشد.'
    } else {
        'Mock Helper communication passed; no install or restore operation was performed.'
    }
    Output = $output
}
