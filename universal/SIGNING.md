# Signing and release security

- Preview builds are unsigned and must not be presented as trusted production releases.
- Obtain a publicly trusted code-signing certificate or managed signing service.
- Keep the private key in a hardware-backed or managed signing store; never commit keys or PFX passwords.
- For a certificate accessible in CurrentUser/My, run Sign-Installer.ps1 with the EXE path and certificate thumbprint.
- Verify Authenticode status and publish the final signed EXE checksum.
- Online manifest authenticity still requires a separately trusted signing key and verification before installation.
- SHA-256 alone does not authenticate a publisher.
- SmartScreen reputation and Windows access permissions are independent of signature validity.
- Release only after real Windows install, update, rollback and restore tests.
