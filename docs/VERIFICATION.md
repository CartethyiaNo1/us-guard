# 验证记录（公开脱敏版）

环境：Windows / Admin（Administrators），UAC `ConsentPromptBehaviorAdmin=0`，日期 2026-12-25。

## 干净退出修复（2026-12-26）

- 托盘 **退出 US Guard（停止代理与守护）** 现在写入 `%LOCALAPPDATA%\USGuard\autostart.disabled`，通知扩展 `setEnabled(false)`，随后停止 Xray/TUN 并退出。
- 实测：存在退出标记时执行计划任务 `USGuard`，5 秒后无 USGuard 进程、标记保留（看门狗静默退出）；手动启动 `USGuard.exe` 后进程恢复、标记被删除，自启重新生效。
- 用户此前看到“退出后又弹出来”，是因为旧版只关闭进程，计划任务每分钟看门狗仍会重新拉起；现在只有手动启动才会恢复守护。

## 1.1.0 安全加固（2026-12-25 下午）

- Chrome 硬锁定：删除“关闭 Chrome 美国代理后直连”的语义；TUN 的 `chrome.exe` 规则恒为 `xray-us-socks`，Chrome DNS 恒为 `dns-remote`，扩展始终 `setEnabled(true)`。设置文件里的旧 `ChromeProxyOn` / `ExtensionArmed=false` 会被归一化为强制启用。
- 独立测试模式 `TestModeOn`：开启后 Xray 与 USG-TUN 全部停止，7890/7891/7892/7898 全部关闭，`USG-TUN` 适配器消失；扩展保持启用并连接。实测 Chrome 新标签页打开 `www.baidu.com` 与 `www.google.com/search?q=test` 均返回 `ERR_PROXY_CONNECTION_FAILED`；关闭测试模式并重启保护后，Chrome 刷新 Google 搜索页恢复正常，Xray/TUN 重新上线。
- 测试模式依赖扩展已加载并连接：测试时通过 Chrome 扩展页重新加载未打包扩展，日志出现“扩展已连接 v0.3.0”；未连接时界面会显示等待连接，不应当作已受控状态。
- 当前常规模式：TUN 总闸开、系统代理关、Chrome 硬锁定仅美国；Xray、sing-box、`USG-TUN`、扩展连接、出口检测全部正常。

## 1.1.0 新增验证（2026-12-25）

| 检查 | 结果 |
|---|---|
| 自定义代理格式解析 | 9 个样本全部解析成功：`socks5://user:pass@host:port`、`host:port`、`user:pass@host:port`、`host:port:user:pass`、`https://user:pass@host:port`、`trojan://`、`ss://`、`vmess://`、`vless://` |
| 自定义 Xray 配置 | 9 个样本生成的 `config.active.json` 全部 `xray run -test` → `Configuration OK`（Trojan/VMess/Shadowsocks 输出了 Xray 的 deprecated 警告，配置有效） |
| 自定义 SOCKS5 端到端 | 本机第二个 Xray 实例（不同可执行文件路径，端口 17891/17898）作为 SOCKS5 上游；设置 `Test SOCKS5` 并重启后，日志显示“当前代理：Test SOCKS5”，`xray/config.active.json` outbound 为 `protocol=socks, 127.0.0.1:17891`，经 7898 的检测出口为 `YOUR_SERVER_IP / US / Los Angeles` |
| 恢复默认节点 | 恢复设置后，日志显示“当前代理：默认美国节点”，active outbound 为 `vless / YOUR_SERVER_IP:443`，探测通过 |
| 双延迟指标 | 默认节点日志：`首连 1130–1172 ms · 线路 RTT 195–207 ms`；界面拆分为“线路 RTT”和“首连检测” |
| 开机显示主窗口 | `ShowOnStartup=true` 时任务/`--autostart` 启动后 `MainWindowHandle != 0`，标题“US Guard · 美国出口保护中”；单实例保持 1 个常驻进程 |
| 仅托盘模式 | `ShowOnStartup=false` 时启动后 `MainWindowHandle=0`，进程存活、TUN 正常、探测通过；该模式会弹气泡提醒 |
| ProxyForm | 在 STA 线程加载 `USGuard.exe` 并实例化 `ProxyForm`（无当前节点、带当前节点两种），`Handle` 创建成功，窗口 540×520 |
| 扩展 | 0.3.0 重新加载后继续自动连接 `扩展已连接 v0.3.0` |

## 1.0.0 构建与配置

| 检查 | 结果 |
|---|---|
| `scripts/build-ui.ps1`（csc 4.8，C# 5，x64） | `BUILD OK`；生成 `ui/USGuard.exe`、`ui/USGuard.NativeHost.exe`、原生 manifest |
| `USGuard.NativeHost.exe` 子系统 | 控制台 `/target:exe`（GUI 子系统拿不到原生消息 stdio） |
| 四种 TUN 组合 `sing-box check` | `sys-on/chrome-on`、`sys-on/chrome-off`、`sys-off/chrome-on`、`sys-off/chrome-off` 全部 `EXIT 0` |
| Chrome 扩展语法 | `node --check extension/background.js` 通过；manifest 为 0.3.0 + `nativeMessaging` |
| 扩展重载 | Chrome 扩展页显示 0.3.0、Service Worker 正常；重新加载后 app 日志出现 `扩展已连接 v0.3.0` |

