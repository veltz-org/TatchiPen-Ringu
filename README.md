# TatchiPen Ringu

> **Note:** **TatchiPen Ringu was made with AI.**

An original, lightweight, native Windows 11 **strictly stylus-only radial tool wheel** designed for smooth, distraction-free note-taking in **Xournal++** (and optionally any Windows app) on pen-enabled Windows 11 laptops and 2-in-1 tablets.

## Highlights (v1.4.0)

- **Strictly Stylus / Pen-Only Radial Wheel (`PT_PEN` Only):**
  - Responds exclusively to native **Windows Ink `PT_PEN` & HID Pen Digitizer (`UsagePage 0x0D, Usage 0x02`)** input.
  - Mouse clicks, mouse hover, and finger/palm touchscreen taps **never** trigger, highlight, select, or accidentally dismiss the radial wheel.
  - Decodes exact absolute stylus hover **X/Y coordinates** directly from the digitizer across all 4 display orientations (`0°`, `90°`, `180°`, `270°`), opening centered right at your hovering pen tip while keeping both the main wheel and all nested sub-menus strictly inside the screen edges.
- **Original Machined Identity & Wheel Visual Customizations:**
  - Built with its own distinct visual design: deep matte-charcoal beveled dial, precision-cut **Segmented Arcs** with brushed-silver outer accents and electric-blue active bands, and a high-contrast central live tool readout hub (**zero neon glow, zero trails/beams**).
  - Dedicated **Wheel Style** customization studio in Settings with live miniature preview, built-in **Icon Style** preset (matching the app icon), plus **Obsidian Graphite**, **Nordic Slate**, **High-Contrast Daylight**, and **Custom Colors** (Base, Segment Accent, Active Highlight), 3 Segment Styles (`Segmented Arcs`, `Squircle Tiles`, `Minimal Open`), Size/Opacity/Motion sliders, and high-contrast accessibility options.
- **Compact Floating Touch Keyboard on Text (`T`) — Never Docked:**
  - Selecting **Text (`T`)** switches Xournal++ to the Text tool and forces the Windows 11 Touch Keyboard strictly into **Floating Compact mode**, automatically detecting and resetting any full-width docked state so your writing canvas never shifts or resizes.
- **100% Working Xournal++ Actions & Zero-Admin Palm Guard:**
  - Verified against Xournal++ 1.3.8: Pen/Highlighter colors & sizes, Eraser modes & sizes, Setsquare, Compass, Straight Line, Shapes, Select tools, Page/Paper styles (`plain`, `lined`, `ruled`, `graph`, `dotted`, `isodotted`, Sidebar, Page Reorder), Undo/Redo, Zoom (`Fit`, `100%`, `In`, `Out`), Clipboard (`Win + V`), and an editable **Google Gemini** slice.
  - **Zero-Admin Scroll & Zoom Lock** blocks accidental wheel/trackpad scroll and anchors Xournal++'s zoom & page to auto-revert accidental finger pinch-zooms/page jumps—plus optional 1-time UAC setup for hardware finger-touch mute (keeping your stylus 100% active).
- **Standard Self-Contained Windows 11 Setup Wizard & Clean Uninstaller:**
  - Packaged with **Inno Setup 6** bundling the complete self-contained `.NET 10` Windows x64 runtime—runs out of the box with zero runtime prerequisites and no Administrator prompt.
  - Standard Windows wizard for License agreement, install folder, Start Menu folder, optional Desktop shortcut, optional Run on Startup toggle, and a clean **Apps & Features** uninstaller.
- **Privacy, Security & Google Drive Safety:**
  - **100% Local-Only:** Zero telemetry, zero analytics, and **zero keystroke logging** (uses OS `RegisterHotKey`—no always-on global keyboard hook).
  - Strict `InputSanitizer` validation on all editable Ring Editor actions, deterministic path-stripped binaries, and Google Drive sync-safe `.gitignore` + `Directory.Build.props`.

## Installation & Private-Repository Updates

This repository is hosted privately at **`https://github.com/veltz-org/TatchiPen-Ringu`**.

1. Sign in to GitHub with an authorized `veltz-org` account and download **`TatchiPenRingu-Setup-v1.4.0.exe`** from [GitHub Releases](https://github.com/veltz-org/TatchiPen-Ringu/releases/latest).
2. Run the Windows Setup wizard—choose your install folder, Start Menu/Desktop shortcuts, and startup preference (no `.NET` install or Administrator prompt required).
3. **Optional Automatic In-App Updates (Private Repo):** Because `veltz-org/TatchiPen-Ringu` is private, unauthenticated update checks guide you directly to the Releases page. To enable verified HTTPS + SHA-256 in-app update downloads, set a read-only GitHub Personal Access Token (Contents/Releases read permission) in your Windows user environment variable **`TATCHIPEN_GITHUB_TOKEN`**. Tokens are read only from memory/environment, sent exclusively to `api.github.com`, and never stored in config files or forwarded to download CDNs.
4. To uninstall cleanly at any time, open **Windows Settings → Apps → Installed apps → TatchiPen Ringu → Uninstall**.

## Building From Source

```powershell
# Run automated test suite
dotnet run --project src/TatchiPenRingu.Tests/TatchiPenRingu.Tests.csproj -c Release

# Rebuild multi-size transparent .ico/.png from a custom image (optional)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/build-icon.ps1 -SourcePath path\to\icon.png

# Build self-contained Windows Setup Wizard (.exe) + portable ZIP + SHA-256 checksums
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/package-release.ps1 -Version 1.4.0
```

## Policies, License & Attribution

- **AI Attribution:** **TatchiPen Ringu was made with AI.**
- **License & Warranty Disclaimer:** Licensed under the **[Apache License, Version 2.0](LICENSE)** (`Copyright © 2026 veltz-org`). Distributed strictly on an **"AS IS"** basis, without warranties or conditions of any kind and without liability. See [LICENSE](LICENSE) and [NOTICE](NOTICE).
- **Privacy Policy:** [PRIVACY.md](PRIVACY.md) — 100% local-only operation, zero telemetry, zero keystroke logging.
- **Security Policy:** [SECURITY.md](SECURITY.md) — security architecture & vulnerability reporting.
- **Contributing:** [CONTRIBUTING.md](CONTRIBUTING.md) — build rules & contribution guidelines.
