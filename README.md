# US Guard Desktop

A Windows tray console for a **US-only Chrome exit** plus optional TUN routing for other applications. It starts and supervises Xray-core and sing-box, exposes four interlocked switches, supports custom proxy upstreams, and shows two separate latency metrics so a full HTTPS probe is never confused with line RTT.

## Credits / 致谢

- **Idea and product direction:** [CartethyiaNo1](https://github.com/CartethyiaNo1) — the original concept of a single US-exit control console with a TUN master switch, Chrome/extension dependency and custom-proxy support.
- **Development, synthesis, documentation and release:** AI assistant **DeepSeek-Flash** (Bai / 宝宝).
- **Open-source foundations:** Xray-core, sing-box, Wintun, Newtonsoft.Json, .NET WinForms, GeoMirror and the design references listed in [docs/OPEN-SOURCE.md](docs/OPEN-SOURCE.md).

中文说明：本项目的**思路与产品方向由 CartethyiaNo1 提供**；**代码开发、资料归纳、文档整理与发布由 AI 助手 DeepSeek-Flash（Bai/宝宝）完成**。项目建立在下列开源项目与 Windows 组件之上，详见开源说明与许可证文件。

## Features

| Feature | Details |
|---|---|
| TUN master switch | Stops/starts `USG-TUN` and Xray together; sub-switches are disabled when the master is off |
| System proxy | Other apps use the TUN: foreign traffic goes through the upstream; geosite/geoip CN traffic can stay direct |
| Chrome-only US exit | Chrome is routed to a US-only Xray inbound, both through TUN process rules and the bundled MV3 extension PAC |
| Extension interlock | Chrome proxy requires the extension to be armed; Native Messaging lets the desktop app pause/resume protection |
| Custom proxy | Paste HTTP / HTTPS / SOCKS5 / SOCKS5H forms, or VLESS / VMess / Trojan / Shadowsocks share links; switch nodes from the main window |
| Two latency numbers | **Line RTT** = direct TCP handshake to the current upstream; **First-connect probe** = complete HTTPS request through the proxy |
| Strong autostart | Logon scheduled task + one-minute watchdog + HKCU Run fallback + in-process child supervision; single instance |
| Visible after login | Main window is shown on autostart by default; tray icon changes color with state; tray menu can switch to tray-only + notification |
| Desktop shortcut | Installer creates `US Guard.lnk` on the desktop |

## Download

Use the **Releases** page of this repository:

- `us-guard-desktop-1.1.0.zip` — desktop app, extension, upstream runtime binaries, scripts and license texts
- `us-guard-extension-0.3.0.zip` — Chrome extension only (fixed extension key/ID)

The Git repository contains source code and templates only. Upstream binaries are attached to Releases with their licenses; no proxy credentials, server address, UUID or private settings are stored in this repository.

## Quick start (Windows 10/11 x64)

Requirements: .NET Framework 4.8 (included in Windows 10/11), Google Chrome 116+, administrator rights.

1. Download and extract `us-guard-desktop-1.1.0.zip` to a folder such as `D:\US-Guard` (Unicode/Chinese folder names are supported).
2. Configure your own upstream **one of two ways**:
   - **VLESS + REALITY default node:** edit `xray\config.json` (copied from `xray\config.example.json` on first install) and replace `your-server.example.com`, UUID, Reality public key, short ID and SNI with your own values.
   - **Any other supported proxy:** leave the placeholder and add it in the app with **自定义代理** (see below).
3. In an elevated PowerShell:

   ```powershell
   cd "D:\US-Guard"
   powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\install-ui.ps1
   ```

   The installer registers the `USGuard` scheduled task, the HKCU Run fallback, the Chrome Native Messaging host, creates a desktop shortcut and starts the tray app.
4. Load the extension in Chrome: open `chrome://extensions`, enable Developer mode, choose **Load unpacked**, select the `extension` folder. The manifest includes a fixed `key`, so the extension ID is always:

   ```text
   ilmmepghbfddphilmmgaegeanabkmogg
   ```

   The native-host manifest is generated with this exact `allowed_origins` value. Click **Reload** after updating the extension.
5. Open the app from the desktop shortcut. On autostart it shows the main window; closing the window hides it to the tray.

## Using custom proxies

Click **自定义代理** next to the node selector and paste one of:

```text
socks5://user:pass@host:port        socks5h://host:port
http://host:port                    https://user:pass@host:port
host:port                           user:pass@host:port
host:port:user:pass
vless://...    vmess://...    trojan://...    ss://...
```

- Plain `host:port` is parsed as SOCKS5 by default; use the type selector for HTTP / HTTPS / SOCKS5.
- Share links support `reality` / `tls` and `tcp` / `ws` / `grpc` / `http` transports; Shadowsocks supports SIP002 links without plugins.
- Click **解析预览** to verify protocol, address, port and node name, then **保存并切换**.
- The controller rewrites `xray/config.active.json` and restarts Xray/TUN. Custom hostnames are resolved to IPv4 and excluded from the TUN route to prevent loops.
- Default-node probes require the expected exit IP (if configured) and US country; custom nodes require a confirmed US country. Non-US exits show “出口国家 XX，不是美国”.

## Latency: what the two numbers mean

| Metric | Meaning | Typical |
|---|---|---:|
| **线路 RTT** | Direct TCP handshake from the desktop process to the current upstream server | depends on route, often 150–300 ms for a US West Coast VPS from China |
| **首连检测** | Complete HTTPS request through the proxy with a fresh connection (proxy handshake + REALITY/TLS + HTTP response) | roughly 0.9–1.3 s for a US West Coast VPS |

A speed-test app showing 200–400 ms is normally reporting TCP/ICMP RTT. Reusing an established proxy connection is much faster (about 0.2–0.3 s time-to-first-byte in local testing). The two metrics are intentionally separate.

## Autostart and visibility

- Primary: scheduled task `USGuard` with a logon trigger and a one-minute repetition watchdog; `IgnoreNew`, restart-on-failure, no execution limit, battery restrictions disabled.
- The task runs with a limited token and the app self-elevates via UAC because this machine's Task Scheduler returned `0x80070001` when launching the app directly with a highest-privilege token. On a normal UAC-prompt machine, expect one elevation confirmation at login.
- Fallback: `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\USGuard` runs `runtime/start-ui-fallback.vbs`, which only elevates if `USGuard.exe` is absent.
- `ShowOnStartup` (default `true`) controls whether autostart opens the main window. Toggle it from the tray menu **开机时显示主窗口**; when off, the app stays in the tray and shows a balloon notification once the first status arrives.
- Tray icon colors: green protected, amber starting/degraded, red error, gray off, blue idle. Only one resident instance is allowed.

## Logs and settings

- Settings: `%LOCALAPPDATA%\USGuard\settings.json`
- Logs: `%LOCALAPPDATA%\USGuard\logs\usguard.log` and `startup-error.log`
- Install log: `logs\install-ui.log` inside the extracted folder
- Never commit your local `xray/config.json`, `xray/config.active.json`, `tun/config.active.json`, settings, logs or generated bridge manifest. They are listed in `.gitignore`.

## Build from source

Source builds use the C# 5 compiler that ships with .NET Framework 4.8; no .NET SDK is required.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build-ui.ps1
```

The runtime upstream binaries (`runtime/xray.exe`, `runtime/sing-box.exe`, `runtime/wintun.dll`, geodata and TUN rules) are included in the Release zip, not in the Git tree. To build a local release package, place those files under `runtime/` and `tun/rules/` (or extract the Release zip and rebuild the UI there).

## Open-source reuse and licenses

This project does not reimplement proxy protocols, TUN, JSON parsing or WinForms:

| Component | Version | License | Use |
|---|---:|---|---|
| [XTLS/Xray-core](https://github.com/XTLS/Xray-core) | 26.11.9 | MPL-2.0 | Upstream proxy core; unmodified binary in Release |
| [SagerNet/sing-box](https://github.com/SagerNet/sing-box) | 1.14.3 | GPL-3.0-or-later | TUN, DNS hijack and rule-based routing; unmodified binary in Release |
| [Wintun](https://git.zx2c4.com/wintun/) (WireGuard LLC) | matching sing-box runtime | GPL-2.0 | Windows TUN driver used by sing-box |
| [JamesNK/Newtonsoft.Json](https://github.com/JamesNK/Newtonsoft.Json) | 13.0.3 | MIT | JSON parsing/generation |
| [dotnet/winforms](https://github.com/dotnet/winforms) | .NET Framework 4.8 | MIT | Desktop UI framework |
| [GeoMirror](https://github.com/Azurboy/geomirror) | reference | MIT | Timezone spoofing code adapted into `extension/timezone.js` |

Design references only (no source copied): [Clash Verge Rev](https://github.com/clash-verge-rev/clash-verge-rev), [v2rayN](https://github.com/2dust/v2rayN), [ZeroOmega](https://github.com/zero-peak/ZeroOmega).

Full license texts are in [`licenses/`](licenses/); attribution and source-availability details are in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md). Our own code is MIT-licensed; see [LICENSE](LICENSE).

## Security note

US Guard is a local proxy orchestration client. You are responsible for using only upstream servers you are authorised to use and for complying with the terms of the services you access. The repository intentionally ships a placeholder Xray config and an extension with an empty expected-IP default.
