function Get-HelperResult {
    param([int]$ExitCode, [ValidateSet('en','fa')][string]$Language = 'en')
    $messages = @{
        0 = @('Operation completed.','عملیات انجام شد.')
        2 = @('Invalid helper command.','فرمان نامعتبر است.')
        5 = @('Administrator access required.','دسترسی مدیر لازم است.')
        50 = @('Native helper is not enabled.','موتور جدید هنوز فعال نشده است.')
        1223 = @('Administrator request cancelled.','درخواست دسترسی مدیر لغو شد.')
    }
    $pair = $messages[$ExitCode]
    if ($null -eq $pair) { $pair = @("Helper failed (code $ExitCode).","خطای موتور (کد $ExitCode).") }
    [pscustomobject]@{
        ExitCode = $ExitCode
        Success = ($ExitCode -eq 0)
        Cancelled = ($ExitCode -eq 1223)
        Message = $pair[[int]($Language -eq 'fa')]
    }
}
function Get-HelperArguments {
    param([Parameter(Mandatory)][ValidateSet('install','restore')][string]$Operation)
    @($Operation.ToLowerInvariant(), 'desktop-default')
}

# Translate the actual Windows launch exception, including wrapped exceptions.
# No elevation is initiated by this function.
function Get-HelperLaunchFailure {
    param([Parameter(Mandatory)][System.Exception]$Exception,
          [ValidateSet('en','fa')][string]$Language = 'en')
    $current = $Exception
    while ($null -ne $current) {
        if ($current -is [System.ComponentModel.Win32Exception]) {
            return Get-HelperResult -ExitCode $current.NativeErrorCode -Language $Language
        }
        $current = $current.InnerException
    }
    return Get-HelperResult -ExitCode -1 -Language $Language
}

# Fail-closed GUI bridge. No elevation or executable launch until release approval.
function Invoke-HelperOperation {
    param([Parameter(Mandatory)][ValidateSet('install','restore')][string]$Operation,
          [ValidateSet('en','fa')][string]$Language = 'en')
    $arguments = @(Get-HelperArguments -Operation $Operation)
    if ($arguments.Count -ne 2 -or $arguments[1] -ne 'desktop-default') {
        return Get-HelperResult -ExitCode 2 -Language $Language
    }
    return Get-HelperResult -ExitCode 50 -Language $Language
}
