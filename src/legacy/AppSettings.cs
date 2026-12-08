using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace ExplorerTabs
{
    public sealed class AppSettings
    {
        public List<string> Tabs { get; set; }
        public List<bool> Pinned { get; set; }
        public int ActiveIndex { get; set; }
        public int WindowX { get; set; }
        public int WindowY { get; set; }
        public int WindowW { get; set; }
        public int WindowH { get; set; }
        public bool Maximized { get; set; }
        public bool ShowNavPane { get; set; }

        public AppSettings()
        {
            Tabs = new List<string>();
            Pinned = new List<bool>();
            ActiveIndex = 0;
            WindowW = 1120;
            WindowH = 720;
            ShowNavPane = true;
        }

        public static string FilePath()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ExplorerTabs");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "settings.json");
        }

        public static AppSettings Load()
        {
            try
            {
                string path = FilePath();
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path);
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    AppSettings s = ser.Deserialize<AppSettings>(json);
                    if (s != null)
                    {
                        if (s.Tabs == null)
                        {
                            s.Tabs = new List<string>();
                        }
                        if (s.Pinned == null)
                        {
                            s.Pinned = new List<bool>();
                        }
                        if (s.WindowW < 640)
                        {
                            s.WindowW = 1120;
                        }
                        if (s.WindowH < 400)
                        {
                            s.WindowH = 720;
                        }
                        return s;
                    }
                }
            }
            catch
            {
            }
            return new AppSettings();
        }

        public void Save()
        {
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                File.WriteAllText(FilePath(), ser.Serialize(this));
            }
            catch
            {
            }
        }
    }

    internal static class ShellRegistration
    {
        private const string KeyName = "ExplorerTabs";
        private const string MenuText = "在多标签文件管理器中打开";

        public static bool IsInstalled()
        {
            Microsoft.Win32.RegistryKey key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Classes\Directory\shell\" + KeyName);
            if (key != null)
            {
                key.Close();
                return true;
            }
            return false;
        }

        public static void Install()
        {
            Install(Application.ExecutablePath);
        }

        public static void Install(string exe)
        {
            if (string.IsNullOrEmpty(exe))
            {
                exe = Application.ExecutablePath;
            }
            WriteEntry(@"Software\Classes\Directory\shell\" + KeyName, exe, "\"" + exe + "\" \"%1\"");
            WriteEntry(@"Software\Classes\Directory\Background\shell\" + KeyName, exe, "\"" + exe + "\" \"%V\"");
            WriteEntry(@"Software\Classes\Drive\shell\" + KeyName, exe, "\"" + exe + "\" \"%1\"");
        }

        public static void Uninstall()
        {
            DeleteEntry(@"Software\Classes\Directory\shell\" + KeyName);
            DeleteEntry(@"Software\Classes\Directory\Background\shell\" + KeyName);
            DeleteEntry(@"Software\Classes\Drive\shell\" + KeyName);
        }

        private static void WriteEntry(string keyPath, string icon, string command)
        {
            Microsoft.Win32.Registry.SetValue("HKEY_CURRENT_USER\\" + keyPath, "", MenuText);
            Microsoft.Win32.Registry.SetValue("HKEY_CURRENT_USER\\" + keyPath, "Icon", icon);
            Microsoft.Win32.Registry.SetValue("HKEY_CURRENT_USER\\" + keyPath + "\\command", "", command);
        }

        private static void DeleteEntry(string keyPath)
        {
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(keyPath, false);
        }
    }
}
