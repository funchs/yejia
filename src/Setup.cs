using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ExplorerTabs
{
    internal static class Setup
    {
        public const string ProductName = "页夹";
        public const string ProductVersion = "2.1.0";
        public const string Publisher = "ExplorerTabs";
        public const string UninstallKeyName = "ExplorerTabsPlugin";
        public const string RunValueName = "ExplorerTabsPlugin";
        public const string VerbName = "ExplorerTabsTab";

        public static string InstallDir()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "ExplorerTabs");
        }

        public static string InstallExe()
        {
            return Path.Combine(InstallDir(), "ExplorerTabs.exe");
        }

        public static bool IsInstalled()
        {
            if (!File.Exists(InstallExe()))
            {
                return false;
            }
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + UninstallKeyName))
            {
                return key != null;
            }
        }

        public static bool IsRunningFromInstallDir()
        {
            return PathsEqual(Application.ExecutablePath, InstallExe());
        }

        public static void Install(bool silent)
        {
            string srcExe = Application.ExecutablePath;
            string destDir = InstallDir();
            string destExe = InstallExe();
            Directory.CreateDirectory(destDir);
            CloseOtherInstances();
            if (!PathsEqual(srcExe, destExe))
            {
                File.Copy(srcExe, destExe, true);
            }
            try
            {
                string srcDir = Path.GetDirectoryName(srcExe) ?? "";
                string traySrc = Path.Combine(srcDir, "tray.ico");
                if (!File.Exists(traySrc))
                {
                    traySrc = Path.Combine(srcDir, "pack", "tray.ico");
                }
                if (File.Exists(traySrc))
                {
                    File.Copy(traySrc, Path.Combine(destDir, "tray.ico"), true);
                }
            }
            catch
            {
            }

            ShellVerbs.Install(destExe);
            ShellExtensions.ApplyPreferredOnInstall();
            WriteRunKey(destExe);
            RemoveLegacyShortcuts();
            CreateShortcut(DesktopLnk(), destExe, "/launch", ProductName, destDir);
            string programsDir = StartMenuDir();
            Directory.CreateDirectory(programsDir);
            CreateShortcut(Path.Combine(programsDir, ProductName + ".lnk"), destExe, "/launch", ProductName, destDir);
            CreateShortcut(Path.Combine(programsDir, "卸载 " + ProductName + ".lnk"), destExe, "/uninst", "卸载 " + ProductName, destDir);
            WriteUninstallKey(destExe);

            if (!silent)
            {
                MessageBox.Show(
                    "页夹已安装。\n\n" +
                    "打开的仍是系统自带的文件资源管理器，窗口顶部会多一排标签。\n\n" +
                    "也可以对文件夹右键 →「在新标签页中打开」。\n" +
                    "可选扩展「复制为路径」已默认开启，可在托盘 → 扩展功能 中开关。\n\n" +
                    "安装位置：\n" + destDir,
                    ProductName,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            try
            {
                Process.Start(destExe, "/launch");
            }
            catch
            {
            }
        }

        public static void RepairRegistration()
        {
            string destDir = InstallDir();
            string destExe = InstallExe();
            if (!File.Exists(destExe))
            {
                destExe = Application.ExecutablePath;
                destDir = Path.GetDirectoryName(destExe);
            }
            WriteRunKey(destExe);
            ShellVerbs.Install(destExe);
            ShellExtensions.ApplyPreferredOnInstall();
            RemoveLegacyShortcuts();
            CreateShortcut(DesktopLnk(), destExe, "/launch", ProductName, destDir);
            string programsDir = StartMenuDir();
            Directory.CreateDirectory(programsDir);
            CreateShortcut(Path.Combine(programsDir, ProductName + ".lnk"), destExe, "/launch", ProductName, destDir);
        }

        private static void RemoveLegacyShortcuts()
        {
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string start = Environment.GetFolderPath(Environment.SpecialFolder.StartMenu);
            DeleteFileSilent(Path.Combine(desktop, "多标签文件管理器.lnk"));
            try
            {
                string oldDir = Path.Combine(start, "Programs", "多标签文件管理器");
                if (Directory.Exists(oldDir))
                {
                    Directory.Delete(oldDir, true);
                }
            }
            catch
            {
            }
        }

        public static void Uninstall(bool silent)
        {
            if (!silent)
            {
                DialogResult r = MessageBox.Show(
                    "确定卸载「页夹」吗？\n资源管理器会恢复为没有标签栏的原样。",
                    ProductName,
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (r != DialogResult.Yes)
                {
                    return;
                }
            }

            try { ShellVerbs.Uninstall(); }
            catch { }
            try { ShellExtensions.RemoveOnUninstall(); }
            catch { }
            try
            {
                RegistryKey run = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);
                if (run != null)
                {
                    run.DeleteValue(RunValueName, false);
                    run.Close();
                }
            }
            catch { }
            DeleteFileSilent(DesktopLnk());
            try
            {
                string programsDir = StartMenuDir();
                if (Directory.Exists(programsDir))
                {
                    Directory.Delete(programsDir, true);
                }
            }
            catch { }
            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + UninstallKeyName, false);
            }
            catch { }

            string destDir = InstallDir();
            string destExe = InstallExe();
            string running = Application.ExecutablePath;
            bool runningFromInstall = PathsEqual(running, destExe) || PathIsUnder(running, destDir);
            CloseOtherInstances();

            if (!runningFromInstall)
            {
                DeleteDirSilent(destDir);
                if (!silent)
                {
                    MessageBox.Show("已卸载。请重新打开文件夹窗口。", ProductName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                return;
            }

            Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = "/c ping 127.0.0.1 -n 2 >nul & taskkill /IM ExplorerTabs.exe /F >nul 2>&1 & rmdir /s /q \"" + destDir + "\"",
                WindowStyle = ProcessWindowStyle.Hidden,
                CreateNoWindow = true,
                UseShellExecute = false
            });
            if (!silent)
            {
                MessageBox.Show("已卸载。请重新打开文件夹窗口。", ProductName, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private static void WriteRunKey(string destExe)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
            {
                key.SetValue(RunValueName, "\"" + destExe + "\" /tray");
            }
        }

        private static string DesktopLnk()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), ProductName + ".lnk");
        }

        private static string StartMenuDir()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs", ProductName);
        }

        private static void WriteUninstallKey(string destExe)
        {
            string keyPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + UninstallKeyName;
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(keyPath))
            {
                key.SetValue("DisplayName", ProductName);
                key.SetValue("DisplayVersion", ProductVersion);
                key.SetValue("Publisher", Publisher);
                key.SetValue("InstallLocation", InstallDir());
                key.SetValue("DisplayIcon", destExe);
                key.SetValue("UninstallString", "\"" + destExe + "\" /uninst");
                key.SetValue("QuietUninstallString", "\"" + destExe + "\" /uninst /silent");
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
        }

        private static void CreateShortcut(string lnkPath, string target, string arguments, string description, string workDir)
        {
            Type wsh = Type.GetTypeFromProgID("WScript.Shell");
            if (wsh == null)
            {
                return;
            }
            object shell = Activator.CreateInstance(wsh);
            object sc = wsh.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
            Type st = sc.GetType();
            st.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { target });
            st.InvokeMember("Arguments", BindingFlags.SetProperty, null, sc, new object[] { arguments ?? "" });
            st.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { workDir });
            st.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { description });
            string iconPath = Path.Combine(workDir, "app.ico");
            if (!File.Exists(iconPath))
            {
                iconPath = target;
            }
            st.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { iconPath + ",0" });
            st.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
        }

        private static void CloseOtherInstances()
        {
            int mine = Process.GetCurrentProcess().Id;
            Process[] list = Process.GetProcessesByName("ExplorerTabs");
            for (int i = 0; i < list.Length; i++)
            {
                if (list[i].Id == mine)
                {
                    continue;
                }
                try
                {
                    list[i].Kill();
                    list[i].WaitForExit(3000);
                }
                catch
                {
                }
            }
        }

        private static void DeleteFileSilent(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
            }
        }

        private static void DeleteDirSilent(string path)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, true);
                }
            }
            catch
            {
            }
        }

        private static bool PathsEqual(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b))
            {
                return false;
            }
            return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
        }

        private static bool PathIsUnder(string file, string dir)
        {
            try
            {
                string f = Path.GetFullPath(file).TrimEnd(Path.DirectorySeparatorChar);
                string d = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                return f.StartsWith(d, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }
    }

    internal static class ShellVerbs
    {
        // Sorts immediately after the system verb "opennewwindow" (在新窗口中打开).
        private const string Verb = "opennewwindowtab";

        public static void Install(string exe)
        {
            string open = "\"" + exe + "\" /tab \"%1\"";
            string background = "\"" + exe + "\" /tab \"%V\"";
            Write(@"Software\Classes\Folder\shell\" + Verb, open);
            Write(@"Software\Classes\Directory\shell\" + Verb, open);
            Write(@"Software\Classes\Drive\shell\" + Verb, open);
            Write(@"Software\Classes\Directory\Background\shell\" + Verb, background);
            RemoveLegacy();
        }

        public static void Uninstall()
        {
            Delete(@"Software\Classes\Folder\shell\" + Verb);
            Delete(@"Software\Classes\Directory\shell\" + Verb);
            Delete(@"Software\Classes\Drive\shell\" + Verb);
            Delete(@"Software\Classes\Directory\Background\shell\" + Verb);
            RemoveLegacy();
        }

        private static void RemoveLegacy()
        {
            Delete(@"Software\Classes\Directory\shell\ExplorerTabsTab");
            Delete(@"Software\Classes\Directory\Background\shell\ExplorerTabsTab");
            Delete(@"Software\Classes\Drive\shell\ExplorerTabsTab");
            Delete(@"Software\Classes\Folder\shell\ExplorerTabsTab");
            Delete(@"Software\Classes\Directory\shell\ExplorerTabs");
            Delete(@"Software\Classes\Directory\Background\shell\ExplorerTabs");
            Delete(@"Software\Classes\Drive\shell\ExplorerTabs");
        }

        private static void Write(string keyPath, string command)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(keyPath))
            {
                if (key == null)
                {
                    return;
                }
                key.SetValue("MUIVerb", "@windows.storage.dll,-8519");
                key.SetValue("MultiSelectModel", "Document");
                try
                {
                    key.DeleteValue("Icon", false);
                    key.DeleteValue("OnlyInBrowserWindow", false);
                    key.DeleteValue("LaunchExplorerFlags", false);
                }
                catch
                {
                }
            }
            Registry.SetValue("HKEY_CURRENT_USER\\" + keyPath + "\\command", "", command);
        }

        private static void Delete(string keyPath)
        {
            Registry.CurrentUser.DeleteSubKeyTree(keyPath, false);
        }
    }
}
