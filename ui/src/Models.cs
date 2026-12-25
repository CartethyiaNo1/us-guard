using System;
using System.Collections.Generic;

namespace USGuard
{
    public class ProxyProfile
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Kind { get; set; }
        public string Raw { get; set; }
        public string Address { get; set; }
        public int Port { get; set; }
        public string Uuid { get; set; }
        public string Password { get; set; }
        public string Username { get; set; }
        public string Method { get; set; }
        public int AlterId { get; set; }
        public string Flow { get; set; }
        public string Network { get; set; }
        public string Security { get; set; }
        public string Sni { get; set; }
        public string Fingerprint { get; set; }
        public string PublicKey { get; set; }
        public string ShortId { get; set; }
        public string SpiderX { get; set; }
        public string Path { get; set; }
        public string Host { get; set; }
        public string ServiceName { get; set; }
        public string HeaderType { get; set; }
        public string Alpn { get; set; }
        public bool AllowInsecure { get; set; }

        public ProxyProfile Clone()
        {
            return (ProxyProfile)MemberwiseClone();
        }
    }

    public class AppSettings
    {
        public bool MasterOn { get; set; }
        public bool SystemProxyOn { get; set; }
        public bool ChromeProxyOn { get; set; }
        public bool ExtensionArmed { get; set; }
        public bool TestModeOn { get; set; }
        public string ExpectedIp { get; set; }
        public string NodeName { get; set; }
        public string LocationLabel { get; set; }
        public string CountryCode { get; set; }
        public int ProbeIntervalSec { get; set; }
        public int ProbeTimeoutMs { get; set; }
        public List<ProxyProfile> CustomProxies { get; set; }
        public string ActiveProfileId { get; set; }
        public bool ShowOnStartup { get; set; }

        public AppSettings()
        {
            MasterOn = true;
            SystemProxyOn = true;
            ChromeProxyOn = true;
            ExtensionArmed = true;
            TestModeOn = false;
            ExpectedIp = "";
            NodeName = "默认美国节点";
            LocationLabel = "United States";
            CountryCode = "US";
            ProbeIntervalSec = 20;
            ProbeTimeoutMs = 5000;
            CustomProxies = new List<ProxyProfile>();
            ActiveProfileId = "default";
            ShowOnStartup = true;
        }

        public AppSettings Clone()
        {
            AppSettings copy = (AppSettings)MemberwiseClone();
            copy.CustomProxies = new List<ProxyProfile>();
            if (CustomProxies != null)
            {
                for (int i = 0; i < CustomProxies.Count; i++)
                {
                    if (CustomProxies[i] != null) copy.CustomProxies.Add(CustomProxies[i].Clone());
                }
            }
            return copy;
        }

        public void Normalize()
        {
            if (ExpectedIp == null) ExpectedIp = "";
            if (String.IsNullOrWhiteSpace(NodeName)) NodeName = "默认美国节点";
            if (String.IsNullOrWhiteSpace(LocationLabel)) LocationLabel = "United States";
            if (String.IsNullOrWhiteSpace(CountryCode)) CountryCode = "US";
            if (ProbeIntervalSec < 5 || ProbeIntervalSec > 300) ProbeIntervalSec = 20;
            if (ProbeTimeoutMs < 1000 || ProbeTimeoutMs > 15000) ProbeTimeoutMs = 5000;
            if (CustomProxies == null) CustomProxies = new List<ProxyProfile>();
            // Chrome/extension protection is a hard lock, not a user-switchable
            // bypass. Only the independent TestModeOn switch can simulate an
            // upstream outage while keeping Chrome fail-closed.
            ChromeProxyOn = true;
            ExtensionArmed = true;
            if (String.IsNullOrEmpty(ActiveProfileId)) ActiveProfileId = "default";
            bool activeExists = ActiveProfileId == "default";
            for (int i = 0; i < CustomProxies.Count; i++)
            {
                if (CustomProxies[i] != null && CustomProxies[i].Id == ActiveProfileId) activeExists = true;
            }
            if (!activeExists) ActiveProfileId = "default";
        }
    }

    public class LogEntry
    {
        public DateTime Time { get; set; }
        public string Message { get; set; }
    }

    public class GuardSnapshot
    {
        public AppSettings Settings { get; set; }
        public bool XrayReady { get; set; }
        public bool TunProcessAlive { get; set; }
        public bool TunAdapterUp { get; set; }
        public bool TunReady { get; set; }
        public bool SystemEffective { get; set; }
        public bool ChromeEffective { get; set; }
        public bool ExtensionConnected { get; set; }
        public bool ExtensionEnabled { get; set; }
        public bool ExtensionStatusKnown { get; set; }
        public bool ExtensionHealthy { get; set; }
        public string ExtensionVersion { get; set; }
        public string ExtensionPhase { get; set; }
        public string AppliedVariant { get; set; }
        public string Phase { get; set; }
        public string PhaseTitle { get; set; }
        public string PhaseDetail { get; set; }
        public string ExitIp { get; set; }
        public string Country { get; set; }
        public string City { get; set; }
        public string Org { get; set; }
        public int LatencyMs { get; set; }
        public bool ProbeOk { get; set; }
        public string ProbeError { get; set; }
        public DateTime LastProbeAt { get; set; }
        public string ProbeSource { get; set; }
        public string LastError { get; set; }
        public bool Starting { get; set; }
        public bool PendingExtCommand { get; set; }
        public int RttMs { get; set; }
        public string RttError { get; set; }
        public List<LogEntry> Logs { get; set; }
    }
}
