# 开源选型与复用说明

日期：2026-12-25。星标数取自 GitHub API `/repos/{owner}/{repo}` 的 `stargazers_count`，会随时间变化。

## 选型原则

1. 能在同类项目里找到成熟开源实现的，不在本项目里从零重写。
2. 同一能力有多个候选时，优先星标更高、维护更活跃、许可证清晰的项目。
3. 运行时直接复用的依赖保留原许可证与通知；只参考设计的项目在本文和 `THIRD_PARTY_NOTICES.md` 中明确标注，不把参考项目的源码说成本项目源码。
4. 用户明确要求运行时不使用 Clash，因此 Clash Verge Rev 只作为界面与自启设计参考，不进入运行链路。

## 项目对照

| 能力 | 采用的开源项目 | GitHub 星标 | 许可证 | 本项目中的用法 |
|---|---|---:|---|---|
| 代理传输内核 | [XTLS/Xray-core](https://github.com/XTLS/Xray-core) | 43,642 | MPL-2.0 | 直接复用 `runtime/xray.exe` 26.11.9；VLESS + Reality + XTLS Vision 到美国 VPS，提供 7890/7891/7892/7898 |
| 虚拟网卡、DNS、路由分流 | [SagerNet/sing-box](https://github.com/SagerNet/sing-box) | 41,213 | 以仓库 LICENSE 为准（GPL-3.0） | 直接复用 `runtime/sing-box.exe` 1.14.3 + `wintun.dll`；负责 `USG-TUN`、TUN DNS、按进程与 GeoSite/GeoIP 路由 |
| JSON 解析/生成 | [JamesNK/Newtonsoft.Json](https://github.com/JamesNK/Newtonsoft.Json) | 11,329 | MIT | 直接引用 `ui/Newtonsoft.Json.dll` 13.0.3；设置、TUN 配置生成、原生桥接消息 |
| Windows 桌面 GUI 基础 | [dotnet/winforms](https://github.com/dotnet/winforms) | 4,893 | MIT | 直接使用 .NET Framework 4.8 自带的 WinForms；本项目没有重写控件库，只做了少量圆角绘制与开关控件 |
| Proxy/PAC 扩展与开关设计参考 | [clash-verge-rev/clash-verge-rev](https://github.com/clash-verge-rev/clash-verge-rev) | 166,832 | GPL-3.0 | 设计参考：托盘常驻、集中式开关、开机自启与退出语义；运行时不包含、不启动 Clash |
| Windows 代理客户端功能布局参考 | [2dust/v2rayN](https://github.com/2dust/v2rayN) | 123,497 | GPL-3.0 | 设计参考：节点/延迟状态、TUN 与系统代理分栏、日志区；未复制其源码 |
| Chrome PAC / 代理配置模型参考 | [zero-peak/ZeroOmega](https://github.com/zero-peak/ZeroOmega) | 8,229 | GPL-3.0 | 设计参考：`chrome.proxy` + PAC profile；未复制其源码 |
| Chrome 页面时区对齐 | [Azurboy/geomirror](https://github.com/Azurboy/geomirror) | 126 | MIT | 直接参考并改写 `extension/timezone.js`（与本工作区既有 ClaudeGuard `spoof.js` 一并），把 `Intl`/`Date` 对齐到 `America/Los_Angeles` |

## 哪些不是手搓的

- **代理协议**：VLESS + Reality + XTLS Vision 全部由 Xray-core 实现；本项目没有实现任何加密传输协议。
- **TUN 与 dns hijack**：由 sing-box 与 Wintun 实现；本项目只生成四套 JSON 路由组合并负责拉起、停止、健康检查。
- **JSON**：由 Newtonsoft.Json 处理；只使用其 `JObject`/序列化能力生成与读取配置。
- **Chrome 扩展代理**：继续使用 `chrome.proxy`、PAC、`chrome.privacy` 的官方 API 和既有扩展代码；0.3.0 只增加 Native Messaging 桥接。
- **托盘图标、窗体、消息循环**：使用 .NET Framework WinForms 自带 `NotifyIcon`、`Form`、`Application.Run`、`Timer`，没有自造消息泵。
- **本项目新增的部分**：状态机、C# 控制器（进程守护与失败恢复）、WinForms 控制台、TCP loopback 原生桥接、安装/验证脚本、文档。这些是把现成内核接到用户要的“一个界面 + 强自启”上的粘合层。

## 许可证文本位置

- `runtime/XRAY-LICENSE.txt`：Xray-core（MPL-2.0）。
- `ui/lib/Newtonsoft.Json.LICENSE.md`：Newtonsoft.Json（MIT）。
- `THIRD_PARTY_NOTICES.md`：汇总通知；GeoMirror MIT 全文、设计参考项目说明。
- `LICENSE`：本项目的 MIT 许可证。

> GPL 项目（sing-box、Clash Verge Rev、v2rayN、ZeroOmega）在本安装中是独立可执行文件或仅作设计参考；本项目新增的 C#/JS 代码没有复制它们的源码。若今后要把本项目与 GPL 代码静态链接或复制源码，应重新按 GPL 兼容性评估发布方式。
