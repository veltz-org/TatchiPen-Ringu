# TatchiPen Ringu

> **Note:** **TatchiPen Ringu was made with AI.**

An original, lightweight, native Windows 11 **strictly stylus-only radial tool wheel** designed for smooth, distraction-free note-taking in **Xournal++** (and optionally any Windows app) on pen-enabled Windows 11 laptops and 2-in-1 tablets.

## Highlights (v1.5.0)

- **Classic Segmented Wheel + Cohesive Concentric Nested Sub-Menus:**
  - Clean dark **Classic Segmented** radial wheel (default) with outer arc accents, crisp vector icons, and a **single hover readout inside the center circle** (never duplicated on top of the wheel).
  - Reworked **concentric segmented sub-menus** and **Level-2 nested sub-menus** (e.g., `Pen › Colors / Size / Highlighter`, `Rulers & Shapes › Shapes`, `Page & Paper › Paper Style / Manage Page`) that animate at 60fps+ with elastic spring fan-out, hover scale-up, and subtle stylus magnetic pull (**zero neon glow, zero trails/beams**), and glide along open space or fold cleanly inward near screen edges & corners.
- **5 Distinct Wheel Styles + Interactive HSV Color Wheel (No Hex Typing):**
  - Choose between **Classic Segmented** (Default), **Icon Style** (matching the new flat 2D vector app icon), **Precision Tiles**, **Daylight High-Contrast**, and **Minimal Open**.
  - Pick any accent color directly on the interactive **HSV Color Wheel** + Brightness slider + quick swatches — your chosen accent color applies automatically across **all 5 Wheel Styles**, inside a responsive Settings & Nested Ring Editor UI.
- **Strictly Stylus / Pen-Only (`PT_PEN` Only) + 1-Tap Side Barrel / Top Cap Picker:**
  - Responds exclusively to native **Windows Ink `PT_PEN` & HID Pen Digitizer (`UsagePage 0x0D, Usage 0x02`)** input — mouse clicks and finger touches never trigger, hover, select, or dismiss the radial wheel.
  - 1-tap visual trigger cards for **Front Side Button**, **Back Side Button**, **Top / Cap Button**, or **Both Side Buttons**, plus 1-tap **Auto-Detect Pen Button** and live HID/`PT_PEN` tester.
- **Zero Bounce-Back Zoom, Pen Lock + Rulers & Floating Compact Keyboard:**
  - Fixed sticky Zoom-Fit and power-tick unlock bounce-back so manual zooming works smoothly whenever Lock is OFF.
  - When **Scroll & Zoom Lock** is ON, finger/palm scroll & zoom are blocked while your stylus AND Xournal++ rulers (**Setsquare** & **Compass**) remain 100% usable.
  - Selecting **Text (`T`)** switches Xournal++ to the Text tool and strictly enforces the Windows 11 Touch Keyboard in **Floating Compact mode** (never docked).
- **Standard Self-Contained Windows 11 Setup Wizard & Clean Uninstaller:**
  - Packaged with **Inno Setup 6** bundling the complete self-contained `.NET 10` Windows x64 runtime and flat 2D vector multi-size `.ico`—runs out of the box with zero runtime prerequisites and no Administrator prompt.
- **Privacy, Security & Google Drive Safety:**
  - **100% Local-Only:** Zero telemetry, zero analytics, and **zero keystroke logging** (uses OS `RegisterHotKey`—no always-on global keyboard hook).
  - Strict `InputSanitizer` validation on all editable Ring Editor actions (including Level-2 nested items), deterministic path-stripped binaries, and Google Drive sync-safe `.gitignore` + `Directory.Build.props`.

## Installation & Private-Repository Updates

This repository is hosted privately at **`https://github.com/veltz-org/TatchiPen-Ringu`**.

1. Sign in to GitHub with an authorized `veltz-org` account and download **`TatchiPenRingu-Setup-v1.5.0.exe`** from [GitHub Releases](https://github.com/veltz-org/TatchiPen-Ringu/releases/latest).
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
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/package-release.ps1 -Version 1.5.0
```

## Policies, License & Attribution

- **AI Attribution:** **TatchiPen Ringu was made with AI.**
- **License & Warranty Disclaimer:** Licensed under the **[Apache License, Version 2.0](LICENSE)** (`Copyright © 2026 veltz-org`). Distributed strictly on an **"AS IS"** basis, without warranties or conditions of any kind and without liability. See [LICENSE](LICENSE) and [NOTICE](NOTICE).
- **Privacy Policy:** [PRIVACY.md](PRIVACY.md) — 100% local-only operation, zero telemetry, zero keystroke logging.
- **Security Policy:** [SECURITY.md](SECURITY.md) — security architecture & vulnerability reporting.
- **Contributing:** [CONTRIBUTING.md](CONTRIBUTING.md) — build rules & contribution guidelines.
