[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$dir = Join-Path $env:TEMP ('OrcaPipeTests-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $dir | Out-Null
try {
    $exe = Join-Path $dir 'DiagnosticNamedPipeServerTests.exe'
    $sources = @('HelperProtocolContract.cs','HelperProtocolResponseContract.cs','DiagnosticNamedPipeServer.cs','DiagnosticNamedPipeServerTests.cs') | ForEach-Object { Join-Path $PSScriptRoot $_ }
    & $csc /nologo /target:exe /platform:x64 /main:DiagnosticNamedPipeServerTests /reference:System.Core.dll /reference:System.Security.dll /reference:System.Web.Extensions.dll "/out:$exe" $sources
    if ($LASTEXITCODE -ne 0) { throw 'Diagnostic pipe compilation failed.' }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw 'Diagnostic pipe tests failed.' }
} finally {
    Remove-Item -LiteralPath $dir -Recurse -Force
}
