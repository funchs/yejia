using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;

namespace ExplorerTabs
{
    public delegate void PathHandler(string path, string title);

    internal static class Log
    {
        private static readonly string PathName = Path.Combine(Path.GetTempPath(), "ExplorerTabs.log");

        public static void Write(string message)
        {
            try
            {
                File.AppendAllText(PathName, DateTime.Now.ToString("HH:mm:ss.fff") + " " + message + Environment.NewLine);
            }
            catch
            {
            }
        }
    }

    public sealed class ExplorerHost : Panel
    {
        private readonly WebBrowser _wb;
        private string _pendingPath;
        private string _currentPath;
        private string _currentTitle;
        private bool _navigated;
        private bool _showFrames;

        public event PathHandler NavigationComplete;
        public event PathHandler NewTabRequested;

        public ExplorerHost()
        {
            _showFrames = true;
            _wb = new WebBrowser();
            _wb.Dock = DockStyle.Fill;
            _wb.ScriptErrorsSuppressed = true;
            _wb.WebBrowserShortcutsEnabled = true;
            _wb.AllowWebBrowserDrop = true;
            _wb.IsWebBrowserContextMenuEnabled = true;
            _wb.Navigating += WbNavigating;
            _wb.Navigated += WbNavigated;
            _wb.DocumentCompleted += WbDocumentCompleted;
            Controls.Add(_wb);
        }

        public bool ShowFrames
        {
            get { return _showFrames; }
            set { _showFrames = value; }
        }

        public string CurrentPath
        {
            get { return _currentPath; }
        }

        public string CurrentTitle
        {
            get { return _currentTitle; }
        }

        public bool HasNavigated
        {
            get { return _navigated; }
        }

        public void Navigate(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                path = Native.ThisPc;
            }
            if (!IsHandleCreated)
            {
                _pendingPath = path;
                return;
            }
            if (IsThisPc(path))
            {
                ShowThisPc();
                return;
            }
            string target = ToNavigateTarget(path);
            Log.Write("Navigate " + target);
            try
            {
                _wb.Navigate(target);
            }
            catch (Exception ex)
            {
                Log.Write("Navigate failed " + ex.Message);
            }
        }

        private static bool IsThisPc(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return true;
            }
            if (string.Equals(path, Native.ThisPc, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            if (path.StartsWith("shell:MyComputerFolder", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            return false;
        }

        private void ShowThisPc()
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.Append("<html><head><meta http-equiv='Content-Type' content='text/html; charset=utf-8'>");
            sb.Append("<style>body{font-family:'Segoe UI',sans-serif;padding:20px;color:#222}");
            sb.Append("a{display:block;padding:10px 12px;margin:6px 0;background:#f3f3f3;color:#0067c0;text-decoration:none;border-radius:4px}");
            sb.Append("a:hover{background:#e5f1fb}</style></head><body>");
            sb.Append("<h2>此电脑</h2>");
            try
            {
                DriveInfo[] drives = DriveInfo.GetDrives();
                for (int i = 0; i < drives.Length; i++)
                {
                    DriveInfo d = drives[i];
                    if (!d.IsReady)
                    {
                        continue;
                    }
                    string href = new Uri(d.RootDirectory.FullName).AbsoluteUri;
                    string label = d.Name;
                    try
                    {
                        if (!string.IsNullOrEmpty(d.VolumeLabel))
                        {
                            label = d.VolumeLabel + " (" + d.Name.TrimEnd('\\') + ")";
                        }
                    }
                    catch
                    {
                    }
                    sb.Append("<a href='").Append(href).Append("'>").Append(System.Net.WebUtility.HtmlEncode(label)).Append("</a>");
                }
            }
            catch (Exception ex)
            {
                Log.Write("ShowThisPc " + ex.Message);
            }
            sb.Append("</body></html>");
            _wb.DocumentText = sb.ToString();
            _navigated = true;
            _currentPath = Native.ThisPc;
            _currentTitle = "此电脑";
            Log.Write("ShowThisPc");
            if (NavigationComplete != null)
            {
                NavigationComplete(_currentPath, _currentTitle);
            }
        }

        public void GoBack()
        {
            try
            {
                if (_wb.CanGoBack)
                {
                    _wb.GoBack();
                }
            }
            catch
            {
            }
        }

        public void GoForward()
        {
            try
            {
                if (_wb.CanGoForward)
                {
                    _wb.GoForward();
                }
            }
            catch
            {
            }
        }

        public void GoUp()
        {
            string path = _currentPath;
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path))
            {
                Navigate(Native.ThisPc);
                return;
            }
            DirectoryInfo parent = Directory.GetParent(path);
            if (parent == null)
            {
                Navigate(Native.ThisPc);
                return;
            }
            Navigate(parent.FullName);
        }

