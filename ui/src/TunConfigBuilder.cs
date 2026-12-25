using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using Newtonsoft.Json.Linq;

namespace USGuard
{
    public static class TunConfigBuilder
    {
        public static string VariantKey(bool systemOn, bool chromeOn)
        {
            return (systemOn ? "sys-on" : "sys-off") + "_" + (chromeOn ? "chrome-on" : "chrome-off");
        }

        public static JObject Build(bool systemOn, bool chromeOn, IEnumerable<string> extraExcludeIps)
        {
            if (!File.Exists(_baseConfigPath)) throw new FileNotFoundException("TUN 基础配置缺失", _baseConfigPath);
            JObject root = JObject.Parse(File.ReadAllText(_baseConfigPath, Encoding.UTF8));

            JObject dns = (JObject)root["dns"];
            if (dns == null) throw new InvalidDataException("TUN 配置缺少 dns");
            JArray dnsRules = new JArray();
            JObject chromeDns = new JObject();
            chromeDns["process_name"] = new JArray("chrome.exe");
            chromeDns["server"] = chromeOn ? "dns-remote" : "dns-local";
            dnsRules.Add(chromeDns);
            if (systemOn)
            {
                JObject cnDns = new JObject();
                cnDns["rule_set"] = new JArray("geosite-cn");
                cnDns["server"] = "dns-local";
                dnsRules.Add(cnDns);
            }
            dns["rules"] = dnsRules;
            dns["final"] = systemOn ? "dns-remote" : "dns-local";

            JObject route = (JObject)root["route"];
            if (route == null) throw new InvalidDataException("TUN 配置缺少 route");
            JArray rules = new JArray();
            rules.Add(new JObject { { "action", "sniff" } });
            rules.Add(new JObject { { "protocol", "dns" }, { "action", "hijack-dns" } });

            JObject chromeRoute = new JObject();
            chromeRoute["process_name"] = new JArray("chrome.exe");
            chromeRoute["outbound"] = chromeOn ? "xray-us-socks" : "direct";
            rules.Add(chromeRoute);

            JObject coreRoute = new JObject();
            coreRoute["process_name"] = new JArray("xray.exe", "sing-box.exe");
            coreRoute["outbound"] = "direct";
            rules.Add(coreRoute);
            rules.Add(new JObject { { "ip_is_private", true }, { "outbound", "direct" } });

            if (systemOn)
            {
                rules.Add(new JObject { { "rule_set", new JArray("geosite-cn") }, { "outbound", "direct" } });
                rules.Add(new JObject { { "rule_set", new JArray("geoip-cn") }, { "outbound", "direct" } });
            }
            rules.Add(new JObject { { "outbound", systemOn ? "xray-socks" : "direct" } });
            route["rules"] = rules;
            route.Remove("final");

            JObject log = (JObject)root["log"];
            if (log != null) log["output"] = "./sing-box-tun.log";

            if (extraExcludeIps != null)
            {
                JArray inbounds = root["inbounds"] as JArray;
                JObject tun = (inbounds != null && inbounds.Count > 0) ? inbounds[0] as JObject : null;
                if (tun != null)
                {
                    JArray exclude = tun["route_exclude_address"] as JArray;
                    if (exclude == null) { exclude = new JArray(); tun["route_exclude_address"] = exclude; }
                    HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < exclude.Count; i++) seen.Add((string)exclude[i] ?? "");
                    foreach (string raw in extraExcludeIps)
                    {
                        string ip = (raw ?? "").Trim();
                        IPAddress addr;
                        if (ip.Length > 0 && IPAddress.TryParse(ip, out addr) && addr.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                        {
                            string cidr = ip + "/32";
                            if (seen.Add(cidr)) exclude.Add(cidr);
                        }
                    }
                }
            }
            return root;
        }

        private static string _baseConfigPath;

        public static void Initialize(string baseConfigPath)
        {
            _baseConfigPath = baseConfigPath;
        }

        public static string WriteActiveConfig(AppPaths paths, bool systemOn, bool chromeOn, IEnumerable<string> extraExcludeIps)
        {
            JObject root = Build(systemOn, chromeOn, extraExcludeIps);
            string json = root.ToString(Newtonsoft.Json.Formatting.Indented);
            string tmp = paths.TunActiveConfig + ".tmp";
            File.WriteAllText(tmp, json, new UTF8Encoding(false));
            if (File.Exists(paths.TunActiveConfig))
            {
                try { File.Replace(tmp, paths.TunActiveConfig, null); }
                catch
                {
                    File.Copy(tmp, paths.TunActiveConfig, true);
                    File.Delete(tmp);
                }
            }
            else
            {
                File.Move(tmp, paths.TunActiveConfig);
            }
            return VariantKey(systemOn, chromeOn);
        }
    }
}
