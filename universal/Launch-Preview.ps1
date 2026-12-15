$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
$log = Join-Path $PSScriptRoot 'installer.log'
try {
    Add-Content -LiteralPath $log -Value ("{0:o} Launcher started" -f (Get-Date))
    & (Join-Path $PSScriptRoot 'Universal-GUI.ps1')
} catch {
    $message = $_ | Out-String
    try { Add-Content -LiteralPath $log -Value $message } catch {}
    [void][Windows.Forms.MessageBox]::Show("Startup failed / خطای راه‌اندازی`n$message`n$log",'Universal V4','OK','Error')
    exit 1
}
