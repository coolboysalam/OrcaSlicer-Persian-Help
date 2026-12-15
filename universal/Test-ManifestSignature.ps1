[CmdletBinding()]
param([Parameter(Mandatory)][string]$Manifest,[Parameter(Mandatory)][string]$Signature,[Parameter(Mandatory)][string]$TrustedCertificate,[Parameter(Mandatory)][string]$PinnedSha256)
$ErrorActionPreference = 'Stop'
if ($PinnedSha256 -notmatch '^[a-fA-F0-9]{64}$') { throw 'Invalid trusted certificate pin.' }
$cert = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2 -ArgumentList $TrustedCertificate
$sha = [Security.Cryptography.SHA256]::Create()
try { $pin = [BitConverter]::ToString($sha.ComputeHash($cert.RawData)).Replace('-','') } finally { $sha.Dispose() }
if ($pin -ne $PinnedSha256) { throw 'Untrusted manifest signing certificate.' }
$now = [DateTime]::UtcNow
if ($now -lt $cert.NotBefore.ToUniversalTime() -or $now -gt $cert.NotAfter.ToUniversalTime()) {
    throw 'Signing certificate is outside its validity period.'
}
$eku = @($cert.Extensions | Where-Object { $_ -is [Security.Cryptography.X509Certificates.X509EnhancedKeyUsageExtension] } |
    ForEach-Object { $_.EnhancedKeyUsages } | ForEach-Object { $_.Value })
if ('1.3.6.1.5.5.7.3.3' -notin $eku) { throw 'Certificate lacks Code Signing EKU.' }
$rsa = [Security.Cryptography.X509Certificates.RSACertificateExtensions]::GetRSAPublicKey($cert)
if (-not $rsa) { throw 'RSA signing certificate required.' }
try {
    if ($rsa.KeySize -lt 3072) { throw 'RSA key too small.' }
    $bytes = [IO.File]::ReadAllBytes($Manifest)
    $sig = [IO.File]::ReadAllBytes($Signature)
    if ($bytes.Length -eq 0 -or $bytes.Length -gt 262144) { throw 'Manifest size invalid.' }
    if ($sig.Length -ne [int]($rsa.KeySize / 8)) { throw 'Manifest signature size invalid.' }
    if (-not $rsa.VerifyData($bytes,$sig,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)) { throw 'Manifest signature invalid.' }
    Write-Output $true
} finally { $rsa.Dispose(); $cert.Dispose() }
