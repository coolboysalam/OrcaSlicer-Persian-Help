$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/HelperCommunication.ps1"
foreach ($language in @('en','fa')) {
    foreach ($code in @(0,2,5,50,1223,999)) {
        $r = Get-HelperResult -ExitCode $code -Language $language
        if ($r.Success -ne ($code -eq 0) -or $r.Cancelled -ne ($code -eq 1223) -or [string]::IsNullOrWhiteSpace($r.Message)) { throw "Invalid result: $code" }
    }
}
foreach ($operation in @('install','restore')) {
    $a = @(Get-HelperArguments -Operation $operation)
    if ($a.Count -ne 2 -or $a[0] -ne $operation -or $a[1] -ne 'desktop-default') { throw 'Invalid command contract' }
}
Write-Output 'HELPER_COMMUNICATION_PASS'
