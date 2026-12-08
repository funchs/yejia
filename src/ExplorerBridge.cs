using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace ExplorerTabs
{
    internal sealed class ExplorerWindow
    {
        public IntPtr Hwnd;
        public object Browser;
        public string LocationUrl;
        public string LocationName;

        public bool Navigate(string path)
        {
            if (Browser == null || string.IsNullOrEmpty(path))
            {
                return false;
            }
            string target = path.Trim();
            // Keep shell: / ::{ namespace paths; only normalize file paths.
            if (!target.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)
                && !target.StartsWith("::{", StringComparison.Ordinal))
            {
                target = ExplorerBridge.UrlToPath(target);
            }
            if (string.IsNullOrEmpty(target))
            {
                return false;
            }
            RefreshLocation();
            string current = ExplorerBridge.UrlToPath(LocationUrl);
            if (!IsShellNamespace(target) && ExplorerBridge.SameFolder(current, target))
            {
                return true;
            }
            // Never use file:// URLs — Explorer mis-decodes Unicode in them.
            object[] args2 = new object[] { target, Type.Missing, Type.Missing, Type.Missing, Type.Missing };
            try
            {
                Browser.GetType().InvokeMember("Navigate2", BindingFlags.InvokeMethod, null, Browser, args2);
                return true;
            }
            catch
            {
                try
                {
                    Browser.GetType().InvokeMember("Navigate2", BindingFlags.InvokeMethod, null, Browser, new object[] { target });
                    return true;
                }
                catch
                {
                    try
                    {
                        Browser.GetType().InvokeMember("Navigate", BindingFlags.InvokeMethod, null, Browser, new object[] { target });
                        return true;
                    }
                    catch
                    {
                        return false;
                    }
                }
            }
        }

        private static bool IsShellNamespace(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }
            return path.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith("::{", StringComparison.Ordinal);
        }

        public void GoBack()
        {
            TryCall("GoBack");
        }

        public void GoForward()
        {
            TryCall("GoForward");
        }

        public void Refresh()
        {
            TryCall("Refresh");
        }

        public void Quit()
        {
            TryCall("Quit");
        }

        private void TryCall(string name)
        {
            if (Browser == null)
            {
                return;
            }
            try
            {
                Browser.GetType().InvokeMember(name, BindingFlags.InvokeMethod, null, Browser, null);
            }
            catch
            {
            }
        }

        public void RefreshLocation()
        {
            if (Browser == null)
            {
                return;
            }
            try
            {
                object url = Browser.GetType().InvokeMember("LocationURL", BindingFlags.GetProperty, null, Browser, null);
                LocationUrl = url == null ? "" : url.ToString();
            }
            catch
            {
            }
            try
            {
                object name = Browser.GetType().InvokeMember("LocationName", BindingFlags.GetProperty, null, Browser, null);
                LocationName = name == null ? "" : name.ToString();
            }
            catch
            {
            }
        }
    }

    internal static class ExplorerBridge
    {
        public static List<ExplorerWindow> GetWindows()
        {
            List<ExplorerWindow> list = new List<ExplorerWindow>();
            object shell = null;
            try
            {
                Type t = Type.GetTypeFromProgID("Shell.Application");
                if (t == null)
                {
                    return list;
                }
                shell = Activator.CreateInstance(t);
                object windows = t.InvokeMember("Windows", BindingFlags.InvokeMethod, null, shell, null);
                if (windows == null)
                {
                    return list;
                }
                int count = Convert.ToInt32(windows.GetType().InvokeMember("Count", BindingFlags.GetProperty, null, windows, null));
                for (int i = 0; i < count; i++)
                {
                    object win = null;
                    try
                    {
                        win = windows.GetType().InvokeMember("Item", BindingFlags.InvokeMethod, null, windows, new object[] { i });
                        if (win == null)
                        {
                            continue;
                        }
                        object hwndObj = win.GetType().InvokeMember("HWND", BindingFlags.GetProperty, null, win, null);
                        IntPtr hwnd = new IntPtr(Convert.ToInt64(hwndObj));
                        if (!Win32.IsExplorerWindow(hwnd))
                        {
                            continue;
                        }
                        ExplorerWindow ew = new ExplorerWindow();
                        ew.Hwnd = hwnd;
                        ew.Browser = win;
                        ew.RefreshLocation();
                        list.Add(ew);
                    }
                    catch
                    {
                    }
                }
            }
            catch
            {
            }
            return list;
        }

        public static ExplorerWindow FromHwnd(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero)
            {
                return null;
            }
            IntPtr root = Win32.GetAncestor(hwnd, Win32.GA_ROOT);
            if (root == IntPtr.Zero)
            {
                root = hwnd;
            }
            List<ExplorerWindow> all = GetWindows();
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].Hwnd == hwnd || all[i].Hwnd == root)
                {
                    return all[i];
                }
            }
            return null;
        }

        public static string UrlToPath(string url)
        {
            if (string.IsNullOrEmpty(url))
            {
                return url;
            }
            try
            {
                if (url.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
                {
                    Uri uri = new Uri(url);
                    string local = uri.LocalPath;
                    if (!string.IsNullOrEmpty(local))
                    {
                        return local;
                    }
                }
            }
            catch
            {
            }
            if (url.StartsWith("file:///", StringComparison.OrdinalIgnoreCase) && url.Length > 8)
            {
                string rest = url.Substring(8).Replace('/', '\\');
                try
                {
                    rest = Uri.UnescapeDataString(rest);
                }
                catch
                {
                }
                return rest;
            }
            return url;
        }

        public static bool SameFolder(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b))
            {
                return false;
            }
            if (a.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) || b.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)
                || a.StartsWith("::{", StringComparison.Ordinal) || b.StartsWith("::{", StringComparison.Ordinal))
            {
                return string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
            }
            try
            {
                string na = Path.GetFullPath(a).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string nb = Path.GetFullPath(b).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                return string.Equals(na, nb, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
            }
        }

        public static string TitleFromPath(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return "此电脑";
            }
            if (path.StartsWith("shell:MyComputerFolder", StringComparison.OrdinalIgnoreCase)
                || path.IndexOf("20D04FE0-3AEA-1069-A2D8-08002B30309D", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "此电脑";
            }
            string filePath = UrlToPath(path);
            try
            {
                if (Directory.Exists(filePath) || File.Exists(filePath))
                {
                    string name = Path.GetFileName(filePath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                    if (!string.IsNullOrEmpty(name))
                    {
                        return name;
                    }
                    return filePath;
                }
            }
            catch
            {
            }
            return filePath;
        }
    }

    [ComVisible(true)]
    [ClassInterface(ClassInterfaceType.AutoDispatch)]
    public sealed class BrowserSink
    {
        public event Action<string> Navigated;
        public event Action<string> NewWindowUrl;

        [DispId(252)]
        public void NavigateComplete2(object pDisp, ref object url)
        {
            if (Navigated != null)
            {
                Navigated(url == null ? "" : url.ToString());
            }
        }

        [DispId(273)]
        public void NewWindow3(ref object ppDisp, ref bool cancel, uint dwFlags, string bstrUrlContext, string bstrUrl)
        {
            if (!string.IsNullOrEmpty(bstrUrl) && NewWindowUrl != null)
            {
                cancel = true;
                NewWindowUrl(bstrUrl);
            }
        }
    }
}
