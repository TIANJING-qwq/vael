<div align="center">

<img src="Assets/app.png" width="140" alt="Vael Logo" />

# Vael

**Lightweight all-in-one system toolbox · Desktop widgets · System tweaks**

**English** | [简体中文](README.md)

[![Release](https://img.shields.io/badge/release-v0.7.1-blue)](https://github.com/TIANJING-qwq/Vael/releases/latest)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![Avalonia UI](https://img.shields.io/badge/Avalonia-11.3-8A2BE2)](https://avaloniaui.net/)
[![FluentAvalonia](https://img.shields.io/badge/FluentAvalonia-2.2-0078D4)](https://github.com/amwx/FluentAvalonia)
[![Platform](https://img.shields.io/badge/platform-Windows-lightgrey)](#)
[![License](https://img.shields.io/badge/license-BSD--3-green)](LICENSE)

</div>

---

> 🤖 **AI Disclosure**: Most of this project — code, UI and documentation — is written by AI (DeepSeek). Humans handle requirements, review and releases.
>
> ⚠️ **Status**: Most features have not been fully verified yet. Please use with caution, especially system tweaks that modify the registry or services.

## Introduction

**Vael** is a Windows desktop toolbox built with **C# / .NET 8 + Avalonia UI**, in Fluent Design style.

One app packs: **17 desktop widgets** (clock / countdown / performance monitor / coin flip / random picker / pomodoro / calculator…), **114 system optimizations**, **115 Windows problem auto-fixes**, scheduled CCTV live TV, a meme gallery, a notification system, a plugin ecosystem, a web access limiter, auto updates, and more handy utilities.

> Pure client-side tool. No user data is collected; sensitive credentials are AES-encrypted and stored locally.

> 🌐 The UI ships with **Simplified Chinese / English** built-in switching (Settings → General → Interface language).

## Documentation

| Document | Description |
|----------|-------------|
| [Architecture](docs/ARCHITECTURE.md) | Technical architecture, module map, update / plugin / i18n pipelines |
| [Contributing](docs/CONTRIBUTING.md) | Environment, build & release commands, conventions, AI contribution policy |
| [Security & Privacy](docs/SECURITY.md) | Local data, AES credentials, telemetry policy, plugin & proxy boundaries |
| [FAQ](docs/FAQ.md) | Install, updates, AV false positives, admin rights, web limiter, languages |
| [Changelog](docs/CHANGELOG.md) | Version history |
| [Plugin Development](docs/PLUGIN_DEVELOPMENT.md) | Full plugin API guide |

---

## Feature Overview

### Desktop Widgets (rewritten in v0.7.0)

Independent floating windows on the desktop — **click to open / click again to close**. The manager page is a **category gallery**: pick a category, click a card, done. Right-click any floating widget for its menu (**Settings / Always on top / Close**); the close button only appears on hover.

| Category | Widgets |
|----------|---------|
| Time | Digital Clock, Gaokao Countdown, Custom Countdown, Pomodoro, Rest Reminder |
| System | Performance Monitor (CPU / memory / network), Battery, Disk Space, Memory Curve (60 s) |
| Fun | Dice, Coin Flip (**toss + spin animation**), Quote Card, Random Meme |
| Tools | Calculator, Random Name Picker (**slot-machine roll**), Random Question Number, Aqua Dock |

Highlights:

- **Material capsule switcher**: Mica / Acrylic / **Liquid Glass** (SKSL shader that refracts the desktop wallpaper) — switches every widget in real time
- **Session memory**: positions, pinned state and parameters are saved automatically and restored on restart
- **Non-linear animations**: fade+scale open/close, ease-out lottery rolls
- Plugins can register extra widget cards via `RegisterWidgetCard`

### System Optimizer (114 items)

One-click or per-item deep tweaks, covering:

- **Interface**: animation speed, menu delay, taskbar transparency, disabling Windows widgets…
- **Network**: TCP throughput, adapter power saving, DNS, removing traffic throttling…
- **Performance**: background apps, game scheduling, memory compression, Storage Sense…
- **Security / Privacy**: LSASS protection, telemetry, advertising ID, activity history…

Each item comes with a description and risk note, and can be reverted one-click.

### Windows Problem Doctor (115 entries)

Lag / no sound / no network / BSOD / unreadable USB drives… 115 common problems with:

- Keyword search by symptom
- **Manual fix** instructions
- **One-click auto fix** (service restart / registry / network stack reset, etc.)

### Web Access Limiter (v0.7.0)

Need to stop yourself (or a shared PC) from browsing? This feature:

- Runs a **local MITM proxy** on `127.0.0.1:18899` (self-signed root CA + per-domain leaf certificates)
- Configures **only your browsers** to use it (Chromium family via policy registry — Chrome / Edge / Brave / Vivaldi / Opera; Firefox via `user.js`) — the **system proxy is never touched**, so WeChat and other apps are unaffected
- Every web page gets **302-redirected to a local block page** (left 33% artwork + big English title, favicon included)
- Requires **administrator rights**; browsers must be restarted after toggling

Turn the switch off (also admin) and everything is restored: proxy config removed, root certificate uninstalled.

### CCTV Scheduled Live

- Uses **Edge WebView2** to open CCTV's official live page (`tv.cctv.com`) — official player and CDN, stable playback
- CCTV-1 General / CCTV-13 News
- Daily schedule (crosses midnight supported); auto full-screen playback at the scheduled time

### Notification System

- Acrylic translucent background, theme-aware
- Non-linear animations, automatic stacking
- Top-most display even when the main window is hidden

### Meme Gallery

- Images are **not bundled** with the app — downloaded on demand from GitHub Releases (zip streaming, no double disk usage)
- JPG / PNG / **animated GIF** / WebP and more
- Grid thumbnails + full-size preview + the Random Meme widget

### Plugin System

- Dynamically loaded third-party .NET 8 class libraries
- Full API: logging, notifications, system actions, config persistence, event subscription, custom tabs / widget cards / windows
- Per-plugin data directory, built-in management page with one-click enable/disable
- See **[Plugin Development Guide](docs/PLUGIN_DEVELOPMENT.md)**

### Browser Extension Linkage

- Built-in Chrome extension (`Extensions/browser-plugin/` — load it at `chrome://extensions`)
- Keyword hit → local IPC (`POST http://127.0.0.1:18520/notify`) → toast notification
- Optional auto action: **plays a chosen alert audio** (since v0.7.0; no more browser windows); an optional password prompt must fail/timeout before the action runs

### Auto Update

- GitHub Releases + silent installer upgrade (Inno Setup, in-place overwrite of the current directory)
- **Automatic best-route detection**: direct connection + 4 gh-proxy mirrors probed in parallel; the fastest wins (can also run manually)
- **GitHub API rate-limit fallback**: when `api.github.com` is throttled (60 req/h), the update checker falls back to the `releases/latest` 302 redirect and the Releases **Atom feed** for version info and notes
- Download progress + live speed + cancel, proxy support
- A dedicated **Update** page: version, codename, changelog timeline

### UI & Personalization

- **Player-style About & Settings pages** (v0.7.0): centered brand header + expandable info cards; Settings is split into **7 top tabs** (General / Appearance / Sounds / Update / Network / Notifications & Linkage / Security)
- **Mica / Acrylic** window materials (same pipeline as the widgets)
- Light / Dark / follow-system themes
- Global click sound effects (custom `.wav`)
- **Interface language**: Simplified Chinese / English, switchable in Settings (dictionary-based i18n)
- Custom title bar, tray, auto start, single instance

### Network Tools (bonus)

- Connectivity check, local / public IP display
- Portal auto-authentication (supports ikuai8 and common gateways, one-click / fully automatic)

---

## Getting Started

### Requirements

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- Windows 10 1809+ (CCTV needs the Edge WebView2 runtime)

### Download

Grab the installer for your platform from [GitHub Releases](https://github.com/TIANJING-qwq/Vael/releases/latest):

- **Windows** — `Vael_Setup_v*.exe` (Inno Setup installer) or portable `Vael_win-x64_*.zip`
- **Linux** — `Vael_linux-x64_*.deb` (`sudo apt install ./Vael_linux-x64_*.deb`; needs `dotnet-runtime-8.0`)
- **macOS** — `Vael_osx-arm64_*.dmg` / `Vael_osx-x64_*.dmg` (drag `Vael.app` into Applications; unsigned → right-click → Open the first time; needs .NET 8 runtime)

### Run from source

```bash
git clone https://github.com/TIANJING-qwq/Vael.git
cd Vael
dotnet restore
dotnet run
```

### Publish a standalone executable

```powershell
dotnet publish -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -o ./publish/win-x64
```

> Pushing a `v*` tag triggers CI that builds the Windows installer + portable ZIP, the Linux `.deb` package and two macOS `.dmg` images, and publishes the Release (`.github/workflows/release.yml`). See [Contributing](docs/CONTRIBUTING.md) for the release process.

---

## Project Structure (core)

```text
Vael/
├── Services/
│   ├── SystemOptimizer.cs            # System optimizer (114 items)
│   ├── WindowsProblemCatalog.cs      # Problem doctor (115 entries)
│   ├── GalleryService.cs             # Gallery (zip streaming)
│   ├── UpdateService.cs              # Auto update + best-route detection + web fallback
│   ├── WebBlockService.cs            # Web access limiter (local MITM proxy)
│   ├── LocalizationService.cs        # i18n (zh-CN / en-US)
│   └── LocalIpcServer.cs             # Browser extension IPC (127.0.0.1:18520)
├── Views/
│   ├── WidgetView.axaml(.cs)         # Widget manager — category gallery (17 widgets + materials)
│   ├── SimpleWidgetWindow.axaml.cs   # Generic floating widget window (materials/session/menu)
│   ├── UpdateView.axaml              # Update page (changelog timeline)
│   ├── GalleryView.axaml             # Meme gallery
│   └── OptimizationView.axaml        # System optimizer
├── Assets/i18n/                      # Language dictionaries (en.json)
├── Extensions/browser-plugin/        # Built-in browser extension
├── Plugins/                          # Plugin system
└── .github/workflows/release.yml     # One-click release pipeline
```

---

## Configuration File Locations

| Platform | Path |
|----------|------|
| Windows | `%APPDATA%\SchoolBusytools\` |

Contains: `config.json` (incl. widget session), `secure.key`, `logs/`, `gallery/`, `cover_cache/`, `plugins/{id}/`, `pending_update/`, `webblock-ca.pfx`. Falls back to the app directory when `%APPDATA%` is not writable.

---

## Tech Stack

| Category | Technology | Version |
|----------|-----------|---------|
| Language | C# | 12 |
| Runtime | .NET | 8 |
| UI framework | Avalonia UI | 11.3 |
| Design system | FluentAvalonia | 2.2 |
| Video playback | WebView2 (Edge) | 1.0 |
| JSON | Newtonsoft.Json | 13.0 |
| Auto update | Updatum | 1.4 |
| Materials | DWM (Mica/Acrylic) + ACCENT blur + SKSL liquid glass | - |
| i18n | Built-in dictionary (`Assets/i18n/en.json`) | - |

---

## FAQ (short)

See the full **[FAQ](docs/FAQ.md)** for details.

**Q: First launch is slow?**
A: The single-file exe needs to extract itself first, ~2–5 s, then it's normal.

**Q: CCTV won't play?**
A: It depends on the Edge WebView2 runtime — preinstalled on Windows 11; install the Evergreen runtime on Windows 10.

**Q: Antivirus flags it?**
A: Unsigned binaries get heuristic false positives. **Huorong reporting `SBtools.dll` as `HEUR:Trojan/Distool.a` is a false positive** — it re-triggers on every new build because the hash changes. Add the Vael install folder to Huorong's trust zone before updating, or submit the sample to Huorong's forum for review. See [Security & Privacy](docs/SECURITY.md) and the [FAQ](docs/FAQ.md).

**Q: Widgets didn't restore / no animations?**
A: Sessions are saved automatically (on close and periodically) and restored within ~3 s of launch; animations require Windows visual effects to be enabled.

**Q: Mica/Acrylic has no effect?**
A: Acrylic uses ACCENT compositing blur (Windows 10 1803+); Mica needs Windows 11; light theme falls back to an opaque background.

**Q: Auto update fails?**
A: Enable "Auto-detect best route" in Settings → Update (probes direct + gh-proxy mirrors), or pick a mirror manually. GitHub API rate limits are already handled by the built-in web fallback.

---

## Changelog (excerpt)

### v0.7.1
- **Update fallback for GitHub API rate limits**: `releases/latest` 302 redirect + Releases Atom feed — version checks, changelog, route detection and downloads all survive the 60 req/h API cap

### v0.7.0
- **Widget rewrite v2**: category gallery manager, new floating cards, hover-revealed close button, right-click menu (Settings / Always on top / Close)
- **Player-style About & Settings** redesign; Settings split into 7 tabs
- **Auto best-route detection** for update downloads (direct + 4 gh-proxy mirrors, parallel probes)
- **Plugin linkage plays alert audio** instead of opening browser windows
- **Web access limiter** (local MITM proxy redirects pages to a block page)

### v0.6.x
- Fixed the always-failing auto update (installer AppMutex); CCTV schedule saving; real network toggle; auto-start mutex & rollback; navigation / widget / material persistence
- Antivirus warning dialog before updates + installer path selection (v0.6.1)
- About page redesign + responsive fixes (v0.6.2 / v0.6.3)

Full history: **[Changelog](docs/CHANGELOG.md)**.

---

## Contributing

Issues and PRs are welcome: Fork → feature branch → commit → Pull Request. Please read **[CONTRIBUTING.md](docs/CONTRIBUTING.md)** first — including the AI contribution policy (AI-generated code is welcome but must be reviewed by a human).

## License

**BSD-3 License**.

---

<div align="center">

**Vael · tianjing & deepseek**

⭐ If this project helps you, please give it a Star!

</div>
