using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace USGuard
{
    public static class ProxyParser
    {
        public static ProxyProfile Parse(string input, string preferredKind, string customName)
        {
            if (String.IsNullOrWhiteSpace(input)) throw new FormatException("请粘贴代理地址或分享链接");
            string raw = Regex.Replace(input.Trim(), "\\s+", "");
            string lower = raw.ToLowerInvariant();
            ProxyProfile p;
            if (lower.StartsWith("vless://")) p = ParseVless(raw);
            else if (lower.StartsWith("vmess://")) p = ParseVmess(raw);
            else if (lower.StartsWith("trojan://")) p = ParseTrojan(raw);
            else if (lower.StartsWith("ss://")) p = ParseShadowsocks(raw);
            else p = ParseSimple(raw, preferredKind);

            p.Id = "custom-" + Guid.NewGuid().ToString("N").Substring(0, 12);
            p.Raw = raw;
            if (!String.IsNullOrWhiteSpace(customName)) p.Name = customName.Trim();
            if (String.IsNullOrWhiteSpace(p.Name)) p.Name = p.Kind.ToUpperInvariant() + " " + p.Address + ":" + p.Port;
            if (p.Name.Length > 70) p.Name = p.Name.Substring(0, 70);
            return p;
        }

        private static ProxyProfile ParseSimple(string raw, string preferredKind)
        {
            string pref = (preferredKind ?? "").Trim().ToLowerInvariant();
            string kind = "socks";
            string security = "";
            if (pref == "http") kind = "http";
            else if (pref == "https") { kind = "http"; security = "tls"; }
            else if (pref == "socks" || pref == "socks5" || pref == "socks5h") kind = "socks";

            string body = raw;
            Match scheme = Regex.Match(raw, "^(https?|socks5h?|socks)://(.*)$", RegexOptions.IgnoreCase);
            if (scheme.Success)
            {
                string sc = scheme.Groups[1].Value.ToLowerInvariant();
                body = scheme.Groups[2].Value;
                if (sc == "http" || sc == "https") { kind = "http"; security = sc == "https" ? "tls" : ""; }
                else { kind = "socks"; security = ""; }
            }

            string user = "";
            string pass = "";
            string hostPort = body;
            int at = body.LastIndexOf('@');
            if (at > 0)
            {
                SplitUserInfo(body.Substring(0, at), out user, out pass);
                hostPort = body.Substring(at + 1);
            }
            else if (raw.IndexOf("://", StringComparison.Ordinal) < 0 && CountOutsideBrackets(body, ':') >= 3)
            {
                int c1 = body.IndexOf(':');
                int c2 = body.IndexOf(':', c1 + 1);
                int c3 = body.IndexOf(':', c2 + 1);
                string host = body.Substring(0, c1);
                int port;
                if (!Int32.TryParse(body.Substring(c1 + 1, c2 - c1 - 1), out port)) throw new FormatException("端口格式不正确");
                user = Uri.UnescapeDataString(body.Substring(c2 + 1, c3 - c2 - 1));
                pass = Uri.UnescapeDataString(body.Substring(c3 + 1));
                return MakeSimple(kind, security, host, port, user, pass);
            }

            string host2;
            int port2;
            ParseHostPort(hostPort, out host2, out port2);
            return MakeSimple(kind, security, host2, port2, user, pass);
        }

        private static ProxyProfile MakeSimple(string kind, string security, string host, int port, string user, string pass)
        {
            if (String.IsNullOrWhiteSpace(host)) throw new FormatException("代理地址为空");
            if (port <= 0 || port > 65535) throw new FormatException("端口格式不正确");
            ProxyProfile p = new ProxyProfile();
            p.Kind = kind;
            p.Address = host.Trim();
            p.Port = port;
            p.Username = user ?? "";
            p.Password = pass ?? "";
            p.Security = security ?? "";
            p.Network = "tcp";
            return p;
        }

        private static ProxyProfile ParseVless(string raw)
        {
            string uuid, host, fragment;
            int port;
            Dictionary<string, string> q;
            SplitLink(raw, out uuid, out host, out port, out q, out fragment);
            if (String.IsNullOrWhiteSpace(uuid)) throw new FormatException("VLESS 链接缺少 UUID");
            ProxyProfile p = NewShareProfile("vless", host, port, fragment);
            p.Uuid = uuid;
            p.Flow = Query(q, "flow", "");
            p.Security = Query(q, "security", "none").ToLowerInvariant();
            p.Sni = Query(q, "sni", Query(q, "serverName", ""));
            p.Fingerprint = Query(q, "fp", "chrome");
            p.PublicKey = Query(q, "pbk", "");
            p.ShortId = Query(q, "sid", "");
            p.SpiderX = Query(q, "spx", "");
            p.Network = NormalizeNetwork(Query(q, "type", "tcp"));
            p.HeaderType = Query(q, "headerType", "none");
            p.Path = Decode(Query(q, "path", ""));
            p.Host = Decode(Query(q, "host", ""));
            p.ServiceName = Decode(Query(q, "serviceName", ""));
            p.Alpn = Decode(Query(q, "alpn", ""));
            p.AllowInsecure = IsTrue(Query(q, "allowInsecure", ""));
            if (p.Security == "reality")
            {
                if (String.IsNullOrEmpty(p.PublicKey)) throw new FormatException("VLESS REALITY 链接缺少 pbk（公钥）");
                if (String.IsNullOrEmpty(p.Sni)) throw new FormatException("VLESS REALITY 链接缺少 sni");
            }
            ValidateNetwork(p.Network);
            return p;
        }

        private static ProxyProfile ParseTrojan(string raw)
        {
            string password, host, fragment;
            int port;
            Dictionary<string, string> q;
            SplitLink(raw, out password, out host, out port, out q, out fragment);
            if (String.IsNullOrWhiteSpace(password)) throw new FormatException("Trojan 链接缺少密码");
            ProxyProfile p = NewShareProfile("trojan", host, port, fragment);
            p.Password = password;
            p.Security = Query(q, "security", "tls").ToLowerInvariant();
            p.Sni = Query(q, "sni", Query(q, "peer", host));
            p.Fingerprint = Query(q, "fp", "chrome");
            p.Network = NormalizeNetwork(Query(q, "type", "tcp"));
            p.HeaderType = Query(q, "headerType", "none");
            p.Path = Decode(Query(q, "path", ""));
            p.Host = Decode(Query(q, "host", ""));
            p.ServiceName = Decode(Query(q, "serviceName", ""));
            p.Alpn = Decode(Query(q, "alpn", ""));
            p.AllowInsecure = IsTrue(Query(q, "allowInsecure", ""));
            ValidateNetwork(p.Network);
            return p;
        }

        private static ProxyProfile ParseVmess(string raw)
        {
            string payload = raw.Substring("vmess://".Length);
            string json = Base64Decode(payload);
            JObject o;
            try { o = JObject.Parse(json); }
            catch (Exception ex) { throw new FormatException("VMess 内容不是有效的 JSON：" + ex.Message); }
            string host = (string)o["add"] ?? "";
            int port = ToInt((string)o["port"]);
            string id = (string)o["id"] ?? "";
            if (String.IsNullOrWhiteSpace(host) || port <= 0 || String.IsNullOrWhiteSpace(id)) throw new FormatException("VMess 链接缺少 add / port / id");
            ProxyProfile p = NewShareProfile("vmess", host.Trim(), port, (string)o["ps"] ?? "");
            p.Uuid = id.Trim();
            p.AlterId = ToInt((string)o["aid"]);
            p.Method = (string)o["scy"] ?? "auto";
            p.Network = NormalizeNetwork((string)o["net"] ?? "tcp");
            p.HeaderType = (string)o["type"] ?? "none";
            p.Host = (string)o["host"] ?? "";
            p.Path = (string)o["path"] ?? "";
            string tls = (string)o["tls"] ?? "";
            p.Security = String.Equals(tls, "tls", StringComparison.OrdinalIgnoreCase) ? "tls" : "none";
            p.Sni = (string)o["sni"] ?? p.Host;
            p.Fingerprint = (string)o["fp"] ?? "chrome";
            p.Alpn = (string)o["alpn"] ?? "";
            ValidateNetwork(p.Network);
            return p;
        }

        private static ProxyProfile ParseShadowsocks(string raw)
        {
            string body = raw.Substring("ss://".Length);
            string fragment = "";
            int hash = body.IndexOf('#');
            if (hash >= 0) { fragment = Decode(body.Substring(hash + 1)); body = body.Substring(0, hash); }
            string query = "";
            int qm = body.IndexOf('?');
            if (qm >= 0) { query = body.Substring(qm + 1); body = body.Substring(0, qm); }
            if (query.IndexOf("plugin=", StringComparison.OrdinalIgnoreCase) >= 0)
                throw new FormatException("Shadowsocks 插件参数暂未支持，请使用不带 plugin 的 SIP002 链接");

            string userPart, hostPort;
            int at = body.LastIndexOf('@');
            if (at > 0)
            {
                userPart = body.Substring(0, at);
                hostPort = body.Substring(at + 1);
                if (userPart.IndexOf(':') < 0) userPart = Base64Decode(userPart);
            }
            else
            {
                string whole = Base64Decode(body);
                int a2 = whole.LastIndexOf('@');
                if (a2 <= 0) throw new FormatException("Shadowsocks 链接缺少 @ 分隔");
                userPart = whole.Substring(0, a2);
                hostPort = whole.Substring(a2 + 1);
            }
            int colon = userPart.IndexOf(':');
            if (colon <= 0) throw new FormatException("Shadowsocks 链接缺少 method:password");
            string method = Decode(userPart.Substring(0, colon));
            string password = Decode(userPart.Substring(colon + 1));
            string host; int port;
            ParseHostPort(hostPort, out host, out port);
            ProxyProfile p = NewShareProfile("ss", host, port, fragment);
            p.Method = method;
            p.Password = password;
            return p;
        }

        private static ProxyProfile NewShareProfile(string kind, string host, int port, string name)
        {
            if (String.IsNullOrWhiteSpace(host) || port <= 0 || port > 65535) throw new FormatException("分享链接缺少有效的服务器地址或端口");
            ProxyProfile p = new ProxyProfile();
            p.Kind = kind;
            p.Address = host;
            p.Port = port;
            p.Network = "tcp";
            p.Security = "none";
            p.Name = name ?? "";
            return p;
        }

        private static void SplitLink(string raw, out string userinfo, out string host, out int port,
            out Dictionary<string, string> query, out string fragment)
        {
            query = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            fragment = "";
            int scheme = raw.IndexOf("://", StringComparison.Ordinal);
            string rest = raw.Substring(scheme + 3);
            int hash = rest.IndexOf('#');
            if (hash >= 0) { fragment = Decode(rest.Substring(hash + 1)); rest = rest.Substring(0, hash); }
            int qm = rest.IndexOf('?');
            if (qm >= 0)
            {
                string qs = rest.Substring(qm + 1);
                rest = rest.Substring(0, qm);
                string[] pairs = qs.Split('&');
                for (int i = 0; i < pairs.Length; i++)
                {
                    if (pairs[i].Length == 0) continue;
                    int eq = pairs[i].IndexOf('=');
                    string k = eq >= 0 ? pairs[i].Substring(0, eq) : pairs[i];
                    string v = eq >= 0 ? pairs[i].Substring(eq + 1) : "";
                    query[Decode(k)] = Decode(v);
                }
            }
            int at = rest.LastIndexOf('@');
            if (at <= 0) throw new FormatException("分享链接缺少用户信息 @ 服务器");
            userinfo = Decode(rest.Substring(0, at));
            ParseHostPort(rest.Substring(at + 1), out host, out port);
        }

        private static string Query(Dictionary<string, string> q, string key, string fallback)
        {
            string v;
            if (q.TryGetValue(key, out v) && v != null) return v;
            return fallback;
        }

        private static string NormalizeNetwork(string network)
        {
            string n = (network ?? "tcp").Trim().ToLowerInvariant();
            if (n == "h2") return "http";
            if (n == "") return "tcp";
            return n;
        }

        private static void ValidateNetwork(string network)
        {
            if (network != "tcp" && network != "ws" && network != "grpc" && network != "http")
                throw new FormatException("暂不支持的传输方式：" + network + "（支持 tcp / ws / grpc / http）");
        }

        private static void ParseHostPort(string hostPort, out string host, out int port)
        {
            hostPort = hostPort.Trim();
            string portText;
            if (hostPort.StartsWith("["))
            {
                int close = hostPort.IndexOf(']');
                if (close < 0 || close + 1 >= hostPort.Length || hostPort[close + 1] != ':') throw new FormatException("IPv6 地址格式不正确");
                host = hostPort.Substring(1, close - 1);
                portText = hostPort.Substring(close + 2);
            }
            else
            {
                int colon = hostPort.LastIndexOf(':');
                if (colon <= 0) throw new FormatException("地址缺少端口，应类似 host:port");
                host = hostPort.Substring(0, colon);
                portText = hostPort.Substring(colon + 1);
                if (host.IndexOf(':') >= 0) throw new FormatException("IPv6 地址请用 [addr]:port 形式");
            }
            if (!Int32.TryParse(portText, out port) || port <= 0 || port > 65535) throw new FormatException("端口格式不正确");
            if (host.IndexOf(' ') >= 0 || host.Length == 0) throw new FormatException("代理地址格式不正确");
        }

        private static void SplitUserInfo(string s, out string user, out string pass)
        {
            int c = s.IndexOf(':');
            if (c < 0) { user = Decode(s); pass = ""; }
            else { user = Decode(s.Substring(0, c)); pass = Decode(s.Substring(c + 1)); }
        }

        private static int CountOutsideBrackets(string s, char ch)
        {
            int n = 0;
            bool bracket = false;
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '[') bracket = true;
                else if (s[i] == ']') bracket = false;
                else if (s[i] == ch && !bracket) n++;
            }
            return n;
        }

        private static string Decode(string s)
        {
            if (String.IsNullOrEmpty(s)) return "";
            try { return Uri.UnescapeDataString(s); }
            catch { return s; }
        }

        private static string Base64Decode(string s)
        {
            string t = Regex.Replace((s ?? "").Trim(), "\\s+", "").Replace('-', '+').Replace('_', '/');
            switch (t.Length % 4)
            {
                case 2: t += "=="; break;
                case 3: t += "="; break;
                case 1: throw new FormatException("Base64 内容长度不正确");
            }
            try { return Encoding.UTF8.GetString(Convert.FromBase64String(t)); }
            catch (Exception ex) { throw new FormatException("Base64 解码失败：" + ex.Message); }
        }

        private static int ToInt(string s)
        {
            int v;
            return Int32.TryParse((s ?? "").Trim(), out v) ? v : 0;
        }

        private static bool IsTrue(string s)
        {
            return s == "1" || String.Equals(s, "true", StringComparison.OrdinalIgnoreCase);
        }
    }
}
