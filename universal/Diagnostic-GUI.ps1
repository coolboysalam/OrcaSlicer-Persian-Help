param([switch]$SelfTest)
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'
$form = New-Object Windows.Forms.Form
$form.Text = 'OrcaSlicer Persian Help V4 Beta 5 Diagnostic'
$form.ClientSize = New-Object Drawing.Size(850,450)
$form.StartPosition = 'CenterScreen'
$lang = New-Object Windows.Forms.ComboBox
$lang.SetBounds(680,15,150,30)
$lang.DropDownStyle = 'DropDownList'
[void]$lang.Items.AddRange(@('English','فارسی'))
$heading = New-Object Windows.Forms.Label
$heading.SetBounds(15,15,650,55)
$scan = New-Object Windows.Forms.Button
$scan.SetBounds(15,75,150,35)
$output = New-Object Windows.Forms.TextBox
$output.SetBounds(15,120,820,260)
$output.Multiline = $true
$output.ReadOnly = $true
$output.ScrollBars = 'Both'
$credit = New-Object Windows.Forms.Label
$credit.SetBounds(15,390,820,25)
$link = New-Object Windows.Forms.LinkLabel
$link.SetBounds(15,415,820,25)
$link.Text = 'https://github.com/coolboysalam/OrcaSlicer-Persian-Help'
$link.Add_LinkClicked({ Start-Process $link.Text })
$form.Controls.AddRange(@($lang,$heading,$scan,$output,$credit,$link))
function Set-Language {
    $fa = $lang.SelectedIndex -eq 1
    $heading.Text = if ($fa) { 'نسخه تشخیصی بتا ۵ — فقط خواندنی؛ نصب و بازیابی غیرفعال است' } else { 'Beta 5 Diagnostic — read-only; install and restore disabled' }
    $scan.Text = if ($fa) { 'شناسایی' } else { 'Detect' }
    $credit.Text = if ($fa) { 'تهیه و توسعه: امید طاهری' } else { 'Prepared and maintained by: Omid Taheri' }
}
function Scan-Installations {
    try {
        $items = @(& "$PSScriptRoot/Detect-OrcaSlicer.ps1")
        $output.Text = ($items | Select-Object ProductVersion,InstallationType,Status,InstallDir | Format-List | Out-String)
    } catch { $output.Text = $_.Exception.Message }
}
$lang.Add_SelectedIndexChanged({ Set-Language })
$scan.Add_Click({ Scan-Installations })
$lang.SelectedIndex = 0
if ($SelfTest) {
    $lang.SelectedIndex = 1
    if ($scan.Text -ne 'شناسایی' -or -not $output.ReadOnly) { throw 'Diagnostic GUI test failed' }
    $form.Dispose()
    Write-Output 'DIAGNOSTIC_GUI_PASS'
    return
}
Scan-Installations
[void]$form.ShowDialog()
$form.Dispose()
