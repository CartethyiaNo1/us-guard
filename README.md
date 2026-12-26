# US Guard Desktop · 美国出口统一控制台

**简体中文（优先）** · [English below](#english)

Windows 托盘控制台：把 Chrome 的美国出口、TUN 系统分流、Xray 与 sing-box 守护、自定义代理、开机自启和状态可见性收进一个界面。

## 界面截图

| 主界面 | 自定义代理 |
|---|---|
| ![US Guard 主界面](docs/images/main-window.png) | ![自定义代理窗口](docs/images/custom-proxy-dialog.png) |

> 截图中的出口 IP 与节点名称为文档占位值（`203.0.113.10`、`Demo Exit · US`），不是真实代理信息；界面由真实运行的 US Guard Desktop 1.1.0 截取。

## 署名

- **思路与产品方向：** [CartethyiaNo1](https://github.com/CartethyiaNo1)
- **开发、归纳、文档与发布：** AI 助手 **DeepSeek-Flash（Bai / 宝宝）**
- **开源基础：** Xray-core、sing-box、Wintun、Newtonsoft.Json、.NET WinForms、GeoMirror

最初的一体化控制台思路（TUN 总闸、Chrome 与扩展联动开关、自定义代理、更清晰的延迟口径、开机可见状态）由 **CartethyiaNo1** 提出；代码实现、开源许可证审查、脱敏处理、文档整理与发布由 AI 助手完成。

## 功能

| 功能 | 说明 |
|---|---|
| TUN 总闸 | 一键启停 `USG-TUN` 与 Xray；开启时 Chrome 硬锁定仅美国；关闭后 Chrome 与其它软件都不接管 |
| 系统代理 | 其它软件经 TUN 转发：国外走上游，国内站点可保持直连；关闭后其它软件直连 |
| Chrome 仅美国出口 | **硬锁定**：只要 TUN 总闸开着，Chrome 永远只能走美国出口；美国通道断开即断网，不回落中国直连 |
| 扩展保护 | 随 TUN 总闸强制启用，没有关闭 Chrome 直连的开关；扩展断线时 TUN 仍强制美国，TUN 异常时扩展 PAC 拒绝直连 |
| 测试模式 | **独立开关**：开启后 Xray 与 TUN 全部停摆，其它软件直连；扩展保持启用并锁定 Chrome 断网，用来验证美国代理停摆时 Chrome 仍 fail-closed |
| 自定义代理 | 支持 HTTP / HTTPS / SOCKS5 / SOCKS5H 常见写法，以及 VLESS / VMess / Trojan / Shadowsocks 分享链接 |
| 双延迟指标 | **线路 RTT**：到当前代理服务器的 TCP 握手耗时；**首连检测**：经代理完整访问 HTTPS 接口的耗时 |
| 强自启 | 登录计划任务 + 每分钟看门狗 + HKCU Run 兜底 + 进程内 Xray/TUN 守护；单实例运行 |
| 开机可见 | 默认登录后显示主窗口；托盘图标按状态变色；托盘菜单可切换“仅托盘 + 气泡提醒” |
| 桌面快捷方式 | 安装脚本自动创建 `US Guard.lnk`，双击即可打开程序 |

## 下载

请到本仓库的 **Releases** 页面下载：

- `us-guard-desktop-1.1.0.zip`：桌面端完整包（程序、Chrome 扩展、上游运行时二进制、脚本、许可证与文档）
- `us-guard-extension-0.3.0.zip`：仅 Chrome 扩展（固定扩展 ID）

Git 仓库只保存源码与模板；上游二进制作为 Release 资产发布并附带许可证文本。仓库与 Release 包不包含任何真实代理地址、UUID、密钥或私人设置。

## 快速开始（Windows 10/11 x64）

需要：.NET Framework 4.8（Windows 10/11 自带）、Google Chrome 116+、管理员权限。

1. 下载并解压 `us-guard-desktop-1.1.0.zip` 到例如 `D:\US-Guard`（支持中文目录名）。
2. 配置你自己的上游，任选一种：
   - **VLESS + REALITY 默认节点：** 首次安装会从 `xray\config.example.json` 复制出 `xray\config.json`；把其中的 `your-server.example.com`、UUID、Reality 公钥、shortId、SNI 换成你自己的值。
   - **其他支持的代理：** 保留占位配置，在程序里点 **自定义代理** 添加即可（支持格式见下）。
3. 在管理员 PowerShell 中运行：

   ```powershell
   cd "D:\US-Guard"
   powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\install-ui.ps1
   ```

   安装脚本会注册 `USGuard` 计划任务、HKCU Run 兜底、Chrome Native Messaging Host，创建桌面快捷方式并启动托盘程序。
4. 在 Chrome 地址栏打开 `chrome://extensions`，开启开发者模式，点 **加载已解压的扩展程序**，选择 `extension` 目录。扩展清单内含固定 `key`，扩展 ID 始终为：

   ```text
   ilmmepghbfddphilmmgaegeanabkmogg
   ```

   原生宿主清单由安装脚本按这个 ID 生成；更新扩展后点“重新加载”。
5. 双击桌面上的 **US Guard** 快捷方式打开。关掉主窗口只是收起到托盘，不会停止保护。

## 使用自定义代理

点主界面节点选择框旁的 **自定义代理**，可粘贴：

```text
socks5://user:pass@host:port        socks5h://host:port
http://host:port                    https://user:pass@host:port
host:port                           user:pass@host:port
host:port:user:pass
vless://...    vmess://...    trojan://...    ss://...
```

- 只写 `host:port` 时默认按 SOCKS5 解析；可在“类型”里改成 HTTP / HTTPS / SOCKS5。
- 分享链接支持 `reality` / `tls` 以及 `tcp` / `ws` / `grpc` / `http` 传输；Shadowsocks 支持不带插件参数的 SIP002 链接。
- 点 **解析预览** 确认识别到的协议、地址、端口与节点名，再点 **保存并切换**。
- 控制器会重写 `xray/config.active.json` 并重启 Xray 与 TUN；自定义域名会解析出 IPv4 并加入 TUN 排除列表，避免回环。
- 默认节点在配置了期望 IP 时会精确校验 IP 与美国国家；自定义节点要求确认出口为 US，非美国出口会显示“出口国家 XX，不是美国”。

## 两个延迟数字

| 指标 | 含义 | 典型值 |
|---|---|---:|
| **线路 RTT** | 桌面进程直接 TCP 连接当前上游服务器端口的耗时 | 视线路而定，中国到美西 VPS 常见 150–300 ms |
| **首连检测** | 经代理全新建立连接并完成一次 HTTPS 请求（代理握手 + REALITY/TLS + HTTP 响应） | 美西 VPS 通常约 0.9–1.3 s |

测速软件显示的 200–400 ms 通常只是 TCP/ICMP RTT；复用已建立的代理连接后，本地测试首字节约 0.2–0.3 s。两个指标故意分开显示。

## 开机自启与可见性

- 主自启：计划任务 `USGuard`，登录触发 + 每分钟看门狗；`IgnoreNew`、失败重启、无执行时限、电池限制关闭。
- 计划任务以 Limited 令牌启动，程序自行通过 UAC 提权（本机 Task Scheduler 以高权限令牌直接启动程序会返回 `0x80070001`）。在默认弹出 UAC 的机器上，登录时预计会出现一次提权确认。
- 兜底：`HKCU\Software\Microsoft\Windows\CurrentVersion\Run\USGuard` 运行 `runtime/start-ui-fallback.vbs`，只有在 `USGuard.exe` 不存在时才提权拉起。
- `ShowOnStartup` 默认 `true`：自启后直接显示主窗口；托盘右键 **开机时显示主窗口** 可关闭，关闭后只驻留托盘并在首次状态就绪时弹气泡。
- 托盘图标颜色：绿色=保护中，黄色=启动/待验证，红色=异常，灰色=关闭，蓝色=待命。只允许一个常驻实例。
- **彻底退出：** 托盘右键 **退出 US Guard（停止代理与守护）** 会先通知扩展解除保护、停止 Xray 与 USG-TUN，并写入退出标记；计划任务与 Run 兜底之后的 `--autostart` 启动会静默退出，不再一分钟弹回来。下次双击桌面快捷方式 / 手动启动时，退出标记会自动清除，开机自启恢复。

## 测试模式（独立开关）

主界面右上角的 **测试模式** 开关，或托盘右键 **测试模式（代理停摆）**。

- **独立于** TUN 总闸、系统代理、节点选择：开启测试模式不会改写这些设置，只临时覆盖运行时；关闭后按原设置恢复。
- **开启时：** 停止 Xray 与 `USG-TUN`（7890 / 7891 / 7892 / 7898 全部关闭）；扩展保持启用，PAC 仍指向已停摆的 7898，因此 Chrome 访问 Google、百度等任何网站都会报 `ERR_PROXY_CONNECTION_FAILED`；其它软件按无代理网络直连。主界面显示“测试模式 · 代理已停摆”。
- **关闭时：** 按原 TUN 总闸与系统代理状态恢复；Xray/TUN 重建，扩展强制重新启用；出口探测恢复后 Chrome 回到美国出口。
- **验证前提：** 先在 Chrome 中加载扩展并确认界面显示“扩展 已连接”。扩展未加载/未连接时界面会显示“等待扩展连接”，此时不能把 Chrome 当作已受控状态；测试模式用于验证代理停摆时的扩展 fail-closed 行为。

## 日志与设置

- 设置：`%LOCALAPPDATA%\USGuard\settings.json`
- 日志：`%LOCALAPPDATA%\USGuard\logs\usguard.log`、`startup-error.log`
- 安装日志：解压目录下的 `logs\install-ui.log`
- 不要提交本地的 `xray/config.json`、`xray/config.active.json`、`tun/config.active.json`、设置、日志或生成的桥接清单；它们都在 `.gitignore` 中。

## 从源码构建

需要 .NET Framework 4.8 自带的 C# 5 编译器，无需 .NET SDK：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build-ui.ps1
```

上游运行时二进制（`runtime/xray.exe`、`runtime/sing-box.exe`、`runtime/wintun.dll`、geodata、TUN 规则集）在 Release zip 中，不在 Git 源码树里。本地重新打包时，把它们放入 `runtime/` 与 `tun/rules/`，或直接解压 Release zip 后在解压目录重建 UI。

## 开源复用与许可证

本项目没有重写代理协议、TUN、JSON 解析或 WinForms：

| 组件 | 版本 | 许可证 | 用法 |
|---|---:|---|---|
| [XTLS/Xray-core](https://github.com/XTLS/Xray-core) | 26.11.9 | MPL-2.0 | 上游代理内核；Release 中使用未修改的官方二进制 |
| [SagerNet/sing-box](https://github.com/SagerNet/sing-box) | 1.14.3 | GPL-3.0-or-later | TUN、DNS 劫持与规则路由；Release 中使用未修改的官方二进制 |
| [Wintun](https://git.zx2c4.com/wintun/)（WireGuard LLC） | 随 sing-box 运行时 | GPL-2.0 | sing-box 使用的 Windows TUN 驱动 |
| [JamesNK/Newtonsoft.Json](https://github.com/JamesNK/Newtonsoft.Json) | 13.0.3 | MIT | JSON 解析与生成 |
| [dotnet/winforms](https://github.com/dotnet/winforms) | .NET Framework 4.8 | MIT | 桌面 UI 框架 |
| [GeoMirror](https://github.com/Azurboy/geomirror) | 参考实现 | MIT | 改写进 `extension/timezone.js` 的时区对齐逻辑 |

仅作设计参考、没有复制源码的项目：[Clash Verge Rev](https://github.com/clash-verge-rev/clash-verge-rev)、[v2rayN](https://github.com/2dust/v2rayN)、[ZeroOmega](https://github.com/zero-peak/ZeroOmega)。

完整许可证文本在 [`licenses/`](licenses/)；署名与对应源码获取方式在 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。本项目新增代码采用 MIT 许可证，见 [LICENSE](LICENSE)。

## 安全说明

US Guard 是本地代理编排客户端。请只使用你有权使用的上游服务器，并遵守所访问服务的条款。仓库故意只提供占位 Xray 配置，扩展的期望 IP 默认留空。

---

<a id="english"></a>
# English

**English** · [简体中文（优先）](#us-guard-desktop--美国出口统一控制台)

A Windows tray console that brings together a US-only Chrome exit, TUN routing for other apps, Xray/sing-box supervision, custom proxy upstreams, strong autostart and clear visibility of whether protection is on.

## Screenshots

| Main window | Custom proxy dialog |
|---|---|
| ![US Guard main window](docs/images/main-window.png) | ![Custom proxy dialog](docs/images/custom-proxy-dialog.png) |

> The exit IP and node name in the screenshot are documentation placeholders (`203.0.113.10`, `Demo Exit · US`), not real proxy details. The screens were captured from the running US Guard Desktop 1.1.0.

## Credits

- **Idea and product direction:** [CartethyiaNo1](https://github.com/CartethyiaNo1)
- **Development, synthesis, documentation and release:** AI assistant **DeepSeek-Flash** (Bai / 宝宝)
- **Open-source foundations:** Xray-core, sing-box, Wintun, Newtonsoft.Json, .NET WinForms, GeoMirror

The original concept — a single US-exit control console with a TUN master switch, Chrome/extension dependency, custom-proxy support, clearer latency metrics and visible autostart — was proposed by **CartethyiaNo1**. Implementation, licence review, sanitisation, documentation and release were carried out by the AI assistant.

## Features

| Feature | Details |
|---|---|
| TUN master switch | Starts/stops `USG-TUN` and Xray together; sub-switches are disabled and greyed out when the master is off |
| System proxy | Other apps use the TUN: foreign traffic goes through the upstream; CN sites can remain direct |
| Chrome-only US exit | **Hard lock**: while the TUN master is on, Chrome can only use the US exit; if the US path drops, Chrome is offline and never falls back to a China direct route |
| Extension protection | Forced on with the TUN master; there is no switch that unlocks direct Chrome traffic. If the extension disconnects, TUN still forces the US path; if TUN fails, the extension PAC still refuses direct traffic |
| Test mode | **Independent switch**: stops Xray and TUN completely while keeping the extension enabled and fail-closed, proving Chrome stays offline when the upstream is down |
| Custom proxy | HTTP / HTTPS / SOCKS5 / SOCKS5H forms plus VLESS / VMess / Trojan / Shadowsocks share links |
| Two latency numbers | **Line RTT**: direct TCP handshake to the current upstream; **First-connect probe**: full HTTPS request through the proxy |
| Strong autostart | Logon scheduled task, one-minute watchdog, HKCU Run fallback and in-process Xray/TUN supervision; single instance |
| Visible after login | Main window shown by default; colour-coded tray icon; tray option for tray-only start with a balloon notification |
| Desktop shortcut | Installer creates `US Guard.lnk`; double-click to open |

## Download

Use the repository **Releases** page:

- `us-guard-desktop-1.1.0.zip` — complete desktop package: app, Chrome extension, upstream runtime binaries, scripts, licences and docs
- `us-guard-extension-0.3.0.zip` — Chrome extension only, with a fixed extension ID

The Git tree contains source and templates only. Upstream binaries are attached to Releases with their licence texts. No real proxy address, UUID, key or private setting is present in the repository or release assets.

## Quick start (Windows 10/11 x64)

Requirements: .NET Framework 4.8, Google Chrome 116+, administrator rights.

1. Download and extract `us-guard-desktop-1.1.0.zip` to a folder such as `D:\US-Guard` (Unicode/Chinese folder names are supported).
2. Bring your own upstream, using either option:
   - **VLESS + REALITY default node:** on first install, `xray\config.json` is copied from `xray\config.example.json`; replace `your-server.example.com`, UUID, Reality public key, short ID and SNI with your own values.
   - **Any other supported proxy:** keep the placeholder config and add the proxy in the app under **自定义代理**.
3. In an elevated PowerShell:

   ```powershell
   cd "D:\US-Guard"
   powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\install-ui.ps1
   ```

   The installer registers the `USGuard` task, the HKCU Run fallback and the Chrome Native Messaging host, creates a desktop shortcut and starts the tray app.
4. In Chrome open `chrome://extensions`, enable Developer mode, choose **Load unpacked** and select the `extension` folder. The manifest has a fixed `key`, so the extension ID is always `ilmmepghbfddphilmmgaegeanabkmogg`.
5. Open **US Guard** from the desktop shortcut. Closing the window hides it to the tray; protection keeps running.

## Using custom proxies

Click **自定义代理** next to the node selector and paste:

```text
socks5://user:pass@host:port        socks5h://host:port
http://host:port                    https://user:pass@host:port
host:port                           user:pass@host:port
host:port:user:pass
vless://...    vmess://...    trojan://...    ss://...
```

- Plain `host:port` defaults to SOCKS5; choose HTTP / HTTPS / SOCKS5 in the type selector.
- Share links support `reality` / `tls` and `tcp` / `ws` / `grpc` / `http` transports; Shadowsocks supports SIP002 links without plugins.
- Click **解析预览** to confirm protocol, address, port and node name, then **保存并切换**.
- The controller rewrites `xray/config.active.json` and restarts Xray/TUN. Custom hostnames are resolved to IPv4 and excluded from the TUN route to prevent loops.
- Default-node probes check the configured expected IP (when set) and US country; custom nodes require a confirmed US exit. A non-US exit is shown as “出口国家 XX，不是美国”.

## Latency: what the two numbers mean

| Metric | Meaning | Typical |
|---|---|---:|
| **Line RTT** | Direct TCP handshake from the desktop process to the current upstream server | depends on route; 150–300 ms is common from China to a US West Coast VPS |
| **First-connect probe** | Fresh full HTTPS request through the proxy (proxy handshake + REALITY/TLS + HTTP response) | roughly 0.9–1.3 s for a US West Coast VPS |

A speed-test app showing 200–400 ms is normally reporting TCP/ICMP RTT. Reusing an established proxy connection is much faster (about 0.2–0.3 s time-to-first-byte locally). The two metrics are intentionally separate.

## Autostart and visibility

- Primary: scheduled task `USGuard` with a logon trigger and one-minute repetition watchdog; `IgnoreNew`, restart-on-failure, no execution limit, battery restrictions disabled.
- The task uses a limited token and the app self-elevates through UAC because this machine's Task Scheduler returned `0x80070001` when launching the app directly with a highest-privilege token. On a normal UAC-prompt machine, expect one elevation confirmation at login.
- Fallback: `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\USGuard` runs `runtime/start-ui-fallback.vbs`, which only elevates if `USGuard.exe` is absent.
- `ShowOnStartup` defaults to `true`. Toggle it from the tray menu **开机时显示主窗口**; when off, the app stays in the tray and shows one balloon notification after the first status arrives.
- Tray colours: green protected, amber starting/degraded, red error, grey off, blue idle. Only one resident instance is allowed.
- **Clean exit:** tray → **退出 US Guard（停止代理与守护）** disables extension protection, stops Xray and USG-TUN, and writes an exit sentinel. Later `--autostart` launches from the scheduled task or Run fallback exit silently, so the app no longer pops back every minute. Starting it manually from the desktop shortcut clears the sentinel and re-arms autostart.

## Test mode (independent switch)

Use the **测试模式** toggle in the top-right of the main window, or **测试模式（代理停摆）** in the tray menu.

- Independent of the TUN master, system proxy and node selector: entering test mode does not modify their saved values and only overrides runtime behaviour; leaving it restores them.
- **When on:** Xray and `USG-TUN` are stopped (ports 7890 / 7891 / 7892 / 7898 closed). The extension stays enabled, and its PAC still points at the stopped 7898 port, so Chrome shows `ERR_PROXY_CONNECTION_FAILED` for Google, Baidu and any other website. Other apps behave like a machine with no proxy. The window shows “测试模式 · 代理已停摆”.
- **When off:** the previous TUN master and system-proxy state is restored; Xray/TUN are rebuilt and the extension is force-enabled again. Chrome returns to the US exit after the probe recovers.
- **Prerequisite:** load the extension in Chrome and confirm the app shows “扩展 已连接”. If the extension is absent or disconnected, the app shows a waiting state and Chrome is not considered controlled. Test mode verifies fail-closed behaviour when the proxy upstream is down; it does not provide a China direct route for a controlled Chrome instance.

## Logs and settings

- Settings: `%LOCALAPPDATA%\USGuard\settings.json`
- Logs: `%LOCALAPPDATA%\USGuard\logs\usguard.log` and `startup-error.log`
- Install log: `logs\install-ui.log` inside the extracted folder
- Never commit local `xray/config.json`, `xray/config.active.json`, `tun/config.active.json`, settings, logs or generated bridge manifests; they are in `.gitignore`.

## Build from source

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build-ui.ps1
```

The C# 5 compiler shipped with .NET Framework 4.8 is enough; no .NET SDK is required. Runtime binaries and rule data are in the Release zip, not in Git. For a local package, place them under `runtime/` and `tun/rules/`, or extract the Release zip and rebuild the UI there.

## Open-source reuse and licences

| Component | Version | Licence | Use |
|---|---:|---|---|
| [XTLS/Xray-core](https://github.com/XTLS/Xray-core) | 26.11.9 | MPL-2.0 | Upstream proxy core; unmodified official binary in Release |
| [SagerNet/sing-box](https://github.com/SagerNet/sing-box) | 1.14.3 | GPL-3.0-or-later | TUN, DNS hijacking and rule routing; unmodified official binary in Release |
| [Wintun](https://git.zx2c4.com/wintun/) (WireGuard LLC) | matching sing-box runtime | GPL-2.0 | Windows TUN driver used by sing-box |
| [JamesNK/Newtonsoft.Json](https://github.com/JamesNK/Newtonsoft.Json) | 13.0.3 | MIT | JSON parsing/generation |
| [dotnet/winforms](https://github.com/dotnet/winforms) | .NET Framework 4.8 | MIT | Desktop UI framework |
| [GeoMirror](https://github.com/Azurboy/geomirror) | reference | MIT | Timezone code adapted into `extension/timezone.js` |

Design references only (no source copied): [Clash Verge Rev](https://github.com/clash-verge-rev/clash-verge-rev), [v2rayN](https://github.com/2dust/v2rayN), [ZeroOmega](https://github.com/zero-peak/ZeroOmega).

Full licence texts are in [`licenses/`](licenses/); attribution and source availability are in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md). Our own code is MIT-licensed; see [LICENSE](LICENSE).

## Security note

US Guard is a local proxy orchestration client. Use only upstream servers you are authorised to use and follow the terms of the services you access. The repository intentionally ships a placeholder Xray config and an empty default expected IP in the extension.
