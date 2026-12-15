[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$CertificateThumbprint,
    [Parameter(Mandatory)][string]$ManifestPath,
    [Parameter(Mandatory)][string]$HelperPath,
    [Parameter(Mandatory)][string]$InstallerPath
)
$ErrorActionPreference = 'Stop'
$thumb = ($CertificateThumbprint -replace '\s','').ToUpperInvariant()
if ($thumb -notmatch '\A[0-9A-F]{40,64}\z') { throw 'Invalid certificate thumbprint.' }
foreach ($path in @($ManifestPath,$HelperPath,$InstallerPath)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Release file missing: $path" }
}
$cert = Get-Item -LiteralPath "Cert:\CurrentUser\My\$thumb" -ErrorAction Stop
if (-not $cert.HasPrivateKey) { throw 'Signing certificate has no accessible private key.' }
$now = [DateTime]::UtcNow
if ($now -lt $cert.NotBefore.ToUniversalTime() -or $now -gt $cert.NotAfter.ToUniversalTime()) {
    throw 'Signing certificate is outside its validity period.'
}
$eku = @($cert.Extensions | Where-Object { $_ -is [Security.Cryptography.X509Certificates.X509EnhancedKeyUsageExtension] } |
    ForEach-Object { $_.EnhancedKeyUsages } | ForEach-Object { $_.Value })
if ('1.3.6.1.5.5.7.3.3' -notin $eku) { throw 'Certificate lacks Code Signing EKU.' }
$rsa = [Security.Cryptography.X509Certificates.RSACertificateExtensions]::GetRSAPrivateKey($cert)
if (-not $rsa -or $rsa.KeySize -lt 3072) { throw 'RSA signing key must be at least 3072 bits.' }
try {
    $manifestBytes = [IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $ManifestPath))
    $signature = $rsa.SignData($manifestBytes,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)
    [IO.File]::WriteAllBytes("$ManifestPath.sig",$signature)
} finally { if ($rsa) { $rsa.Dispose() } }
$signtool = Get-Command signtool.exe -ErrorAction SilentlyContinue
if (-not $signtool) { throw 'Windows SDK signtool.exe is required; no unsigned fallback is permitted.' }
foreach ($file in @($HelperPath,$InstallerPath)) {
    & $signtool.Source sign /sha1 $thumb /s My /fd SHA256 /tr 'http://timestamp.digicert.com' /td SHA256 $file
    if ($LASTEXITCODE -ne 0) { throw "Authenticode signing failed: $file" }
    & $signtool.Source verify /pa /all $file
    if ($LASTEXITCODE -ne 0) { throw "Authenticode verification failed: $file" }
}
Get-FileHash -LiteralPath $ManifestPath -Algorithm SHA256
Get-FileHash -LiteralPath "$ManifestPath.sig" -Algorithm SHA256
Get-FileHash -LiteralPath $HelperPath -Algorithm SHA256
Get-FileHash -LiteralPath $InstallerPath -Algorithm SHA256
Write-Output 'RELEASE_SIGNING_COMPLETE'
