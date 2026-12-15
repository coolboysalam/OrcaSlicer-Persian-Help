# Universal V4 — staged signing build plan

Status: design only; no SignPath account, signing policy ID, credentials, or signed artifacts configured.

1. Build native helper from reviewed immutable commit in CI.
2. Submit helper to approved SignPath policy; retrieve signed helper and verify Authenticode, expected signer and timestamp.
3. Compute SHA-256 of signed helper. Bind digest to the launcher build from the same commit. Never pin unsigned bytes.
4. Build launcher; sign and verify launcher if shipped as executable.
5. Package exact signed helper and launcher, license, notices, reviewed catalog sources and manifest into installer. Verify packaged member hashes against signed inputs.
6. Submit final installer to approved SignPath policy. Verify Authenticode and expected signer, then calculate final release checksums.
7. Publish only after independent release approval and security gates.

The existing Prepare-ReleaseSigning.ps1 is a local-certificate prototype, not a SignPath integration. It signs an already-built installer and helper together, which is incompatible with a pinned signed helper. Do not use it for production. Remote Authenticode signing does not imply support for arbitrary detached RSA manifest signatures; choose and review a separate manifest trust mechanism before enabling online Apply.

Required gates: immutable source/build provenance; pinned CI dependencies; approved SignPath artifact configuration and manual approval; no private key export; verified publisher and timestamp; standard-user and UAC tests; handle-safe privileged operations and crash recovery; corresponding source and notices. Existing helper and manifest pins stay empty until approved. Existing Beta4 elevated PowerShell launcher is not a production launcher.

Metadata: product OrcaSlicer Persian Help Universal; maintainer Omid Taheri (coolboysalam); version 4.0.0 only after release approval. Certificate publisher is determined by the signing provider, not the application metadata.

No Microsoft Store support. No production release or signing request is authorized by this design.
