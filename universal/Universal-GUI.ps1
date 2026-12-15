param([switch]$SelfTest)
# Windows Forms bilingual installer shell; installation remains gated by manifest.
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'
$form = New-Object Windows.Forms.Form
$form.Text = 'OrcaSlicer Persian Help Universal V4'
$form.ClientSize = New-Object Drawing.Size(820,570)
$form.FormBorderStyle = 'FixedDialog'
$form.MaximizeBox = $false
$form.Font = New-Object Drawing.Font('Segoe UI',10)
$form.BackColor = [Drawing.Color]::FromArgb(245,247,250)
$heading = New-Object Windows.Forms.Label
$heading.SetBounds(20,15,590,35)
$heading.Font = New-Object Drawing.Font('Segoe UI',18,[Drawing.FontStyle]::Bold)
$heading.Text = 'OrcaSlicer Persian Help'
$versionLabel = New-Object Windows.Forms.Label
$versionLabel.SetBounds(22,52,580,25)
$versionLabel.Text = 'Universal V4 Beta 4'
$statusLabel = New-Object Windows.Forms.Label
$statusLabel.SetBounds(20,255,780,48)
$statusLabel.AutoEllipsis = $true
$progress = New-Object Windows.Forms.ProgressBar
$progress.SetBounds(20,350,780,12)
$progress.Style = 'Continuous'
$form.Controls.AddRange(@($heading,$versionLabel,$statusLabel,$progress))
$form.StartPosition = 'CenterScreen'
$lang = New-Object Windows.Forms.ComboBox
$lang.DropDownStyle = 'DropDownList'
[void]$lang.Items.AddRange(@('English','فارسی'))
$lang.SetBounds(650,20,150,30)
$list = New-Object Windows.Forms.ListBox
$list.SetBounds(20,90,780,150)
$log = New-Object Windows.Forms.TextBox
$log.Multiline = $true
$log.ReadOnly = $true
$log.ScrollBars = 'Vertical'
$log.SetBounds(20,375,780,120)
$buttons = @{}
$i = 0
foreach ($key in @('scan','browse','install','restore','updates','mock')) {
    $b = New-Object Windows.Forms.Button
    $b.SetBounds((20+130*$i),305,125,36)
    $b.FlatStyle = 'Flat'
    $b.BackColor = [Drawing.Color]::White
    if ($key -eq 'install') {
        $b.BackColor = [Drawing.Color]::FromArgb(25,105,175)
        $b.ForeColor = [Drawing.Color]::White
    }
    $buttons[$key] = $b
    $form.Controls.Add($b)
    $i++
}
$credit = New-Object Windows.Forms.Label
$credit.SetBounds(20,505,780,22)
$credit.Text = 'Prepared and maintained by: Omid Taheri'
$link = New-Object Windows.Forms.LinkLabel
$link.SetBounds(20,530,780,24)
$link.Text = 'https://github.com/coolboysalam/OrcaSlicer-Persian-Help'
$link.Add_LinkClicked({
    try {
        # Open through the unelevated desktop shell where available.
        $shell = New-Object -ComObject Shell.Application
        $shell.ShellExecute('https://github.com/coolboysalam/OrcaSlicer-Persian-Help','','','open',1)
    } catch { $log.AppendText("GitHub: $($link.Text)`r`n") }
})
$form.Controls.AddRange(@($lang,$list,$log,$credit,$link))
$script:found = @()
# Keep diagnostic logs in the protected installer directory, not an elevated user-selected path.
function Write-InstallerLog([string]$message) {
    $log.AppendText($message + "`r`n")
    if ($SelfTest) { return }
    try {
        $path = Join-Path $PSScriptRoot 'installer.log'
        if ((Test-Path -LiteralPath $path) -and (Get-Item -LiteralPath $path).Length -gt 1048576) {
            Move-Item -LiteralPath $path -Destination "$path.1" -Force
        }
        $line = "[{0}] {1}" -f [DateTimeOffset]::Now.ToString('o'), ($message -replace '[\r\n]+',' | ')
        [IO.File]::AppendAllText($path,$line + [Environment]::NewLine,(New-Object Text.UTF8Encoding($false)))
    } catch { $log.AppendText("Diagnostic log could not be saved.`r`n") }
}
# Store only a validated language preference; never load executable settings.
function Get-PreferredLanguage {
    try {
        $value = Get-ItemPropertyValue -LiteralPath 'HKCU:\Software\OrcaPersianHelpUniversal' -Name Language -ErrorAction Stop
        if ($value -eq 'fa') { return 1 }
    } catch {}
    return 0
}
function Save-PreferredLanguage {
    if ($SelfTest) { return }
    try {
        $key = 'HKCU:\Software\OrcaPersianHelpUniversal'
        New-Item -Path $key -Force | Out-Null
        $value = if ($lang.SelectedIndex -eq 1) { 'fa' } else { 'en' }
        New-ItemProperty -LiteralPath $key -Name Language -Value $value -PropertyType String -Force | Out-Null
    } catch { $log.AppendText("Language preference could not be saved.`r`n") }
}
function Refresh-List([string]$dir) {
    $list.Items.Clear()
    if ($dir) { $script:found = @(& "$PSScriptRoot/Detect-OrcaSlicer.ps1" -InstallDir $dir) }
    else { $script:found = @(& "$PSScriptRoot/Detect-OrcaSlicer.ps1") }
    foreach ($d in $script:found) { [void]$list.Items.Add("$($d.ProductVersion) | $($d.Status) | $($d.InstallDir)") }
    if ($list.Items.Count) {
        $index = 0
        for ($j=0; $j -lt $script:found.Count; $j++) {
            if ($script:found[$j].InstallationType -eq 'desktop' -and $script:found[$j].Version) { $index = $j; break }
        }
        $list.SelectedIndex = $index
    }
    else { $log.AppendText("No installation found / نصب پیدا نشد`r`n") }
}
function Set-Language {
    $fa = $lang.SelectedIndex -eq 1
    $labels = if ($fa) { @('شناسایی','انتخاب مسیر','نصب','بازیابی','بررسی نسخه‌ها','تست ارتباط آزمایشی') } else { @('Detect','Browse','Install','Restore','Check releases','Test Mock Helper') }
    $i = 0
    foreach ($key in @('scan','browse','install','restore','updates','mock')) { $buttons[$key].Text = $labels[$i]; $i++ }
    # Avoid recreating the visible WinForms window handle during language changes.
    $rtl = if ($fa) { [Windows.Forms.RightToLeft]::Yes } else { [Windows.Forms.RightToLeft]::No }
    # Keep control handles and layout stable when switching languages.
    $heading.Text = if ($fa) { 'فارسی‌ساز راهنمای OrcaSlicer' } else { 'OrcaSlicer Persian Help' }
    Update-ActionButtons
    $credit.Text = if ($fa) { 'تهیه و توسعه: امید طاهری' } else { 'Prepared and maintained by: Omid Taheri' }
    $form.Text = if ($fa) { 'فارسی‌ساز راهنمای OrcaSlicer - Universal V4' } else { 'OrcaSlicer Persian Help Universal V4' }
}
function Assert-CatalogWritable([string]$dir) {
    $target = Join-Path $dir 'resources/i18n/en/OrcaSlicer.mo'
    if (-not (Test-Path -LiteralPath $target -PathType Leaf)) { throw 'English catalog not found.' }
    $probe = Join-Path (Split-Path $target -Parent) ('.universal-access-' + [guid]::NewGuid().ToString('N'))
    try {
        $stream = [IO.File]::Open($probe,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
        $stream.Dispose()
    } catch [UnauthorizedAccessException] {
        throw 'Protected directory. Administrator access required. / مسیر محافظت شده است؛ دسترسی مدیر لازم است.'
    } finally {
        if (Test-Path -LiteralPath $probe) { Remove-Item -LiteralPath $probe -ErrorAction SilentlyContinue }
    }
}
function Invoke-Catalog([bool]$restore) {
    # Legacy path-based install/restore is intentionally blocked. The
    # privileged helper is not production-approved and must remain fail-closed.
    Write-InstallerLog "BLOCKED: legacy catalog operation is disabled pending signed helper integration."
    return
    try {
        if ($list.SelectedIndex -lt 0) { throw 'Select an installation / یک نصب را انتخاب کنید' }
        $d = $script:found[$list.SelectedIndex]
        if (-not $restore -and $d.Status -notin @('ready','beta-test')) { throw 'Package not approved / بسته هنوز تایید نشده است' }
        $info = Get-CatalogState $d
        $message = if ($restore) { 'Restore the first saved catalog? It may contain an older translation. / بازیابی نخستین فایل پشتیبان؟ ممکن است شامل ترجمه قدیمی باشد.' } else { 'Install Persian help? The current catalog will be backed up on first install. / نصب راهنمای فارسی؟ فایل فعلی در نخستین نصب پشتیبان‌گیری می‌شود.' }
        $answer = [Windows.Forms.MessageBox]::Show("$message`n$($d.InstallDir)",'Universal V4','YesNo','Question')
        if ($answer -ne 'Yes') { return }
        $operation = if ($restore) { 'RESTORE' } else { 'INSTALL' }
        Write-InstallerLog "$operation START version=$($d.Version) path=$($d.InstallDir)"
        $progress.Value = 20
        $progress.Refresh()
        Assert-CatalogWritable $d.InstallDir
        $progress.Value = 50
        $progress.Refresh()
        $result = & "$PSScriptRoot/Install-Universal.ps1" -InstallDir $d.InstallDir -RestorePrevious:$restore -AllowBeta
        $progress.Value = 100
        Write-InstallerLog ($result | Out-String).Trim()
        $info = Get-CatalogState $d
        Write-InstallerLog "$operation SUCCESS version=$($d.Version) catalog=$($info.State) backup=$($info.BackupState)"
        $log.AppendText("Backup: $($info.BackupState) | $($info.BackupPath)`r`n")
        Update-ActionButtons
    } catch { $progress.Value = 0; Write-InstallerLog "CATALOG ERROR: $($_.Exception.Message)" }
}
function Get-CatalogState($d) {
    $target = Join-Path $d.InstallDir 'resources/i18n/en/OrcaSlicer.mo'
    $backup = "$target.universal-$($d.Version).previous"
    $hash = $null
    $helpCount = $null
    $installedRelease = $null
    $validation = 'unknown'
    $state = 'unknown'
    $backupState = 'missing'
    try {
        $manifest = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'manifest.json') -Raw | ConvertFrom-Json
        $entry = $manifest.versions.PSObject.Properties[$d.Version]
        if ($entry) {
            $helpCount = $entry.Value.translatedHelpKeys
            $validation = $entry.Value.validation
        }
        if (Test-Path -LiteralPath $target -PathType Leaf) {
            $hash = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash
            if ($entry -and $entry.Value.status -in @('ready','beta-test') -and $hash -eq $entry.Value.sha256) { $state = 'installed'; $installedRelease = $entry.Value.catalogRelease }
            else {
                $state = 'different-catalog'
                if ($entry) {
                    $matches = @($entry.Value.knownLegacyCatalogs | Where-Object { $_ -and $_.sha256 -eq $hash })
                    if ($matches.Count -eq 1) { $installedRelease = $matches[0].release }
                }
            }
        } else { $state = 'missing-catalog' }
        if ((Test-Path -LiteralPath "$backup.sha256" -PathType Leaf) -and -not (Test-Path -LiteralPath $backup -PathType Leaf)) { $backupState = 'invalid' }
        if (Test-Path -LiteralPath $backup -PathType Leaf) {
            $backupState = 'unverified'
            if (Test-Path -LiteralPath "$backup.sha256" -PathType Leaf) {
                $expected = (Get-Content -LiteralPath "$backup.sha256" -Raw).Trim()
                if ($expected -match '^[a-fA-F0-9]{64}$' -and (Get-FileHash -LiteralPath $backup -Algorithm SHA256).Hash -eq $expected) {
                    $backupState = 'verified'
                    if ($state -ne 'installed' -and $hash -eq $expected) { $state = 'previous-catalog' }
                } else { $backupState = 'invalid' }
            }
        }
    } catch { $state = 'unknown' }
    [pscustomobject]@{State=$state;BackupState=$backupState;BackupPath=$backup;HelpCount=$helpCount;Validation=$validation;InstalledRelease=$installedRelease}
}
function Update-ActionButtons {
    $selected = if ($list.SelectedIndex -ge 0) { $script:found[$list.SelectedIndex] } else { $null }
    $desktop = ($null -ne $selected -and $selected.InstallationType -eq 'desktop' -and [bool]$selected.Version)
    $buttons.install.Enabled = ($desktop -and $selected.Status -in @('ready','beta-test'))
    $buttons.restore.Enabled = $desktop
    $buttons.updates.Enabled = $desktop
    $fa = $lang.SelectedIndex -eq 1
    $statusLabel.Text = if ($null -eq $selected) {
        if ($fa) { 'یک نسخه را انتخاب کنید' } else { 'Select an installation' }
    } elseif ($selected.InstallationType -eq 'store') {
        if ($fa) { 'نسخه Microsoft Store پشتیبانی نمی‌شود' } else { 'Microsoft Store is not supported (read-only).' }
    } else {
        $info = Get-CatalogState $selected
        $buttons.restore.Enabled = ($desktop -and $info.BackupState -eq 'verified')
        $buttons.install.Enabled = ($buttons.install.Enabled -and $info.State -notin @('installed','unknown','missing-catalog') -and $info.BackupState -in @('missing','verified'))
        if ($fa) {
            $states = @{installed='نصب شده';'different-catalog'='کاتالوگ متفاوت';'previous-catalog'='کاتالوگ قبلی';'missing-catalog'='فایل ناموجود';unknown='نامشخص'}
            $backups = @{verified='معتبر';missing='موجود نیست';unverified='تایید نشده';invalid='نامعتبر'}
            $details = if ($null -ne $info.HelpCount) { "کلیدهای راهنما: $($info.HelpCount) | " + $(if ($info.Validation -eq 'automated-pass') { 'تست خودکار موفق' } else { 'اعتبارسنجی نامشخص' }) } else { 'اطلاعات بسته موجود نیست' }
            $release = if ($info.InstalledRelease) { $info.InstalledRelease } else { 'نامشخص' }
            "OrcaSlicer $($selected.Version) | $($states[$info.State]) | پشتیبان: $($backups[$info.BackupState])`r`n$details | نسخه نصب‌شده: $release"
        } else {
            $details = if ($null -ne $info.HelpCount) { "Help keys: $($info.HelpCount) | Validation: $($info.Validation)" } else { 'Package details unavailable' }
            $release = if ($info.InstalledRelease) { $info.InstalledRelease } else { 'Unknown' }
            "OrcaSlicer $($selected.Version) | $($info.State) | Backup: $($info.BackupState)`r`n$details | Installed: $release"
        }
    }
    # Hard release gate: do not expose legacy direct-write or online-apply actions.
    $buttons.install.Enabled = $false
    $buttons.restore.Enabled = $false
    $buttons.updates.Enabled = $false
    # Explicitly non-privileged diagnostic only; no install/restore arguments exist.
    $buttons.mock.Enabled = (-not $SelfTest -and (Test-Path -LiteralPath (Join-Path $PSScriptRoot 'Invoke-MockHelperGuiTest.ps1') -PathType Leaf))
}
$list.Add_SelectedIndexChanged({ Update-ActionButtons })
Update-ActionButtons
$lang.Add_SelectedIndexChanged({
    try { Set-Language; Save-PreferredLanguage } catch {
        $message = $_ | Out-String
        $log.AppendText($message)
        Write-InstallerLog $message
    }
})
$buttons.scan.Add_Click({ try { Refresh-List } catch { $log.AppendText("$($_.Exception.Message)`r`n") } })
$buttons.browse.Add_Click({
    $dialog = New-Object Windows.Forms.FolderBrowserDialog
    try { if ($dialog.ShowDialog() -eq 'OK') { Refresh-List $dialog.SelectedPath } } catch { $log.AppendText("$($_.Exception.Message)`r`n") } finally { $dialog.Dispose() }
})
$buttons.install.Add_Click({ Invoke-Catalog $false })
$buttons.restore.Add_Click({ Invoke-Catalog $true })
$buttons.mock.Add_Click({
    try {
        $buttons.mock.Enabled = $false
        $statusLabel.Text = if ($lang.SelectedIndex -eq 1) { 'در حال آزمایش ارتباط محلی با Mock Helper...' } else { 'Testing local Mock Helper communication...' }
        $form.Refresh()
        $language = if ($lang.SelectedIndex -eq 1) { 'fa' } else { 'en' }
        $result = & "$PSScriptRoot/Invoke-MockHelperGuiTest.ps1" -Language $language
        foreach ($line in $result.Output) { Write-InstallerLog "$line" }
        Write-InstallerLog $result.Message
        $statusLabel.Text = $result.Message
    } catch {
        Write-InstallerLog "MOCK HELPER GUI TEST FAILED: $($_.Exception.Message)"
        $statusLabel.Text = if ($lang.SelectedIndex -eq 1) { 'آزمایش ارتباط ناموفق بود؛ جزئیات در گزارش ثبت شد.' } else { 'Mock Helper test failed; see diagnostic log.' }
    } finally {
        Update-ActionButtons
    }
})
$buttons.updates.Add_Click({
    Write-InstallerLog "BLOCKED: online apply is disabled pending signed update verification."
    return
    try {
        if ($list.SelectedIndex -lt 0) { throw 'Select an installation / یک نصب را انتخاب کنید' }
        $d = $script:found[$list.SelectedIndex]
        $result = & "$PSScriptRoot/Update-Online.ps1" -InstallDir $d.InstallDir
        Write-InstallerLog "UPDATE CHECK version=$($d.Version): $(($result | Out-String).Trim())"
        if (($result | Out-String) -match '^Available:') {
            if ([Windows.Forms.MessageBox]::Show('Download and install? / دانلود و نصب شود؟','Universal V4','YesNo','Question') -eq 'Yes') {
                Assert-CatalogWritable $d.InstallDir
                $log.AppendText((& "$PSScriptRoot/Update-Online.ps1" -InstallDir $d.InstallDir -Apply | Out-String))
            }
        }
    } catch { $log.AppendText("$($_.Exception.Message)`r`n") }
})
$lang.SelectedIndex = Get-PreferredLanguage
try { Refresh-List } catch { $log.AppendText("$($_.Exception.Message)`r`n") }
if ($SelfTest) {
    $lang.SelectedIndex = 1
    Set-Language
    if ($buttons.install.Text -ne 'نصب') { throw 'Persian language test failed' }
    $lang.SelectedIndex = 0
    Set-Language
    if ($buttons.install.Text -ne 'Install') { throw 'English language test failed' }
    Update-ActionButtons
    if ($buttons.install.Enabled -or $buttons.restore.Enabled -or $buttons.updates.Enabled) {
        throw 'Release gate failed: legacy install, restore, or online apply became enabled.'
    }
    # Exercise the GUI result presentation only; never launch an elevated helper here.
    . "$PSScriptRoot/HelperCommunication.ps1"
    foreach ($language in @('en','fa')) {
        foreach ($code in @(2,5,50,1223)) {
            $result = Get-HelperResult -ExitCode $code -Language $language
            Write-InstallerLog $result.Message
            if ($result.Success -or -not $log.Text.Contains($result.Message)) {
                throw 'Helper result presentation failed.'
            }
        }
    }
    Write-Output 'GUI_HELPER_PRESENTATION_PASS'
    $form.Dispose()
    Write-Output 'Bilingual control smoke test passed.'
    return
}
[void]$form.ShowDialog()
$form.Dispose()
