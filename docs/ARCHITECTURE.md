# Vael Architecture

> Applies to **v0.7.1** · Last updated: 2026-12
>
> 🤖 Like the rest of the project, most of this document and the code it describes is AI-authored, and most features have not been fully verified yet.

This document describes how Vael is built: the technology choices, how the code is organized, and the pipelines behind auto-update, plugins/IPC, the web access limiter, i18n, and the build/release process.

---

## 1. High-Level Overview

Vael is a **single-process .NET 8 desktop app** built on **Avalonia UI 11.3 + FluentAvalonia 2.2**, targeting **Windows first** (Linux/macOS builds exist but most system features are Windows-only and gated at runtime).

```text
┌──────────────────────────────────────────────────────────────┐
│                          MainWindow                          │
│   Sidebar navigation → ContentFrame.Navigate(typeof(View))   │
└───┬────────┬────────┬────────┬────────┬────────┬─────────────┘
    │        │        │        │        │        │
 Features  Optimizer  Problems  Widgets  Gallery  Update/Plugins/
 Network   (114)      (115)     (17)              Settings/About…
    │        │         │         │        │        │
    ▼        ▼         ▼         ▼        ▼        ▼
┌────────────────────── Services layer ────────────────────────┐
│ ConfigManager   SecureStorage   LogService   HttpClientFactory│
│ SystemOptimizer WindowsProblemCatalog GalleryService          │
│ UpdateService   WebBlockService LocalizationService          │
│ LocalIpcServer  NetworkMonitor  ClickSoundService            │
│ PlaybackScheduler CctvChannels AutoStartManager WindowBackdrop│
└──────────────────────────────────────────────────────────────┘
     ▲            ▲              ▲              ▲
  Browser      Plugins/       Assets/i18n    GitHub Releases
  extension    (DLLs)         (en.json)      (update / gallery)
```

A few naming facts that help when reading the code:

