# Transaction-signing key custody

This key is for signing local transaction metadata only. It is not Authenticode
code signing and does not establish a publicly trusted publisher identity.

## Provisioning

Run `New-TransactionSigningKey.ps1` on a trusted, offline Windows workstation:

```powershell
.\New-TransactionSigningKey.ps1 -PublicKeyOutput "C:\OfflineKey\transaction-public.xml" -PrivatePfxOutput "E:\OfflineVault\transaction-private.pfx"
```

Use a strong PFX password of at least 16 characters. Keep the PFX offline,
encrypted, and access-controlled. Keep its password separately. Do not put
the PFX, password, private-key XML, or private key material in Git, GitHub
Actions secrets, build artifacts, support bundles, or the installer.

The public XML key may be reviewed and then pinned in the application or a
signed release configuration. Before pinning it, record its SHA-256 fingerprint
through an independently trusted channel and review the public key. Key rotation
must be explicit: support a planned overlap period, identify the key ID in each
record, and never silently trust a new key supplied beside an untrusted record.

## Operational limitations

- The script creates a self-signed RSA-2048 certificate for transaction metadata.
- It does not sign executables or installers.
- It does not remove SmartScreen or unknown-publisher warnings.
- The current verifier accepts a public XML key as an argument; it is not yet
  connected to a pinned production key, signed Commit Marker, or startup policy.
- RSA-2048/SHA-256 is a prototype compatibility choice. Reassess algorithm and
  platform support before production release.
- If the private key is lost, existing signatures can still be verified using
  the public key, but new records cannot be signed with that identity.

Do not generate or commit a production private key in GitHub Actions. CI should
use ephemeral test keys only, as the native prototype tests currently do.
