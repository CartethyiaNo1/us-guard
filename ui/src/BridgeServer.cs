using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Newtonsoft.Json.Linq;

namespace USGuard
{
    public class BridgeClient : IDisposable
    {
        private readonly TcpClient _tcp;
        private readonly NetworkStream _stream;
        private readonly object _writeLock = new object();
        private int _closed;

        public BridgeClient(TcpClient tcp, NetworkStream stream)
        {
            _tcp = tcp;
            _stream = stream;
        }

        public bool IsAlive
        {
            get { return Thread.VolatileRead(ref _closed) == 0; }
        }

        public byte[] ReadFrame()
        {
            return NativeHost.NativeFraming.ReadFrame(_stream);
        }

        public bool Send(string json)
        {
            if (String.IsNullOrEmpty(json) || !IsAlive) return false;
            try
            {
                lock (_writeLock)
                {
                    if (!IsAlive) return false;
                    NativeHost.NativeFraming.WriteText(_stream, json);
                }
                return true;
            }
            catch
            {
                Close();
                return false;
            }
        }

        public void Close()
        {
            if (Interlocked.Exchange(ref _closed, 1) != 0) return;
            try { _stream.Dispose(); } catch { }
            try { _tcp.Close(); } catch { }
        }

        public void Dispose()
        {
            Close();
        }
    }

    /// <summary>
    /// Loopback bridge between USGuard.exe (elevated) and the Chrome native
    /// messaging host (medium integrity). TCP on 127.0.0.1 is used instead of a
    /// named pipe because Windows integrity levels block a medium-integrity
    /// Chrome child from opening an elevated process's pipe. The endpoint file
    /// contains a random per-run token and an ephemeral loopback port; every
    /// connection must authenticate with that token before any frame is routed.
    /// </summary>
    public class BridgeServer : IDisposable
    {
        private readonly object _clientsLock = new object();
        private readonly List<BridgeClient> _clients = new List<BridgeClient>();
        private readonly string _token;
        private readonly string _endpointFile;
        private TcpListener _listener;
        private Thread _acceptThread;
        private volatile bool _running;

        public event Action<BridgeClient> ClientConnected;
        public event Action<BridgeClient> ClientDisconnected;
        public event Action<BridgeClient, string> MessageReceived;

        public BridgeServer()
        {
            byte[] random = new byte[24];
            using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider())
            {
                rng.GetBytes(random);
            }
            StringBuilder sb = new StringBuilder(random.Length * 2);
            for (int i = 0; i < random.Length; i++) sb.Append(random[i].ToString("x2"));
            _token = sb.ToString();
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "USGuard");
            Directory.CreateDirectory(dir);
            _endpointFile = Path.Combine(dir, "bridge.endpoint");
        }

        public void Start()
        {
            if (_running) return;
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            int port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            string tmp = _endpointFile + ".tmp";
            File.WriteAllText(tmp, _token + "\n" + port + "\n", new UTF8Encoding(false));
            if (File.Exists(_endpointFile)) File.Delete(_endpointFile);
            File.Move(tmp, _endpointFile);
            _running = true;
            _acceptThread = new Thread(AcceptLoop);
            _acceptThread.IsBackground = true;
            _acceptThread.Name = "USGuard Bridge Accept";
            _acceptThread.Start();
        }

        private void AcceptLoop()
        {
            while (_running)
            {
                TcpClient tcp = null;
                try
                {
                    tcp = _listener.AcceptTcpClient();
                    if (!_running) { tcp.Close(); break; }
                    tcp.NoDelay = true;
                    NetworkStream stream = tcp.GetStream();
                    stream.ReadTimeout = 3000;
                    byte[] first = NativeHost.NativeFraming.ReadFrame(stream);
                    if (first == null) { tcp.Close(); continue; }
                    bool authenticated = false;
                    try
                    {
                        JObject auth = JObject.Parse(Encoding.UTF8.GetString(first));
                        string type = (string)auth["type"] ?? "";
                        string token = (string)auth["token"] ?? "";
                        authenticated = type == "auth" && String.Equals(token, _token, StringComparison.Ordinal);
                    }
                    catch { }
                    if (!authenticated)
                    {
                        try { NativeHost.NativeFraming.WriteText(stream, "{\"type\":\"error\",\"message\":\"bridge auth failed\"}"); } catch { }
                        tcp.Close();
                        continue;
                    }
                    stream.ReadTimeout = Timeout.Infinite;
                    BridgeClient client = new BridgeClient(tcp, stream);
                    lock (_clientsLock) _clients.Add(client);
                    try { if (ClientConnected != null) ClientConnected(client); } catch { }
                    Thread reader = new Thread(delegate() { ReadLoop(client); });
                    reader.IsBackground = true;
                    reader.Name = "USGuard Bridge Reader";
                    reader.Start();
                }
                catch
                {
                    if (tcp != null) { try { tcp.Close(); } catch { } }
                    if (!_running) break;
                    Thread.Sleep(100);
                }
            }
        }

        private void ReadLoop(BridgeClient client)
        {
            try
            {
                while (_running && client.IsAlive)
                {
                    byte[] frame = client.ReadFrame();
                    if (frame == null) break;
                    string json = Encoding.UTF8.GetString(frame);
                    try { if (MessageReceived != null) MessageReceived(client, json); } catch { }
                }
            }
            catch { }
            finally
            {
                client.Close();
                lock (_clientsLock) _clients.Remove(client);
                try { if (ClientDisconnected != null) ClientDisconnected(client); } catch { }
            }
        }

        public void Broadcast(string json)
        {
            BridgeClient[] copy;
            lock (_clientsLock) copy = _clients.ToArray();
            for (int i = 0; i < copy.Length; i++) copy[i].Send(json);
        }

        public int ClientCount
        {
            get { lock (_clientsLock) return _clients.Count; }
        }

        public void Dispose()
        {
            _running = false;
            try { if (_listener != null) _listener.Stop(); } catch { }
            BridgeClient[] copy;
            lock (_clientsLock) copy = _clients.ToArray();
            for (int i = 0; i < copy.Length; i++) copy[i].Close();
            try { if (File.Exists(_endpointFile)) File.Delete(_endpointFile); } catch { }
        }
    }
}
