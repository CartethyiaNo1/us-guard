using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace USGuard
{
    public class GuardService : IDisposable
    {
        private const string TunAdapterName = "USG-TUN";
        private const string Prefix = "http://127.0.0.1:7898";

        private readonly AppPaths _paths;
        private readonly SettingsStore _store;
        private readonly BridgeServer _bridge;
        private readonly object _gate = new object();
        private readonly AutoResetEvent _wake = new AutoResetEvent(false);
        private readonly AutoResetEvent _probeWake = new AutoResetEvent(false);
        private readonly List<LogEntry> _logs = new List<LogEntry>();

        private AppSettings _settings;
        private Thread _worker;
        private Thread _probeThread;
        private volatile bool _running;

        private Process _xray;
        private Process _tun;
        private bool _xrayReady;
        private bool _tunReady;
        private DateTime _xrayStarted = DateTime.MinValue;
        private DateTime _tunStarted = DateTime.MinValue;
        private DateTime _nextXrayTry = DateTime.MinValue;
        private DateTime _nextTunTry = DateTime.MinValue;
        private string _appliedVariant;
        private string _appliedProfileId;
        private string _lastError;
        private bool _wasMaster;
        private bool _inTestMode;
        private bool _forceExtSync;
        private volatile bool _exiting;
        private int _xrayRestarts;
        private int _tunRestarts;

        private bool _probeOk;
        private string _exitIp;
        private string _country;
        private string _city;
        private string _org;
        private int _latencyMs;
        private string _probeError;
        private string _probeSource;
        private DateTime _lastProbeAt = DateTime.MinValue;
        private DateTime _nextProbeAt = DateTime.MinValue;
        private bool _probeRequested;
        private int _rttMs;
        private string _rttError;
        private string _defaultServer = "";
        private int _defaultPort = 443;

        private bool _extConnected;
        private bool _extStatusKnown;
        private bool _extEnabled;
        private bool _extHealthy;
        private string _extVersion = "";
        private string _extPhase = "";
        private string _extPendingId;
        private bool _extPendingEnabled;
        private DateTime _extPendingAt = DateTime.MinValue;
        private DateTime _lastExtSendAt = DateTime.MinValue;
        private DateTime _extLastSeen = DateTime.MinValue;
        private BridgeClient _extClient;

        private long _xrayLogCount;
        private long _tunLogCount;

        public GuardService(AppPaths paths)
        {
            _paths = paths;
            // .NET Framework can default to an old TLS stack under some machine
            // policies; the probe endpoint requires TLS 1.2+.
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            ServicePointManager.Expect100Continue = false;
            _store = new SettingsStore(paths);
            _bridge = new BridgeServer();
            _bridge.ClientConnected += OnBridgeClientConnected;
            _bridge.ClientDisconnected += OnBridgeClientDisconnected;
            _bridge.MessageReceived += OnBridgeMessage;
        }

        public void Start()
        {
            _paths.EnsureDirectories();
            TunConfigBuilder.Initialize(_paths.TunBaseConfig);
            string warning;
            _settings = _store.Load(out warning);
            LoadDefaultUpstream();
            try { _store.Save(_settings); } catch { }
            AddLog("US Guard 桌面端启动 v1.1.0");
            if (!String.IsNullOrEmpty(warning)) AddLog(warning);
            _bridge.Start();
            _running = true;
            _worker = new Thread(WorkerLoop);
            _worker.IsBackground = true;
            _worker.Name = "USGuard Supervisor";
            _worker.Start();
            _probeThread = new Thread(ProbeLoop);
            _probeThread.IsBackground = true;
            _probeThread.Name = "USGuard Probe";
            _probeThread.Start();
            AddLog("后台守护线程已启动");
        }

        public void SetMaster(bool on)
        {
            lock (_gate)
            {
                if (_settings.MasterOn == on) return;
                _settings.MasterOn = on;
                SaveSettingsLocked();
            }
            AddLog(on ? "操作：开启 TUN 总闸" : "操作：关闭 TUN 总闸");
            _wake.Set();
        }

        public void SetSystemProxy(bool on)
        {
            lock (_gate)
            {
                if (!_settings.MasterOn || _settings.SystemProxyOn == on) return;
                _settings.SystemProxyOn = on;
                SaveSettingsLocked();
            }
            AddLog(on ? "操作：开启系统代理（其它软件经 TUN）" : "操作：关闭系统代理（其它软件直连）");
            _wake.Set();
        }

        public void SetChromeProxy(bool on)
        {
            if (!on) AddLog("Chrome 仅美国已强制锁定，忽略关闭请求");
            _wake.Set();
        }

        public void SetExtensionArmed(bool on)
        {
            if (!on) AddLog("扩展保护已强制启用，忽略关闭请求");
            _wake.Set();
        }

        public void SetTestMode(bool on)
        {
            lock (_gate)
            {
                if (_settings.TestModeOn == on) return;
                _settings.TestModeOn = on;
                SaveSettingsLocked();
            }
            AddLog(on ? "操作：开启测试模式（代理全部停摆，Chrome 扩展锁定断网）" : "操作：关闭测试模式，恢复原保护状态");
            _wake.Set();
        }

        public void RequestExit()
        {
            if (_exiting) return;
            _exiting = true;
            try
            {
                Directory.CreateDirectory(_paths.DataDir);
                File.WriteAllText(Path.Combine(_paths.DataDir, "autostart.disabled"),
                    "User exited at " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\r\n", new UTF8Encoding(false));
            }
            catch { }
            AddLog("用户退出：停止代理并暂停开机自启/看门狗，直到下次手动启动");
            _wake.Set();
        }

        public void SetShowOnStartup(bool on)
        {
            lock (_gate)
            {
                if (_settings.ShowOnStartup == on) return;
                _settings.ShowOnStartup = on;
                SaveSettingsLocked();
            }
            AddLog(on ? "设置：开机时显示主窗口" : "设置：开机仅驻留托盘并提醒");
        }

        public ProxyProfile GetActiveProfile()
        {
            lock (_gate) return GetActiveProfileLocked();
        }

        public string GetActiveProfileId()
        {
            lock (_gate) return _settings.ActiveProfileId;
        }

        public bool SaveCustomProfile(ProxyProfile profile)
        {
            if (profile == null) return false;
            ProxyProfile copy = profile.Clone();
            XrayConfigBuilder.BuildOutbound(copy);
            copy.Id = String.IsNullOrEmpty(copy.Id) ? "custom-" + Guid.NewGuid().ToString("N").Substring(0, 12) : copy.Id;
            if (String.IsNullOrWhiteSpace(copy.Name)) copy.Name = copy.Kind.ToUpperInvariant() + " " + copy.Address + ":" + copy.Port;
            if (copy.Name.Length > 70) copy.Name = copy.Name.Substring(0, 70);
            string id;
            lock (_gate)
            {
                if (_settings.CustomProxies == null) _settings.CustomProxies = new List<ProxyProfile>();
                bool replaced = false;
                for (int i = 0; i < _settings.CustomProxies.Count; i++)
                {
                    if (_settings.CustomProxies[i] != null && _settings.CustomProxies[i].Id == copy.Id)
                    {
                        _settings.CustomProxies[i] = copy;
                        replaced = true;
                        break;
                    }
                }
                if (!replaced) _settings.CustomProxies.Add(copy);
                _settings.ActiveProfileId = copy.Id;
                SaveSettingsLocked();
                id = copy.Id;
            }
            AddLog("已保存并切换到自定义代理：" + copy.Name + "（" + copy.Kind.ToUpperInvariant() + " " + copy.Address + ":" + copy.Port + "）");
            _wake.Set();
            return true;
        }

        public bool SelectProfile(string id)
        {
            string name;
            lock (_gate)
            {
                string target = id ?? "default";
                if (target != "default" && FindProfileLocked(target) == null) target = "default";
                if (_settings.ActiveProfileId == target) return false;
                _settings.ActiveProfileId = target;
                SaveSettingsLocked();
                name = target == "default" ? _settings.NodeName : FindProfileLocked(target).Name;
            }
            AddLog("切换代理：" + name);
            _wake.Set();
            return true;
        }

        public bool RemoveProfile(string id)
        {
            if (String.IsNullOrEmpty(id) || id == "default") return false;
            string removedName = null;
            lock (_gate)
            {
                if (_settings.CustomProxies != null)
                {
                    for (int i = 0; i < _settings.CustomProxies.Count; i++)
                    {
                        ProxyProfile p = _settings.CustomProxies[i];
                        if (p != null && p.Id == id)
                        {
                            removedName = p.Name;
                            _settings.CustomProxies.RemoveAt(i);
                            break;
                        }
                    }
                }
                if (removedName == null) return false;
                if (_settings.ActiveProfileId == id) _settings.ActiveProfileId = "default";
                SaveSettingsLocked();
            }
            AddLog("已删除自定义代理：" + removedName);
            _wake.Set();
            return true;
        }

        public void RequestProbe()
        {
            bool can;
            lock (_gate) can = _settings.MasterOn && _xrayReady && _tunReady;
            if (!can)
            {
                AddLog("立即检测已排队：等待 Xray 与 USG-TUN 就绪");
            }
            _probeRequested = true;
            _nextProbeAt = DateTime.MinValue;
            _probeWake.Set();
        }

        private void SaveSettingsLocked()
        {
            try { _store.Save(_settings); }
            catch (Exception ex) { AddLog("保存设置失败：" + ex.Message); }
        }

        private void AddLog(string message)
        {
            DateTime now = DateTime.Now;
            lock (_gate)
            {
                _logs.Insert(0, new LogEntry { Time = now, Message = message });
                if (_logs.Count > 80) _logs.RemoveAt(_logs.Count - 1);
            }
            try
            {
                File.AppendAllText(_paths.AppLog, now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + message + "\r\n", new UTF8Encoding(false));
            }
            catch { }
        }

        private void AddLogLocked(string message)
        {
            DateTime now = DateTime.Now;
            _logs.Insert(0, new LogEntry { Time = now, Message = message });
            if (_logs.Count > 80) _logs.RemoveAt(_logs.Count - 1);
            try { File.AppendAllText(_paths.AppLog, now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + message + "\r\n", new UTF8Encoding(false)); } catch { }
        }

        private void SetError(string message)
        {
            lock (_gate) _lastError = message;
            AddLog(message);
        }

        private static bool IsAlive(Process p)
        {
            if (p == null) return false;
            try { return !p.HasExited; }
            catch { return false; }
        }

        private static void KillProcess(Process p)
        {
            if (p == null) return;
            try
            {
                if (!p.HasExited)
                {
                    p.Kill();
                    p.WaitForExit(3000);
                }
            }
            catch { }
            try { p.Dispose(); } catch { }
        }

        private void CleanupStaleProcesses()
        {
            string[] names = { "xray", "sing-box" };
            for (int n = 0; n < names.Length; n++)
            {
                string expected = names[n] == "xray" ? _paths.XrayExe : _paths.SingBoxExe;
                Process[] all;
                try { all = Process.GetProcessesByName(names[n]); } catch { continue; }
                for (int i = 0; i < all.Length; i++)
                {
                    Process p = all[i];
                    bool ours = false;
                    try
                    {
                        string path = p.MainModule.FileName;
                        ours = String.Equals(path, expected, StringComparison.OrdinalIgnoreCase);
                    }
                    catch { }
                    if (ours)
                    {
                        AddLog("清理上次残留的 " + names[n] + "（PID " + p.Id + "）");
                        KillProcess(p);
                    }
                    else
                    {
                        try { p.Dispose(); } catch { }
                    }
                }
            }
            Thread.Sleep(500);
        }

        private void WorkerLoop()
        {
            try { CleanupStaleProcesses(); }
            catch (Exception ex) { AddLog("启动清理异常：" + ex.Message); }

            while (_running)
            {
                try { Tick(); }
                catch (Exception ex)
                {
                    SetError("守护循环异常：" + ex.Message);
                }
                _wake.WaitOne(250);
            }
        }

        private void LoadDefaultUpstream()
        {
            try
            {
                JObject root = JObject.Parse(File.ReadAllText(_paths.XrayConfig, Encoding.UTF8));
                JArray outbounds = root["outbounds"] as JArray;
                if (outbounds == null) return;
                for (int i = 0; i < outbounds.Count; i++)
                {
                    JObject ob = outbounds[i] as JObject;
                    if (ob == null || (string)ob["tag"] != "us-vless") continue;
                    JArray vnext = ob["settings"]["vnext"] as JArray;
                    if (vnext != null && vnext.Count > 0)
                    {
                        string addr = (string)vnext[0]["address"];
                        int port = (int)vnext[0]["port"];
                        if (!String.IsNullOrEmpty(addr) && port > 0) { _defaultServer = addr; _defaultPort = port; }
                    }
                    break;
                }
            }
            catch { }
        }

        private ProxyProfile FindProfileLocked(string id)
        {
            if (String.IsNullOrEmpty(id) || _settings.CustomProxies == null) return null;
            for (int i = 0; i < _settings.CustomProxies.Count; i++)
            {
                ProxyProfile p = _settings.CustomProxies[i];
                if (p != null && p.Id == id) return p;
            }
            return null;
        }

        private ProxyProfile GetActiveProfileLocked()
        {
            if (_settings.ActiveProfileId == "default" || String.IsNullOrEmpty(_settings.ActiveProfileId)) return null;
            ProxyProfile p = FindProfileLocked(_settings.ActiveProfileId);
            return p == null ? null : p.Clone();
        }

        private List<string> ResolveExcludeIps(ProxyProfile profile)
        {
            List<string> list = new List<string>();
            string address = profile != null ? profile.Address : null;
            if (profile == null)
            {
                lock (_gate) address = _defaultServer;
            }
            if (String.IsNullOrWhiteSpace(address)) return list;
            IPAddress addr;
            if (IPAddress.TryParse(address, out addr))
            {
                if (addr.AddressFamily == AddressFamily.InterNetwork) list.Add(addr.ToString());
                return list;
            }
            try
            {
                IPAddress[] all = Dns.GetHostAddresses(address);
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i].AddressFamily == AddressFamily.InterNetwork) list.Add(all[i].ToString());
                }
            }
            catch { }
            return list;
        }

        private void MeasureRtt(ProxyProfile profile)
        {
            string host;
            int port;
            lock (_gate)
            {
                if (profile != null) { host = profile.Address; port = profile.Port; }
                else { host = _defaultServer; port = _defaultPort; }
                if (String.IsNullOrWhiteSpace(host)) { _rttMs = 0; _rttError = null; return; }
            }
            int rtt = 0;
            string error = null;
            Stopwatch sw = Stopwatch.StartNew();
            try
            {
                using (TcpClient tcp = new TcpClient())
                {
                    IAsyncResult ar = tcp.BeginConnect(host, port, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(2500))
                    {
                        sw.Stop();
                        error = "线路 RTT 探测超时";
                    }
                    else
                    {
                        tcp.EndConnect(ar);
                        sw.Stop();
                        rtt = (int)Math.Max(0, sw.ElapsedMilliseconds);
                    }
                }
            }
            catch (Exception ex)
            {
                sw.Stop();
                error = ex.Message;
            }
            lock (_gate)
            {
                _rttMs = rtt;
                _rttError = error;
            }
        }

        private void Tick()
        {
            DateTime now = DateTime.UtcNow;
            AppSettings s;
            lock (_gate) s = _settings.Clone();

            if (_exiting)
            {
                StopTunInternal(false);
                StopXrayInternal(false);
                lock (_gate)
                {
                    _xrayReady = false;
                    _tunReady = false;
                    _appliedVariant = null;
                }
                ReconcileExtension(false);
                return;
            }

            if (s.TestModeOn)
            {
                bool entered;
                lock (_gate)
                {
                    entered = !_inTestMode;
                    _inTestMode = true;
                    _wasMaster = false;
                }
                if (entered) AddLog("测试模式开启：停止 Xray 与 USG-TUN；扩展保持启用并锁定 Chrome 断网");
                StopTunInternal(false);
                StopXrayInternal(false);
                lock (_gate)
                {
                    _xrayReady = false;
                    _tunReady = false;
                    _appliedVariant = null;
                    _appliedProfileId = null;
                    _lastError = null;
                    ResetProbeLocked();
                }
                ReconcileExtension(true);
                return;
            }
            bool exitedTest;
            lock (_gate)
            {
                exitedTest = _inTestMode;
                _inTestMode = false;
                if (exitedTest) _forceExtSync = true;
            }
            if (exitedTest) AddLog("测试模式关闭：恢复原有保护状态");

            if (!s.MasterOn)
            {
                bool transition;
                lock (_gate)
                {
                    transition = _wasMaster;
                    _wasMaster = false;
                }
                if (transition) AddLog("TUN 总闸已关闭：停止 USG-TUN 与 Xray，子开关全部失效");
                StopTunInternal(false);
                StopXrayInternal(false);
                lock (_gate)
                {
                    _xrayReady = false;
                    _tunReady = false;
                    _appliedVariant = null;
                    _appliedProfileId = null;
                    _lastError = null;
                    _rttMs = 0;
                    _rttError = null;
                    if (transition) ResetProbeLocked();
                }
                ReconcileExtension(false);
                return;
            }

            bool first;
            lock (_gate)
            {
                first = !_wasMaster;
                if (first)
                {
                    _wasMaster = true;
                    _nextXrayTry = DateTime.MinValue;
                    _nextTunTry = DateTime.MinValue;
                    _appliedVariant = null;
                    _appliedProfileId = null;
                    _lastError = null;
                    _probeRequested = true;
                }
            }
            if (first) AddLog("TUN 总闸开启：正在拉起 Xray 与 USG-TUN");

            string activeId;
            ProxyProfile activeProfile;
            lock (_gate)
            {
                activeId = _settings.ActiveProfileId ?? "default";
                activeProfile = GetActiveProfileLocked();
            }
            if (_appliedProfileId != activeId)
            {
                if (!first)
                {
                    StopTunInternal(true);
                    StopXrayInternal(false);
                    lock (_gate)
                    {
                        _xrayReady = false;
                        _tunReady = false;
                        _appliedVariant = null;
                        _nextXrayTry = DateTime.MinValue;
                        _nextTunTry = DateTime.MinValue;
                        ResetProbeLocked();
                        _rttMs = 0;
                        _rttError = null;
                        _probeRequested = true;
                    }
                    AddLog("切换上游节点，重启 Xray 与 TUN");
                }
                try
                {
                    XrayConfigBuilder.WriteActiveConfig(_paths, activeProfile);
                }
                catch (Exception ex)
                {
                    SetError("生成 Xray 配置失败：" + ex.Message);
                    return;
                }
                lock (_gate)
                {
                    _appliedProfileId = activeId;
                    _rttMs = 0;
                    _rttError = null;
                }
                AddLog("当前代理：" + (activeProfile == null ? _settings.NodeName : activeProfile.Name));
            }

            EnsureXray(now);

            bool xrayNow;
            lock (_gate) xrayNow = _xrayReady;
            if (xrayNow)
            {
                bool chromeOn = true; // Chrome is hard-locked to the US-only exit
                string desired = TunConfigBuilder.VariantKey(s.SystemProxyOn, chromeOn);
                string applied;
                lock (_gate) applied = _appliedVariant;
                if (applied != desired)
                {
                    StopTunInternal(true);
                    try
                    {
                        ProxyProfile excludeProfile;
                        lock (_gate) excludeProfile = GetActiveProfileLocked();
                        List<string> excludes = ResolveExcludeIps(excludeProfile);
                        TunConfigBuilder.WriteActiveConfig(_paths, s.SystemProxyOn, chromeOn, excludes);
                        lock (_gate)
                        {
                            _appliedVariant = desired;
                            _tunStarted = DateTime.MinValue;
                            _nextTunTry = DateTime.UtcNow.AddMilliseconds(350);
                        }
                        AddLog("TUN 路由组合：" + DescribeVariant(s.SystemProxyOn, chromeOn));
                    }
                    catch (Exception ex)
                    {
                        SetError("生成 TUN 配置失败：" + ex.Message);
                        return;
                    }
                }
                EnsureTun(DateTime.UtcNow, s);
            }

            ReconcileExtension(true);
        }

        private static string DescribeVariant(bool systemOn, bool chromeOn)
        {
            return (systemOn ? "系统代理开（其它软件国外美国/国内直连）" : "系统代理关（其它软件直连）")
                + " + " + (chromeOn ? "Chrome 仅美国" : "Chrome 不接管");
        }

        private void EnsureXray(DateTime now)
        {
            bool alive = IsAlive(_xray);
            bool ready;
            lock (_gate) ready = _xrayReady;

            if (!alive)
            {
                if (ready)
                {
                    lock (_gate) _xrayReady = false;
                    AddLog("Xray 已退出，守护将自动重启");
                }
                if (_xray != null)
                {
                    try { _xray.Dispose(); } catch { }
                    _xray = null;
                }
                if (now >= _nextXrayTry) StartXray(now);
                return;
            }

            if (!ready)
            {
                if (PortsReady())
                {
                    lock (_gate)
                    {
                        _xrayReady = true;
                        _lastError = null;
                    }
                    AddLog("Xray 就绪：7890 / 7891 / 7892 / 7898");
                    _probeWake.Set();
                }
                else if (now - _xrayStarted > TimeSpan.FromSeconds(12))
                {
                    SetError("Xray 启动超时（等待 7890/7891/7892/7898 端口）");
                    StopXrayInternal(false);
                    _nextXrayTry = DateTime.UtcNow.AddSeconds(1.5);
                }
            }
        }

        private bool PortsReady()
        {
            int[] ports = { 7890, 7891, 7892, 7898 };
            for (int i = 0; i < ports.Length; i++)
            {
                if (!IsPortOpen(ports[i])) return false;
            }
            return true;
        }

        private static bool IsPortOpen(int port)
        {
            try
            {
                using (System.Net.Sockets.TcpClient client = new System.Net.Sockets.TcpClient())
                {
                    IAsyncResult ar = client.BeginConnect("127.0.0.1", port, null, null);
                    bool ok = ar.AsyncWaitHandle.WaitOne(300);
                    if (!ok) return false;
                    client.EndConnect(ar);
                    return true;
                }
            }
            catch { return false; }
        }

        private static bool IsUsefulCoreLog(string line)
        {
            if (String.IsNullOrEmpty(line)) return false;
            string l = line.ToLowerInvariant();
            return l.Contains("error") || l.Contains("warn") || l.Contains("fail") || l.Contains("fatal") || l.Contains("panic");
        }

        private void StartXray(DateTime now)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(_paths.XrayExe, "run -c xray\\config.active.json");
                psi.WorkingDirectory = _paths.Root;
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                Process p = new Process();
                p.StartInfo = psi;
                p.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
                {
                    if (IsUsefulCoreLog(e.Data) && Interlocked.Increment(ref _xrayLogCount) <= 30) AddLog("xray: " + e.Data);
                };
                p.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
                {
                    if (IsUsefulCoreLog(e.Data) && Interlocked.Increment(ref _xrayLogCount) <= 30) AddLog("xray: " + e.Data);
                };
                p.Start();
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                _xray = p;
                _xrayStarted = now;
                _xrayRestarts++;
                AddLog("启动 Xray（第 " + _xrayRestarts + " 次）");
            }
            catch (Exception ex)
            {
                _xray = null;
                _nextXrayTry = DateTime.UtcNow.AddSeconds(2);
                SetError("Xray 启动失败：" + ex.Message);
            }
        }

        private void StopXrayInternal(bool log)
        {
            bool wasAlive = IsAlive(_xray);
            Process p = _xray;
            _xray = null;
            bool ready;
            lock (_gate)
            {
                ready = _xrayReady;
                _xrayReady = false;
            }
            if (p != null) KillProcess(p);
            if (log && (wasAlive || ready)) AddLog("Xray 已停止");
        }

        private void EnsureTun(DateTime now, AppSettings s)
        {
            bool alive = IsAlive(_tun);
            bool ready;
            lock (_gate) ready = _tunReady;

            if (!alive)
            {
                if (_tun != null || ready)
                {
                    if (_tun != null) AddLog("USG-TUN 已退出，守护将自动重启");
                    try { if (_tun != null) _tun.Dispose(); } catch { }
                    _tun = null;
                    lock (_gate) _tunReady = false;
                    _nextTunTry = DateTime.UtcNow.AddSeconds(1.2);
                }
                if (now >= _nextTunTry) StartTun(DateTime.UtcNow, s);
                return;
            }

            if (!ready)
            {
                if (AdapterUp())
                {
                    lock (_gate)
                    {
                        _tunReady = true;
                        _lastError = null;
                        _nextProbeAt = DateTime.MinValue;
                    }
                    AddLog("USG-TUN 适配器已就绪");
                    _probeRequested = true;
                    _probeWake.Set();
                }
                else if (now - _tunStarted > TimeSpan.FromSeconds(12))
                {
                    SetError("USG-TUN 启动超时（虚拟网卡未就绪）");
                    StopTunInternal(false);
                    _nextTunTry = DateTime.UtcNow.AddSeconds(1.5);
                }
            }
        }

        private bool AdapterUp()
        {
            try
            {
                NetworkInterface[] all = NetworkInterface.GetAllNetworkInterfaces();
                for (int i = 0; i < all.Length; i++)
                {
                    if (String.Equals(all[i].Name, TunAdapterName, StringComparison.OrdinalIgnoreCase)
                        && all[i].OperationalStatus == OperationalStatus.Up)
                    {
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        private void StartTun(DateTime now, AppSettings s)
        {
            try
            {
                if (!File.Exists(_paths.TunActiveConfig))
                {
                    ProxyProfile excludeProfile;
                    lock (_gate) excludeProfile = GetActiveProfileLocked();
                    TunConfigBuilder.WriteActiveConfig(_paths, s.SystemProxyOn, s.ExtensionArmed && s.ChromeProxyOn, ResolveExcludeIps(excludeProfile));
                }
                // sing-box changes its working directory before opening the config, so
                // both paths must be absolute when -D points at the tun directory.
                ProcessStartInfo psi = new ProcessStartInfo(_paths.SingBoxExe,
                    "run -c \"" + _paths.TunActiveConfig + "\" -D \"" + _paths.TunDir + "\"");
                psi.WorkingDirectory = _paths.Root;
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                Process p = new Process();
                p.StartInfo = psi;
                p.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
                {
                    if (!String.IsNullOrEmpty(e.Data) && Interlocked.Increment(ref _tunLogCount) <= 30) AddLog("sing-box: " + e.Data);
                };
                p.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
                {
                    if (!String.IsNullOrEmpty(e.Data) && Interlocked.Increment(ref _tunLogCount) <= 30) AddLog("sing-box: " + e.Data);
                };
                p.Start();
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                _tun = p;
                _tunStarted = now;
                _tunRestarts++;
                lock (_gate) _tunReady = false;
                AddLog("启动 sing-box TUN（第 " + _tunRestarts + " 次）");
            }
            catch (Exception ex)
            {
                _tun = null;
                _nextTunTry = DateTime.UtcNow.AddSeconds(2);
                SetError("USG-TUN 启动失败：" + ex.Message);
            }
        }

        private void StopTunInternal(bool log)
        {
            bool wasAlive = IsAlive(_tun);
            Process p = _tun;
            _tun = null;
            bool ready;
            lock (_gate)
            {
                ready = _tunReady;
                _tunReady = false;
            }
            if (p != null) KillProcess(p);
            if (log && wasAlive) AddLog("USG-TUN 已停止");
            if (ready && !wasAlive) { }
        }

        private void ResetProbeLocked()
        {
            _probeOk = false;
            _exitIp = null;
            _country = null;
            _city = null;
            _org = null;
            _latencyMs = 0;
            _probeError = null;
            _probeSource = null;
            _lastProbeAt = DateTime.MinValue;
            _nextProbeAt = DateTime.MinValue;
            _rttMs = 0;
            _rttError = null;
        }

        private void ProbeLoop()
        {
            while (_running)
            {
                bool due = false;
                bool ready = false;
                AppSettings s = null;
                ProxyProfile profile = null;
                lock (_gate)
                {
                    if (_probeRequested)
                    {
                        _probeRequested = false;
                        _nextProbeAt = DateTime.MinValue;
                    }
                    s = _settings.Clone();
                    profile = GetActiveProfileLocked();
                    ready = _xrayReady && _tunReady;
                    if (s.MasterOn && ready && DateTime.UtcNow >= _nextProbeAt) due = true;
                }

                if (due)
                {
                    ProbeResult r = RunProbe(s, profile);
                    MeasureRtt(profile);
                    bool shouldLog;
                    lock (_gate)
                    {
                        shouldLog = _probeOk != r.Ok || _lastProbeAt == DateTime.MinValue || (_probeError ?? "") != (r.Error ?? "");
                        _lastProbeAt = DateTime.Now;
                        _nextProbeAt = DateTime.UtcNow.AddSeconds(s.ProbeIntervalSec);
                        _probeOk = r.Ok;
                        _probeError = r.Error;
                        _probeSource = r.Source;
                        if (!String.IsNullOrEmpty(r.Ip)) _exitIp = r.Ip;
                        if (!String.IsNullOrEmpty(r.Country)) _country = r.Country;
                        if (!String.IsNullOrEmpty(r.City)) _city = r.City;
                        if (!String.IsNullOrEmpty(r.Org)) _org = r.Org;
                        if (r.LatencyMs > 0) _latencyMs = r.LatencyMs;
                    }
                    if (shouldLog)
                    {
                        int rttNow;
                        lock (_gate) rttNow = _rttMs;
                        if (r.Ok) AddLog("出口检测通过：" + r.Ip + " · " + r.City + " · 首连 " + r.LatencyMs + " ms · 线路 RTT " + (rttNow > 0 ? rttNow + " ms" : "—"));
                        else AddLog("出口检测失败：" + (String.IsNullOrEmpty(r.Error) ? "未知错误" : r.Error));
                    }
                    continue;
                }
                _probeWake.WaitOne(1000);
            }
        }

        private class ProbeResult
        {
            public bool Ok;
            public string Ip = "";
            public string Country = "";
            public string City = "";
            public string Org = "";
            public int LatencyMs;
            public string Source = "";
            public string Error;
        }

        private ProbeResult RunProbe(AppSettings s, ProxyProfile profile)
        {
            string[] urls = { "https://api.ip.sb/geoip", "https://api.ipify.org/?format=json", "https://ipinfo.io/json" };
            string lastError = "探测失败";
            bool isDefault = profile == null;
            bool requireExpectedIp = isDefault && !String.IsNullOrEmpty(s.ExpectedIp);
            for (int i = 0; i < urls.Length; i++)
            {
                ProbeResult r = FetchProbe(urls[i], s);
                if (!String.IsNullOrEmpty(r.Error))
                {
                    lastError = r.Error;
                    continue;
                }
                if (requireExpectedIp)
                {
                    if (!String.Equals(r.Ip, s.ExpectedIp, StringComparison.Ordinal))
                    {
                        r.Ok = false;
                        r.Error = "出口 IP " + r.Ip + " ≠ 期望 " + s.ExpectedIp;
                        return r;
                    }
                    if (!String.IsNullOrEmpty(r.Country) && !String.Equals(r.Country, s.CountryCode, StringComparison.OrdinalIgnoreCase))
                    {
                        r.Ok = false;
                        r.Error = "出口国家 " + r.Country + " ≠ 期望 " + s.CountryCode;
                        return r;
                    }
                }
                else
                {
                    if (String.IsNullOrEmpty(r.Country))
                    {
                        lastError = "自定义代理出口国家未确认（" + r.Source + "）";
                        continue;
                    }
                    if (!String.Equals(r.Country, s.CountryCode, StringComparison.OrdinalIgnoreCase))
                    {
                        r.Ok = false;
                        r.Error = "出口国家 " + r.Country + "，不是美国（" + r.Ip + "）";
                        return r;
                    }
                }
                r.Ok = true;
                return r;
            }
            return new ProbeResult { Ok = false, Error = lastError };
        }

        private ProbeResult FetchProbe(string url, AppSettings s)
        {
            Stopwatch sw = Stopwatch.StartNew();
            try
            {
                HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
                request.Method = "GET";
                request.Proxy = new WebProxy("http://127.0.0.1:7898", false);
                request.Timeout = s.ProbeTimeoutMs;
                request.ReadWriteTimeout = s.ProbeTimeoutMs;
                request.KeepAlive = false;
                request.UserAgent = "USGuard/1.0";
                request.Accept = "application/json";
                request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;

                string body;
                using (HttpWebResponse resp = (HttpWebResponse)request.GetResponse())
                using (StreamReader reader = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    body = reader.ReadToEnd();
                }
                sw.Stop();
                JObject o = JObject.Parse(body);
                ProbeResult r = new ProbeResult();
                r.Ip = ((string)o["ip"] ?? "").Trim();
                r.Country = ((string)o["country_code"] ?? (string)o["country"] ?? "").Trim();
                if (r.Country.Length == 2) r.Country = r.Country.ToUpperInvariant();
                r.City = ((string)o["city"] ?? "").Trim();
                r.Org = ((string)o["org"] ?? (string)o["isp"] ?? (string)o["asn_organization"] ?? "").Trim();
                r.LatencyMs = (int)Math.Max(0, sw.ElapsedMilliseconds);
                r.Source = new Uri(url).Host;
                if (String.IsNullOrEmpty(r.Ip)) r.Error = "响应缺少 IP";
                return r;
            }
            catch (WebException ex)
            {
                if (ex.Status == WebExceptionStatus.Timeout) return new ProbeResult { Error = "检测超时（" + s.ProbeTimeoutMs + "ms）" };
                return new ProbeResult { Error = ex.Message };
            }
            catch (Exception ex)
            {
                return new ProbeResult { Error = ex.Message };
            }
        }

        // ------------------------------------------------------------------
        // Native Messaging bridge
        // ------------------------------------------------------------------
        private void OnBridgeClientConnected(BridgeClient client)
        {
            lock (_gate)
            {
                _extLastSeen = DateTime.UtcNow;
            }
        }

        private void OnBridgeClientDisconnected(BridgeClient client)
        {
            bool wasCurrent;
            lock (_gate) wasCurrent = ReferenceEquals(_extClient, client);
            if (!wasCurrent) return;
            lock (_gate)
            {
                _extClient = null;
                bool was = _extConnected;
                _extConnected = false;
                _extStatusKnown = false;
                _extEnabled = false;
                _extHealthy = false;
                _extPhase = "disconnected";
                _extPendingId = null;
                if (was) AddLogLocked("扩展桥接已断开");
            }
        }

        private bool IsCurrentClient(BridgeClient c)
        {
            lock (_gate) return _extClient == null || ReferenceEquals(_extClient, c);
        }

        private void OnBridgeMessage(BridgeClient client, string json)
        {
            JObject root;
            string type;
            try
            {
                root = JObject.Parse(json);
                type = (string)root["type"] ?? "";
            }
            catch { return; }

            bool accepted = false;
            lock (_gate)
            {
                if (type == "hello")
                {
                    _extClient = client;
                    _extConnected = true;
                    _extLastSeen = DateTime.UtcNow;
                    _extVersion = (string)root["extVersion"] ?? "";
                    accepted = true;
                    AddLogLocked("扩展已连接" + (_extVersion.Length > 0 ? " v" + _extVersion : ""));
                    if (root["status"] != null) ApplyExtStatusLocked(root["status"]);
                }
                else if (ReferenceEquals(_extClient, client) || (type == "status" && _extClient == null))
                {
                    accepted = true;
                    _extClient = client;
                    _extConnected = true;
                    _extLastSeen = DateTime.UtcNow;
                    if (type == "status")
                    {
                        if (root["extVersion"] != null) _extVersion = (string)root["extVersion"];
                        if (root["status"] != null) ApplyExtStatusLocked(root["status"]);
                    }
                    else if (type == "reply")
                    {
                        string id = (string)root["id"] ?? "";
                        bool ok = root["ok"] != null && (bool)root["ok"];
                        if (!String.IsNullOrEmpty(id) && id == _extPendingId) _extPendingId = null;
                        if (ok && root["data"] != null)
                        {
                            ApplyExtStatusLocked(root["data"]);
                        }
                        else if (!ok)
                        {
                            string err = (string)root["error"] ?? "未知错误";
                            _extPendingId = null;
                            AddLogLocked("扩展命令失败：" + err);
                        }
                    }
                    else if (type == "error")
                    {
                        AddLogLocked("扩展桥接错误：" + ((string)root["message"] ?? "未知错误"));
                    }
                }
            }
            if (!accepted && type == "hello")
            {
                // A newer native port always wins over a stale one.
                lock (_gate)
                {
                    _extClient = client;
                    _extConnected = true;
                    _extLastSeen = DateTime.UtcNow;
                    _extVersion = (string)root["extVersion"] ?? "";
                    if (root["status"] != null) ApplyExtStatusLocked(root["status"]);
                }
                AddLog("扩展已连接" + (!String.IsNullOrEmpty(_extVersion) ? " v" + _extVersion : ""));
            }
        }

        private void ApplyExtStatusLocked(JToken statusToken)
        {
            JObject status = statusToken as JObject;
            if (status == null) return;
            JObject settings = status["settings"] as JObject;
            JObject state = status["state"] as JObject;
            if (settings != null)
            {
                JToken enabled = settings["enabled"];
                if (enabled != null && enabled.Type == JTokenType.Boolean)
                {
                    _extEnabled = (bool)enabled;
                    _extStatusKnown = true;
                }
            }
            if (state != null)
            {
                _extPhase = (string)state["phase"] ?? "";
                _extHealthy = _extEnabled && _extPhase != "blocked" && _extPhase != "disabled";
            }
        }

        private void ReconcileExtension(bool desiredEnabled)
        {
            BridgeClient client;
            bool connected, known, enabled;
            bool force;
            string pendingId;
            DateTime pendingAt, lastSend;
            DateTime now = DateTime.UtcNow;
            lock (_gate)
            {
                force = _forceExtSync;
                connected = _extConnected;
                known = _extStatusKnown;
                enabled = _extEnabled;
                pendingId = _extPendingId;
                pendingAt = _extPendingAt;
                lastSend = _lastExtSendAt;
                client = _extClient;
                if (connected && _extLastSeen != DateTime.MinValue && now - _extLastSeen > TimeSpan.FromSeconds(200))
                {
                    connected = false;
                    _extConnected = false;
                    _extHealthy = false;
                    _extPhase = "timeout";
                    AddLogLocked("扩展状态心跳超时，等待自动重连");
                }
            }
            if (!connected || !known) return;
            if (!String.IsNullOrEmpty(pendingId))
            {
                if (now - pendingAt < TimeSpan.FromSeconds(4)) return;
                lock (_gate)
                {
                    if (_extPendingId == pendingId) _extPendingId = null;
                }
                AddLog("扩展命令超时，重试");
            }
            if (enabled == desiredEnabled && !force) return;
            if (now - lastSend < TimeSpan.FromMilliseconds(900)) return;

            string id = Guid.NewGuid().ToString("N").Substring(0, 10);
            JObject cmd = new JObject();
            cmd["type"] = "command";
            cmd["id"] = id;
            cmd["action"] = "setEnabled";
            cmd["enabled"] = desiredEnabled;
            lock (_gate)
            {
                _extPendingId = id;
                _extPendingEnabled = desiredEnabled;
                _extPendingAt = now;
                _lastExtSendAt = now;
                _forceExtSync = false;
            }
            _bridge.Broadcast(cmd.ToString(Formatting.None));
            AddLog(desiredEnabled ? "通知扩展：启用 Chrome 美国保护" : "通知扩展：暂停 Chrome 代理（保持桥接待命）");
        }

        // ------------------------------------------------------------------
        // Snapshot for UI
        // ------------------------------------------------------------------
        public GuardSnapshot GetSnapshot()
        {
            lock (_gate)
            {
                AppSettings s = _settings.Clone();
                bool xrayAlive = _xrayReady && IsAlive(_xray);
                bool tunAlive = IsAlive(_tun);
                bool adapter = tunAlive && AdapterUp();
                bool tunnelReady = xrayAlive && tunAlive && adapter;
                bool testMode = s.TestModeOn;
                bool sysEff = s.MasterOn && !testMode && s.SystemProxyOn;
                bool chromeEff = s.MasterOn && !testMode;
                bool anySub = sysEff || chromeEff;

                string phase, title, detail;
                if (testMode)
                {
                    phase = "test";
                    title = "测试模式 · 代理已停摆";
                    detail = "Xray 与 USG-TUN 已停止；扩展保持启用，Chrome 锁定断网（无中国直连）";
                }
                else if (!s.MasterOn)
                {
                    phase = "off";
                    title = "保护已关闭";
                    detail = "TUN 总闸关闭 · Chrome 与其它软件均不接管";
                }
                else if (!tunnelReady)
                {
                    if (!String.IsNullOrEmpty(_lastError))
                    {
                        phase = "error";
                        title = "保护异常";
                        detail = _lastError;
                    }
                    else
                    {
                        phase = "starting";
                        title = "正在启动…";
                        detail = "正在建立 Xray 与 USG-TUN 通道";
                    }
                }
                else if (!anySub)
                {
                    phase = "idle";
                    title = "TUN 已就绪";
                    detail = "子代理全部关闭 · 没有流量被接管";
                }
                else if (_probeOk)
                {
                    phase = "protected";
                    title = "美国出口保护中";
                    string chromeText = "Chrome 强制仅美国出口（无直连）";
                    string sysText = sysEff ? "其它软件经 TUN（国外美国 / 国内直连）" : "其它软件直连";
                    detail = chromeText + " · " + sysText;
                }
                else if (!String.IsNullOrEmpty(_probeError) && _lastProbeAt != DateTime.MinValue)
                {
                    phase = "degraded";
                    title = "已连接 · 出口待验证";
                    detail = _probeError;
                }
                else
                {
                    phase = "starting";
                    title = "通道已建立 · 正在验证出口";
                    detail = "正在通过 127.0.0.1:7898 验证美国 IP";
                }

                GuardSnapshot snap = new GuardSnapshot();
                snap.Settings = s;
                snap.XrayReady = xrayAlive;
                snap.TunProcessAlive = tunAlive;
                snap.TunAdapterUp = adapter;
                snap.TunReady = tunnelReady;
                snap.SystemEffective = sysEff;
                snap.ChromeEffective = chromeEff;
                snap.ExtensionConnected = _extConnected;
                snap.ExtensionEnabled = _extEnabled;
                snap.ExtensionStatusKnown = _extStatusKnown;
                snap.ExtensionHealthy = _extEnabled && _extHealthy;
                snap.ExtensionVersion = _extVersion;
                snap.ExtensionPhase = _extPhase;
                snap.AppliedVariant = _appliedVariant;
                snap.Phase = phase;
                snap.PhaseTitle = title;
                snap.PhaseDetail = detail;
                snap.ExitIp = _exitIp;
                snap.Country = _country;
                snap.City = _city;
                snap.Org = _org;
                snap.LatencyMs = _latencyMs;
                snap.ProbeOk = _probeOk;
                snap.ProbeError = _probeError;
                snap.LastProbeAt = _lastProbeAt;
                snap.ProbeSource = _probeSource;
                snap.LastError = _lastError;
                snap.Starting = s.MasterOn && !testMode && !tunnelReady && String.IsNullOrEmpty(_lastError);
                snap.PendingExtCommand = !String.IsNullOrEmpty(_extPendingId);
                snap.RttMs = _rttMs;
                snap.RttError = _rttError;
                snap.Logs = new List<LogEntry>(_logs);
                return snap;
            }
        }

        public void Dispose()
        {
            _running = false;
            try { _bridge.Dispose(); } catch { }
            _wake.Set();
            _probeWake.Set();
            try { if (_worker != null) _worker.Join(4000); } catch { }
            try { if (_probeThread != null) _probeThread.Join(1500); } catch { }
            StopTunInternal(false);
            StopXrayInternal(false);
            AddLog("US Guard 已退出，Xray 与 USG-TUN 已停止");
        }
    }
}
