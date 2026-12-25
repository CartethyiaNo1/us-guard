using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace USGuard.NativeHost
{
    internal static class NativeHostProgram
    {
        // The desktop app writes "<token>\n<port>\n" while its loopback listener
        // is up. A stale file after a crash simply makes the next connect fail and
        // Chrome's service worker retries after the app has started again.
        private static string EndpointFile
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "USGuard", "bridge.endpoint");
            }
        }

        private static int Main(string[] args)
        {
            try
            {
                string[] lines = File.ReadAllLines(EndpointFile);
                if (lines.Length < 2) throw new IOException("bridge.endpoint is incomplete");
                string token = lines[0].Trim();
                int port;
                if (!Int32.TryParse(lines[1].Trim(), out port) || port <= 0 || port > 65535) throw new IOException("bridge.endpoint has an invalid port");

                using (TcpClient tcp = new TcpClient())
                {
                    tcp.NoDelay = true;
                    IAsyncResult ar = tcp.BeginConnect(IPAddress.Loopback, port, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(4000))
                    {
                        try { tcp.Close(); } catch { }
                        throw new IOException("bridge connect timed out");
                    }
                    tcp.EndConnect(ar);
                    NetworkStream stream = tcp.GetStream();
                    NativeFraming.WriteText(stream, "{\"type\":\"auth\",\"token\":\"" + token + "\"}");
                    Stream stdin = Console.OpenStandardInput();
                    Stream stdout = Console.OpenStandardOutput();
                    ManualResetEvent done = new ManualResetEvent(false);

                    Thread toHost = new Thread(delegate()
                    {
                        try { Pump(stdin, stream); } catch { }
                        finally { try { done.Set(); } catch { } }
                    });
                    toHost.IsBackground = true;
                    toHost.Start();

                    Thread toChrome = new Thread(delegate()
                    {
                        try { Pump(stream, stdout); } catch { }
                        finally { try { done.Set(); } catch { } }
                    });
                    toChrome.IsBackground = true;
                    toChrome.Start();

                    done.WaitOne();
                    try { stream.Dispose(); } catch { }
                }
            }
            catch
            {
                try
                {
                    NativeFraming.WriteText(Console.OpenStandardOutput(), "{\"type\":\"error\",\"message\":\"US Guard desktop app is not running\"}");
                }
                catch { }
            }
            return 0;
        }

        private static void Pump(Stream input, Stream output)
        {
            while (true)
            {
                byte[] frame = NativeFraming.ReadFrame(input);
                if (frame == null) return;
                NativeFraming.WriteFrame(output, frame);
            }
        }
    }
}
