param([switch]$SelfTest,[switch]$Beta6Prototype)
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'
function Write-DiagnosticLog([string]$Message) {
    if ($SelfTest -and -not $script:testLogDir) { return }
    try {
        $dir = if ($SelfTest) { $script:testLogDir } else { Join-Path $env:LOCALAPPDATA 'OrcaPersianHelpDiagnosticLogs' }
        [void](New-Item -ItemType Directory -Path $dir -Force)
        $file = Join-Path $dir 'diagnostic.log'
        if ((Test-Path -LiteralPath $file) -and (Get-Item -LiteralPath $file).Length -gt 1MB) {
            Move-Item -LiteralPath $file -Destination "$file.1" -Force
        }
        Add-Content -LiteralPath $file -Encoding UTF8 -Value ("{0:o} {1}" -f (Get-Date),($Message -replace '[\r\n]+',' '))
    } catch {}
}
Write-DiagnosticLog 'Diagnostic startup'
trap {
    Write-DiagnosticLog $_.Exception.Message
    [void][Windows.Forms.MessageBox]::Show($_.Exception.Message,'Diagnostic startup error')
    exit 1
}
$form = New-Object Windows.Forms.Form
$form.Text = 'OrcaSlicer Persian Help V4 Beta 5 Diagnostic'
$form.ClientSize = New-Object Drawing.Size(850,450)
$form.StartPosition = 'CenterScreen'
$form.Font = New-Object Drawing.Font('Segoe UI',10)
$form.BackColor = [Drawing.Color]::FromArgb(245,247,250)
$form.ClientSize = New-Object Drawing.Size(850,580)
$form.MinimumSize = $form.Size
$script:items = @()
$script:settings = 'HKCU:\Software\OrcaPersianHelpDiagnostic'
$lang = New-Object Windows.Forms.ComboBox
$lang.SetBounds(680,15,150,30)
$lang.DropDownStyle = 'DropDownList'
[void]$lang.Items.AddRange(@('English','فارسی'))
$heading = New-Object Windows.Forms.Label
$heading.SetBounds(15,15,650,55)
$heading.Font = New-Object Drawing.Font('Segoe UI',12,[Drawing.FontStyle]::Bold)
$scan = New-Object Windows.Forms.Button
$scan.SetBounds(15,75,150,35)
$output = New-Object Windows.Forms.TextBox
$output.SetBounds(15,120,820,390)
$output.Multiline = $true
$output.ReadOnly = $true
$output.ScrollBars = 'Both'
$credit = New-Object Windows.Forms.Label
$credit.SetBounds(15,520,820,25)
$link = New-Object Windows.Forms.LinkLabel
$link.SetBounds(15,545,820,25)
$link.Text = 'https://github.com/coolboysalam/OrcaSlicer-Persian-Help'
$link.Add_LinkClicked({ Start-Process $link.Text })
$form.Controls.AddRange(@($lang,$heading,$scan,$output,$credit,$link))
if ($Beta6Prototype) {
    . "$PSScriptRoot/HelperCommunication.ps1"
    $form.Text = 'OrcaSlicer Persian Help V4 Beta 6 Prototype'
    $install = New-Object Windows.Forms.Button
    $restore = New-Object Windows.Forms.Button
    $install.SetBounds(180,75,150,35)
    $restore.SetBounds(345,75,150,35)
    $install.Enabled = $false
    $restore.Enabled = $false
    $form.Controls.AddRange(@($install,$restore))
}
function Set-Language {
    $fa = $lang.SelectedIndex -eq 1
    $heading.Text = if ($fa) { 'نسخه تشخیصی بتا ۵ — فقط خواندنی؛ نصب و بازیابی غیرفعال است' } else { 'Beta 5 Diagnostic — read-only; install and restore disabled' }
    if ($Beta6Prototype) {
        $heading.Text = if ($fa) {'بتا ۶ آزمایشی — موتور نصب هنوز فعال نیست'} else {'Beta 6 prototype — installation engine disabled'}
        $install.Text = if ($fa) {'نصب فارسی‌ساز'} else {'Install'}
        $restore.Text = if ($fa) {'بازیابی'} else {'Restore'}
    }
    $scan.Text = if ($fa) { 'شناسایی' } else { 'Detect' }
    $credit.Text = if ($fa) { 'تهیه و توسعه: امید طاهری' } else { 'Prepared and maintained by: Omid Taheri' }
}
function Get-Text($en,$faText) {
    if ($lang.SelectedIndex -eq 1) { return $faText }; return $en
}
function Show-Installations {
    $lines = @()
    $manifestPath = Join-Path $PSScriptRoot 'manifest.json'
    if ($SelfTest -and -not $script:fixtureManifest) { return }
    if ($SelfTest) { $manifestPath = $script:fixtureManifest }
    try {
        $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
        foreach ($d in $script:items) {
            $lines += "$(Get-Text 'Version' 'نسخه'): $($d.ProductVersion)"
            $lines += "$(Get-Text 'Installation type' 'نوع نصب'): $($d.InstallationType)"
            $lines += "$(Get-Text 'Package status' 'وضعیت بسته'): $($d.Status)"
            $lines += "$(Get-Text 'Path' 'مسیر'): $($d.InstallDir)"
            if ($d.InstallationType -eq 'store') { $lines += (Get-Text 'Store: unsupported for installation' 'نسخه فروشگاه: نصب پشتیبانی نمی‌شود'); $lines += ''; continue }
            $entry = $null
            if ($d.Version) { $entry = $manifest.versions.PSObject.Properties[$d.Version] }
            $target = Join-Path $d.InstallDir 'resources/i18n/en/OrcaSlicer.mo'
            if ($entry) { $lines += "$(Get-Text 'Available translated keys' 'تعداد کلیدهای ترجمه بسته'): $($entry.Value.translatedHelpKeys)" }
            try {
                $hash = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash
                $release = Get-Text 'Unknown / different catalog' 'ناشناخته یا کاتالوگ متفاوت'
                if ($entry) {
                    if ($hash -eq $entry.Value.sha256) { $release = $entry.Value.catalogRelease }
                    foreach ($legacy in @($entry.Value.knownLegacyCatalogs)) { if ($legacy -and $hash -eq $legacy.sha256) { $release = $legacy.release } }
                }
                $lines += "$(Get-Text 'Catalog release' 'نسخه کاتالوگ'): $release"
                $lines += "SHA-256: $hash"
                if ($d.Version) {
                    $backup = "$target.universal-$($d.Version).previous"
                    $side = "$backup.sha256"
                    $state = Get-Text 'Missing' 'موجود نیست'
                    if ((Test-Path -LiteralPath $backup) -or (Test-Path -LiteralPath $side)) {
                        $state = Get-Text 'Incomplete / invalid' 'ناقص یا نامعتبر'
                        if ((Test-Path -LiteralPath $backup -PathType Leaf) -and (Test-Path -LiteralPath $side -PathType Leaf)) {
                            $expected = (Get-Content -LiteralPath $side -Raw).Trim()
                            if ($expected -match '^[0-9a-fA-F]{64}$' -and (Get-FileHash -LiteralPath $backup -Algorithm SHA256).Hash -eq $expected) { $state = Get-Text 'Verified' 'تأیید شده' }
                        }
                    }
                    $lines += "$(Get-Text 'Backup' 'پشتیبان'): $state"
                }
            } catch { $lines += "$(Get-Text 'Catalog/backup unavailable' 'کاتالوگ یا پشتیبان قابل بررسی نیست'): $($_.Exception.Message)" }
            $lines += ''
        }
        if (-not $lines.Count) { $lines += (Get-Text 'No installation detected' 'نسخه‌ای شناسایی نشد') }
        $output.Text = $lines -join [Environment]::NewLine
    } catch { Write-DiagnosticLog $_.Exception.Message; $output.Text = $_.Exception.Message }
}
function Scan-Installations {
    try { $script:items = @(& "$PSScriptRoot/Detect-OrcaSlicer.ps1"); Show-Installations }
    catch { Write-DiagnosticLog $_.Exception.Message; $output.Text = $_.Exception.Message }
}
function Save-Language([string]$value) {
    if ($value -notin @('en','fa')) { throw 'Invalid language' }
    [void](New-Item -Path $script:settings -Force)
    Set-ItemProperty -Path $script:settings -Name Language -Value $value
}
function Read-Language {
    $saved = Get-ItemProperty -Path $script:settings -Name Language -ErrorAction SilentlyContinue
    if ($saved.Language -eq 'fa') { return 'fa' }; return 'en'
}
$lang.Add_SelectedIndexChanged({
    Set-Language
    if (-not $SelfTest) {
        try {
            Save-Language $(if ($lang.SelectedIndex -eq 1) {'fa'} else {'en'})
        } catch {}
        Show-Installations
    }
})
$scan.Add_Click({ Scan-Installations })
if (-not $SelfTest) {
    if ((Read-Language) -eq 'fa') { $lang.SelectedIndex = 1 } else { $lang.SelectedIndex = 0 }
} else { $lang.SelectedIndex = 0 }
if ($SelfTest) {
    $lang.SelectedIndex = 1
    if ($scan.Text -ne 'شناسایی' -or -not $output.ReadOnly) { throw 'Diagnostic GUI test failed' }
    if ($Beta6Prototype) {
        if ($install.Enabled -or $restore.Enabled) { throw 'Prototype must remain disabled' }
        foreach ($operation in @('install','restore')) {
            foreach ($language in @('en','fa')) {
                $result = Invoke-HelperOperation -Operation $operation -Language $language
                if ($result.Success -or $result.ExitCode -ne 50) { throw 'Disabled bridge failed' }
            }
        }
        Write-Output 'BETA6_GUI_GATE_PASS'
    }
    $fixture = Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid().ToString())
    try {
        $dir = Join-Path $fixture 'resources/i18n/en'
        [void](New-Item -ItemType Directory -Path $dir -Force)
        $target = Join-Path $dir 'OrcaSlicer.mo'
        [IO.File]::WriteAllText($target,'test catalog')
        $hash = (Get-FileHash -LiteralPath $target).Hash
        $script:fixtureManifest = Join-Path $fixture 'manifest.json'
        @{versions=@{'2.5.3'=@{sha256=$hash;catalogRelease='Universal V4';translatedHelpKeys=782}}} | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $script:fixtureManifest
        $script:items = @([pscustomobject]@{Version='2.5.3';ProductVersion='2.5.3';InstallationType='desktop';Status='beta-test';InstallDir=$fixture})
        $lang.SelectedIndex = 0
        Show-Installations
        if ($output.Text -notmatch 'Catalog release: Universal V4' -or $output.Text -notmatch 'Backup: Missing' -or $output.Text -notmatch '782') { throw 'Catalog fixture failed' }
        $backup = "$target.universal-2.5.3.previous"
        Copy-Item -LiteralPath $target -Destination $backup
        Show-Installations
        if ($output.Text -notmatch 'Backup: Incomplete / invalid') { throw 'Incomplete backup fixture failed' }
        Set-Content -LiteralPath "$backup.sha256" -Value $hash
        Show-Installations
        if ($output.Text -notmatch 'Backup: Verified') { throw 'Verified backup fixture failed' }
        [IO.File]::WriteAllText($backup,'corrupted')
        [IO.File]::WriteAllText($target,'different')
        Show-Installations
        if ($output.Text -notmatch 'Backup: Incomplete / invalid' -or $output.Text -notmatch 'Unknown / different catalog') { throw 'Corrupt fixture failed' }
        $lang.SelectedIndex = 1
        Show-Installations
        if ($output.Text -notmatch 'نسخه کاتالوگ' -or $output.Text -notmatch 'ناقص یا نامعتبر') { throw 'Persian fixture failed' }
        Write-Output 'DIAGNOSTIC_CATALOG_REGRESSION_PASS'
        $script:testLogDir = Join-Path $fixture 'logs'
        Write-DiagnosticLog "آزمایش گزارش"
        $logFile = Join-Path $script:testLogDir 'diagnostic.log'
        if ((Get-Content -LiteralPath $logFile -Raw -Encoding UTF8) -notmatch 'آزمایش گزارش') { throw 'UTF8 logging failed' }
        [IO.File]::WriteAllBytes($logFile,(New-Object byte[] (1MB+1)))
        Write-DiagnosticLog 'rotation test'
        if (-not (Test-Path -LiteralPath "$logFile.1") -or (Get-Content -LiteralPath $logFile -Raw) -notmatch 'rotation test') { throw 'Log rotation failed' }
        $script:settings = 'HKCU:\Software\OrcaPersianHelpDiagnosticTest-' + [Guid]::NewGuid().ToString()
        try {
            if ((Read-Language) -ne 'en') { throw 'Default language failed' }
            Save-Language 'fa'
            if ((Read-Language) -ne 'fa') { throw 'Persian persistence failed' }
            Save-Language 'en'
            if ((Read-Language) -ne 'en') { throw 'English persistence failed' }
        } finally { Remove-Item -LiteralPath $script:settings -Force -ErrorAction SilentlyContinue }
        Write-Output 'DIAGNOSTIC_SETTINGS_LOGGING_PASS'
    } finally { Remove-Item -LiteralPath $fixture -Recurse -Force -ErrorAction SilentlyContinue }
    $form.Dispose()
    Write-Output 'DIAGNOSTIC_GUI_PASS'
    return
}
Scan-Installations
Write-DiagnosticLog "GUI ready; detected $($script:items.Count) installations"
[void]$form.ShowDialog()
Write-DiagnosticLog "GUI closed"
$form.Dispose()
