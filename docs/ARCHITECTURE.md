# US Guard Desktop 1.1.0 架构与状态机（公开版）

## 1. 运行拓扑

```text
Chrome ──(扩展 PAC → 127.0.0.1:7898)──┐
Chrome ──(TUN chrome.exe → 7892)──────┤
其它软件 ─(TUN 系统代理开 → 7891/直连)─┼── Xray 26.11.9 ── VLESS/Reality ── 美国 VPS YOUR_SERVER_IP
本机探测(HTTP 代理 7898) ─────────────┘

USGuard.exe (WinForms 托盘 + 控制器)
  ├─ 生成 xray\config.active.json（默认 VLESS 模板或自定义代理）→ 拉起/守护 runtime\xray.exe
  ├─ 生成 tun\config.active.json（4 种组合）→ 拉起/守护 runtime\sing-box.exe
  ├─ 出口探测：api.ip.sb → api.ipify.org → ipinfo.io（均经 7898）
  ├─ TCP 127.0.0.1 随机端口 + 随机 token ← USGuard.NativeHost.exe ← Chrome 扩展
  └─ 计划任务 USGuard（登录 + 每分钟）+ HKCU Run 兜底 VBS
```

不再有独立的 `USGuard-Xray` 计划任务和 `USGuard-TUN` Run 项：Xray 与 sing-box 均由 `USGuard.exe` 作为子进程管理。旧任务在安装时备份到 `logs/backup-autostart/` 后移除，避免与桌面端抢端口或重复拉起。

## 1.1 自定义上游节点

- 设置新增 `CustomProxies`（节点列表）、`ActiveProfileId`（`default` 或某个自定义节点 ID）。
- `ProxyParser` 支持：`host:port`、`host:port:user:pass`、`user:pass@host:port`、`http://`、`https://`、`socks5://`、`socks5h://`、`vless://`、`vmess://`、`trojan://`、`ss://`（无 plugin 的 SIP002）。
- `XrayConfigBuilder` 读取 `xray/config.json` 作为模板，保留全部入站与路由规则，只替换 `tag=us-vless` 的上游 outbound，写入 `xray/config.active.json`。默认节点即模板原配置。
- 自定义协议：HTTP/HTTPS、SOCKS5、VLESS（含 Reality/TLS，tcp/ws/grpc/http）、VMess、Trojan、Shadowsocks。支持的字段来自分享链接 query 或 VMess Base64 JSON。
- 切换节点：控制器停止 TUN 与 Xray，重写 Xray 配置，重置探测结果，启动 Xray，再按当前「系统代理 × Chrome 代理」重写 TUN 配置并重启 TUN。
- 自定义服务器是域名时，解析 IPv4 并加入 TUN `route_exclude_address`（`/32`），防止 Xray/桌面端的上游连接被 TUN 绕回；本机回环地址与默认美国 VPS 本来就在排除列表。
- 探测：默认节点继续要求出口 IP 精确等于 `YOUR_SERVER_IP` 且国家为 US；自定义节点不限定具体 IP，但必须确认国家为 `US`，否则状态为“出口待验证 / 出口国家 XX，不是美国”。这样非美国节点也能工作，但界面会明确提示。

## 1.2 延迟指标（双口径）

- **线路 RTT**（`RttMs`）：每轮探测同时从桌面进程直接 TCP 连接当前上游 `Address:Port`，用 `Stopwatch` 记录握手耗时；不走代理、不含 TLS。默认美国 VPS 实测通常 150–300 ms（取决于线路）。
- **首连检测**（`LatencyMs`）：经 7898 完整 HTTPS 请求 `api.ip.sb/geoip` 的 `KeepAlive=false` 耗时，包含代理建连、REALITY/TLS 握手、网站响应；默认节点实测约 0.9–1.3 s。
- 界面把两者分列显示，避免把“完整首连探测耗时”误读为“线路延迟”。复用连接的实测首字节约 0.24 s。

## 2. 开关语义

