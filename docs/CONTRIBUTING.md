# Contributing to Vael

> Applies to **v0.7.x** · Last updated: 2026-12

First things first:

> 🤖 **AI Disclosure**: Most of Vael — code, UI design and documentation — is written by AI (DeepSeek), with humans doing requirements, review and releases. **AI-generated contributions are welcome**, but they must be reviewed by a human before being merged (see [AI contributions](#ai-contributions)).
>
> ⚠️ Please keep in mind that **most features have not been fully verified yet** — test your changes on a machine you can afford to reset, and prefer reversible changes.

Thank you for helping make Vael better! This guide covers the environment, build/release commands, code structure, and the conventions PRs are expected to follow.

---

## 1. Environment

| Requirement | Notes |
|-------------|-------|
| Windows 10 1809+ (Windows 11 recommended) | Mica material and several tweaks are Win11-only |
| [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) | `dotnet --version` should report 8.x |
| Git | Any recent version |
| Optional: [Inno Setup 6/7](https://jrsoftware.org/isinfo.php) | Only needed to build the installer locally |
| Optional: Edge WebView2 runtime | Only needed for the CCTV live feature |

## 2. Build & Run

```bash
git clone https://github.com/TIANJING-qwq/Vael.git
cd Vael
dotnet restore
dotnet run          # run the app from source
dotnet build        # compile only
```

### Publish

Framework-dependent single-folder publish (what CI does):

```bash
dotnet publish -c Release -r win-x64 --self-contained false -o ./publish/win-x64
```

Self-contained single file:

```powershell
dotnet publish -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -o ./publish/win-x64
```

> The win-x64 build needs the LibVLC native files (`libvlc.dll`, `libvlccore.dll`, `plugins/`). They come from the `VideoLAN.LibVLC.Windows` NuGet package; if missing, copy them from `%USERPROFILE%\.nuget\packages\videolan.libvlc.windows\3.0.21\build\x64\`.

### Full pipelines

| Script | What it does |
|--------|--------------|
| `build.ps1` | Publishes **win-x64 / linux-x64 / osx-arm64 / osx-x64**, verifies VLC dependencies, creates one ZIP per RID, compiles the Inno Setup installer |
| `publish.ps1 -Version 0.7.2 [-SkipPublish] [-KeepArtifacts]` | Bumps the version in `SBtools.csproj` + `installer.iss`, publishes win-x64, builds ZIP + `Vael_Setup_v0.7.2.exe`, creates the GitHub Release via `gh` (or skips it), then cleans up |
| `.github/workflows/release.yml` | **CI (preferred)**: pushing a tag `v*` builds all four platforms + the Windows installer and publishes the Release automatically |

Typical release flow:

```bash
# after merging version bumps + changelog
git tag v0.7.2
git push origin v0.7.2     # CI takes over
```

> The auto-updater parses CI's fixed asset names (`Vael_{rid}_{tag}.zip`, `Vael_Setup_{tag}.exe`). Never rename release assets.

## 3. Project Layout

See [ARCHITECTURE.md](ARCHITECTURE.md) for a full tour. Quick map:

```text
Services/    feature services (optimizer, updater, web limiter, i18n, IPC…)
Models/      config & data types (ConfigManager, SecureStorage, WindowsProblem…)
Views/       pages and windows (code-behind; .axaml only where it helps)
Controls/    reusable controls (LiquidGlass, NotificationToast, MarkdownRenderer)
ViewModels/  thin ViewModels
Plugins/     plugin contract + manager + built-in demo plugin
Extensions/browser-plugin/   Chrome extension
Assets/i18n/ en.json UI dictionary
```

Common tasks:

- **New page**: create `Views/MyView.axaml(.cs)`, add a `case "myview"` to the navigation switch in `MainWindow.axaml.cs`, add a sidebar entry.
- **New widget**: add an entry to the `Catalog` array in `Views/WidgetView.axaml.cs` (key, glyph, name, description, category) and implement the content in `SimpleWidgetWindow`'s kind switch. Update the count in READMEs.
- **New optimizer item**: append to `SystemOptimizer.AllItems` with apply/restore/check lambdas.
- **New problem entry**: append `P(id, category, symptom, …)` in `WindowsProblemCatalog.cs`.
- **New plugin**: follow [PLUGIN_DEVELOPMENT.md](PLUGIN_DEVELOPMENT.md).

## 4. Coding Conventions

- **C# 12, .NET 8**, file-scoped namespaces (`namespace SBtools.Services;`).
- UI is mostly **code-built**; keep new pages consistent with the existing code-behind style unless the page clearly benefits from XAML.
- **Logging**: use `LogService.Log(message, "category")` — never `Console.WriteLine`.
- **Settings**: add typed properties to `ConfigManager` (they persist on set). Encrypt secrets through `SecureStorage`, never store them plaintext.
- **UI strings**: write them in Chinese first — that string is the i18n key. If you introduce new UI text, add matching entries to `Assets/i18n/en.json` (key = the Chinese source string, value = English). `Loc.T("中文")` is used for strings built in code.
- **Cross-platform**: gate Windows-only features behind `PlatformInfo` / `OperatingSystem.IsWindows()`.
- **Admin-only features** (registry writes, certificate store, policy registry) must check and report privileges instead of crashing.
- Failures in background/render paths should **log and degrade**, not throw (see `Controls/LiquidGlass.cs` for the pattern and its two hard-learned rules).

## 5. Commit & PR Conventions

The repo uses Conventional-Commit-flavored, Chinese-language subjects:

```text
feat(模块): 新功能说明
fix(模块): 修复说明
ui: 界面调整
docs: 文档调整
chore: 版本 0.7.2 / 仓库杂务
release: v0.7.1——一句话总览
```

PR rules:

1. One logical feature/fix per PR; branch off `main` with a descriptive name (`feat/widget-timer`).
2. **Describe how you tested it** — especially for optimizer/problem entries (which Windows version, elevated or not).
3. Update the docs that your change affects: `docs/CHANGELOG.md` (new section or bullet under the unreleased part), READMEs, and the relevant `docs/*.md`.
4. Don't bump versions or edit `installer.iss`'s version by hand in feature PRs — `publish.ps1` / CI own release versioning.
5. Never commit build output (`bin/`, `obj/`, `publish/`) or user data.
6. Do **not** weaken security boundaries in the name of convenience (e.g. silently removing admin checks, widening IPC to non-loopback, shipping the AES key).

### Bug reports

Include: Vael version (About page), Windows version, whether it ran elevated, steps to reproduce, and the log files under `%APPDATA%\SchoolBusytools\logs\`. For update failures attach `setup_update.log` too.

## 6. Documentation Contributions

- Documentation lives in `README.md` (中文), `README_EN.md` and `docs/*.md`. All are English/Chinese Markdown in **UTF-8 (no BOM)**.
- Keep the bilingual pair in sync: if you change a fact in one README, mirror it in the other.
- The docs follow the current state of the app; when behavior changes, update ARCHITECTURE/SECURITY/FAQ in the same PR.

## 7. AI Contributions

Vael is largely AI-developed, and we're comfortable with that — under a few rules:

1. **Disclose it.** Say in the PR description that the code is AI-generated (and which tool, if you like).
2. **A human must review** the diff: AI output can look right while being subtly wrong — run the feature, not just the compiler.
3. **No blind bulk commits.** Large AI-generated dumps without tests or description will be closed.
4. Watch for classic AI slip-ups: invented APIs (verify every `Updatum`/Avalonia call against the actual package version), broken async/threading (UI thread vs compositor thread), and forgotten i18n keys.

## 8. Licensing

By contributing you agree that your contributions are licensed under the project's **BSD-3-Clause** license ([LICENSE](../LICENSE)).

---

*Back to [README](../README_EN.md) · [Architecture](ARCHITECTURE.md) · [Security](SECURITY.md) · [FAQ](FAQ.md)*
