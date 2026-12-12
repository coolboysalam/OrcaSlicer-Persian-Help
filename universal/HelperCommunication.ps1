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
