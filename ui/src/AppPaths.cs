using System;
using System.IO;

namespace USGuard
{
    public class AppPaths
    {
        public string Root { get; private set; }
        public string UiDir { get; private set; }
        public string RuntimeDir { get; private set; }
        public string TunDir { get; private set; }
        public string XrayDir { get; private set; }
        public string XrayExe { get; private set; }
        public string SingBoxExe { get; private set; }
        public string XrayConfig { get; private set; }
        public string XrayActiveConfig { get; private set; }
        public string TunBaseConfig { get; private set; }
        public string TunActiveConfig { get; private set; }
        public string DataDir { get; private set; }
        public string SettingsFile { get; private set; }
        public string LogDir { get; private set; }
        public string AppLog { get; private set; }

        public AppPaths()
        {
            UiDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\', '/');
            Root = Path.GetFullPath(Path.Combine(UiDir, ".."));
            RuntimeDir = Path.Combine(Root, "runtime");
            TunDir = Path.Combine(Root, "tun");
            XrayDir = Path.Combine(Root, "xray");
            XrayExe = Path.Combine(RuntimeDir, "xray.exe");
            SingBoxExe = Path.Combine(RuntimeDir, "sing-box.exe");
            XrayConfig = Path.Combine(XrayDir, "config.json");
            XrayActiveConfig = Path.Combine(XrayDir, "config.active.json");
            TunBaseConfig = Path.Combine(TunDir, "config.json");
            TunActiveConfig = Path.Combine(TunDir, "config.active.json");
            DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "USGuard");
            SettingsFile = Path.Combine(DataDir, "settings.json");
            LogDir = Path.Combine(DataDir, "logs");
            AppLog = Path.Combine(LogDir, "usguard.log");
        }

        public void EnsureDirectories()
        {
            Directory.CreateDirectory(DataDir);
            Directory.CreateDirectory(LogDir);
        }
    }
}
