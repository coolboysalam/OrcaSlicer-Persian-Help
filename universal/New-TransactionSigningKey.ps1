[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)]
    [string]$PublicKeyOutput,
    [Parameter(Mandatory=$true)]
    [string]$PrivatePfxOutput
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

# This certificate signs transaction metadata only. It is NOT Windows Authenticode
# code signing and does not remove SmartScreen/unknown-publisher warnings.
if (Test-Path -LiteralPath $PublicKeyOutput) { throw "Public-key output already exists." }
if (Test-Path -LiteralPath $PrivatePfxOutput) { throw "Private-key output already exists." }

$parent = Split-Path -Parent $PrivatePfxOutput
if (-not (Test-Path -LiteralPath $parent)) {
    New-Item -ItemType Directory -Path $parent -Force | Out-Null
}
$securePassword = Read-Host "Enter a strong password for the offline private-key PFX" -AsSecureString
if ($securePassword.Length -lt 16) { throw "Use a password with at least 16 characters." }

$cert = New-SelfSignedCertificate `
    -Subject "CN=OrcaSlicer Persian Help Transaction Signing" `
    -CertStoreLocation "Cert:\CurrentUser\My" `
    -KeyAlgorithm RSA -KeyLength 2048 -KeySpec Signature `
    -HashAlgorithm SHA256 -KeyExportPolicy Exportable `
    -NotAfter (Get-Date).AddYears(5)

try {
    Export-PfxCertificate -Cert $cert -FilePath $PrivatePfxOutput -Password $securePassword | Out-Null
    $publicRsa = [System.Security.Cryptography.X509Certificates.RSACertificateExtensions]::GetRSAPublicKey($cert)
    try {
        $publicXml = $publicRsa.ToXmlString($false)
        [System.IO.File]::WriteAllText($PublicKeyOutput, $publicXml, [System.Text.Encoding]::ASCII)
    } finally {
        if ($publicRsa) { $publicRsa.Dispose() }
    }
    Write-Output "TRANSACTION_SIGNING_KEY_CREATED"
    Write-Output "Public key: $PublicKeyOutput"
    Write-Output "Private PFX: $PrivatePfxOutput"
    Write-Warning "Move the PFX to encrypted offline storage and remove unnecessary copies. Never commit it, upload it to CI, or include it in the installer."
    Write-Warning "Back up the PFX and password separately. Loss means existing signed transaction records cannot be newly signed."
    Write-Warning "This self-signed key authenticates transaction metadata only; it is not a publicly trusted code-signing certificate."
} catch {
    Remove-Item -LiteralPath $PrivatePfxOutput -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $PublicKeyOutput -Force -ErrorAction SilentlyContinue
    throw
} finally {
    if ($cert) {
        Remove-Item -LiteralPath ("Cert:\\CurrentUser\\My\\" + $cert.Thumbprint) -Force -ErrorAction SilentlyContinue
    }
}
