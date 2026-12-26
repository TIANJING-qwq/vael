# Security & Privacy

> Applies to **v0.7.x** · Last updated: 2026-12
>
> 🤖 Most of this project is AI-authored, and **most features have not been fully verified yet** — treat the guarantees below as design intent, and verify anything security-critical in your own environment.

This page explains what Vael stores on your machine, what it sends over the network, what runs with elevated privileges, and how to report vulnerabilities. Product behavior details live in [ARCHITECTURE.md](ARCHITECTURE.md).

---

## 1. Local Data

Vael is a **local, offline-first tool**. All data stays in:

| Path | Contents |
|------|----------|
| `%APPDATA%\SchoolBusytools\config.json` | All settings, including the widget session and plugin enable lists. **Plaintext except credential fields.** |
| `%APPDATA%\SchoolBusytools\secure.key` | AES key used to encrypt credentials |
| `%APPDATA%\SchoolBusytools\logs\` | App logs and `setup_update.log` |
| `gallery\`, `cover_cache\`, `plugins\{id}\`, `pending_update\`, `tmp\`, `cctv_sources.json`, `webblock-ca.pfx` | Feature data (see below) |

If `%APPDATA%` is not writable (sandboxed/restricted environments), everything falls back to a `SchoolBusytools` folder next to the executable.

Uninstalling does not delete this folder; remove it manually for a full reset (this also wipes encrypted credentials).

## 2. Credentials & Encryption

- Sensitive values (campus-portal password, quit/settings security code) are encrypted with **AES** before being written into `config.json`.
- The random AES key is stored in `secure.key` in the same folder.
- **Honest threat model**: this protects secrets from casual snooping (someone opening `config.json`, syncing it into a repo or chat). It is **not** strong protection against an attacker who controls your user account and reads both `config.json` **and** `secure.key`. Do not treat it as a password manager.
- The quit/settings security codes are a **client-side convenience lock**, not an anti-tamper boundary.

## 3. Telemetry

**None.** Vael contains no analytics, crash reporting or tracking components. Nothing is uploaded about your usage.

## 4. Network Traffic

The only network requests Vael makes are feature requests you trigger or explicitly enable:

| Feature | Talks to | Purpose |
|---------|----------|---------|
| Auto update | `github.com` / `api.github.com` / Releases **Atom feed**; optionally `gh-proxy.com`, `gh-proxy.org`, `v4/v6.gh-proxy.org` mirrors | Version checks (incl. the 302/Atom rate-limit fallback), changelog, downloads |
| Meme gallery | GitHub Releases (`gallery` asset) | Downloading the image pack |
| CCTV live | `tv.cctv.com` (WebView2) and the IPTV source list from `best-fan/iptv-sources` | Official live streams / daily source refresh |
| Portal authentication | Your campus network gateway (e.g. ikuai8) | Logging you into the captive portal with credentials you entered |
| Web access limiter | `127.0.0.1:18899` only | Local interception page (see §6) |
| Browser extension IPC | `127.0.0.1:18520` only | Local notifications |

All remote endpoints above are reached over HTTPS except the campus portal itself (which is whatever the gateway provides). Update downloads through a gh-proxy mirror are plain HTTPS to that mirror — if you don't trust third-party mirrors, disable "auto-detect best route" and keep the direct route.

## 5. Administrator Privileges

Vael normally runs unprivileged. It asks for elevation only where the OS requires it:

- **Web access limiter** — writing browser **policy registry keys**, installing a root certificate into the machine Trusted Root store (both enabling and disabling).
- **"Start as administrator" auto start** — creates a scheduled task with `/rl highest`.
- **Some optimizer/problem-fix actions** — registry writes outside HKCU, service restarts, network-stack resets. They expect an elevated process; without one they will report failures rather than silently pass.

## 6. Web Access Limiter — What It Installs and Why

The "limit browser web access" feature is the most invasive thing Vael can do, so here is exactly what happens when you enable it:

1. A **local proxy** listens on `127.0.0.1:18899`. It does **not** forward traffic anywhere — every request is answered with a `302` redirect to a locally generated block page. Nothing about your browsing leaves the machine.
2. A self-signed **root CA** (`CN=Vael Web Block Root CA`) is generated locally and installed into the **machine Trusted Root store**, plus per-domain leaf certificates, so HTTPS pages can be answered locally without browser warnings. The PFX lives at `%APPDATA%\SchoolBusytools\webblock-ca.pfx`.
3. **Only browsers** are pointed at the proxy: Chromium-family via their policy registry keys (Chrome/Edge/Brave/Vivaldi/Opera), Firefox via a generated `user.js`. The **system proxy is never modified**, so WeChat and other apps are unaffected.
4. Disabling (also admin-gated) removes the browser proxy config, uninstalls the root CA, stops the listener, and cleans up legacy firewall rules.

Risks you accept by enabling it: a root CA in your trust store while the feature is on (third parties can't use it without your machine's key material, but it *is* a trust-store change — it's removed on disable), and temporary breakage of browser web access (by design). Browsers should be restarted after toggling. Don't enable this on a machine where others rely on normal browsing.

## 7. Plugins

Plugins are `.NET 8` DLLs loaded from the `Plugins\` folder next to the executable.

- **They run fully trusted inside the Vael process** — there is no sandbox, no permission boundary. A malicious plugin can do anything your user account can do, including reading `secure.key`.
- Only install plugins you built yourself or trust completely, and never copy plugin DLLs from untrusted sources.
- The built-in plugin management page can enable/disable plugins; disabling deactivates the plugin and removes its UI, but the code remains loaded until restart.
- Each plugin gets an isolated data directory (`%APPDATA%\SchoolBusytools\plugins\{id}\`) — that separates *data*, not *trust*.

## 8. Local IPC Endpoints

Two loopback-only services are exposed while the app runs:

| Endpoint | Purpose | Trust notes |
|----------|---------|-------------|
| `http://127.0.0.1:18520/notify` | Receives keyword notifications from the bundled browser extension | **Any local process** can POST to it. Impact is limited to a toast, the `KeywordMatched` plugin event, and (if you enabled it) the alert audio — gated behind an optional password prompt. Treat the notification text as untrusted input. |
| `http://127.0.0.1:18899` | Web-limiter block page (when enabled) | Serves only the built-in block page and images |

