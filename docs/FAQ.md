# Vael FAQ

> Applies to **v0.7.x** · Last updated: 2026-12

> 🤖 **AI Disclosure**: most of Vael (code, docs, UI) is written by AI (DeepSeek).
>
> ⚠️ **⚠️ Important: most features have not been fully verified yet (most features have not been fully verified yet).** This FAQ documents intended behavior; if something doesn't match, please [open an issue](https://github.com/TIANJING-qwq/Vael/issues). Use caution with system tweaks — they modify the registry or services.

- [Installation & first run](#installation--first-run)
- [Updates](#updates)
- [Antivirus false positives](#antivirus-false-positives)
- [Admin rights](#admin-rights)
- [Web access limiter](#web-access-limiter)
- [Desktop widgets](#desktop-widgets)
- [Sound & audio](#sound--audio)
- [Languages (i18n)](#languages-i18n)
- [CCTV live](#cctv-live)
- [System optimizer & problem fixes](#system-optimizer--problem-fixes)
- [Meme gallery & plugins](#meme-gallery--plugins)
- [Data & reset](#data--reset)

---

## Installation & first run

**Q: Installer or portable ZIP?**
A: Both are on [GitHub Releases](https://github.com/TIANJING-qwq/Vael/releases/latest). The installer (`Vael_Setup_v*.exe`) supports in-place upgrades and the auto-updater prefers it; the ZIP is portable (keep it out of `Program Files` unless you run updates as admin).

**Q: First launch takes a few seconds?**
A: The single-file exe extracts itself first (~2–5 s). After that it starts normally.

**Q: What are the requirements?**
A: Windows 10 1809+ (Windows 11 recommended for Mica). CCTV needs the Edge WebView2 runtime. .NET is bundled in release builds.

**Q: Does the app phone home?**
A: No — no telemetry, no analytics. See [SECURITY.md](SECURITY.md#telemetry) for the exact list of network requests.

## Updates

**Q: Update check fails with a GitHub error?**
A: Since v0.7.1, unauthenticated GitHub API calls (60/hour, shared IPs often exhaust them) are handled by a built-in fallback: the app reads the `releases/latest` 302 redirect for the latest tag and the Releases Atom feed for notes. If it still fails, check your connectivity to `github.com`, wait for the rate limit to reset, or retry later.

**Q: Download is slow or fails?**
A: Enable **Settings → Update → Auto-detect best route** (probes direct + 4 gh-proxy mirrors in parallel and picks the fastest), or select a mirror manually. Proxy support is available in the same tab.

**Q: The update downloads but "didn't finish"?**
A: Most often antivirus quarantined the new DLL mid-install (see [Antivirus false positives](#antivirus-false-positives)) → the installer rolls back. Check `%APPDATA%\SchoolBusytools\logs\setup_update.log`; Vael also shows an "update not finished" notice on next start. Close your AV or add the install folder to its trust zone, then retry (Settings → Update offers a manual forced update too).

**Q: Where do I see what changed?**
A: Update page → changelog timeline, or [docs/CHANGELOG.md](CHANGELOG.md).

## Antivirus false positives

**Q: Huorong reports `SBtools.dll` as `HEUR:Trojan/Distool.a` — is it a virus?**
A: It is a **known false positive** on the unsigned main DLL. Huorong officially cleared it once (forum reply, 2026-11-05), but each release has a new hash, so it re-triggers. Consequence: during an update the DLL gets quarantined → installer fails → auto rollback. Fixes (either one):
1. Huorong → Security settings → **Trust zone → Add folder**: add the Vael install directory, then update/reinstall;
2. Submit the sample `SBtools.dll` to Huorong's forum ("virus scanning feedback") asking them to re-check `HEUR:Trojan/Distool.a`.

**Q: Defender/360/other AV also flags it?**
A: Same cause — unsigned binaries + heuristic scanning. Verify you downloaded from the official Releases page, then add an exclusion for the install folder if you trust it. Building from source is the definitive answer. See [SECURITY.md](SECURITY.md#antivirus-false-positives).

## Admin rights

**Q: When does Vael need administrator?**
A: Only for: enabling/disabling the **web access limiter** (browser policy registry + root certificate), the "run as administrator" auto-start task, and some optimizer/problem-fix actions (HKLM registry, services, network reset). Everything else works unprivileged.

**Q: Can I skip UAC for the admin features?**
A: Settings → General → "Start as administrator" creates a scheduled task with highest privileges so login-time starts are elevated without prompts.

## Web access limiter

**Q: How does "limit browser web access" work?**
A: Vael runs a local proxy on `127.0.0.1:18899`, points **only your browsers** at it (Chromium policy registry; Firefox `user.js`), and every web page gets 302-redirected to a local block page (left artwork + big English title). The system proxy is untouched, so **WeChat, QQ, games and other apps are unaffected**. Requires admin; **restart your browsers after toggling**.

**Q: Which browsers are covered?**
A: Chromium-family (Chrome/Edge/Brave/Vivaldi/Opera) via policy registry; Firefox via `user.js`. Browsers with their own proxy settings that ignore policy (rare) won't be covered.

**Q: Browser shows certificate warnings while blocking?**
A: The limiter installs a local root CA when enabled. If you toggled without admin rights or the install failed, warnings can appear — re-toggle properly as admin, or disable the feature (also needs admin) to remove everything.

**Q: How do I restore normal browsing?**
A: Settings → Network/Security tab → turn the limiter **off** (admin required), then restart browsers. Everything (proxy config, root certificate, local service) is removed automatically.

**Q: Can I see the block page without enabling it?**
A: Yes — click "Preview block page"; it opens the local page only, without touching any proxy settings.

## Desktop widgets

**Q: How many widgets are there?**
A: **17**, in four categories — Time (digital clock, gaokao countdown, custom countdown, pomodoro, rest reminder), System (performance monitor, battery, disk space, memory curve), Fun (dice, coin flip, quote card, random meme), Tools (calculator, random name picker, random question number, Aqua Dock).

**Q: Widgets didn't restore after restart?**
A: Sessions are saved on close (and periodically, ~every 10 s). Give the app ~3 s after launch; they restore in place with pinned state. If `%APPDATA%` is unwritable the fallback directory is used instead — don't move the data folder mid-session.

**Q: Close button? Right-click menu?**
A: Hover a floating widget to reveal the ✕ button; right-click gives **Settings / Always on top / Close**.

**Q: Materials look flat or missing?**
A: Mica needs **Windows 11**; Acrylic works on Win10 1803+; **Liquid Glass** needs a visible wallpaper and GPU rendering (it's an SKSL shader that refracts the wallpaper) and silently falls back to a frosted layer when unsupported. Light theme falls back to opaque backgrounds.

## Sound & audio

**Q: No click sounds / notification audio?**
A: Check Settings → Sounds (file, volume, preview) and Windows volume mixer for Vael. The plugin-linkage alert uses its own selected `.wav` (Settings → Notifications & Linkage, with preview since v0.7.0).

**Q: Custom sounds?**
A: Any `.wav` — click sound and alert audio both accept custom files (built-ins live in the app's `Sounds/` folder).

## Languages (i18n)

**Q: How do I switch to English?**
A: Settings → General → **Interface language** → English. Applies immediately; some dynamically generated text only refreshes when you reopen that page.

**Q: Some text is still Chinese?**
A: The dictionary (`Assets/i18n/en.json`) may not cover every dynamic string yet. Missing keys intentionally fall back to Chinese. Contributions welcome (see [CONTRIBUTING.md](CONTRIBUTING.md#4-coding-conventions)).

## CCTV live

**Q: CCTV won't play?**
A: Install the **Edge WebView2 runtime** (Evergreen) on Windows 10; Windows 11 has it. Channel sources refresh daily from a public IPTV list and are cached offline to `cctv_sources.json`.

**Q: Playback crashes on old hardware?**
A: Older iGPU drivers can break GPU rendering; Vael includes software-rendering fallbacks and prefers hardware decode with automatic fallback. Update your GPU driver if issues persist.

## System optimizer & problem fixes

**Q: Are the 114 optimizations / 115 fixes safe?**
A: Each item shows a description and risk note, and every optimization can be reverted one-click ("restore"). Some actions require elevation. **Most of these have not been fully verified yet** — review an item before applying it, and create a restore point for bigger changes.

**Q: An optimization didn't take effect?**
A: Some need elevation, a restart of the shell/explorer, or a reboot. The item's status badge re-checks the actual system state; if it still shows unchanged, the action likely needs admin or a restart.

## Meme gallery & plugins

**Q: Gallery downloads fail?**
A: The image pack ships as a GitHub Release asset; use the proxy option in the download dialog, or download the ZIP manually and import it locally.

**Q: How do I install/remove a plugin?**
A: Drop the plugin `.dll` into the `Plugins\` folder next to the exe and restart (or reload from the Plugins page); toggle enable/disable on the Plugins page. Data lives in `%APPDATA%\SchoolBusytools\plugins\{id}\`. **Plugins run with full trust — only install ones you trust** (see [SECURITY.md](SECURITY.md#plugins)).

## Data & reset

**Q: Where is everything stored?**
A: `%APPDATA%\SchoolBusytools\` — config, logs, gallery, plugin data, pending updates. Full layout in [ARCHITECTURE.md](ARCHITECTURE.md#12-data--persistence-layout).

**Q: How do I fully reset the app?**
A: Exit Vael, delete that folder, start again. Note this also deletes the AES key (`secure.key`) — encrypted credentials (portal password, security codes) become unrecoverable and must be re-entered.

---

*Still stuck? [Open an issue](https://github.com/TIANJING-qwq/Vael/issues) with your version, Windows version, and the logs from `%APPDATA%\SchoolBusytools\logs\`.*

*Back to [README](../README_EN.md) · [Architecture](ARCHITECTURE.md) · [Security](SECURITY.md) · [Contributing](CONTRIBUTING.md)*
