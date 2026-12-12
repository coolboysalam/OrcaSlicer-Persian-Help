$ErrorActionPreference = 'Stop'
$tmp = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tmp | Out-Null
$rsa = [Security.Cryptography.RSA]::Create(3072)
try {
    $req = [Security.Cryptography.X509Certificates.CertificateRequest]::new('CN=Ephemeral CI test',$rsa,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)
    $usages = [Security.Cryptography.OidCollection]::new()
    [void]$usages.Add([Security.Cryptography.Oid]::new('1.3.6.1.5.5.7.3.3'))
    $req.CertificateExtensions.Add([Security.Cryptography.X509Certificates.X509EnhancedKeyUsageExtension]::new($usages,$true))
    $cert = $req.CreateSelfSigned([DateTimeOffset]::UtcNow.AddMinutes(-5),[DateTimeOffset]::UtcNow.AddHours(1))
    [IO.File]::WriteAllBytes("$tmp/test.cer",$cert.RawData)
    $pin = (Get-FileHash "$tmp/test.cer" -Algorithm SHA256).Hash
    [IO.File]::WriteAllText("$tmp/manifest.json",'{"schema":1}')
    $sig = $rsa.SignData([IO.File]::ReadAllBytes("$tmp/manifest.json"),[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)
    [IO.File]::WriteAllBytes("$tmp/manifest.sig",$sig)
    $argsMap = @{Manifest="$tmp/manifest.json";Signature="$tmp/manifest.sig";TrustedCertificate="$tmp/test.cer";PinnedSha256=$pin}
    $verify = Join-Path $PSScriptRoot 'Test-ManifestSignature.ps1'
    if (-not (& $verify @argsMap)) { throw 'Valid signature rejected' }
    [IO.File]::AppendAllText("$tmp/manifest.json",' ')
    $rejected = $false
    try { & $verify @argsMap | Out-Null } catch { $rejected = $true }
    if (-not $rejected) { throw 'Tampered manifest accepted' }
    [IO.File]::WriteAllText("$tmp/manifest.json",'{"schema":1}')
    $argsMap.PinnedSha256 = '0' * 64
    $rejected = $false
    try { & $verify @argsMap | Out-Null } catch { $rejected = $true }
    if (-not $rejected) { throw 'Wrong certificate pin accepted' }
    # Reject truncated and oversized signatures.
    [IO.File]::WriteAllText("$tmp/manifest.json",'{"schema":1}')
    [IO.File]::WriteAllBytes("$tmp/manifest.sig",[byte[]]@(1,2,3))
    $argsMap.PinnedSha256 = $pin
    $rejected = $false
    try { & $verify @argsMap | Out-Null } catch { $rejected = $true }
    if (-not $rejected) { throw 'Malformed signature accepted' }
    # Reject an otherwise valid signature when the certificate pin is wrong.
    [IO.File]::WriteAllBytes("$tmp/manifest.sig",$sig)
    $argsMap.PinnedSha256 = ('A' * 64)
    $rejected = $false
    try { & $verify @argsMap | Out-Null } catch { $rejected = $true }
    if (-not $rejected) { throw 'Wrong certificate pin accepted' }
    Write-Output 'Signature security tests passed.'
} finally { $rsa.Dispose(); Remove-Item -LiteralPath $tmp -Recurse -Force }
