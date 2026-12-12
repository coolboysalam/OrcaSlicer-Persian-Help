param([Parameter(Mandatory)][string]$HelperPath)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/HelperCommunication.ps1"
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
try {
    $principal = New-Object Security.Principal.WindowsPrincipal($identity)
    $expected = if ($principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { 50 } else { 5 }
} finally { $identity.Dispose() }
foreach ($operation in @('install','restore')) {
    $arguments = @(Get-HelperArguments -Operation $operation)
    $p = Start-Process -FilePath $HelperPath -ArgumentList $arguments -Wait -PassThru
    try {
        if ($p.ExitCode -ne $expected) { throw "Unexpected helper exit: $($p.ExitCode)" }
        foreach ($language in @('en','fa')) {
            $result = Get-HelperResult -ExitCode $p.ExitCode -Language $language
            if ($result.Success -or $result.Cancelled -or -not $result.Message) { throw 'Invalid result mapping' }
        }
    } finally { $p.Dispose() }
}
$p = Start-Process -FilePath $HelperPath -ArgumentList @('install','invalid-selector') -Wait -PassThru
try { if ($p.ExitCode -ne 2) { throw 'Invalid command was not rejected' } } finally { $p.Dispose() }
Write-Output 'STANDALONE_HELPER_PROCESS_PASS'
