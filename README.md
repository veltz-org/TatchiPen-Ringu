# TatchiPen Ringu

> **Note:** **TatchiPen Ringu was made with AI.**

An original, lightweight, native Windows 11 **strictly stylus-only radial tool wheel** designed for fast, effortless note-taking in **Xournal++** (and optionally any Windows app) on pen-enabled Windows 11 laptops and 2-in-1 tablets.

## Highlights (v2.0.0)

- **Clean Studio UI, Light & Dark Mode + 6 Distinct Wheel Styles:**
  - Full **Dark Mode / Light Mode** toggle that adapts the radial wheel, nested sub-menus, Settings, Ring Editor, and native Windows titlebar cleanly with WCAG-checked contrast.
  - **Minimal Open** is now the default wheel style alongside 5 additional structurally distinct designs: **Soft Pills**, **Segmented Arc**, **Orbit Nodes**, **Precision Dials**, and **Icon Signature**.
  - Interactive **HSV Accent Color Wheel** works reliably with **Stylus, Touch, and Mouse** inside scrolling pages and updates all 6 styles and Settings live.
- **Strict Single-Item Hover, Stay-Open Repeatable Actions & Expanded Xournal++ Tools:**
  - **Strict single-item hover:** Never highlights two slices at once — only the hovered item lights up while active tools show a subtle status dot.
  - **Forgiving radial hit-testing** with a clean center dead-zone, edge-safe nested sub-menus, and 60fps+ elastic spring animations (subtle magnetic pull, zero glow, zero trail).
  - **Per-button "Stay Open after tap"** (`KeepWheelOpen`) on repeatable controls (Undo, Redo, Zoom In/Out/Fit/100%, Prev/Next Page, New Page, Move Page, Pen Lock, Grid/Rotation Snap) — tap repeatedly without reopening the wheel, then dismiss with Center `×`, barrel button, outside pen tap, `Esc`, or a normal tool.
  - **Expanded Xournal++ 1.3.8 tools:** Line styles (Solid/Dashed/Dotted), Pen Fill, Double Arrow, Spline, Grid Snap, Rotation Snap, Prev/Next Page, Fullscreen, Save, Export PDF, Cut, Select All, LaTeX, and Layer controls.
- **Smart Gemini AI Homework Helper:**
  - One-tap radial action that optionally saves your Xournal++ document (`Ctrl+S` + Lua bridge), triggers your configured Gemini shortcut (default `Alt+G`), pastes your customizable homework-check prompt (safely backing up and restoring your clipboard), and optionally auto-sends.
- **Strictly Stylus-Only (`PT_PEN`) + Zero-Snap-Back Touch-Level Pen Lock:**
  - Event-driven Windows Ink `PT_PEN` & HID Pen Digitizer (`UsagePage 0x0D, Usage 0x02`) trigger detection with hover lift-release grace — mouse clicks and finger touches never activate or disturb the wheel.
  - **Zero-Snap-Back Pen Lock:** Uses an event-driven `PT_TOUCH` absorber shield over Xournal++ that blocks finger scroll/pinch-zoom before Xournal++ ever receives them (eliminating jarring viewport snap-back!) and flips instantly transparent the moment your stylus enters hover range so writing and moving/rotating Xournal++ Setsquare & Compass rulers work seamlessly. Optional 1-time Hardware Finger Mute (`COL01`) also supported.
- **Fixed Floating Compact Touch Keyboard & Private-Repo Auto-Updater:**
  - Eliminated the Touch Keyboard open-close-open glitch; selecting **Text (`T`)** immediately hides the wheel and reliably raises the Windows 11 **Floating Compact Touch Keyboard** even over fullscreen Xournal++.
  - Improved Auto-Updater supports `TATCHIPEN_GITHUB_TOKEN`, `GITHUB_TOKEN`, or local signed-in `gh auth token` (in-memory only, sent exclusively to `api.github.com`), retry-safe file swap, and Apps & Features version sync.
- **Battery & Privacy Hardened:**
  - **Zero idle CPU/GPU:** No always-on global mouse hook (installed strictly while Pen Lock is ON), no always-on global keyboard hook (installed strictly while the wheel is open), and the WPF animation loop stops automatically the instant springs settle.
  - **100% Local-Only:** Zero telemetry, zero analytics, zero keystroke logging, unprivileged (`asInvoker`) execution, strict `InputSanitizer` validation, and Google Drive sync-safe `.gitignore` + `Directory.Build.props`.

## Installation & Private-Repository Updates

This repository is hosted privately at **`https://github.com/veltz-org/TatchiPen-Ringu`**.

1. Sign in to GitHub with an authorized `veltz-org` account and download **`TatchiPenRingu-Setup-v2.0.0.exe`** from [GitHub Releases](https://github.com/veltz-org/TatchiPen-Ringu/releases/latest).
2. Run the Windows Setup wizard — choose your install folder, Start Menu/Desktop shortcuts, and startup preference (no `.NET` install or Administrator prompt required).
3. **Automatic In-App Updates (Private Repo):** Because `veltz-org/TatchiPen-Ringu` is private, you can enable verified HTTPS + SHA-256 in-app update downloads either by signing in with GitHub CLI (`gh auth login`) or by setting a read-only GitHub Personal Access Token (Contents/Releases read permission) in your Windows user environment variable **`TATCHIPEN_GITHUB_TOKEN`**. Tokens are kept strictly in memory, sent exclusively to `api.github.com`, and never written to disk or forwarded to download CDNs.
4. To uninstall cleanly at any time, open **Windows Settings → Apps → Installed apps → TatchiPen Ringu → Uninstall**.

## Building From Source

```powershell
# Run automated test suite
dotnet run --project src/TatchiPenRingu.Tests/TatchiPenRingu.Tests.csproj -c Release

# Rebuild multi-size transparent .ico/.png from a custom image (optional)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/build-icon.ps1 -SourcePath path\to\icon.png

# Build self-contained Windows Setup Wizard (.exe) + portable ZIP + SHA-256 checksums
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/package-release.ps1 -Version 2.0.0
```

## Policies, License & Attribution

- **AI Attribution:** **TatchiPen Ringu was made with AI.**
- **License & Warranty Disclaimer:** Licensed under the **[Apache License, Version 2.0](LICENSE)** (`Copyright © 2026 veltz-org`). Distributed strictly on an **"AS IS"** basis, without warranties or conditions of any kind and without liability. See [LICENSE](LICENSE) and [NOTICE](NOTICE).
- **Privacy Policy:** [PRIVACY.md](PRIVACY.md) — 100% local-only operation, zero telemetry, zero keystroke logging.
- **Security Policy:** [SECURITY.md](SECURITY.md) — security architecture & vulnerability reporting.
- **Contributing:** [CONTRIBUTING.md](CONTRIBUTING.md) — build rules & contribution guidelines.
