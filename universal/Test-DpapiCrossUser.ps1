[CmdletBinding()]
param([Parameter(Mandatory)][string]$TestExecutable)
$ErrorActionPreference = 'Stop'
$exe = (Resolve-Path -LiteralPath $TestExecutable).Path
$shared = Join-Path $env:RUNNER_TEMP ("dpapi-cross-user-" + [Guid]::NewGuid().ToString('N'))
$user = "DpapiProbe" + [Guid]::NewGuid().ToString('N').Substring(0,8)
$passwordText = "Aa9!" + [Guid]::NewGuid().ToString('N') + "zZ"
$password = ConvertTo-SecureString $passwordText -AsPlainText -Force
$created = $false
try {
    New-Item -ItemType Directory -Path $shared -Force | Out-Null
    & icacls.exe $shared /grant '*S-1-5-32-545:(OI)(CI)R' /T /C | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Could not grant read access to isolated DPAPI test fixtures.' }
    & net.exe user $user $passwordText /add /y | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Could not create temporary standard Windows user.' }
    $created = $true
    & $exe '--cross-user-prepare' $shared
    if ($LASTEXITCODE -ne 0) { throw 'Current-user DPAPI fixture preparation failed.' }
    & $exe '--same-user-probe' $shared
    if ($LASTEXITCODE -ne 0) { throw 'Same-user DPAPI restart persistence failed.' }
    $credential = New-Object System.Management.Automation.PSCredential($user,$password)
    $arguments = '--cross-user-probe "' + $shared + '"'
    $process = Start-Process -FilePath $exe -ArgumentList $arguments -Credential $credential -LoadUserProfile -WindowStyle Hidden -Wait -PassThru
    if ($process.ExitCode -ne 0) { throw "Cross-user DPAPI probe failed with exit code $($process.ExitCode)." }
    Write-Output 'DPAPI_CROSS_WINDOWS_USER_ISOLATION_PASS'
}
finally {
    if ($created) {
        & net.exe user $user /delete | Out-Null
    }
    if (Test-Path -LiteralPath $shared) { Remove-Item -LiteralPath $shared -Recurse -Force }
    $passwordText = $null
    $password = $null
}
