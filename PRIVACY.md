# Privacy Policy — TatchiPen Ringu

**Effective Date:** 2026  
**Project:** TatchiPen Ringu (`veltz-org/TatchiPen-Ringu`)  
**Attribution:** TatchiPen Ringu was made with AI.

## 1. Local-Only Operation
TatchiPen Ringu runs **100% locally** on your Windows 11 PC. It does **not** collect, transmit, store remotely, sell, or share any personal data, usage analytics, crash telemetry, screen contents, documents, or note-taking activity.

## 2. Zero Keystroke Logging & Strictly Stylus-Only Input
- **No Keystroke Logging:** TatchiPen Ringu never logs, records, or stores keystrokes, typed text, clipboard contents, or unrelated user input.
- **No Always-On Global Keyboard Hook:** The optional `Ctrl+Alt+Space` accessibility shortcut uses Windows' built-in OS `RegisterHotKey` API. A minimal escape/task-switch hook (`Esc`, `Win`, `Alt+Tab` only) is attached strictly while the radial wheel overlay is visibly open and is immediately unhooked the moment the wheel closes.
- **Strictly Stylus-Only Radial Input:** The radial wheel processes only raw HID Pen Digitizer (`UsagePage 0x0D, Usage 0x02`) and native Windows Ink `PT_PEN` events. Regular mouse clicks and finger touches do not trigger or interact with the wheel. Pointer coordinates are kept transiently in memory only and are never written to log files.

## 3. Data Stored Locally on Your Device
All settings and operational files remain strictly inside your Windows user profile under `%LOCALAPPDATA%\TatchiPenRingu\`:
- `settings.json` — Your trigger, wheel style, theme, and per-app activation preferences.
- `ring-layout.json` — Your custom radial segments and sub-menus.
- `bridge\` — Local ephemeral command/acknowledge handshake files exchanged with the local Xournal++ Lua plugin (`TatchiPenRinguBridge`).
- `backups\` — Local timestamped safety backups of your Xournal++ `settings.xml` created prior to enabling the bridge plugin.
- `logs\` — Minimal local diagnostic logs containing startup/error status only (never keystrokes, clipboard text, or pen coordinates).

You can remove all local data at any time via Windows Settings → Apps → Installed apps → **TatchiPen Ringu** → **Uninstall** (or by deleting `%LOCALAPPDATA%\TatchiPenRingu`).

## 4. Network Access (Updates & User-Triggered Links Only)
TatchiPen Ringu makes **no background network connections** except:
1. **Optional GitHub Release Checks:** When enabled or triggered manually, the app checks `https://api.github.com/repos/veltz-org/TatchiPen-Ringu/releases/latest` over pinned HTTPS. Because the repository is private, authenticated in-app checks require an optional read-only `TATCHIPEN_GITHUB_TOKEN` environment variable supplied by you—tokens are read from memory/environment only, never written to disk, and never forwarded outside `api.github.com`.
2. **Explicit User Actions:** Opening a web URL you explicitly tapped on the wheel (such as Google Gemini) or clicking a repository/documentation link in **About, Updates & Legal**.

## 5. Contact
For privacy questions or requests, please open an issue in the `veltz-org/TatchiPen-Ringu` repository.
