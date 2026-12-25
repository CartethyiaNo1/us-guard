using System;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace USGuard
{
    /// <summary>
    /// Builds xray/config.active.json from the bundled base config. The default
    /// profile uses the original VLESS+REALITY outbound unchanged; a custom
    /// profile replaces the upstream outbound while keeping all local inbounds,
    /// routing rules and tags (us-vless / direct) intact.
    /// </summary>
    public static class XrayConfigBuilder
    {
        public static void WriteActiveConfig(AppPaths paths, ProxyProfile profile)
        {
            if (!File.Exists(paths.XrayConfig)) throw new FileNotFoundException("Xray 基础配置缺失", paths.XrayConfig);
            JObject root = JObject.Parse(File.ReadAllText(paths.XrayConfig, Encoding.UTF8));
            if (profile != null)
            {
                JArray oldOutbounds = root["outbounds"] as JArray;
                JObject direct = null;
                if (oldOutbounds != null)
                {
                    for (int i = 0; i < oldOutbounds.Count; i++)
                    {
                        JObject ob = oldOutbounds[i] as JObject;
                        if (ob != null && (string)ob["tag"] == "direct") { direct = (JObject)ob.DeepClone(); break; }
                    }
                }
                if (direct == null)
                {
                    direct = new JObject();
                    direct["tag"] = "direct";
                    direct["protocol"] = "freedom";
                    direct["settings"] = new JObject();
                }
                JArray outbounds = new JArray();
                outbounds.Add(BuildOutbound(profile));
                outbounds.Add(direct);
                root["outbounds"] = outbounds;
            }
            WriteAtomic(paths.XrayActiveConfig, root.ToString(Formatting.Indented));
        }

        public static JObject BuildOutbound(ProxyProfile p)
        {
            if (p == null) throw new ArgumentNullException("profile");
            if (String.IsNullOrWhiteSpace(p.Address) || p.Port <= 0 || p.Port > 65535) throw new FormatException("自定义代理缺少有效的地址或端口");
            string kind = (p.Kind ?? "").ToLowerInvariant();
            JObject ob = new JObject();
            ob["tag"] = "us-vless";
            if (kind == "http") return BuildHttp(p);
            if (kind == "socks" || kind == "socks5" || kind == "socks5h") return BuildSocks(p);
            if (kind == "vless") return BuildVless(p);
            if (kind == "vmess") return BuildVmess(p);
            if (kind == "trojan") return BuildTrojan(p);
            if (kind == "ss" || kind == "shadowsocks") return BuildShadowsocks(p);
            throw new FormatException("暂不支持的代理类型：" + kind);
        }

        private static JObject BuildHttp(ProxyProfile p)
        {
            JObject ob = new JObject();
            ob["tag"] = "us-vless";
            ob["protocol"] = "http";
            JObject server = new JObject();
            server["address"] = p.Address;
            server["port"] = p.Port;
            if (!String.IsNullOrEmpty(p.Username) || !String.IsNullOrEmpty(p.Password))
            {
                JObject u = new JObject();
                u["user"] = p.Username ?? "";
                u["pass"] = p.Password ?? "";
                server["users"] = new JArray(u);
            }
            JObject settings = new JObject();
            settings["servers"] = new JArray(server);
            ob["settings"] = settings;
            if (String.Equals(p.Security, "tls", StringComparison.OrdinalIgnoreCase))
            {
                JObject tls = new JObject();
                tls["serverName"] = String.IsNullOrEmpty(p.Sni) ? p.Address : p.Sni;
                if (p.AllowInsecure) tls["allowInsecure"] = true;
                if (!String.IsNullOrEmpty(p.Fingerprint)) tls["fingerprint"] = p.Fingerprint;
                ob["streamSettings"] = new JObject { { "security", "tls" }, { "tlsSettings", tls } };
            }
            return ob;
        }

        private static JObject BuildSocks(ProxyProfile p)
        {
            JObject ob = new JObject();
            ob["tag"] = "us-vless";
            ob["protocol"] = "socks";
            JObject server = new JObject();
            server["address"] = p.Address;
            server["port"] = p.Port;
            if (!String.IsNullOrEmpty(p.Username) || !String.IsNullOrEmpty(p.Password))
            {
                JObject u = new JObject();
                u["user"] = p.Username ?? "";
                u["pass"] = p.Password ?? "";
                server["users"] = new JArray(u);
            }
            JObject settings = new JObject();
            settings["servers"] = new JArray(server);
            ob["settings"] = settings;
            if (String.Equals(p.Security, "tls", StringComparison.OrdinalIgnoreCase))
            {
                JObject tls = new JObject();
                tls["serverName"] = String.IsNullOrEmpty(p.Sni) ? p.Address : p.Sni;
                if (p.AllowInsecure) tls["allowInsecure"] = true;
                if (!String.IsNullOrEmpty(p.Fingerprint)) tls["fingerprint"] = p.Fingerprint;
                ob["streamSettings"] = new JObject { { "security", "tls" }, { "tlsSettings", tls } };
            }
            return ob;
        }

        private static JObject BuildVless(ProxyProfile p)
        {
            if (String.IsNullOrWhiteSpace(p.Uuid)) throw new FormatException("VLESS 配置缺少 UUID");
            JObject ob = new JObject();
            ob["tag"] = "us-vless";
            ob["protocol"] = "vless";
            JObject user = new JObject();
            user["id"] = p.Uuid;
            user["encryption"] = "none";
            if (!String.IsNullOrEmpty(p.Flow)) user["flow"] = p.Flow;
            JObject vnextServer = new JObject();
            vnextServer["address"] = p.Address;
            vnextServer["port"] = p.Port;
            vnextServer["users"] = new JArray(user);
            JObject settings = new JObject();
            settings["vnext"] = new JArray(vnextServer);
            ob["settings"] = settings;
            ob["streamSettings"] = BuildStream(p);
            return ob;
        }

        private static JObject BuildVmess(ProxyProfile p)
        {
            if (String.IsNullOrWhiteSpace(p.Uuid)) throw new FormatException("VMess 配置缺少 id");
            JObject ob = new JObject();
            ob["tag"] = "us-vless";
            ob["protocol"] = "vmess";
            JObject user = new JObject();
            user["id"] = p.Uuid;
            user["alterId"] = p.AlterId;
            user["security"] = String.IsNullOrEmpty(p.Method) ? "auto" : p.Method;
            JObject vnextServer = new JObject();
            vnextServer["address"] = p.Address;
            vnextServer["port"] = p.Port;
            vnextServer["users"] = new JArray(user);
            JObject settings = new JObject();
            settings["vnext"] = new JArray(vnextServer);
            ob["settings"] = settings;
            ob["streamSettings"] = BuildStream(p);
            return ob;
        }

        private static JObject BuildTrojan(ProxyProfile p)
        {
            if (String.IsNullOrEmpty(p.Password)) throw new FormatException("Trojan 配置缺少密码");
            JObject ob = new JObject();
            ob["tag"] = "us-vless";
            ob["protocol"] = "trojan";
            JObject server = new JObject();
            server["address"] = p.Address;
            server["port"] = p.Port;
            server["password"] = p.Password;
            JObject settings = new JObject();
            settings["servers"] = new JArray(server);
            ob["settings"] = settings;
            if (String.IsNullOrEmpty(p.Security)) p.Security = "tls";
            if (p.Security == "none") ob["streamSettings"] = BuildStream(p);
            else ob["streamSettings"] = BuildStream(p);
            return ob;
        }

        private static JObject BuildShadowsocks(ProxyProfile p)
        {
            if (String.IsNullOrEmpty(p.Method) || String.IsNullOrEmpty(p.Password)) throw new FormatException("Shadowsocks 配置缺少 method 或 password");
            JObject ob = new JObject();
            ob["tag"] = "us-vless";
            ob["protocol"] = "shadowsocks";
            JObject server = new JObject();
            server["address"] = p.Address;
            server["port"] = p.Port;
            server["method"] = p.Method;
            server["password"] = p.Password;
            JObject settings = new JObject();
            settings["servers"] = new JArray(server);
            ob["settings"] = settings;
            return ob;
        }

        private static JObject BuildStream(ProxyProfile p)
        {
            string network = String.IsNullOrEmpty(p.Network) ? "tcp" : p.Network.ToLowerInvariant();
            if (network == "h2") network = "http";
            string security = String.IsNullOrEmpty(p.Security) ? "none" : p.Security.ToLowerInvariant();
            JObject st = new JObject();
            st["network"] = network;
            st["security"] = security;

            if (security == "tls")
            {
                JObject tls = new JObject();
                string sni = !String.IsNullOrEmpty(p.Sni) ? p.Sni : (!String.IsNullOrEmpty(p.Host) ? p.Host : p.Address);
                tls["serverName"] = sni;
                if (p.AllowInsecure) tls["allowInsecure"] = true;
                if (!String.IsNullOrEmpty(p.Fingerprint)) tls["fingerprint"] = p.Fingerprint;
                AddAlpn(tls, p.Alpn);
                st["tlsSettings"] = tls;
            }
            else if (security == "reality")
            {
                JObject reality = new JObject();
                reality["serverName"] = String.IsNullOrEmpty(p.Sni) ? p.Address : p.Sni;
                reality["fingerprint"] = String.IsNullOrEmpty(p.Fingerprint) ? "chrome" : p.Fingerprint;
                reality["publicKey"] = p.PublicKey ?? "";
                reality["shortId"] = p.ShortId ?? "";
                reality["spiderX"] = String.IsNullOrEmpty(p.SpiderX) ? "" : p.SpiderX;
                st["realitySettings"] = reality;
            }

            if (network == "ws")
            {
                JObject ws = new JObject();
                ws["path"] = String.IsNullOrEmpty(p.Path) ? "/" : p.Path;
                if (!String.IsNullOrEmpty(p.Host))
                {
                    ws["headers"] = new JObject { { "Host", p.Host } };
                }
                st["wsSettings"] = ws;
            }
            else if (network == "grpc")
            {
                JObject grpc = new JObject();
                grpc["serviceName"] = String.IsNullOrEmpty(p.ServiceName) ? (p.Path ?? "") : p.ServiceName;
                st["grpcSettings"] = grpc;
            }
            else if (network == "http")
            {
                JObject http = new JObject();
                JArray paths = new JArray();
                string path = String.IsNullOrEmpty(p.Path) ? "/" : p.Path;
                string[] ps = path.Split(',');
                for (int i = 0; i < ps.Length; i++) { if (ps[i].Trim().Length > 0) paths.Add(ps[i].Trim()); }
                if (paths.Count == 0) paths.Add("/");
                http["path"] = paths;
                if (!String.IsNullOrEmpty(p.Host))
                {
                    JArray hosts = new JArray();
                    string[] hs = p.Host.Split(',');
                    for (int i = 0; i < hs.Length; i++) { if (hs[i].Trim().Length > 0) hosts.Add(hs[i].Trim()); }
                    if (hosts.Count > 0) http["host"] = hosts;
                }
                st["httpSettings"] = http;
            }
            else if (network == "tcp" && String.Equals(p.HeaderType, "http", StringComparison.OrdinalIgnoreCase))
            {
                JObject header = new JObject();
                header["type"] = "http";
                JObject request = new JObject();
                JArray paths = new JArray();
                paths.Add(String.IsNullOrEmpty(p.Path) ? "/" : p.Path);
                request["path"] = paths;
                if (!String.IsNullOrEmpty(p.Host))
                {
                    JObject headers = new JObject();
                    headers["Host"] = new JArray(p.Host);
                    request["headers"] = headers;
                }
                header["request"] = request;
                st["tcpSettings"] = new JObject { { "header", header } };
            }
            return st;
        }

        private static void AddAlpn(JObject tls, string alpn)
        {
            if (String.IsNullOrEmpty(alpn)) return;
            JArray arr = new JArray();
            string[] parts = alpn.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                string v = parts[i].Trim();
                if (v.Length > 0) arr.Add(v);
            }
            if (arr.Count > 0) tls["alpn"] = arr;
        }

        private static void WriteAtomic(string path, string json)
        {
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, json, new UTF8Encoding(false));
            if (File.Exists(path))
            {
                try { File.Replace(tmp, path, null); }
                catch
                {
                    File.Copy(tmp, path, true);
                    File.Delete(tmp);
                }
            }
            else
            {
                File.Move(tmp, path);
            }
        }
    }
}
