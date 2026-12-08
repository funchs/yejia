using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace ExplorerTabs
{
    internal sealed class ExplorerSession : IDisposable
    {
        // Keep in sync with TabStrip default Height so the reserved strip matches painted tabs.
        public const int BarHeight = 34;

        /// <summary>Optional host hook (Attacher) for merging tabs across managed sessions.</summary>
        public static Action<ExplorerSession> MergeAllHandler;

        private readonly IntPtr _hwnd;
        private readonly TabStrip _tabs;
        private readonly TabBarForm _bar;
        private ExplorerWindow _browser;
        private IntPtr _shellTabHwnd;
        private bool _shifted;
        private bool _layouting;
        private bool _navigatingFromTab;
        private bool _suspendNav;
        private bool _barShown;
        private int _lastBarX = int.MinValue;
        private int _lastBarY = int.MinValue;
        private int _lastBarW = int.MinValue;
        private int _lastShellY = int.MinValue;
        private int _lastShellH = int.MinValue;
        private int _lastPlacement = -1; // -1 unknown, 0 normal, 1 minimized, 2 maximized
        private int _lastClientW = -1;
        private int _lastClientH = -1;
        private System.Windows.Forms.Timer _layoutRetry;
        private int _layoutRetryLeft;
        private bool _layoutInvokePending;
        private int _lastLayoutRequestTick;
        private int _adviseCookie;
        private IConnectionPoint _cp;
        private BrowserSink _sink;

        public IntPtr ExplorerHwnd
        {
            get { return _hwnd; }
        }

        public bool IsReady
        {
            get { return _barShown; }
        }

        public ExplorerSession(IntPtr hwnd)
        {
            _hwnd = hwnd;
            _bar = new TabBarForm(hwnd);
            _bar.BackColor = Color.FromArgb(243, 243, 243);

            _tabs = new TabStrip();
            _tabs.Dock = DockStyle.Fill;
            _bar.Controls.Add(_tabs);

            _tabs.ActiveTabChanged += TabsOnActiveTabChanged;
            _tabs.NewTabClicked += delegate { OpenTabDeferred(ThisPcPath(), "此电脑"); };
            _tabs.CloseTabClicked += delegate { CloseActiveTab(); };
            _tabs.MergeAllWindowsClicked += delegate { RequestMergeAllWindows(); };

            BindBrowser();

            string path = "";
            string title = "此电脑";
            if (_browser != null)
            {
                _browser.RefreshLocation();
                path = ExplorerBridge.UrlToPath(_browser.LocationUrl);
                title = string.IsNullOrEmpty(_browser.LocationName) ? ExplorerBridge.TitleFromPath(path) : _browser.LocationName;
            }
            if (string.IsNullOrEmpty(path))
            {
                path = HomePath();
            }
            _suspendNav = true;
            _tabs.AddTab(path, title, true);
            _suspendNav = false;
            _bar.EnsureParented();
            Layout();
        }

        public void CollectTabLocations(List<string> paths, List<string> titles)
        {
            if (paths == null || titles == null)
            {
                return;
            }
            for (int i = 0; i < _tabs.Tabs.Count; i++)
            {
                ExplorerTab tab = _tabs.Tabs[i];
                paths.Add(tab.Path ?? "");
                titles.Add(string.IsNullOrEmpty(tab.Title) ? ExplorerBridge.TitleFromPath(tab.Path) : tab.Title);
            }
        }

        public bool HasTabPath(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }
            for (int i = 0; i < _tabs.Tabs.Count; i++)
            {
                if (ExplorerBridge.SameFolder(_tabs.Tabs[i].Path, path))
                {
                    return true;
                }
            }
            return false;
        }

        private void RequestMergeAllWindows()
        {
            if (_bar != null && _bar.IsHandleCreated)
            {
                _bar.BeginInvoke(new Action(delegate
                {
                    if (MergeAllHandler != null)
                    {
                        MergeAllHandler(this);
                    }
                    else
                    {
                        MergeOtherExplorerWindows();
                    }
                }));
            }
            else if (MergeAllHandler != null)
            {
                MergeAllHandler(this);
            }
            else
            {
                MergeOtherExplorerWindows();
            }
        }

        /// <summary>Fallback: merge other Shell.Application Explorer windows by current location.</summary>
        public void MergeOtherExplorerWindows()
        {
            List<ExplorerWindow> windows;
            try
            {
                windows = ExplorerBridge.GetWindows();
            }
            catch
            {
                return;
            }
            List<IntPtr> closeList = new List<IntPtr>();
            List<string> addPaths = new List<string>();
            List<string> addTitles = new List<string>();
            for (int i = 0; i < windows.Count; i++)
            {
                ExplorerWindow ew = windows[i];
                if (ew == null || ew.Hwnd == IntPtr.Zero || ew.Hwnd == _hwnd)
                {
                    continue;
                }
                if (!Win32.IsWindow(ew.Hwnd) || !Win32.IsExplorerWindow(ew.Hwnd))
                {
                    continue;
                }
                try
                {
                    ew.RefreshLocation();
                }
                catch
                {
                }
                string path = ExplorerBridge.UrlToPath(ew.LocationUrl);
                string title = ew.LocationName;
                if (string.IsNullOrEmpty(path))
                {
                    path = ThisPcPath();
                }
                if (string.IsNullOrEmpty(title))
                {
                    title = ExplorerBridge.TitleFromPath(path);
                }
                if (!HasTabPath(path))
                {
                    addPaths.Add(path);
                    addTitles.Add(title);
                }
                closeList.Add(ew.Hwnd);
            }
            for (int i = 0; i < addPaths.Count; i++)
            {
                try
                {
                    OpenTab(addPaths[i], addTitles[i], false);
                }
                catch
                {
                }
            }
            for (int i = 0; i < closeList.Count; i++)
            {
                CloseExplorerHwnd(closeList[i]);
            }
        }

        internal static void CloseExplorerHwnd(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !Win32.IsWindow(hwnd))
            {
                return;
            }
            try
            {
                ExplorerWindow ew = ExplorerBridge.FromHwnd(hwnd);
                if (ew != null)
                {
                    ew.Quit();
                }
            }
            catch
            {
            }
            if (Win32.IsWindow(hwnd))
            {
                try
                {
                    Win32.PostMessage(hwnd, Win32.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                }
                catch
                {
                }
            }
        }

        public void OpenTab(string path, string title, bool activate)
        {
            if (string.IsNullOrEmpty(path))
            {
                path = ThisPcPath();
            }
            if (string.IsNullOrEmpty(title))
            {
                title = ExplorerBridge.TitleFromPath(path);
            }
            _suspendNav = true;
            _tabs.AddTab(path, title, false);
            int newIndex = _tabs.Tabs.Count - 1;
            if (newIndex < 0)
            {
                _suspendNav = false;
                Layout();
                return;
            }
            if (activate || _tabs.ActiveIndex < 0)
            {
                // Highlight immediately; navigate after the current message so Explorer
                // accepts Navigate (same timing fix as + / shell「在新标签页打开」).
                _tabs.ForceActiveIndex(newIndex);
                _suspendNav = false;
                Layout();
                NavigateActiveDeferred();
            }
            else
            {
                _suspendNav = false;
                Layout();
            }
        }

        /// <summary>
        /// Open and activate a tab after the current UI message (MouseDown / shell menu / IPC).
        /// </summary>
        public void OpenTabDeferred(string path, string title)
        {
            if (_bar != null && _bar.IsHandleCreated)
            {
                _bar.BeginInvoke(new Action(delegate
                {
                    OpenTab(path, title, true);
                }));
            }
            else
            {
                OpenTab(path, title, true);
            }
        }

        private void NavigateActiveDeferred()
        {
            if (_bar != null && _bar.IsHandleCreated)
            {
                _bar.BeginInvoke(new Action(NavigateActive));
            }
            else
            {
                NavigateActive();
            }
        }

        public void InvalidateLayoutCache()
        {
            _lastBarX = int.MinValue;
            _lastBarY = int.MinValue;
            _lastBarW = int.MinValue;
            _lastShellY = int.MinValue;
            _lastShellH = int.MinValue;
            _lastClientW = -1;
            _lastClientH = -1;
        }

        /// <summary>
        /// Re-apply ShellTab gap after size/show/placement changes only.
        /// force schedules a short retry for Explorer undo after restore; does not listen to scroll.
        /// </summary>
        public void RequestLayout(bool force)
        {
            if (!Win32.IsWindow(_hwnd) || Win32.IsIconic(_hwnd))
            {
                return;
            }
            int now = Environment.TickCount;
            if (!force && _lastLayoutRequestTick != 0 && (now - _lastLayoutRequestTick) < 150)
            {
                return;
            }
            if (force && _layoutRetry != null && _layoutRetry.Enabled && _lastLayoutRequestTick != 0 && (now - _lastLayoutRequestTick) < 80)
            {
                if (_layoutRetryLeft < 2)
                {
                    _layoutRetryLeft = 2;
                }
                return;
            }
            _lastLayoutRequestTick = now;
            if (force)
            {
                InvalidateLayoutCache();
            }
            ScheduleLayoutInvoke();
            if (force)
            {
                StartLayoutRetries();
            }
        }

        private void ScheduleLayoutInvoke()
        {
            if (_layoutInvokePending)
            {
                return;
            }
            Action run = delegate
            {
                _layoutInvokePending = false;
                try
                {
                    Layout();
                }
                catch
                {
                }
            };
            if (_bar != null && _bar.IsHandleCreated)
            {
                _layoutInvokePending = true;
                try
                {
                    _bar.BeginInvoke(run);
                }
                catch
                {
                    _layoutInvokePending = false;
                    run();
                }
            }
            else
            {
                run();
            }
        }

        private void StartLayoutRetries()
        {
            if (_layoutRetry == null)
            {
                _layoutRetry = new System.Windows.Forms.Timer();
                _layoutRetry.Interval = 200;
                _layoutRetry.Tick += delegate
                {
                    if (!Win32.IsWindow(_hwnd) || Win32.IsIconic(_hwnd))
                    {
                        _layoutRetry.Stop();
                        _layoutRetryLeft = 0;
                        return;
                    }
                    if (_barShown && !IsShellTabOverlapping())
                    {
                        _layoutRetry.Stop();
                        _layoutRetryLeft = 0;
                        return;
                    }
                    // Only clear shell Y cache so we re-measure; keep client size cache.
                    _lastShellY = int.MinValue;
                    _lastShellH = int.MinValue;
                    try
                    {
                        Layout();
                    }
                    catch
                    {
                    }
                    _layoutRetryLeft--;
                    if (_layoutRetryLeft <= 0)
                    {
                        _layoutRetry.Stop();
                    }
                };
            }
            _layoutRetryLeft = 2; // at most ~400ms after restore
            if (!_layoutRetry.Enabled)
            {
                _layoutRetry.Start();
            }
        }

        /// <summary>
        /// Periodic check: placement / client-size change / overlap only — never move on scroll.
        /// </summary>
        public void Tick()
        {
            if (!Win32.IsWindow(_hwnd))
            {
                return;
            }
            if (Win32.IsIconic(_hwnd))
            {
                _lastPlacement = 1;
                return;
            }
            int placement = Win32.IsZoomed(_hwnd) ? 2 : 0;
            Win32.RECT client;
            Win32.GetClientRect(_hwnd, out client);
            int cw = client.Width;
            int ch = client.Height;
            bool sizeChanged = (_lastClientW >= 0 && (cw != _lastClientW || ch != _lastClientH));

            if (_lastPlacement != placement)
            {
                int prev = _lastPlacement;
                _lastPlacement = placement;
                if (prev == 1 || prev == 2 || placement == 2 || prev == -1)
                {
                    RequestLayout(true);
                }
            }
            else if (sizeChanged)
            {
                RequestLayout(true);
            }
            else if (!_barShown)
            {
                Layout();
            }
            else if (IsShellTabOverlapping())
            {
                // Backup only: Explorer undid our gap without a size event.
                RequestLayout(true);
            }

            if (_browser == null)
            {
                BindBrowser();
            }
        }

        public bool IsShellTabOverlapping()
        {
            try
            {
                IntPtr shellTab = _shellTabHwnd;
                if (shellTab == IntPtr.Zero || !Win32.IsWindow(shellTab))
                {
                    shellTab = FindShellTab();
                }
                if (shellTab == IntPtr.Zero)
                {
                    return false;
                }
                Win32.RECT sr;
                Win32.GetWindowRect(shellTab, out sr);
                Win32.POINT shellTopLeft = ScreenToClientPoint(sr.Left, sr.Top);
                int chromeBottom = FindChromeBottom();
                int barY = chromeBottom >= 8 ? chromeBottom : shellTopLeft.Y;
                int desiredShellY = barY + BarHeight;
                return shellTopLeft.Y < desiredShellY - 2;
            }
            catch
            {
                return false;
            }
        }

        public void Layout()
        {
            if (_layouting || !Win32.IsWindow(_hwnd))
            {
                return;
            }
            if (Win32.IsIconic(_hwnd))
            {
                return;
            }
            _layouting = true;
            bool froze = false;
            bool moved = false;
            try
            {
                IntPtr shellTab = FindShellTab();
                if (shellTab == IntPtr.Zero)
                {
                    return;
                }
                // Only ShellTabWindowClass — never NavPane / StatusBar / AddressBand alone.
                if (Win32.ClassName(shellTab) != "ShellTabWindowClass")
                {
                    // Fallback path from FindShellTab may return DUIView; still only move that host once.
                }
                _shellTabHwnd = shellTab;

                Win32.RECT sr;
                Win32.GetWindowRect(shellTab, out sr);
                Win32.POINT shellTopLeft = ScreenToClientPoint(sr.Left, sr.Top);
                Win32.POINT shellBottomRight = ScreenToClientPoint(sr.Right, sr.Bottom);
                int sx = shellTopLeft.X;
                int sy = shellTopLeft.Y;
                int sw = Math.Max(50, shellBottomRight.X - shellTopLeft.X);
                int sh = Math.Max(50, shellBottomRight.Y - shellTopLeft.Y);

                int chromeBottom = FindChromeBottom();
                if (chromeBottom < 8 && !_barShown)
                {
                    return;
                }
                int barY = chromeBottom;
                if (barY < 8)
                {
                    barY = sy;
                }

                Win32.RECT parentClient;
                Win32.GetClientRect(_hwnd, out parentClient);
                _lastClientW = parentClient.Width;
                _lastClientH = parentClient.Height;

                int barX = sx;
                int barW = sw;
                if (!_barShown)
                {
                    Win32.SendMessage(_hwnd, Win32.WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);
                    froze = true;
                }
                if (barX != _lastBarX || barY != _lastBarY || barW != _lastBarW)
                {
                    Win32.SetWindowPos(_bar.Handle, Win32.HWND_TOP, barX, barY, barW, BarHeight,
                        (uint)(Win32.SWP_NOACTIVATE | Win32.SWP_NOZORDER));
                    _lastBarX = barX;
                    _lastBarY = barY;
                    _lastBarW = barW;
                    moved = true;
                }

                // Push ShellTab down by BarHeight but keep its bottom edge so a sibling
                // status bar (if any) is not covered — avoids status-bar ghost stacks.
                int desiredShellY = barY + BarHeight;
                int shellBottom = sy + sh;
                int bottomGap = parentClient.Height - shellBottom;
                if (bottomGap < 0)
                {
                    bottomGap = 0;
                }
                if (bottomGap > 48)
                {
                    // Shell already short of full client by a lot — treat as no status gap.
                    bottomGap = 0;
                    shellBottom = parentClient.Height;
                }
                int desiredShellH = shellBottom - desiredShellY;
                // When overlapping (sy too high), shellBottom is near parent bottom; H shrinks by BarHeight.
                if (desiredShellH < 40)
                {
                    desiredShellH = parentClient.Height - desiredShellY - bottomGap;
                }
                if (desiredShellY >= 0 && desiredShellH > 40 && sw > 40)
                {
                    if (_lastShellY != desiredShellY || _lastShellH != desiredShellH || sy != desiredShellY || sh != desiredShellH)
                    {
                        Win32.SetWindowPos(shellTab, Win32.HWND_TOP, sx, desiredShellY, sw, desiredShellH,
                            (uint)(Win32.SWP_NOACTIVATE | Win32.SWP_NOZORDER));
                        _lastShellY = desiredShellY;
                        _lastShellH = desiredShellH;
                        moved = true;
                    }
                }
                _shifted = true;

                if (!_barShown)
                {
                    _barShown = true;
                    _bar.Show();
                    froze = false;
                    Win32.SendMessage(_hwnd, Win32.WM_SETREDRAW, new IntPtr(1), IntPtr.Zero);
                    Win32.RedrawWindow(_hwnd, IntPtr.Zero, IntPtr.Zero,
                        Win32.RDW_INVALIDATE | Win32.RDW_ERASE | Win32.RDW_ALLCHILDREN | Win32.RDW_UPDATENOW);
                    moved = false; // already fully redrawn
                }
                else if (moved)
                {
                    // Erase dirty regions left by SetWindowPos (nav/status ghosting).
                    Win32.RedrawWindow(_hwnd, IntPtr.Zero, IntPtr.Zero,
                        Win32.RDW_INVALIDATE | Win32.RDW_ERASE | Win32.RDW_ALLCHILDREN);
                }
            }
            catch
            {
            }
            finally
            {
                if (froze)
                {
                    Win32.SendMessage(_hwnd, Win32.WM_SETREDRAW, new IntPtr(1), IntPtr.Zero);
                    Win32.RedrawWindow(_hwnd, IntPtr.Zero, IntPtr.Zero,
                        Win32.RDW_INVALIDATE | Win32.RDW_ERASE | Win32.RDW_ALLCHILDREN | Win32.RDW_UPDATENOW);
                }
                _layouting = false;
            }
        }

        public void Dispose()
        {
            Unadvise();
            try
            {
                if (_layoutRetry != null)
                {
                    _layoutRetry.Stop();
                    _layoutRetry.Dispose();
                    _layoutRetry = null;
                }
            }
            catch
            {
            }
            try
            {
                if (_shifted && Win32.IsWindow(_shellTabHwnd))
                {
                    Win32.RECT sr;
                    Win32.GetWindowRect(_shellTabHwnd, out sr);
                    Win32.POINT pt = ScreenToClientPoint(sr.Left, sr.Top);
                    Win32.RECT parentClient;
                    Win32.GetClientRect(_hwnd, out parentClient);
                    int restoreY = Math.Max(0, pt.Y - BarHeight);
                    int restoreH = parentClient.Height - restoreY;
                    int restoreW = Math.Max(50, sr.Width);
                    if (restoreH > 40)
                    {
                        Win32.MoveWindow(_shellTabHwnd, pt.X, restoreY, restoreW, restoreH, true);
                    }
                }
            }
            catch
            {
            }
            try
            {
                if (_bar != null && !_bar.IsDisposed)
                {
                    _bar.Hide();
                    _bar.Dispose();
                }
            }
            catch
            {
            }
        }

        private void BindBrowser()
        {
            Unadvise();
            _browser = ExplorerBridge.FromHwnd(_hwnd);
            if (_browser == null || _browser.Browser == null)
            {
                return;
            }
            try
            {
                IConnectionPointContainer cpc = _browser.Browser as IConnectionPointContainer;
                if (cpc == null)
                {
                    return;
                }
                Guid iid = new Guid("34A715A0-6587-11D0-924A-0020AFC7AC4D");
                cpc.FindConnectionPoint(ref iid, out _cp);
                if (_cp == null)
                {
                    return;
                }
                _sink = new BrowserSink();
                _sink.Navigated += OnNavigated;
                _sink.NewWindowUrl += OnNewWindow;
                _cp.Advise(_sink, out _adviseCookie);
            }
            catch
            {
                _cp = null;
                _sink = null;
            }
        }

        private void Unadvise()
        {
            if (_cp != null && _adviseCookie != 0)
            {
                try
                {
                    _cp.Unadvise(_adviseCookie);
                }
                catch
                {
                }
            }
            _cp = null;
            _adviseCookie = 0;
            _sink = null;
        }

        private void OnNavigated(string url)
        {
            if (_navigatingFromTab)
            {
                _navigatingFromTab = false;
            }
            string path = ExplorerBridge.UrlToPath(url);
            ExplorerTab tab = _tabs.ActiveTab;
            if (tab != null)
            {
                tab.Path = path;
                tab.Title = ExplorerBridge.TitleFromPath(path);
                _tabs.Invalidate();
            }
        }

        private void OnNewWindow(string url)
        {
            string path = ExplorerBridge.UrlToPath(url);
            OpenTabDeferred(path, ExplorerBridge.TitleFromPath(path));
        }

        private void TabsOnActiveTabChanged(object sender, EventArgs e)
        {
            if (_suspendNav)
            {
                return;
            }
            NavigateActive();
        }

        private void NavigateActive()
        {
            ExplorerTab tab = _tabs.ActiveTab;
            if (tab == null)
            {
                return;
            }
            if (_browser == null)
            {
                BindBrowser();
            }
            if (_browser == null)
            {
                return;
            }
            string target = tab.Path;
            _navigatingFromTab = true;
            bool ok = _browser.Navigate(target);
            if (!ok)
            {
                // Fallback targets if shell: path fails on this Windows build.
                if (string.Equals(target, "shell:MyComputerFolder", StringComparison.OrdinalIgnoreCase)
                    || (target != null && target.StartsWith("::{", StringComparison.Ordinal)))
                {
                    ok = _browser.Navigate("::{20D04FE0-3AEA-1069-A2D8-08002B30309D}");
                    if (!ok)
                    {
                        ok = _browser.Navigate(HomePath());
                        if (ok)
                        {
                            tab.Path = HomePath();
                            tab.Title = ExplorerBridge.TitleFromPath(tab.Path);
                            _tabs.Invalidate();
                        }
                    }
                    else
                    {
                        tab.Path = "::{20D04FE0-3AEA-1069-A2D8-08002B30309D}";
                    }
                }
            }
            if (!ok)
            {
                _navigatingFromTab = false;
            }
        }

        private void CloseActiveTab()
        {
            int index = _tabs.ActiveIndex;
            int count = _tabs.Tabs.Count;
            if (index < 0 || index >= count)
            {
                return;
            }
            ExplorerTab tab = _tabs.Tabs[index];
            if (tab == null || tab.Pinned)
            {
                return;
            }
            if (count <= 1)
            {
                tab.Path = HomePath();
                tab.Title = "此电脑";
                _tabs.Invalidate();
                NavigateActive();
                return;
            }
            // Suspend nav during RemoveTab so ActiveTabChanged does not navigate
            // with a half-updated index; navigate once afterward.
            _suspendNav = true;
            try
            {
                _tabs.RemoveTab(index);
            }
            finally
            {
                _suspendNav = false;
            }
            if (_tabs.ActiveIndex >= 0 && _tabs.ActiveIndex < _tabs.Tabs.Count)
            {
                NavigateActive();
            }
        }

        private Win32.POINT ScreenToClientPoint(int screenX, int screenY)
        {
            Win32.POINT p = new Win32.POINT();
            p.X = screenX;
            p.Y = screenY;
            Win32.ScreenToClient(_hwnd, ref p);
            return p;
        }

        private int FindChromeBottom()
        {
            int bottom = 0;
            Win32.EnumChildWindows(_hwnd, delegate(IntPtr h, IntPtr lParam)
            {
                if (h == _bar.Handle || !Win32.IsWindowVisible(h))
                {
                    return true;
                }
                string cn = Win32.ClassName(h);
                bool take = cn == "Address Band Root" ||
                    cn == "Breadcrumb Parent" ||
                    cn == "TravelBand" ||
                    cn == "UniversalSearchBand";
                if (cn == "ReBarWindow32")
                {
                    Win32.RECT rr;
                    Win32.GetWindowRect(h, out rr);
                    int rh = rr.Height;
                    // Address toolbar is a short rebar; skip the tall ribbon rebar.
                    if (rh > 8 && rh <= 56)
                    {
                        take = true;
                    }
                }
                if (take)
                {
                    Win32.RECT r;
                    Win32.GetWindowRect(h, out r);
                    Win32.POINT p = ScreenToClientPoint(r.Left, r.Bottom);
                    if (p.Y > bottom && p.Y < 400)
                    {
                        bottom = p.Y;
                    }
                }
                return true;
            }, IntPtr.Zero);
            return bottom;
        }

        private IntPtr FindShellTab()
        {
            IntPtr shellTab = Win32.FindWindowEx(_hwnd, IntPtr.Zero, "ShellTabWindowClass", null);
            if (shellTab != IntPtr.Zero)
            {
                return shellTab;
            }
            // Fallback: rare Explorer layouts without ShellTab — use the file view host.
            IntPtr dui = FindDescendant("DUIViewWndClassName");
            if (dui != IntPtr.Zero)
            {
                return dui;
            }
            return FindDescendant("SHELLDLL_DefView");
        }

        private IntPtr FindDescendant(string className)
        {
            IntPtr found = IntPtr.Zero;
            Win32.EnumChildWindows(_hwnd, delegate(IntPtr h, IntPtr lParam)
            {
                if (h != _bar.Handle && Win32.ClassName(h) == className)
                {
                    found = h;
                    return false;
                }
                return true;
            }, IntPtr.Zero);
            return found;
        }

        private static string HomePath()
        {
            try
            {
                return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            }
            catch
            {
                return "C:\\";
            }
        }

        private static string ThisPcPath()
        {
            return "shell:MyComputerFolder";
        }
    }

    internal sealed class TabBarForm : Form
    {
        private readonly IntPtr _parentHwnd;
        private bool _parented;

        public TabBarForm(IntPtr parentHwnd)
        {
            _parentHwnd = parentHwnd;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            ControlBox = false;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.Manual;
            Size = new Size(200, ExplorerSession.BarHeight);
            Visible = false;
            try
            {
                TopLevel = false;
            }
            catch
            {
            }
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            DoubleBuffered = true;
        }

        public void EnsureParented()
        {
            if (_parented || _parentHwnd == IntPtr.Zero || !Win32.IsWindow(_parentHwnd))
            {
                return;
            }
            IntPtr h = Handle;
            int style = Win32.GetWindowLong(h, Win32.GWL_STYLE);
            style |= Win32.WS_CHILD | Win32.WS_CLIPSIBLINGS | Win32.WS_CLIPCHILDREN;
            style &= ~Win32.WS_POPUP;
            style &= ~Win32.WS_CAPTION;
            Win32.SetWindowLong(h, Win32.GWL_STYLE, style);
            Win32.SetParent(h, _parentHwnd);
            _parented = true;
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.Style = Win32.WS_CHILD | Win32.WS_CLIPSIBLINGS | Win32.WS_CLIPCHILDREN;
                cp.ExStyle = Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TOOLWINDOW;
                cp.Parent = _parentHwnd;
                cp.Caption = "";
                return cp;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Win32.WM_MOUSEACTIVATE)
            {
                m.Result = new IntPtr(Win32.MA_NOACTIVATE);
                return;
            }
            base.WndProc(ref m);
        }
    }
}