| 开关 | 存储字段 | 生效条件 | 行为 |
|---|---|---|---|
| TUN 总闸 | `MasterOn` | 唯一总开关 | 关：停止 USG-TUN 与 Xray，子开关全部显示为关并置灰，通知扩展暂停。开：按子开关恢复路由，启动 Xray + TUN |
| 系统代理 | `SystemProxyOn` | `MasterOn && SystemProxyOn` | 开：其它软件经 TUN，国外 → `xray-socks`(7891)，GeoSite-CN / GeoIP-CN → 直连；关：其它软件经 TUN 直连，TUN 仍保留以满足 Chrome 规则 |
| 扩展保护 | `ExtensionArmed` | `MasterOn && ExtensionArmed` | 扩展开关是 Chrome 代理的前提。关闭时强制 `ChromeProxyOn=false`，Chrome 开关置灰；连接可保持用于状态回传 |
| Google Chrome | `ChromeProxyOn` | `MasterOn && ExtensionArmed && ChromeProxyOn` | 开：TUN `chrome.exe → xray-us-socks`(7892)，DNS 走 `dns-remote`；同时通知扩展 `setEnabled(true)`，扩展 PAC 把 Chrome 全量送到 7898（US-only）。关：TUN `chrome.exe → direct`，扩展 `setEnabled(false)` 清代理 |

总闸关闭时子开关的“期望值”保留在设置中，界面显示为关/灰；总闸重新打开后恢复之前的系统/Chrome/扩展选择。关闭扩展保护会把 `ChromeProxyOn` 持久化为 false，之后需要重新点 Chrome 代理。

## 3. TUN 四组合（`TunConfigBuilder`）

| 系统代理 | Chrome | `chrome.exe` 路由 | Chrome DNS | 最终路由 | 用途 |
|---|---|---|---|---|---|
| 开 | 开 | `xray-us-socks` | `dns-remote` | `xray-socks`（CN 直连） | 默认全开 |
| 关 | 开 | `xray-us-socks` | `dns-remote` | `direct` | 只让 Chrome 走美国 |
| 开 | 关 | `direct` | `dns-local` | `xray-socks`（CN 直连） | Chrome 不接管，其它软件走 TUN |
| 关 | 关 | `direct` | `dns-local` | `direct` | TUN 待命，不接管任何东西 |

共同规则（顺序固定）：`sniff` → `protocol dns → hijack-dns` → chrome 规则 → `xray.exe/sing-box.exe → direct` → `ip_is_private → direct` →（系统代理开时）geosite-cn/geoip-cn direct → 最终规则。TUN `route_exclude_address` 保留 VPS IP 与 `172.19.0.0/30`。生成的 `tun/config.active.json` 用官方 `sing-box check` 预验证过四种组合（全部 EXIT 0）。

## 4. 进程守护与出口探测

- 启动时清理本项目路径下的残留 `runtime\xray.exe`、`runtime\sing-box.exe`，再按当前设置启动。
- 控制器循环每 250 ms 检查：Xray 进程存活与 7890/7891/7892/7898 监听；sing-box 进程存活与 `USG-TUN` 适配器 Up；配置组合键变化时原子重写 `tun\config.active.json` 并重启 TUN；子进程异常退出自动重启，退避 1.2–2 秒；Xray 启动超时 12 秒，TUN 启动超时 12 秒。
- 探测线程每 20 秒（或点“立即检测”）使用 `HttpWebRequest` 显式经 `http://127.0.0.1:7898` 请求 `api.ip.sb/geoip`，失败依次回退 `api.ipify.org`、`ipinfo.io`；要求 IP 完全等于 `YOUR_SERVER_IP`，国家为 `US`。探测失败只影响状态显示，不把 Chrome 改回直连；扩展自身仍有 PAC 熔断（连续 3 次失败进入死端口 `127.0.0.1:9`，连续 2 次成功恢复）。
- 探测结果、进程事件、扩展命令写入 `%LOCALAPPDATA%\USGuard\logs\usguard.log`；启动致命错误写 `startup-error.log`。设置存 `%LOCALAPPDATA%\USGuard\settings.json`。

