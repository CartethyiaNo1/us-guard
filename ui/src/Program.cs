using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace USGuard
{
    internal static class Program
    {
        private const string ShowEventName = "USGuard.ShowWindow";

        [STAThread]
        private static int Main(string[] args)
        {
            bool autostart = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (String.Equals(args[i], "--autostart", StringComparison.OrdinalIgnoreCase)) autostart = true;
            }
            bool startHidden = false;

            // A deliberate tray exit writes this sentinel. Autostart/watchdog
            // launches then exit silently until the user starts the app manually.
            string autostartFlag = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "USGuard", "autostart.disabled");
            if (autostart)
            {
                if (File.Exists(autostartFlag)) return 0;
            }
            else
            {
                try { if (File.Exists(autostartFlag)) File.Delete(autostartFlag); } catch { }
            }

            if (!IsAdministrator())
            {
                Mutex existing = null;
                bool alreadyRunning = Mutex.TryOpenExisting("Local\\USGuard.Desktop.SingleInstance", out existing);
                if (existing != null) existing.Dispose();
                if (alreadyRunning)
                {
                    // A watchdog launch (--autostart) must stay in the tray. A
                    // manual launch must open the window, using the elevated
                    // instance if a lower-integrity process cannot signal it.
                    if (!autostart && !SignalShow())
                    {
                        RelaunchElevated(args);
                    }
                    return 0;
                }
                return RelaunchElevated(args) ? 0 : 1;
            }

            Mutex instance = null;
            bool createdNew = false;
            try
            {
                instance = new Mutex(true, "Local\\USGuard.Desktop.SingleInstance", out createdNew);
                if (!createdNew)
                {
                    SignalShow();
                    return 0;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                AppPaths paths = new AppPaths();
                GuardService service = new GuardService(paths);
                MainForm form = null;
                EventWaitHandle showSignal = null;
                try
                {
                    service.Start();
                    // Autostart shows the main window by default; the tray-only
                    // behavior is opt-in through ShowOnStartup=false.
                    startHidden = autostart && !service.GetSnapshot().Settings.ShowOnStartup;
                    form = new MainForm(service, startHidden);
                    showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
                    MainForm target = form;
                    Thread watcher = new Thread(delegate()
                    {
                        while (true)
                        {
                            try
                            {
                                if (!showSignal.WaitOne(1000)) continue;
                                if (target.IsDisposed) break;
                                target.BeginInvoke(new Action(delegate { target.ShowMain(); }));
                            }
                            catch { break; }
                        }
                    });
                    watcher.IsBackground = true;
                    watcher.Name = "USGuard Show Watcher";
                    watcher.Start();
                    Application.Run(form);
                }
                finally
                {
                    try { if (showSignal != null) showSignal.Dispose(); } catch { }
                    try { service.Dispose(); } catch { }
                }
                return 0;
            }
            catch (Exception ex)
            {
                SafeLog("FATAL: " + ex);
                if (!startHidden)
                {
                    try { MessageBox.Show("US Guard 启动失败：\r\n" + ex.Message, "US Guard", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                    catch { }
                }
                return 1;
            }
            finally
            {
                if (instance != null)
                {
                    try { if (createdNew) instance.ReleaseMutex(); } catch { }
                    try { instance.Close(); } catch { }
                }
            }
        }

        private static void SafeLog(string text)
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "USGuard", "logs");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "startup-error.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + text + "\r\n", new UTF8Encoding(false));
            }
            catch { }
        }

        private static bool IsAdministrator()
        {
            try
            {
                using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                {
                    WindowsPrincipal principal = new WindowsPrincipal(identity);
                    return principal.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch { return false; }
        }

        private static bool RelaunchElevated(string[] args)
        {
            try
            {
                string exe = Assembly.GetExecutingAssembly().Location;
                ProcessStartInfo relaunch = new ProcessStartInfo(exe, String.Join(" ", args));
                relaunch.UseShellExecute = true;
                relaunch.Verb = "runas";
                relaunch.WorkingDirectory = Path.GetDirectoryName(exe);
                Process.Start(relaunch);
                return true;
            }
            catch (Exception ex)
            {
                SafeLog("self-elevation failed: " + ex);
                try { MessageBox.Show("US Guard 需要管理员权限来创建 TUN 网卡。\r\n" + ex.Message, "US Guard", MessageBoxButtons.OK, MessageBoxIcon.Error); } catch { }
                return false;
            }
        }

        private static bool SignalShow()
        {
            try
            {
                using (EventWaitHandle show = EventWaitHandle.OpenExisting(ShowEventName))
                {
                    show.Set();
                }
                return true;
            }
            catch { return false; }
        }
    }
}
