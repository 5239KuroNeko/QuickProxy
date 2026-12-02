<p align="center">
  <img src="src/QuickProxy.App/Assets/quickproxy-enabled.png" alt="QuickProxy" width="96" height="96" />
</p>

<h1 align="center">QuickProxy</h1>

<p align="center">
  <a href="LICENSE.txt"><img src="https://img.shields.io/badge/license-MIT-yellow.svg" alt="License: MIT" /></a>
  <a href="https://github.com/5239KuroNeko/QuickProxy/releases"><img src="https://img.shields.io/badge/platform-Windows%20x64-0078D4?logo=windows&logoColor=white" alt="Platform" /></a>
  <a href="https://dotnet.microsoft.com/"><img src="https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white" alt=".NET" /></a>
  <a href="https://github.com/5239KuroNeko/QuickProxy/releases/latest"><img src="https://img.shields.io/github/v/release/5239KuroNeko/QuickProxy?include_prereleases&label=release" alt="Release" /></a>
  <a href="https://github.com/5239KuroNeko/QuickProxy/releases"><img src="https://img.shields.io/github/downloads/5239KuroNeko/QuickProxy/total?label=downloads" alt="Downloads" /></a>
</p>

<p align="center">
  <a href="README.md">中文</a> · <a href="README.en.md">English</a> · <a href="README.ja.md">日本語</a>
</p>

A Windows tray utility that toggles the **current user’s** system HTTP proxy, copies terminal commands with proxy environment variables, and launches configured apps with those settings applied.

It does **not** run a proxy service or hijack global traffic — it only flips the system proxy and injects environment variables into processes you start through it.

## Download

Pick what you need from [Releases](https://github.com/5239KuroNeko/QuickProxy/releases):

| Package | Notes |
| --- | --- |
| **Portable** `QuickProxy-*-win-x64-portable.zip` / `QuickProxy.App.exe` | Unpack or copy into any **writable** folder |
| **Setup.exe** `QuickProxy-Setup-*.exe` | Installs to `%LOCALAPPDATA%\Programs\QuickProxy` (no admin) |
| **MSI** `QuickProxy-*-x64.msi` | Same target; suited to fleet / enterprise deploy |

Self-contained win-x64; no separate .NET install required.

## Quick start

1. Download the portable build or an installer and start the app
2. It stays in the **notification area** (system tray)
3. Open Settings, enter your HTTP proxy address, and save

Startup behavior:

- **Single instance**: a second launch only activates the running one
- Startup **reads** the system proxy state and does **not** turn the proxy on by itself
- Closing the settings window only hides it; use **Exit** on the tray menu to quit

## Tray

- **Left-click**: toggle the system proxy
- **Right-click menu**:
  - View / toggle the real system proxy state and address
  - Copy proxy environment commands (PowerShell / CMD / Git Bash)
  - Open a terminal with the proxy environment applied
  - Launch configured apps (optional app icons; optional `--proxy-server`)
  - Settings / start with Windows / Exit

Copied commands affect only the **current terminal and its child processes**. They do not change user or machine environment variables.

## Settings overview

- **Overview**: system proxy status, saved config, quick launch and terminal entry points
- **Proxy & bypass**: edit the HTTP proxy address and bypass list; probe reachability
- **Apps**: manage launch entries; create Desktop / Start Menu shortcuts named with `(quickproxy)` that start through QuickProxy
- **Startup & appearance**: auto-start, startup delay, theme, and UI language (Chinese / English / Japanese)

If the live system proxy address differs from the saved config, QuickProxy asks which one to use.

### Chromium-based agents / desktop clients

ChatGPT Desktop, Antigravity, and similar Chromium-based agents often **ignore** system proxy environment variables and need a `--proxy-server` launch flag instead.

For those entries, enable **Append --proxy-server at launch** under Apps. When you start them from QuickProxy (tray, quick panel, or a `(quickproxy)` shortcut), the flag is added from the saved proxy address automatically — without changing global system settings or rewriting your custom argument text.

Apps that already honor `HTTP_PROXY` / `HTTPS_PROXY` usually do not need this option.

## Configuration file

`quickproxy.json` lives in the **same folder** as `QuickProxy.App.exe`.

Keep the app in a user-writable location (do not drop the portable build into `Program Files` or other read-only paths). Save failures are reported clearly; the app will not silently write elsewhere.

## System proxy behavior

- Touches only the current user’s Internet Settings manual proxy (`ProxyEnable` / `ProxyServer`); **no admin rights**
- Does not change `ProxyOverride`, WinHTTP, or PAC
- A **normal exit turns the system proxy off and keeps the address**; forced kill / crash cleanup is not guaranteed

## Build from source

Requires Windows x64, the .NET SDK (see `global.json`), and PowerShell 7.

```powershell
# Tests
dotnet test QuickProxy.sln -c Release

# Portable single-file → artifacts/singlefile/
pwsh -NoProfile -File scripts/publish-singlefile.ps1

# Setup.exe + MSI (requires Inno Setup and WiX CLI locally)
pwsh -NoProfile -File scripts/publish-installers.ps1
```

`artifacts/` is gitignored; ship builds via GitHub Releases.

## License

MIT. The runtime includes a self-contained .NET and [WPF-UI](https://github.com/lepoco/wpfui). See `THIRD-PARTY-NOTICES.md`.
