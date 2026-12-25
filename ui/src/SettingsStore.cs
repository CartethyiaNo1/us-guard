using System;
using System.IO;
using System.Text;
using Newtonsoft.Json;

namespace USGuard
{
    public class SettingsStore
    {
        private readonly AppPaths _paths;
        private readonly object _gate = new object();

        public SettingsStore(AppPaths paths)
        {
            _paths = paths;
        }

        public AppSettings Load(out string warning)
        {
            warning = null;
            lock (_gate)
            {
                try
                {
                    if (!File.Exists(_paths.SettingsFile)) return new AppSettings();
                    string json = File.ReadAllText(_paths.SettingsFile, Encoding.UTF8);
                    AppSettings s = JsonConvert.DeserializeObject<AppSettings>(json);
                    if (s == null) return new AppSettings();
                    s.Normalize();
                    return s;
                }
                catch (Exception ex)
                {
                    warning = "设置文件损坏，已回退默认值：" + ex.Message;
                    try
                    {
                        if (File.Exists(_paths.SettingsFile))
                        {
                            File.Copy(_paths.SettingsFile, _paths.SettingsFile + ".bad-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"), true);
                        }
                    }
                    catch { }
                    return new AppSettings();
                }
            }
        }

        public void Save(AppSettings settings)
        {
            lock (_gate)
            {
                settings.Normalize();
                string json = JsonConvert.SerializeObject(settings, Formatting.Indented);
                string tmp = _paths.SettingsFile + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                if (File.Exists(_paths.SettingsFile))
                {
                    try
                    {
                        File.Replace(tmp, _paths.SettingsFile, null);
                    }
                    catch
                    {
                        File.Copy(tmp, _paths.SettingsFile, true);
                        File.Delete(tmp);
                    }
                }
                else
                {
                    File.Move(tmp, _paths.SettingsFile);
                }
            }
        }
    }
}
