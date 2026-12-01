# Security Policy — TatchiPen Ringu

> **TatchiPen Ringu was made with AI.**

## Supported Versions

| Version | Supported |
| ------- | --------- |
| `1.4.x` | Yes       |
| `< 1.4` | Upgrade to latest release |

## Security Architecture & Hardening

TatchiPen Ringu is built with defense-in-depth for Windows 11 desktop environments:

1. **Least Privilege (`asInvoker`):** Installs per-user and runs strictly unprivileged with zero UAC elevation prompts at startup or during normal operation.
2. **Zero Always-On Keystroke Hook:** Uses OS `RegisterHotKey` rather than an always-on `WH_KEYBOARD_LL` hook; no unrelated keystrokes or coordinates are ever logged.
3. **Strict `PT_PEN` Input Isolation:** The radial wheel window explicitly filters native `WM_POINTER` messages to `PT_PEN` (`3`) and rejects regular mouse (`PT_MOUSE`) and finger touch (`PT_TOUCH`) input.
4. **Ring Editor Input Sanitization (`InputSanitizer`):**
   - URL actions strictly permit `https://` and `http://` only (blocking `javascript:`, `file://`, `ms-msdt:`, `data:`, etc.).
   - Local application paths strictly permit `.exe` and `.lnk` targets while blocking script/shell interpreters (`cmd.exe`, `powershell.exe`, `pwsh.exe`, `mshta.exe`, `wscript.exe`, `cscript.exe`, `rundll32.exe`, `regsvr32.exe`, etc.) and shell metacharacters.
   - Xournal++ bridge commands are validated against a strict allowlist with delimiter/newline injection protection.
   - Optional hardware palm-guard tasks strictly validate touchscreen instance IDs and explicitly refuse stylus digitizer (`COL04`) IDs.
5. **Verified HTTPS + SHA-256 Auto-Updater:**
   - Pins HTTPS and an explicit GitHub host allowlist across every HTTP redirect hop.
   - Optional `TATCHIPEN_GITHUB_TOKEN` Bearer credentials (for private `veltz-org/TatchiPen-Ringu` release checks) are attached exclusively to `api.github.com` and stripped before any redirect to CDN/asset storage.
   - Enforces mandatory `checksums.sha256` verification, Zip-Slip path-traversal blocking, allowed file-extension checks, PE header validation, pre-swap `--healthcheck`, isolated per-run temp staging, and automatic backup rollback.
6. **Deterministic, Path-Stripped Release Binaries:** Built with `<Deterministic>true</Deterministic>`, `<PathMap>`, and stripped debug symbols so local build paths and usernames are never embedded in executables.

## Reporting a Vulnerability

Because `veltz-org/TatchiPen-Ringu` is a private repository under `veltz-org`:
- Please report security vulnerabilities privately via **GitHub Security Advisories** (`https://github.com/veltz-org/TatchiPen-Ringu/security/advisories/new`) or directly to the `veltz-org` maintainers.
- Do **not** post exploit details in public issues or external forums.
- Include reproduction steps, affected version, Windows build, and impact assessment. We aim to acknowledge reports promptly and release verified patches via GitHub Releases with updated SHA-256 manifests.
