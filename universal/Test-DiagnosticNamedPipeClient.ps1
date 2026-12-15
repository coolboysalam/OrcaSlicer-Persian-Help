[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$dir = Join-Path $env:TEMP ('OrcaClientTests-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $dir | Out-Null
try {
    $exe = Join-Path $dir 'DiagnosticNamedPipeClientTests.exe'
    $sources = @('HelperProtocolContract.cs','HelperProtocolResponseContract.cs','DiagnosticNamedPipeServer.cs','DiagnosticNamedPipeClient.cs','DiagnosticNamedPipeClientTests.cs') | ForEach-Object { Join-Path $PSScriptRoot $_ }
    & $csc /nologo /target:exe /platform:x64 /main:DiagnosticNamedPipeClientTests /reference:System.Core.dll /reference:System.Security.dll /reference:System.Web.Extensions.dll "/out:$exe" $sources
    if ($LASTEXITCODE -ne 0) { throw 'Diagnostic client compilation failed.' }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw 'Diagnostic client tests failed.' }
} finally {
    Remove-Item -LiteralPath $dir -Recurse -Force
}