Neither endpoint binds to external interfaces.

## 9. Antivirus False Positives

Vael is **unsigned** (no code-signing certificate), so heuristic engines sometimes flag it. A known case: **Huorong reports `SBtools.dll` as `HEUR:Trojan/Distool.a` — a false positive** that recurs on every release because the build hash changes (the DLL gets quarantined, which then breaks in-place updates).

What we do about it: publish builds only from this repo's CI/local scripts, keep the code open for inspection, and document the Huorong trust-zone workaround ([FAQ](FAQ.md#antivirus-false-positives)). The command-string helper `Services/S.cs` merely avoids embedding sensitive command literals verbatim in the binary; it does not hide behavior from you — everything it builds is visible in source and logs.

**Verify what you run**: download only from the official [GitHub Releases](https://github.com/TIANJING-qwq/Vael/releases/latest) page, and prefer building from source if you want certainty.

## 10. Reporting Vulnerabilities

Please **do not open a public issue** for anything exploitable.

- **Preferred**: open a private vulnerability report via GitHub Security Advisories → [Report a vulnerability](https://github.com/TIANJING-qwq/Vael/security/advisories/new).
- If that's unavailable, open a regular issue titled `[security]` **without exploitation details**, or contact the maintainer via the repository profile, and we'll move the discussion to a private channel.

Please include: affected version (About page), Windows version, whether it ran elevated, reproduction steps and any relevant logs from `%APPDATA%\SchoolBusytools\logs\`.

We respond on a best-effort basis (this is a hobby project — expect days, not hours). Credit in the changelog is yours if you want it.

**Out of scope**: antivirus heuristic flags on unsigned builds; the by-design effects of opt-in features (web limiter blocking pages, optimizer tweaks changing settings, quit-code being a local convenience lock).

---

*Back to [README](../README_EN.md) · [Architecture](ARCHITECTURE.md) · [Contributing](CONTRIBUTING.md) · [FAQ](FAQ.md)*