- The product name is **Vael**, but the assembly and root namespace are **`SBtools`** (historical name `SchoolBusytools`), and the config directory is `%APPDATA%\SchoolBusytools\`.
- Almost all UI is built **code-first** (C# constructing Avalonia controls); only a handful of pages use `.axaml` (MainWindow, SettingsView, GalleryView, dialogs…).
- The architecture is **pragmatic code-behind + a thin ViewModel layer** (`ViewModels/`, `ViewModelBase`, ReactiveUI is referenced but used lightly) rather than a strict MVVM pattern. Services are mostly singletons (`Instance` pattern) or static classes.

## 2. Technology Stack

| Layer | Choice | Notes |
|-------|--------|-------|
| Runtime | .NET 8 (`net8.0-windows` output for the Windows build) | C# 12, file-scoped namespaces |
| UI | Avalonia 11.3.12 + FluentAvalonia 2.2.0 + Avalonia.Themes.Fluent | Fluent Design look |
| Rendering extras | SkiaSharp 2.88 | SKSL shader for the "liquid glass" material |
| Window materials | DWM Mica / Acrylic via `TransparencyLevelHint` + Win32 ACCENT blur | Light theme falls back to opaque |
| Video | Microsoft.Web.WebView2 (CCTV official page), LibVLCSharp 3.8 as fallback | `VideoLAN.LibVLC.Windows` ships the native VLC bits |
| JSON | Newtonsoft.Json | Config + IPC payloads (widget session uses `System.Text.Json`) |
| Update | Updatum 1.4 + custom `HttpClient` download + Inno Setup installer | See §7 |
| Reactive | ReactiveUI / System.Reactive | Light usage in ViewModels |

## 3. Code Organization

```text
Vael/
├── Program.cs               # Entrypoint: logging setup, single instance, startup args
├── App.axaml(.cs)           # Theme application, splash window, autostart detection,
│                            # plugin loading after the main window is ready
├── MainWindow.axaml(.cs)    # Shell: sidebar navigation, tray, toasts, update orchestration,
│                            # session restore, global network monitor hookup
├── Services/                # Feature services (see §4)
├── Models/                  # ConfigManager, SecureStorage, GalleryItem,
│                            # WindowsProblem, NetworkDetector, WiFiAuthenticator
├── ViewModels/              # Thin ViewModels (tabs, status, tools)
├── Views/                   # Pages & windows (code-behind; *.axaml where XAML helps)
├── Controls/                # LiquidGlass (SKSL decorator), MarkdownRenderer,
│                            # NotificationToast, ToastHost
├── Plugins/                 # Plugin contract: IXiYuePlugin, IPluginContext,
│                            # PluginManager, PluginContext, BuiltinDemoPlugin
├── Extensions/browser-plugin/  # Chrome extension (content/background scripts + popup)
├── Assets/i18n/             # en.json dictionary (key = Chinese source string)
├── Sounds/                  # Built-in .wav effects
├── installer.iss            # Inno Setup script (receives /DAppVersion=)
├── build.ps1 / publish.ps1  # Local build / release scripts
└── .github/workflows/release.yml  # CI build + release on v* tags
```

### Navigation model

`MainWindow.axaml.cs` maps a string tag to a page type in one `switch`:

```csharp
case "optimization": ContentFrame.Navigate(typeof(OptimizationView)); break;
case "widgets":      ContentFrame.Navigate(typeof(WidgetView));       break;
```

Plugins can add extra sidebar tabs via `context.RegisterTab(title, buildPage)`, which is unhooked automatically when the plugin is disabled. Floating widget windows, the CCTV player and dialogs live outside the frame.

## 4. Key Services

| Service | Responsibility |
|---------|----------------|
| `ConfigManager` | Singleton config store (`config.json`). Exposes typed properties that **save on set**. Owns `AppDataDir` (`%APPDATA%\SchoolBusytools`, falling back to the app directory when `%APPDATA%` is unwritable) and the widget session blob. |
| `SecureStorage` | AES encryption for credentials (portal password, quit password). Random key stored in `secure.key`. |
| `LogService` | File + in-app logging (`logs/`, viewable in the Lab page). |
| `SystemOptimizer` | **114 declarative `OptimizationItem`s** (id, category, name, description, risk). Each item maps to apply/restore/check lambdas that run registry / service / PowerShell actions. |
| `WindowsProblemCatalog` | **115 `WindowsProblem` entries** (symptom, manual steps, `ProblemAction` list for one-click fixes). |
| `GalleryService` | Meme gallery: downloads a ZIP asset from the `gallery` GitHub release, streams entries (no double disk usage), caches thumbnails, supports animated GIF/WebP. |
| `UpdateService` | Auto update pipeline (see §7). |
| `WebBlockService` | Web access limiter (see §8). |
| `LocalizationService` | i18n engine (see §9). |
| `LocalIpcServer` | HTTP listener on `127.0.0.1:18520` for the browser extension (see §6). |
| `NetworkMonitor` | App-wide connectivity watcher; raises `StatusChanged` / `AuthenticationAttempted` events consumed by portal auth and plugins. |
| `ClickSoundService` | Global click sounds + named playback used by the plugin-linkage alert. |
| `PlaybackScheduler` / `CctvChannels` | CCTV scheduled playback; channel list with daily source refresh from the `best-fan/iptv-sources` feed, cached to `cctv_sources.json`. |
| `AutoStartManager` | Registry/scheduled-task auto start; startup runs with `--autostart` so the app knows it was started by the system. |
| `WindowBackdropService` | Applies Mica/Acrylic per window; dark-mode only, opaque fallback in light theme. |
| `HttpClientFactory` | Shared `HttpClient` with consistent TLS/timeout settings. |
| `S` | Assembles command strings at runtime via `string.Concat` so sensitive command literals (e.g. `taskkill`) do not appear verbatim in the DLL — reduces heuristic AV signatures. |
| `PlatformInfo` | Feature gates (`CanUseCctv`, `CanUseOptimization`…) for cross-platform builds. |

## 5. Widget Subsystem (v2)

- **`Views/WidgetView.axaml.cs`** — the manager page. A static `Catalog` array defines all **17 widgets** with `(key, Segoe Fluent glyph, name, description, category)` across four categories: 时间 Time (clock, gaokao countdown, custom countdown, pomodoro, rest reminder), 系统 System (performance, battery, disk, memory curve), 趣味 Fun (dice, coin flip, quote card, random meme), 工具 Tools (calculator, random name picker, random question number, Aqua Dock). The page builds a category gallery + material capsule chips; a 1.2 s timer refreshes the "enabled" dots.
- **`Views/SimpleWidgetWindow.axaml.cs`** — the generic floating window. One class hosts every widget via a `Config` (title, kind, size, tick callback). It owns:
  - **Materials** (`Materials`: 云母 Mica / 亚克力 Acrylic / 液态玻璃 Liquid Glass). Mica/Acrylic go through Avalonia's `TransparencyLevelHint`; Liquid Glass mounts the `Controls/LiquidGlass` SKSL decorator that samples the desktop wallpaper for a refraction effect (parameters are captured on the UI thread and rendered on the compositor thread; shader failures degrade to a frosted layer instead of crashing).
  - **Session** (`SaveSession` / `RestoreSession`): window list serialized into `ConfigManager.WidgetSession`, saved on close and periodically; restored at startup (logged as “小组件会话已恢复（N 个）”）.
  - **Per-widget chrome**: hover-revealed ✕ button, right-click menu (Settings / Always on top / Close), rounded (18 px) card look.
- **`Views/DockWindow.cs`** — Aqua Dock (macOS-style dock) with icon extraction and independent persistence.
- Plugins register extra cards through `WidgetView.RegisterPluginCard`, deduplicated by `(pluginId, title)`.

## 6. Plugin System & Browser-Extension IPC

### In-process plugins

- `PluginManager` scans `Plugins/*.dll` next to the executable, reflects for `IXiYuePlugin` implementations, and activates them with a `PluginContext`.
- There is **no assembly-load-context isolation**: plugins run fully trusted inside the main process. Exceptions around load/activate are caught and surfaced in the Plugins page; a crash inside plugin UI code is not sandboxed.
- Enable/disable is persisted in config (`DisabledPlugins`); disabling calls `OnUnload`, removes registered UI and detaches the context. DLLs cannot be truly unloaded in-process — "disable" means deactivate.
- Each plugin gets its own data directory: `%APPDATA%\SchoolBusytools\plugins\{PluginId}\` with a `config.json` managed through `IPluginContext.GetConfig* / SetConfig*`.

### Browser extension → Vael

```text
browser extension (content.js hits keyword)
        │  POST http://127.0.0.1:18520/notify  { title, message }
        ▼
LocalIpcServer (HttpListener, CORS: *, localhost only)
        │
        ├─ toast notification (MainWindow.PushToast)
        ├─ KeywordMatched event → plugins
        └─ optional auto action (if 自动联动 enabled):
              password prompt window (timeout = execute)
              → success/failure → ClickSoundService.PlayNamed(alert wav)
```

Since v0.7.0 the auto action **plays a selected alert audio** instead of opening browser windows; the legacy volume-hold / overlay / open-window options were removed. The listener binds only to loopback; if `HttpListener` lacks the URL ACL, the log suggests the `netsh http add urlacl` fix.

## 7. Auto-Update Pipeline

`UpdateService` (singleton) orchestrates check → route → download → install:

1. **Check** — Updatum against GitHub Releases, with a local double-check of the version comparison (guards against "already latest but updates anyway"). Asset regex matches `Vael.*{rid}.*\.zip` / the installer for forced updates.
2. **API rate-limit fallback** (v0.7.1) — unauthenticated `api.github.com` is capped at 60 req/h and often 403s on shared IPs. When the API fails, Vael:
   - reads the **`https://github.com/{owner}/{repo}/releases/latest` 302 redirect** to extract the latest tag (no API quota involved), then constructs the `Vael_Setup_{tag}.exe` URL from CI's fixed naming;
   - fetches release notes from the **Releases Atom feed** (`releases.atom`), stripped to plain text.
   This fallback covers the version check, the online changelog, route detection and forced-test updates.
3. **Route detection** (`DetectBestLineAsync`) — candidates: direct + `gh-proxy.com` / `gh-proxy.org` / `v4.gh-proxy.org` / `v6.gh-proxy.org`. Each is probed with a 1 KB `Range` request against the latest installer; the fastest latency wins. Enabled by default (`UpdateProxyAuto`) and runs before every download; results are shown on the Update page.
4. **Download** — custom `HttpClient` through the chosen prefix, progress + speed events, cancel support, files staged under `%APPDATA%\SchoolBusytools\pending_update`.
5. **Install** — the Inno Setup installer is launched `/SILENT|/VERYSILENT /NORESTART /DIR="<current exe dir>" /LOG="logs\setup_update.log"` (in-place overwrite, so portable installs don't spawn a second copy), with `SUPPRESSMSGBOXES` in silent mode. The app writes `update_attempt.txt` + `relaunch_args.txt` (e.g. `--autostart`), then exits quickly so the installer can replace locked files. Next start consumes the attempt marker and surfaces an "update unfinished" notice if the installer was blocked (e.g. by antivirus quarantine).
6. **Pre-install guard** — before downloading/installing, an in-app dialog asks the user to close Huorong or add a trust-zone exclusion (see [SECURITY](SECURITY.md) — known false positive `HEUR:Trojan/Distool.a`).

## 8. Web Access Limiter (MITM)

`WebBlockService` implements "limit browser web access" without touching the system proxy:

```text
browser ── proxy(127.0.0.1:18899) ──► TcpListener
                                        │ CONNECT/GET → 302 → local block page
    block page: /left.png (Assets/webblock-left.png, left 33%)
                /favicon.jpg (Assets/webblock-title.jpg)
                big English title + small Chinese text
```

- **TLS termination**: a self-signed root CA (`CN=Vael Web Block Root CA`, exported as `webblock-ca.pfx` with a fixed password) is generated and installed into the machine Trusted Root store; per-host leaf certificates are minted and cached so browsers don't warn while the limiter is on. All traffic stays local — the proxy never forwards anywhere, it only answers with the redirect.
- **Per-browser proxy, not system proxy**: Chromium-family browsers (Chrome/Edge/Brave/Vivaldi/Opera) are pointed at `127.0.0.1:18899` through their **policy registry keys**; Firefox gets a generated `user.js`. Therefore WeChat and other non-browser apps are unaffected.
- **Enable/Disable both require administrator** (policy registry + certificate store). Disable removes the proxy config, uninstalls the root CA and stops the listener; legacy firewall-rule leftovers from the v0.7.0-preview design are cleaned up on both paths.
- **Preview mode** starts only the local listener and opens the block page in the default browser (no proxy applied).
- `StartIfEnabled()` re-runs the local service at app start; browsers need a restart after toggling because they cache proxy settings.

## 9. Internationalization (i18n)

`Services/LocalizationService.cs` implements a **source-language dictionary** approach:

- The Chinese UI text is the **key**; `Assets/i18n/en.json` maps `"中文原文" → "English"`. Missing keys fall back to the Chinese text.
- **XAML/static text**: `ApplyTo(visualRoot)` walks the visual tree and translates `TextBlock.Text`, string `ContentControl.Content`, `TabItem.Header`, `MenuItem.Header`, `TextBox.Watermark` and `Window.Title`. It is idempotent and reversible — a reverse map (English → Chinese) lets toggling back restore the originals.
- **Code strings**: `Loc.T("中文")` returns the mapped value for the current language.
- **Switching**: Settings → General → Interface language (`zh-CN` / `en-US`) → `SetLanguage` persists to config and raises `LanguageChanged`; MainWindow rebuilds/re-applies pages. Some dynamically generated text only refreshes when the page is reopened.

## 10. System Optimizer & Problem Doctor

- Optimizer items are data + lambdas: `Apply` typically wraps a `reg add` / `sc config` / PowerShell one-liner (executed via a temp script under `AppDataDir\tmp`), `Restore` writes the Windows default back, `Check` reads the current state to render badges. Actions that need elevation expect the app to be running as admin.
- Problem entries (`Models/WindowsProblem.cs`) declare `ProblemAction`s (service restart, registry set, network-stack reset, command run…) plus manual instructions; `WindowsProblemsView` offers search + one-click execution with logging.
- Both catalogs are **static data files in code** — adding an entry is a one-array change (see [CONTRIBUTING](CONTRIBUTING.md)).

## 11. CCTV Pipeline

- `PlaybackScheduler` evaluates the schedule (enabled, start/end time crossing midnight, weekday mask) stored in config.
- `CctvChannels` holds the two channels (CCTV-1 / CCTV-13) with built-in official URLs plus IPTV sources; the daily updater fetches `cn_cctv.m3u8` from `best-fan/iptv-sources`, filters out URLs without explicit channel ids (prevents "every channel plays CCTV-5"), and caches to `cctv_sources.json`.
- `CctvWebPlayerWindow` opens `tv.cctv.com` in **WebView2** (official player + CDN). LibVLC remains as fallback for sources without a web page. The scheduler triggers full-screen playback at the configured time.

## 12. Data & Persistence Layout

```text
%APPDATA%\SchoolBusytools\        (falls back to <exe>\SchoolBusytools\ when unwritable)
├── config.json                   # All settings, incl. widget session, plugin enable lists
├── secure.key                    # AES key for credential encryption (do not sync/commit)
├── webblock-ca.pfx               # Web-limiter root CA (created only when used)
├── update_attempt.txt            # Pending-update marker
├── relaunch_args.txt             # Post-update relaunch mode (--autostart)
├── cctv_sources.json             # Cached daily IPTV sources
├── logs/                         # App log + setup_update.log
├── gallery/                      # Downloaded meme gallery content
├── cover_cache/                  # Widget/gallery cover cache
├── pending_update/               # Staged update artifacts
├── plugins/{id}/config.json      # Per-plugin data
└── tmp/                          # Optimizer temp scripts
```

## 13. Build & Release

Two equivalent paths produce the same artifacts:

**Local scripts**

- `build.ps1` — clean → `dotnet publish` for `win-x64 / linux-x64 / osx-arm64 / osx-x64` (framework-dependent) → verify/copy LibVLC native bits → ZIP per RID (excluding `.pdb/.xml`) → compile `installer.iss` with ISCC.
- `publish.ps1 -Version x.y.z [-SkipPublish] [-KeepArtifacts]` — rewrites the version in `SBtools.csproj` + `installer.iss`, publishes win-x64, verifies VLC, makes the ZIP and `Vael_Setup_v{x.y.z}.exe`, then creates/uploads the GitHub Release via `gh` (skipped with `-SkipPublish`). Cleans `publish/ obj/ bin/` afterwards.

**CI (preferred)** — `.github/workflows/release.yml` on a `v*` tag:

1. `build` job: matrix over the four RIDs → `dotnet publish -c Release -r <rid> --self-contained false` → copy LibVLC (win-x64) → zip as `Vael_{rid}_{tag}.zip`.
2. `installer` job (windows-latest): publish win-x64, `choco install innosetup`, compile with `/DAppVersion={tag}` → `Vael_Setup_{tag}.exe`.
3. `release` job: merge artifacts and publish with `softprops/action-gh-release` (auto-generated notes).

The updater relies on these exact asset names (`Vael_*_{tag}.zip`, `Vael_Setup_{tag}.exe`) for its web fallback, so renaming assets breaks updates.

## 14. Windows-Specific Notes & Known Caveats

- **Materials**: Mica needs Windows 11 + dark theme; Acrylic uses ACCENT blur (Win10 1803+); Liquid Glass needs a visible wallpaper and a working GPU pipeline, and silently degrades on shader failure (SKSL has no `smoothstep`; parameters are snapshotted on the UI thread because `Render` runs on the compositor thread).
- **Admin**: the web limiter, "run as administrator" auto start (a scheduled task with `/rl highest`), and several optimizer/repair actions expect elevation. UAC prompts are avoided via that scheduled task.
- **Splash & tray**: a splash window with progress stages runs during startup (skippable); the app supports tray minimize, single instance and `--autostart` silent starts.
- **No code signing**: binaries are unsigned; expect AV heuristics to occasionally flag new builds (see [SECURITY](SECURITY.md)).
- **Plugin trust**: plugins are in-process and fully trusted — there is no permission sandbox (see [SECURITY](SECURITY.md#plugins)).

---

*Part of the Vael documentation: [README](../README_EN.md) · [CONTRIBUTING](CONTRIBUTING.md) · [SECURITY](SECURITY.md) · [FAQ](FAQ.md) · [CHANGELOG](CHANGELOG.md)*
