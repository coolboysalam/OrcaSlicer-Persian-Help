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

foreach ($language in @('en','fa')) {
    $cancel = New-Object System.ComponentModel.Win32Exception(1223)
    $wrapped = New-Object System.Exception('Wrapped launch failure',$cancel)
    foreach ($exception in @($cancel,$wrapped)) {
        $result = Get-HelperLaunchFailure -Exception $exception -Language $language
        if (-not $result.Cancelled -or $result.Success -or $result.ExitCode -ne 1223) { throw 'Cancellation mapping failed' }
    }
    $denied = Get-HelperLaunchFailure -Exception (New-Object System.ComponentModel.Win32Exception(5)) -Language $language
    if ($denied.Cancelled -or $denied.Success -or $denied.ExitCode -ne 5) { throw 'Access denial mapping failed' }
    $unknown = Get-HelperLaunchFailure -Exception (New-Object System.Exception('Unknown')) -Language $language
    if ($unknown.Cancelled -or $unknown.Success -or $unknown.ExitCode -ne -1) { throw 'Unknown failure mapping failed' }
}
Write-Output 'UAC_EXCEPTION_MAPPING_PASS'