## 5. Chrome 扩展桥接（Native Messaging）

- 扩展 `manifest.json`：版本 0.3.0，新增 `nativeMessaging` 权限。
- Chrome 读取 `HKCU\Software\Google\Chrome\NativeMessagingHosts\com.usguard.bridge`，指向 `ui/native-host/com.usguard.bridge.json`；`allowed_origins` 限定为当前扩展 ID `ilmmepghbfddphilmmgaegeanabkmogg`。
- Chrome 启动 `ui/USGuard.NativeHost.exe`（控制台子系统，必须用 `/target:exe` 编译，否则 GUI 子系统拿不到标准输入输出）。宿主是纯管道：Chrome 原生消息 4 字节小端长度前缀 → 转发到桌面端；反向亦然。
- 桌面端用 `TcpListener(IPAddress.Loopback, 0)` 监听随机端口，把 `token\nport` 写入 `%LOCALAPPDATA%\USGuard\bridge.endpoint`；原生宿主连接后第一帧发送 `{"type":"auth","token":"..."}`，验证失败立刻断开。使用 TCP 而不是命名管道，是因为提权进程创建的命名管道会被 Windows 完整性级别挡住，普通权限的 Chrome 子进程打不开；loopback TCP 没有这个限制。
- 协议：扩展 → 桌面端 `hello`（含 `status`）、`status`、`reply`；桌面端 → 扩展 `command`（`setEnabled` / `getStatus` / `probeNow` / `forceUnblock`）。桌面端只在 `settings.enabled` 与期望值不同时发 `setEnabled`；扩展每次回复后主动补推状态。连接断开后扩展 2.5 秒重连，`usg-alarm` 每分钟再次检查。
- 弹窗在检测到 `nativeBridge=true` 时显示“由 US Guard 桌面端统一管理”并禁用本地保护按钮，避免与桌面端抢控制权。

## 6. 开机自启（多层）

| 层 | 位置 | 行为 |
|---|---|---|
| 主自启 | 计划任务 `USGuard` | 登录触发（延迟 3 秒）+ 时间触发器每分钟重复；`MultipleInstancesPolicy=IgnoreNew`；`DisallowStartIfOnBatteries=false`；`StopIfGoingOnBatteries=false`；`StartWhenAvailable=true`；`RestartOnFailure` 每分钟、999 次；执行时限 `PT0S`；动作 `USGuard.exe --autostart`；以 Limited 令牌运行，应用启动时自行 `runas` 提权（本机 UAC `ConsentPromptBehaviorAdmin=0`，无弹窗），从而绕过本机 Task Scheduler 高权限令牌创建进程返回 `0x80070001` 的兼容性问题 |
| 看门狗 | 同一任务的每分钟时间触发器 | 进程被结束或崩溃后，下一分钟自动重新拉起；应用单实例互斥，重复拉起只唤醒已有窗口 |
| 登录 Run 兜底 | `HKCU\...\Run\USGuard` → `wscript.exe //B runtime\start-ui-fallback.vbs` | VBS 用 WMI 检查 `USGuard.exe` 是否存在；存在则什么都不做，不存在则 `ShellExecute(..., "runas", 0)` 拉起 `--autostart`。与任务并存不产生重复实例 |
| 进程内守护 | `GuardService` | Xray、TUN 子进程退出自动清理残留并重建 |

> 若把本软件搬到 UAC 会弹窗的机器，登录时可能出现一次 UAC 提权确认；这是 `Limited` 任务 + 应用自提权的预期行为。运行中崩溃恢复同样需要能完成提权。需要完全无提示时必须使用具备合法签名的提权安装方案，或调整该机 UAC 策略。

### 开机显示与托盘