## 自动化状态机测试

测试方式：写入 `%LOCALAPPDATA%\USGuard\settings.json` → 结束 `USGuard.exe` → `Start-ScheduledTask USGuard`（由计划任务自提权拉起）→ 检查生成的 `tun/config.active.json`、适配器、端口、日志。测试后恢复全开。

| 场景 | 结果 |
|---|---|
| 系统代理关 + Chrome 开 | Chrome 规则 `xray-us-socks`；最终规则 `direct`；Chrome DNS `dns-remote`；USG-TUN Up；出口检测通过 |
| 扩展关 + Chrome 关 | Chrome 规则 `direct`；最终规则 `xray-socks`；Chrome DNS `dns-local`；日志出现“通知扩展：暂停 Chrome 代理” |
| 总闸关（从已启用状态） | USG-TUN 不存在；7898/7892 端口关闭；Xray/sing-box 停止；USGuard 驻留；日志出现“通知扩展：暂停”；恢复后 TUN Up、扩展重新启用、出口检测通过 |
| 启动经 `Start-ScheduledTask` | 任务返回 0，应用自行提权成功，日志出现启动记录 |

## 原生桥接

| 检查 | 结果 |
|---|---|
| Chrome → NativeHost → TCP loopback → USGuard | 扩展自动连接；日志 `扩展已连接 v0.3.0`；`USGuard.NativeHost` 进程存在 |
| 桥接安全 | 每轮随机 token + 随机回环端口；首帧 `auth` 校验失败即断开；`allowed_origins` 只允许本扩展 ID |
| 扩展命令 | `setEnabled(false/true)` 日志与扩展回复状态一致；Chrome 页面出口仍为 YOUR_SERVER_IP |

## 开机自启与恢复

| 检查 | 结果 |
|---|---|
| 计划任务 `USGuard` | 登录触发器 + 每分钟时间触发器；`IgnoreNew`；`RestartOnFailure` 999 次/1 分钟；`ExecutionTimeLimit=PT0S`；电池/交流限制关闭；`StartWhenAvailable=true` |
| 任务令牌 | `LeastPrivilege`（cmdlet 显示 `Limited`）；应用通过 `runas` 自提权；任务动作 `USGuard.exe --autostart` |
| HKCU Run 兜底 | `wscript.exe //B "...\runtime\start-ui-fallback.vbs"`；VBS 仅在找不到 `USGuard.exe` 时提权拉起 |
| 旧自启 | `USGuard-Xray` 任务不存在；`USGuard-TUN` Run 值不存在；旧任务已备份到 `logs/backup-autostart/` |
| 结束进程后看门狗恢复 | 13:19:04 结束 USGuard；13:19:50 任务自动拉起新 PID；新实例清理残留 Xray/sing-box（PID 18056/8720），重建 TUN/Xray，扩展重连，出口检测通过（开机自启实测） |
| 单实例 | 任务每分钟重复拉起时已有进程被唤醒/保持单个 USGuard；多次 `Start-ScheduledTask` 未出现第二个常驻实例 |
| 托盘与手动显示 | `--autostart` 看门狗拉起时 `MainWindowHandle=0`（保持托盘隐藏）；手动再次启动后主窗口显示标题“US Guard · 美国出口保护中”，始终只有一个常驻进程 |

## 最终 `verify-ui.ps1`

运行结果：`VERIFY OK`，26 项全部 PASS，包含：

- USGuard / Xray / sing-box 进程与 7890、7891、7892、7898 监听；
- `USG-TUN` Up；
- 计划任务触发器、动作、`Limited` 自提权、`IgnoreNew`、失败重启、无时限；
- HKCU Run 兜底与 VBS 存在；旧任务/旧 Run 不存在；
- Native Host 注册、文件路径、`allowed_origins`；
- 扩展版本 0.3.0 与 `nativeMessaging` 权限；
- 设置持久化（读取到 TUN=true / 系统代理=true / Chrome=true / 扩展=true）；
- 经 7898 的 `api.ip.sb` 出口 `YOUR_SERVER_IP` / US / Los Angeles；
- 日志含“出口检测通过”“扩展已连接”。

## 未执行的检查

- 没有做 GUI 的自动化像素截图对比：桌面控制应用的 CUA 访问审批超时；界面功能通过 WinForms 运行、主窗口标题状态刷新、日志与配置行为验证。若需要逐像素验收，可在允许桌面控制后补截图。
- 没有在非管理员账户、开启 UAC 提示的机器、无网络或 VPS 宕机条件下做破坏性实测；这些路径由代码分支与 fail-closed 设计覆盖，未列为已实测。
