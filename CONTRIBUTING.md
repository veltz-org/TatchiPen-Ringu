# Contributing to TatchiPen Ringu

> **Attribution:** **TatchiPen Ringu was made with AI.**

Thank you for contributing to **TatchiPen Ringu** (`veltz-org/TatchiPen-Ringu`)!

## Licensing & Contributions
All contributions submitted to this repository are governed by the **Apache License, Version 2.0** (see [LICENSE](LICENSE) and [NOTICE](NOTICE)). By submitting a pull request or patch, you confirm that you have the right to license your contribution under Apache 2.0 on an **"AS IS"** basis without warranty or liability.

## Development Prerequisites
- Windows 11 x64
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- [Inno Setup 6](https://jrsoftware.org/isinfo.php) (for building the Windows Setup Wizard `.exe`)
- Optional: Xournal++ 1.3.x for live Lua bridge testing

## Building & Testing Locally

```powershell
# Build solution in Release mode
dotnet build TatchiPenRingu.sln -c Release

# Run the full automated test suite
dotnet run --project src/TatchiPenRingu.Tests/TatchiPenRingu.Tests.csproj -c Release

# Build self-contained Windows Setup Wizard (.exe), portable ZIP & SHA-256 checksums
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/package-release.ps1 -Version 1.4.0
```

## Core Design & Safety Rules
Before opening a pull request, please make sure your changes respect these invariants:
1. **Strictly Stylus-Only Radial Wheel:** Never allow mouse clicks or finger touchscreen taps to trigger, hover, or select items in the radial wheel.
2. **Original Visual Identity & Accessibility:** Maintain TatchiPen Ringu's original machined charcoal/silver/electric-blue identity (do not imitate commercial third-party UI layouts), keep high WCAG contrast, comfortable pen tap targets, and `AutomationProperties` labels, and avoid neon glows or pointer trails/beams.
3. **Zero Keystroke Logging & Least Privilege:** Never add an always-on global keyboard hook, never log user keystrokes or coordinates, and keep the app unprivileged (`asInvoker`).
4. **Input Sanitization:** Any new editable Ring Editor action, path, URL, or bridge command must be validated through `InputSanitizer` and covered by automated tests.
5. **No Personal Info or Machine-Specific Data:** Never commit usernames, local paths, email addresses, API tokens, or real hardware serial/instance IDs.
6. **Cloud Sync Safety:** Keep `.gitignore` and `Directory.Build.props` clean so Google Drive hidden temp folders (`.tmp.drivedownload`, `.tmp.driveupload`, `desktop.ini`) never break Git or MSBuild.
7. **AI Attribution:** Retain the explicit **"TatchiPen Ringu was made with AI."** notice in documentation and About UI.