        public void RefreshView()
        {
            try
            {
                _wb.Refresh(WebBrowserRefreshOption.Completely);
            }
            catch
            {
                if (!string.IsNullOrEmpty(_currentPath))
                {
                    Navigate(_currentPath);
                }
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (!string.IsNullOrEmpty(_pendingPath))
            {
                string p = _pendingPath;
                _pendingPath = null;
                Navigate(p);
            }
        }

        private void WbNavigating(object sender, WebBrowserNavigatingEventArgs e)
        {
            if (e.Url == null)
            {
                return;
            }
            string path = FromUrl(e.Url);
            bool isFile = !string.IsNullOrEmpty(path) && File.Exists(path);
            bool isDir = !string.IsNullOrEmpty(path) && Directory.Exists(path);

            if (isFile)
            {
                e.Cancel = true;
                try
                {
                    Process.Start(path);
                }
                catch (Exception ex)
                {
                    Log.Write("open file " + ex.Message);
                }
                return;
            }

            if (isDir && (ModifierKeys & Keys.Control) == Keys.Control)
            {
                e.Cancel = true;
                if (NewTabRequested != null)
                {
                    NewTabRequested(path, TitleFromPath(path));
                }
            }
        }

        private void WbNavigated(object sender, WebBrowserNavigatedEventArgs e)
        {
            ApplyLocation(e.Url);
        }

        private void WbDocumentCompleted(object sender, WebBrowserDocumentCompletedEventArgs e)
        {
            ApplyLocation(e.Url);
        }

        private void ApplyLocation(Uri uri)
        {
            if (uri != null)
            {
                string abs = uri.ToString();
                if (abs.StartsWith("about:", StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
            }
            string path = FromUrl(uri);
            if (string.IsNullOrEmpty(path))
            {
                return;
            }
            _navigated = true;
            _currentPath = path;
            _currentTitle = TitleFromPath(path);
            Log.Write("Navigated " + path + " title=" + _currentTitle);
            if (NavigationComplete != null)
            {
                NavigationComplete(_currentPath, _currentTitle);
            }
        }

        private static string ToNavigateTarget(string path)
        {
            if (path.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
            {
                return path;
            }
            try
            {
                if (Directory.Exists(path) || File.Exists(path))
                {
                    return new Uri(path).AbsoluteUri;
                }
            }
            catch
            {
            }
            return path;
        }

        private static string FromUrl(Uri uri)
        {
            if (uri == null)
            {
                return null;
            }
            try
            {
                if (uri.IsFile)
                {
                    string local = uri.LocalPath;
                    if (!string.IsNullOrEmpty(uri.Fragment))
                    {
                        local = local + uri.Fragment;
                    }
                    if (local.Length >= 3 && local[0] == '/' && local[2] == ':')
                    {
                        local = local.Substring(1);
                    }
                    return local.Replace('/', '\\');
                }
            }
            catch
            {
            }
            string s = uri.ToString();
            if (s.StartsWith("file:///", StringComparison.OrdinalIgnoreCase))
            {
                string rest = Uri.UnescapeDataString(s.Substring(8)).Replace('/', '\\');
                return rest;
            }
            return s;
        }

        private static string TitleFromPath(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return "文件夹";
            }
            if (path.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
            {
                return "此电脑";
            }
            try
            {
                string name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                if (string.IsNullOrEmpty(name))
                {
                    return path;
                }
                return name;
            }
            catch
            {
                return path;
            }
        }
    }
}