- 默认 `ShowOnStartup=true`。Process 参数 `--autostart` 只表示“来自自启”，是否隐藏由该设置决定；为 true 时主窗口在登录后直接显示，标题带当前状态（如“US Guard · 美国出口保护中”）。
- 托盘右键「开机时显示主窗口」切换该设置；关闭后 `--autostart` 保持 `MainWindowHandle=0` 隐藏，并在首次状态就绪时弹出系统气泡。看门狗重复触发时，新进程检测到已有实例后静默退出，不抢焦点、不重复弹窗。
- 托盘图标按阶段换色：绿色=保护中，黄色=待验证/启动，红色=异常，灰色=关闭，蓝色=待命/启动。手动再次启动 `USGuard.exe` 会唤醒已有窗口。

## 7. 单实例与退出

- 互斥量：`Local\USGuard.Desktop.SingleInstance`；显示事件：`USGuard.ShowWindow`。
- 手动再次启动 `USGuard.exe`（不论是否提权）只会打开已有窗口，不创建第二个控制器。
- 关闭主窗口 = 收起到托盘，Xray/TUN 继续运行。托盘右键“退出 US Guard”才会停止 sing-box 与 Xray；退出后扩展若仍启用，其 PAC 指向已停的 7898，属于 fail-closed，不会回落直连。
- 退出路径：`GuardService.Dispose` 停止 TUN/Xray，删除 `bridge.endpoint`，写日志。

## 8. 文件布局

```text
google-us-guard/
├─ ui/
│  ├─ USGuard.exe                # WinForms 托盘控制台（.NET Framework 4.8，x64）
│  ├─ USGuard.NativeHost.exe     # Chrome Native Messaging 宿主（控制台子系统）
│  ├─ Newtonsoft.Json.dll
│  ├─ USGuard.exe.config
│  ├─ usguard.ico / app.manifest
│  ├─ native-host/com.usguard.bridge.json
│  ├─ lib/                       # Newtonsoft.Json.dll + LICENSE
│  └─ src/                       # C# 5 源码（csc 4.8 可编译）
├─ runtime/                      # xray.exe、sing-box.exe、wintun.dll、规则、VBS
├─ tun/                          # config.json（模板）、config.active.json（运行时生成）
├─ xray/config.json              # 默认 VLESS 模板；config.active.json 运行时生成
├─ extension/                    # Chrome MV3 0.3.0（已加 nativeMessaging 桥）
├─ scripts/
│  ├─ build-ui.ps1               # 编译 exe + 生成 native manifest
│  ├─ install-ui.ps1             # 注册计划任务 + Run 兜底 + Native Host
│  ├─ uninstall-ui.ps1           # 移除自启与 Native Host 注册
│  ├─ verify-ui.ps1              # 26 项自检
│  └─ install-tun.ps1 等旧脚本    # 仅历史/手动恢复用途
├─ docs/                         # 本文件、OPEN-SOURCE.md、旧版 README、验证记录
└─ dist/                         # 发布 zip
```

## 9. 已知边界

- 自定义代理第一阶段支持 Xray 能承载的协议；Hysteria2、TUIC、WireGuard 等需要 sing-box 上游的协议留到后续版本。Shadowsocks 的 `plugin` 参数暂未支持。
- 线路 RTT 以 TCP 握手为准，不含 TLS/REALITY 或域名 DNS 时间；自定义域名节点首次解析可能让 RTT 偏高。
- 扩展桥接连接时，如果同时出现多个 Chrome 桥接客户端，当前只跟随最近一个 `hello` 的客户端；旧客户端断开不会影响新客户端，但在极端并发下可能短暂显示未连接，下一分钟状态推送或扩展重载会恢复。
- 系统代理关闭时 TUN 仍然在线（总闸开着），其它软件经 TUN 的 `direct` 出站；这是为了保持 Chrome 进程级规则即时可用。要真正撤掉虚拟网卡，关总闸。
- TUN 路由下 `geosite-cn` / `geoip-cn` 的中国大陆直连只影响“系统代理开”时的其它软件；Chrome 规则在它们之前，永远优先。
