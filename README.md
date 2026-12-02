# TatchiPen Ringu

> **Note:** **TatchiPen Ringu was made with AI.**

An original, lightweight, native Windows 11 **strictly stylus-only radial tool wheel** designed for fast, effortless note-taking in **Xournal++** (and optionally any Windows app) on pen-enabled Windows 11 laptops and 2-in-1 tablets.

## Highlights (v3.0.0)

- **Real Xournal++ 1.3.8 Tools, Working Fill & Line Styles, Live Active `ON` Badges:**
  - Uncluttered **8 top-level categories** (`45°` wide stylus targets): **Pen**, **Eraser**, **Rulers & Select**, **Pages & View**, **Touch Lock & Zoom**, **Gemini AI**, **Text (T)**, and **Undo & Edit** — **0 duplicate buttons** and **100% unique icons**.
  - Fixed **Fill / Bucket** (`tool-fill` + tool-specific sync), working **Pen Line Styles** (`Solid`, `Dashed`, `Dash-Dot`, `Dotted`), full **12-color Xournal++ Pen Palette** (2-tier concentric arc), Pen/Eraser/Highlighter **Sizes**, **Setsquare**, **Compass**, Shapes, Snapping, Selection, 7 Paper Backgrounds, and Layers.
  - **Live visual active-state `ON` badges & accent rims** clearly show when Fill, Touch Lock, Setsquare, Compass, Snapping, or specific Pen Sizes / Line Styles are active — while preserving **strict single-item hover**.
  - Selecting **Text (T)** switches Xournal++ to Text and opens the Windows 11 **Floating Compact Touch Keyboard** cleanly once (dual `IFrameworkInputPane` + `TextInputHost` detection eliminates the ~50ms flash-close bounce, recovers from docked layouts, and stays on top of fullscreen Xournal++); **Compact Keyboard** is also tucked neatly inside `Text (T)`.
- **Stay-Open Repeatable Actions, Exact Pen-Tip Spawn & Forgiving Sub-Sub-Menus:**
  - All **Sizes** (Pen, Eraser, Highlighter), **Line Styles**, **Fill**, **Snapping**, **Touch Lock**, **Undo/Redo**, **Pages**, and **Zoom** stay open so you can dial in settings smoothly without reopening the wheel.
  - Spawns accurately at the live hovering stylus tip (`PT_PEN` + auto-calibrated HID coordinates) and keeps all sub-menus clamped inside the screen edges with forgiving collapse grace timers and high-contrast indicator dot halos.
- **Upgraded 6-Step Gemini AI Helper Pipeline (`Alt+G`):**
  - Silently saves your open `.xopp` -> exports a fresh PDF via `xournalpp.exe --create-pdf` -> verifies Google Drive sync completion (waits until `.tmp.drive*` upload locks clear) -> opens Gemini (`Alt+G`) -> starts an explicit **New Chat** (`Ctrl+Shift+O`, configurable) -> clears and replaces the input box (`Ctrl+A` + `BackSpace` + `Ctrl+V`) with your guide-only homework helper prompt while restoring your original clipboard.
- **Pure Native Win32 Ruler-Safe Touch Lock (0% Black Screen, 0 UAC, 0 Notification Spam):**
  - Rebuilt with **pure native Win32 layered windows** (zero WPF `HwndSource`, zero black-screen artifacts, zero UAC setup, zero toast/sound spam).
  - **Always-on Scrollbar Guard Strips** cover Xournal++'s side and bottom scrollbars even while writing or using rulers, while the **Ruler-Aware Canvas Shield** automatically lets 1- and 2-finger touch pass through over the canvas whenever **Setsquare** or **Compass** is active so moving, rotating, and resizing rulers works 100% natively!
- **6 Distinct Wheel Styles, Floating Bubbles, Real App Icons & Auto-Saved Custom Swatches:**
  - Choose from **Minimal Open (Default)**, **Floating Bubbles** (ambient floating glass bubbles while open, 0% idle CPU when closed), **Real App Icons** (authentic Xournal++ Lucide toolbar SVGs), **Segmented Arc**, **Precision Dials**, and **Icon Signature**.
  - Interactive HSV **Accent Color Wheel** with **auto-saved Custom Color Swatches** (up to 12 saved swatches, right-click to remove) and **Dynamic Concept B App Icon Recoloring** across the system tray, window, and header.
- **Overhauled Responsive Studio UI, Visual Drag-and-Drop Ring Editor & Quiet Update Notifications:**
  - **Interactive Demo Canvas** right from the top-left sidebar to test your stylus wheel live without leaving settings.
  - **Visual Ring & Sub-Menu Editor** with click-to-expand sub-menus inside the ring preview and a searchable, categorized drag-and-drop Actions Palette; responsive auto-stacking layout works cleanly at any window width.
  - **Smart 1-Tap Stylus Binding** (HP Rechargeable MPP 2.0 compatible) with always-live telemetry, consolidated **Settings** tab with **two-way Windows Startup sync** (`Run` + `StartupApproved\Run`), reliable `EnumWindows` running app detection, and silent non-intrusive update popups (`Update Now`, `Ignore`, `Don't Show Again`).
- **Battery, Privacy & Google Drive Hardening:**
  - **0% idle CPU/GPU:** Event-driven hooks and auto-stopping render loop.
  - **100% Local-Only:** Zero telemetry, zero keystroke logging, unprivileged (`asInvoker`) execution, strict `InputSanitizer` validation, and Google Drive `.tmp.drive*` build exclusions.

## Installation & Private-Repository Updates

This repository is hosted privately at **`https://github.com/veltz-org/TatchiPen-Ringu`**.

1. Sign in to GitHub with an authorized `veltz-org` account and download **`TatchiPenRingu-Setup-v3.0.0.exe`** from [GitHub Releases](https://github.com/veltz-org/TatchiPen-Ringu/releases/latest).
2. Run the Windows Setup wizard — choose your install folder, Start Menu/Desktop shortcuts, and startup preference (no `.NET` install or Administrator prompt required).
3. **Automatic In-App Updates (Private Repo):** Sign in with GitHub CLI (`gh auth login`) or set a read-only GitHub Personal Access Token in your Windows user environment variable **`TATCHIPEN_GITHUB_TOKEN`**. Tokens are kept strictly in memory, sent exclusively to `api.github.com`, and never written to disk or forwarded to CDNs.
4. Uninstall cleanly anytime via **Windows Settings → Apps → Installed apps → TatchiPen Ringu → Uninstall**.

## Building From Source

```powershell
# Run automated test suite (41 tests)
dotnet run --project src/TatchiPenRingu.Tests/TatchiPenRingu.Tests.csproj -c Release

# Build self-contained Windows Setup Wizard (.exe) + portable ZIP + SHA-256 checksums
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/package-release.ps1 -Version 3.0.0
```

## Policies, License & Attribution

- **AI Attribution:** **TatchiPen Ringu was made with AI.**
- **License & Warranty Disclaimer:** Licensed under the **[Apache License, Version 2.0](LICENSE)** (`Copyright © 2026 veltz-org`). Distributed strictly on an **"AS IS"** basis, without warranties or conditions of any kind and without liability. See [LICENSE](LICENSE) and [NOTICE](NOTICE).
- **Privacy Policy:** [PRIVACY.md](PRIVACY.md) — 100% local-only operation, zero telemetry, zero keystroke logging.
- **Security Policy:** [SECURITY.md](SECURITY.md) — security architecture & vulnerability reporting.
- **Contributing:** [CONTRIBUTING.md](CONTRIBUTING.md) — build rules & contribution guidelines.
