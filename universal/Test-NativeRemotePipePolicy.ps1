[CmdletBinding()]
param([string]$OutputPath = (Join-Path $env:TEMP 'NativeRemotePipePolicyTests.exe'))
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw "C# compiler not found: $csc" }
$source = Join-Path $PSScriptRoot 'NativeRemotePipePolicyTests.cs'
if (-not (Test-Path -LiteralPath $source)) { throw "Required source file missing: $source" }
$fullOutput = [System.IO.Path]::GetFullPath($OutputPath)
New-Item -ItemType Directory -Path (Split-Path -Parent $fullOutput) -Force | Out-Null
& $csc /nologo /target:exe /platform:x64 /main:NativeRemotePipePolicyTests /reference:System.Core.dll /reference:System.Security.dll "/out:$fullOutput" $source
if ($LASTEXITCODE -ne 0) { throw 'Native remote-pipe policy test compilation failed.' }
Get-FileHash -LiteralPath $fullOutput -Algorithm SHA256
& $fullOutput
if ($LASTEXITCODE -ne 0) { throw 'Native remote-pipe policy tests failed.' }
Write-Output 'NATIVE_REMOTE_PIPE_POLICY_TESTS_PASS'
