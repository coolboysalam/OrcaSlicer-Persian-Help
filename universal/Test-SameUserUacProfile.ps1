[CmdletBinding()]
param([Parameter(Mandatory)][string]$TestExecutable)
$ErrorActionPreference = 'Stop'
$exe = (Resolve-Path -LiteralPath $TestExecutable).Path
$temp = Join-Path $env:TEMP ("oph-uac-profile-" + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temp -Force | Out-Null
$baseline = Join-Path $temp 'baseline.txt'
$elevated = Join-Path $temp 'elevated.txt'
try {
    & $exe '--same-user-profile-probe' $baseline
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $baseline)) {
        throw 'Non-elevated DPAPI profile probe failed.'
    }

    $argumentLine = '--same-user-profile-probe "' + $elevated + '"'
    try {
        $process = Start-Process -FilePath $exe -ArgumentList $argumentLine -Verb RunAs -Wait -PassThru
    }
    catch [System.ComponentModel.Win32Exception] {
        if ($_.Exception.NativeErrorCode -eq 1223) {
            Write-Output 'UAC_PROFILE_TEST_CANCELLED_BY_USER'
            exit 1223
        }
        throw
    }

    if ($process.ExitCode -ne 0) { throw "Elevated diagnostic exited with code $($process.ExitCode)." }
    if (-not (Test-Path -LiteralPath $elevated)) { throw 'Elevated diagnostic did not produce its result.' }

    function Read-ProbeReport([string]$Path) {
        $values = @{}
        foreach ($line in Get-Content -LiteralPath $Path) {
            $separator = $line.IndexOf('=')
            if ($separator -le 0) { throw "Invalid diagnostic report line in $Path" }
            $name = $line.Substring(0, $separator)
            $value = $line.Substring($separator + 1)
            $values[$name] = $value
        }
        return $values
    }
    # Do not use ConvertFrom-StringData: it treats backslashes in Windows paths
    # as escape sequences (for example, \U in C:\Users).
    $before = Read-ProbeReport $baseline
    $after = Read-ProbeReport $elevated
    foreach ($field in @('UserSid','UserProfile','LocalAppData','KeyId')) {
        if ([string]::IsNullOrWhiteSpace($before[$field]) -or
            -not [string]::Equals($before[$field], $after[$field], [StringComparison]::OrdinalIgnoreCase)) {
            throw "Same-user UAC profile continuity failed for $field."
        }
    }

    Write-Output 'SAME_USER_UAC_PROFILE_AND_DPAPI_CONTINUITY_PASS'
    Write-Output ("User SID: " + $after.UserSid)
    Write-Output ("Profile: " + $after.UserProfile)
    Write-Output ("LocalAppData: " + $after.LocalAppData)
    Write-Output 'DPAPI key identity matched across non-elevated and elevated same-user processes.'
}
finally {
    if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp -Recurse -Force }
}
