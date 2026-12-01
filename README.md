# TatchiPen Ringu

> **Note:** **TatchiPen Ringu was made with AI.**

An original, lightweight, native Windows 11 **strictly stylus-only radial tool wheel** designed for fast, effortless note-taking in **Xournal++** (and optionally any Windows app) on pen-enabled Windows 11 laptops and 2-in-1 tablets.

## Highlights (v2.1.0)

- **Compact 8-Slice Main Ring, 2-Tier Spacious Sub-Menus & 100% Unique Icons:**
  - Uncluttered **8 top-level categories** (`45°` wide stylus targets): **Pen**, **Eraser**, **Rulers & Select**, **Pages & View**, **Pen Lock & Zoom**, **Gemini AI**, **Text (T)**, and **Undo & Edit**.
  - **Zero duplicate buttons** and **100% unique, unmistakable icons** across every button in the wheel and sub-menus.
  - **Smart 2-tier concentric auto-spacing** for large sub-menus like the **full 12-color Xournal++ Pen Palette** and **Manage & Layers**, keeping every target large, readable, and effortless to hit with a stylus.
  - **Real Xournal++ 1.3.8 tools:** Pen Fill / Bucket, Highlighter Fill, Laser Pointer, Insert Image, Setsquare, Compass, Rectangle, Ellipse, Arrow, Double Arrow, Spline, Coordinate Axes, Shape Recognizer, Grid/Rotation Snapping, Box/Lasso/Object/All Selection, Vertical Space, Hand Pan, 7 Paper Backgrounds (including Isometric & Music Staves), and Layer controls.
  - No standalone Keyboard button — selecting **Text (T)** switches Xournal++ to Text and opens the Windows 11 **Floating Compact Touch Keyboard** cleanly once (no double-bounce, works over fullscreen).
- **System Light/Dark Theme, Per-Wheel Override & Locked Wheel Size:**
  - Automatically follows **Windows System Dark/Light mode** (`System` default) for both the app and wheel, with an independent **Wheel Appearance Mode** (`System` / `Dark` / `Light`) selector right inside **Wheel Styles**.
  - **Minimal Open** default plus 5 additional distinct wheel architectures (**Soft Pills**, **Segmented Arc**, **Orbit Nodes**, **Precision Dials**, **Icon Signature**) and an interactive **HSV Accent Color Wheel** supporting Stylus, Touch, and Mouse.
  - Accidental wheel rescaling/pinch-resizing on the wheel itself is permanently disabled.
- **Strict Single-Item Hover, Bulletproof Center Circle & Stay-Open Repeatable Actions:**
  - Never highlights two slices at once; center `×` close hub is always protected (even during tight-corner inward folds), dead-zone taps never accidentally close the wheel, and tapping Level-1 group items opens their nested sub-menu cleanly.
  - Repeatable actions (**Undo**, **Redo**, **Prev/Next Page**, **New Page**, **Move Page**, **Zoom**, **Pen Lock**, **Fill**, **Snapping**) stay open until tapping Center `×`, pressing your barrel button again, tapping outside, or pressing `Esc`.
- **Gemini AI Side Menu (`Alt+G`) + Silent Auto-Save to `Documents\Xournal`:**
  - Tapping **Gemini AI** silently saves your open Xournal++ document into your configurable auto-save folder (defaulting to `Documents\Xournal`, auto-naming untitled notes silently with **zero Save-As dialogs or prompts**), then sends **`Alt+G`** to open Gemini and pastes (and optionally submits) your editable homework helper prompt while preserving your clipboard.
- **Zero-Jump-Back `PT_TOUCH` Pen Lock + Full Ruler Compatibility:**
  - Native layered Win32 `PT_TOUCH` shield (`SetLayeredWindowAttributes`) intercepts and swallows finger scrolling and pinch-zooming BEFORE Xournal++ ever receives them (zero jump-back!), while flipping transparently pass-through in `<0.05ms` the moment your stylus enters hover range so writing and moving/rotating Xournal++ Setsquare & Compass rulers work 100% natively.
- **Google Drive Sync Safety, Battery & Privacy Hardening:**
  - `.gitignore` and `Directory.Build.props` safely exclude `.tmp.drivedownload`, `.tmp.driveupload`, `.tmp.drive*`, `.gd`, `desktop.ini`, `Thumbs.db`, and Drive shortcuts.
  - **0% idle battery drain:** Event-driven hooks (no always-on mouse/keyboard hooks when idle) and auto-stopping WPF render loop.
  - **100% Local-Only:** Zero telemetry, zero keystroke logging, unprivileged (`asInvoker`) execution, and strict `InputSanitizer` validation.

## Installation & Private-Repository Updates

This repository is hosted privately at **`https://github.com/veltz-org/TatchiPen-Ringu`**.

1. Sign in to GitHub with an authorized `veltz-org` account and download **`TatchiPenRingu-Setup-v2.1.0.exe`** from [GitHub Releases](https://github.com/veltz-org/TatchiPen-Ringu/releases/latest).
2. Run the Windows Setup wizard — choose your install folder, Start Menu/Desktop shortcuts, and startup preference (no `.NET` install or Administrator prompt required).
3. **Automatic In-App Updates (Private Repo):** Sign in with GitHub CLI (`gh auth login`) or set a read-only GitHub Personal Access Token in your Windows user environment variable **`TATCHIPEN_GITHUB_TOKEN`**. Tokens are kept strictly in memory, sent exclusively to `api.github.com`, and never written to disk or forwarded to CDNs.
4. Uninstall cleanly anytime via **Windows Settings → Apps → Installed apps → TatchiPen Ringu → Uninstall**.

## Building From Source

```powershell
# Run automated test suite
dotnet run --project src/TatchiPenRingu.Tests/TatchiPenRingu.Tests.csproj -c Release

# Build self-contained Windows Setup Wizard (.exe) + portable ZIP + SHA-256 checksums
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/package-release.ps1 -Version 2.1.0
```

## Policies, License & Attribution

- **AI Attribution:** **TatchiPen Ringu was made with AI.**
- **License & Warranty Disclaimer:** Licensed under the **[Apache License, Version 2.0](LICENSE)** (`Copyright © 2026 veltz-org`). Distributed strictly on an **"AS IS"** basis, without warranties or conditions of any kind and without liability. See [LICENSE](LICENSE) and [NOTICE](NOTICE).
- **Privacy Policy:** [PRIVACY.md](PRIVACY.md) — 100% local-only operation, zero telemetry, zero keystroke logging.
- **Security Policy:** [SECURITY.md](SECURITY.md) — security architecture & vulnerability reporting.
- **Contributing:** [CONTRIBUTING.md](CONTRIBUTING.md) — build rules & contribution guidelines.
