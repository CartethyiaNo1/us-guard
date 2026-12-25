# Third-Party Notices

US Guard Desktop is MIT-licensed (see `LICENSE`). Release archives bundle the following unmodified third-party components. Full license texts are in `licenses/`.

## Xray-core

- Source: https://github.com/XTLS/Xray-core
- Version: 26.11.9 (`runtime/xray.exe`)
- License: Mozilla Public License 2.0 — `licenses/Xray-core-MPL-2.0.txt`
- Use: upstream proxy transport (VLESS + REALITY + XTLS Vision). The binary is unmodified. Source for the corresponding version is available at the upstream repository and its release tags.

## sing-box

- Source: https://github.com/SagerNet/sing-box
- Version: 1.14.3 (`runtime/sing-box.exe`)
- License: GNU General Public License v3.0 or later — `licenses/sing-box-GPL-3.0.txt`
- Use: TUN device, DNS hijacking and rule-based routing. The binary is unmodified. Corresponding source is available at the upstream repository; use the tag matching 1.14.3.

## Wintun

- Source: https://git.zx2c4.com/wintun/
- Copyright: 2018–2021 WireGuard LLC
- License: GNU General Public License v2.0 — `licenses/Wintun-GPL-2.0.txt`
- Use: `runtime/wintun.dll` is used by the bundled sing-box TUN runtime. It is unmodified.

## Newtonsoft.Json

- Source: https://github.com/JamesNK/Newtonsoft.Json
- Version: 13.0.3 (`ui/lib/Newtonsoft.Json.dll`, then copied beside the built app)
- License: MIT — `licenses/Newtonsoft.Json-MIT.txt`
- Use: settings persistence, TUN/Xray configuration generation and native-bridge JSON.

## GeoMirror

- Source: https://github.com/Azurboy/geomirror
- License: MIT — `licenses/GeoMirror-MIT.txt`
- Use: `extension/timezone.js` is adapted from GeoMirror and the earlier local ClaudeGuard timezone code; it aligns `Intl`/`Date` to `America/Los_Angeles` using the `nativize()` approach.

## Design references only (no source copied)

- **Clash Verge Rev** — https://github.com/clash-verge-rev/clash-verge-rev (GPL-3.0). Reference for tray-first layout, autostart behaviour and proxy-control UX. US Guard never launches Clash, `clash-verge.exe`, `verge-mihomo.exe` or `clash_verge_service`.
- **v2rayN** — https://github.com/2dust/v2rayN (GPL-3.0). Reference for proxy-client information architecture and local runtime choices (Xray-core, sing-box, Wintun, GeoIP/GeoSite data were obtained from the upstream projects or a local v2rayN installation).
- **ZeroOmega** — https://github.com/zero-peak/ZeroOmega (GPL-3.0). Reference for the `chrome.proxy` + PAC profile model; no ZeroOmega source is included.

## Data files

- `runtime/geoip.dat` and `runtime/geosite.dat` are v2ray/xray-routing data files distributed with v2rayN / Xray-core. They are used offline by Xray for `geoip:cn` / `geosite:cn` routing.
- `tun/rules/geoip-cn.srs` and `tun/rules/geosite-cn.srs` are sing-box rule-set data derived from the GeoIP/GeoSite datasets; see the sing-box project for the data format and upstream attribution.

See `docs/OPEN-SOURCE.md` for the selection rationale, star counts at review time, and the direct-reuse versus reference-only boundary.
