using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace ExplorerTabs
{
    public sealed class MainForm : Form
    {
        private readonly AppSettings _settings;
        private readonly Panel _toolbar;
        private readonly Button _btnBack;
        private readonly Button _btnForward;
        private readonly Button _btnUp;
        private readonly Button _btnRefresh;
        private readonly TextBox _address;
        private readonly Button _btnGo;
        private readonly TabStrip _tabs;
        private readonly Panel _hostPanel;
        private readonly List<string> _closed = new List<string>();
        private readonly NativeWindow _ipc;
        private bool _showNavPane;
        private bool _smoke;
        private Timer _smokeTimer;

        public MainForm(string initialPath, bool smoke)
        {
            _smoke = smoke;
            _settings = AppSettings.Load();
            _showNavPane = _settings.ShowNavPane;

            Text = "多标签文件管理器";
            StartPosition = FormStartPosition.Manual;
            MinimumSize = new Size(800, 500);
            Font = new Font("Segoe UI", 9f);
            BackColor = Color.White;
            KeyPreview = true;
            Icon = SystemIcons.Application;

            RestoreBoundsFromSettings();

            MenuStrip menu = BuildMenu();

            _toolbar = new Panel();
            _toolbar.Dock = DockStyle.Top;
            _toolbar.Height = 36;
            _toolbar.BackColor = Color.White;
            _toolbar.Padding = new Padding(6, 4, 6, 4);

            _btnBack = MakeToolButton("\uE72B", "后退 (Alt+←)");
            _btnForward = MakeToolButton("\uE72A", "前进 (Alt+→)");
            _btnUp = MakeToolButton("\uE74A", "上级目录 (Alt+↑)");
            _btnRefresh = MakeToolButton("\uE72C", "刷新 (F5)");
            _btnBack.Click += delegate { CallHost(delegate(ExplorerHost h) { h.GoBack(); }); };
            _btnForward.Click += delegate { CallHost(delegate(ExplorerHost h) { h.GoForward(); }); };
            _btnUp.Click += delegate { CallHost(delegate(ExplorerHost h) { h.GoUp(); }); };
            _btnRefresh.Click += delegate { CallHost(delegate(ExplorerHost h) { h.RefreshView(); }); };

            _address = new TextBox();
            _address.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
            _address.Font = new Font("Segoe UI", 9.5f);
            _address.BorderStyle = BorderStyle.FixedSingle;
            _address.KeyDown += Address_KeyDown;

            _btnGo = new Button();
            _btnGo.Text = "转到";
            _btnGo.FlatStyle = FlatStyle.Flat;
            _btnGo.FlatAppearance.BorderColor = Color.FromArgb(200, 200, 200);
            _btnGo.BackColor = Color.FromArgb(0, 120, 215);
            _btnGo.ForeColor = Color.White;
            _btnGo.Width = 56;
            _btnGo.Height = 26;
            _btnGo.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            _btnGo.Click += delegate { NavigateAddress(); };

            _toolbar.Controls.Add(_btnBack);
            _toolbar.Controls.Add(_btnForward);
            _toolbar.Controls.Add(_btnUp);
            _toolbar.Controls.Add(_btnRefresh);
            _toolbar.Controls.Add(_address);
            _toolbar.Controls.Add(_btnGo);
            _toolbar.Resize += delegate { LayoutToolbar(); };

            _tabs = new TabStrip();
            _tabs.Dock = DockStyle.Top;
            _tabs.ActiveTabChanged += delegate { ShowActiveHost(); };
            _tabs.NewTabClicked += delegate { OpenTab(Native.ThisPc, "此电脑", true); };
            _tabs.CloseTabClicked += delegate { CloseActiveTab(); };
            _tabs.DuplicateClicked += delegate { DuplicateActive(); };
            _tabs.CloseOthersClicked += delegate { CloseOtherTabs(); };

            _hostPanel = new Panel();
            _hostPanel.Dock = DockStyle.Fill;
            _hostPanel.BackColor = Color.White;

            Controls.Add(_hostPanel);
            Controls.Add(_tabs);
            Controls.Add(_toolbar);
            Controls.Add(menu);

            LayoutToolbar();
            if (_smoke)
            {
                OpenTab("C:\\", "C:", true);
            }
            else
            {
                RestoreTabs(initialPath);
            }

            _ipc = new IpcNativeWindow(this);
            AllowDrop = true;
            DragEnter += MainForm_DragEnter;
            DragDrop += MainForm_DragDrop;

            if (_smoke)
            {
                _smokeTimer = new Timer();
                _smokeTimer.Interval = 8000;
                _smokeTimer.Tick += SmokeTick;
                _smokeTimer.Start();
            }
        }

        public bool SmokeOk
        {
            get
            {
                ExplorerTab tab = _tabs.ActiveTab;
                return tab != null && tab.Host != null && tab.Host.HasNavigated;
            }
        }

        public void OpenFromIpc(string path)
        {
            if (IsDisposed)
            {
                return;
            }
            BeginInvoke(new MethodInvoker(delegate
            {
                if (IsIconic(Handle) || WindowState == FormWindowState.Minimized)
                {
                    WindowState = FormWindowState.Normal;
                }
                Native.SetForegroundWindow(Handle);
                Activate();
                if (!string.IsNullOrEmpty(path))
                {
                    OpenTab(path, TitleFromPath(path), true);
                }
            }));
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        private void SmokeTick(object sender, EventArgs e)
        {
            _smokeTimer.Stop();
            bool ok = SmokeOk;
            Close();
            Environment.Exit(ok ? 0 : 2);
        }

        private MenuStrip BuildMenu()
        {
            // Using MainMenu for classic look is fine; MenuStrip is more Win10.
            MenuStrip menu = new MenuStrip();
            menu.BackColor = Color.White;
            menu.Font = new Font("Segoe UI", 9f);
            menu.Padding = new Padding(4, 2, 0, 2);

            ToolStripMenuItem file = new ToolStripMenuItem("文件");
            file.DropDownItems.Add("新标签\tCtrl+T", null, delegate { OpenTab(Native.ThisPc, "此电脑", true); });
            file.DropDownItems.Add("复制当前标签\tCtrl+Shift+K", null, delegate { DuplicateActive(); });
            file.DropDownItems.Add("关闭标签\tCtrl+W", null, delegate { CloseActiveTab(); });
            file.DropDownItems.Add("重新打开关闭的标签\tCtrl+Shift+T", null, delegate { ReopenClosed(); });
            file.DropDownItems.Add(new ToolStripSeparator());
            file.DropDownItems.Add("退出", null, delegate { Close(); });

            ToolStripMenuItem view = new ToolStripMenuItem("查看");
            ToolStripMenuItem nav = new ToolStripMenuItem("导航窗格");
            nav.Checked = _showNavPane;
            nav.Click += delegate
            {
                _showNavPane = !_showNavPane;
                nav.Checked = _showNavPane;
                for (int i = 0; i < _tabs.Tabs.Count; i++)
                {
                    if (_tabs.Tabs[i].Host != null)
                    {
                        _tabs.Tabs[i].Host.ShowFrames = _showNavPane;
                    }
                }
            };
            view.DropDownItems.Add(nav);

            ToolStripMenuItem tools = new ToolStripMenuItem("工具");
            tools.DropDownItems.Add("安装到本机（右键菜单 / 开始菜单 / 桌面）", null, delegate
            {
                try
                {
                    Setup.Install(false);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("安装失败：\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            });
            tools.DropDownItems.Add("从本机卸载", null, delegate
            {
                try
                {
                    Setup.Uninstall(false);
                    Close();
                }
                catch (Exception ex)
                {
                    MessageBox.Show("卸载失败：\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            });

            ToolStripMenuItem help = new ToolStripMenuItem("帮助");
            help.DropDownItems.Add("快捷键", null, delegate
            {
                MessageBox.Show(
                    "Ctrl+T        新标签\n" +
                    "Ctrl+W        关闭标签\n" +
                    "Ctrl+Tab      下一个标签\n" +
                    "Ctrl+Shift+Tab 上一个标签\n" +
                    "Ctrl+1..8     切换到第 N 个标签\n" +
                    "Ctrl+L / F4   地址栏\n" +
                    "Ctrl+单击文件夹  在新标签打开\n" +
                    "中键单击标签    关闭\n" +
                    "Alt+← / → / ↑ 后退 / 前进 / 上级\n" +
                    "F5            刷新\n" +
                    "Ctrl+Shift+T  重新打开关闭的标签",
                    "快捷键", MessageBoxButtons.OK, MessageBoxIcon.Information);
            });
            help.DropDownItems.Add("关于", null, delegate
            {
                MessageBox.Show(
                    "多标签文件管理器 1.0\n\n" +
                    "每个标签都是 Windows 外壳文件夹视图：\n" +
                    "资源管理器同一套图标、右键菜单和打开方式。\n\n" +
                    "通过「工具」可以把本程序挂到资源管理器的文件夹右键菜单上，无需注入 explorer.exe。",
                    "关于", MessageBoxButtons.OK, MessageBoxIcon.Information);
            });

            menu.Items.Add(file);
            menu.Items.Add(view);
            menu.Items.Add(tools);
            menu.Items.Add(help);
            menu.Dock = DockStyle.Top;
            MainMenuStrip = menu;
            return menu;
        }

        private Button MakeToolButton(string glyph, string tip)
        {
            Button b = new Button();
            b.Width = 30;
            b.Height = 26;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(230, 230, 230);
            b.BackColor = Color.White;
            try
            {
                b.Font = new Font("Segoe MDL2 Assets", 11f);
                b.Text = glyph;
            }
            catch
            {
                b.Font = new Font("Segoe UI", 9f);
                if (tip.IndexOf("后退") >= 0) b.Text = "<";
                else if (tip.IndexOf("前进") >= 0) b.Text = ">";
                else if (tip.IndexOf("上级") >= 0) b.Text = "^";
                else b.Text = "R";
            }
            b.Margin = new Padding(0);
            ToolTip t = new ToolTip();
            t.SetToolTip(b, tip);
            return b;
        }

        private void LayoutToolbar()
        {
            int x = 8;
            int y = 5;
            _btnBack.Location = new Point(x, y); x += 32;
            _btnForward.Location = new Point(x, y); x += 32;
            _btnUp.Location = new Point(x, y); x += 32;
            _btnRefresh.Location = new Point(x, y); x += 36;
            _btnGo.Location = new Point(_toolbar.Width - 8 - _btnGo.Width, y);
            int addrX = x;
            int addrW = _btnGo.Left - 8 - addrX;
            if (addrW < 80)
            {
                addrW = 80;
            }
            _address.Location = new Point(addrX, y);
            _address.Width = addrW;
            _address.Height = 26;
        }

        private void RestoreBoundsFromSettings()
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int x = _settings.WindowX;
            int y = _settings.WindowY;
            int w = _settings.WindowW;
            int h = _settings.WindowH;
            if (w <= 0) w = 1120;
            if (h <= 0) h = 720;
            if (x < wa.Left - 40 || x > wa.Right - 80)
            {
                x = wa.Left + 40;
            }
            if (y < wa.Top - 40 || y > wa.Bottom - 80)
            {
                y = wa.Top + 40;
            }
            Bounds = new Rectangle(x, y, w, h);
            if (_settings.Maximized)
            {
                WindowState = FormWindowState.Maximized;
            }
        }

        private void RestoreTabs(string extraPath)
        {
            bool opened = false;
            if (_settings.Tabs != null)
            {
                for (int i = 0; i < _settings.Tabs.Count; i++)
                {
                    string path = _settings.Tabs[i];
                    if (string.IsNullOrEmpty(path))
                    {
                        continue;
                    }
                    bool pin = i < _settings.Pinned.Count && _settings.Pinned[i];
                    ExplorerTab tab = OpenTab(path, TitleFromPath(path), false);
                    tab.Pinned = pin;
                    opened = true;
                }
            }
            if (!opened)
            {
                OpenTab(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "主文件夹", true);
            }
            if (_settings.ActiveIndex >= 0 && _settings.ActiveIndex < _tabs.Tabs.Count)
            {
                _tabs.ActiveIndex = _settings.ActiveIndex;
            }
            if (!string.IsNullOrEmpty(extraPath))
            {
                OpenTab(extraPath, TitleFromPath(extraPath), true);
            }
            ShowActiveHost();
        }

        private ExplorerTab OpenTab(string path, string title, bool activate)
        {
            if (string.IsNullOrEmpty(path))
            {
                path = Native.ThisPc;
            }
            if (string.IsNullOrEmpty(title))
            {
                title = TitleFromPath(path);
            }
            ExplorerTab tab = _tabs.AddTab(path, title, activate);
            ExplorerHost host = new ExplorerHost();
            host.Dock = DockStyle.Fill;
            host.ShowFrames = _showNavPane;
            host.NavigationComplete += Host_NavigationComplete;
            host.NewTabRequested += Host_NewTabRequested;
            tab.Host = host;
            _hostPanel.Controls.Add(host);
            host.Navigate(path);
            if (activate)
            {
                ShowActiveHost();
            }
            else
            {
                host.Visible = false;
            }
            if (activate || _tabs.ActiveTab == tab)
            {
                host.Visible = true;
                host.BringToFront();
            }
            return tab;
        }

        private void Host_NavigationComplete(string path, string title)
        {
            ExplorerHost senderHost = null;
            // Find which tab owns this navigation by matching visible host path.
            for (int i = 0; i < _tabs.Tabs.Count; i++)
            {
                ExplorerTab t = _tabs.Tabs[i];
                if (t.Host != null && t.Host.CurrentPath == path)
                {
                    t.Path = path;
                    if (!string.IsNullOrEmpty(title))
                    {
                        t.Title = title;
                    }
                    if (t == _tabs.ActiveTab)
                    {
                        _address.Text = path;
                        Text = title + " - 多标签文件管理器";
                    }
                    _tabs.Invalidate();
                    break;
                }
                senderHost = t.Host;
            }
        }

        private void Host_NewTabRequested(string path, string title)
        {
            OpenTab(path, title, true);
        }

        private void ShowActiveHost()
        {
            ExplorerTab active = _tabs.ActiveTab;
            for (int i = 0; i < _tabs.Tabs.Count; i++)
            {
                ExplorerTab t = _tabs.Tabs[i];
                if (t.Host == null)
                {
                    continue;
                }
                bool on = t == active;
                t.Host.Visible = on;
                if (on)
                {
                    t.Host.BringToFront();
                    if (!string.IsNullOrEmpty(t.Path))
                    {
                        _address.Text = t.Path;
                    }
                    string title = t.Title;
                    if (string.IsNullOrEmpty(title))
                    {
                        title = "多标签文件管理器";
                    }
                    Text = title + " - 多标签文件管理器";
                }
            }
        }

        private void CloseActiveTab()
        {
            ExplorerTab tab = _tabs.ActiveTab;
            if (tab == null)
            {
                return;
            }
            if (tab.Pinned)
            {
                return;
            }
            if (!string.IsNullOrEmpty(tab.Path))
            {
                _closed.Add(tab.Path);
            }
            int index = _tabs.ActiveIndex;
            if (_tabs.Tabs.Count <= 1)
            {
                tab.Host.Navigate(Native.ThisPc);
                tab.Path = Native.ThisPc;
                tab.Title = "此电脑";
                _tabs.Invalidate();
                ShowActiveHost();
                return;
            }
            _tabs.RemoveTab(index);
            ShowActiveHost();
        }

        private void DuplicateActive()
        {
            ExplorerTab tab = _tabs.ActiveTab;
            if (tab == null)
            {
                return;
            }
            OpenTab(tab.Path, tab.Title, true);
        }

        private void CloseOtherTabs()
        {
            ExplorerTab keep = _tabs.ActiveTab;
            if (keep == null)
            {
                return;
            }
            string keepId = keep.Id;
            for (int i = _tabs.Tabs.Count - 1; i >= 0; i--)
            {
                ExplorerTab t = _tabs.Tabs[i];
                if (t.Id == keepId || t.Pinned)
                {
                    continue;
                }
                _tabs.ActiveIndex = i;
                CloseActiveTab();
            }
            for (int i = 0; i < _tabs.Tabs.Count; i++)
            {
                if (_tabs.Tabs[i].Id == keepId)
                {
                    _tabs.ActiveIndex = i;
                    break;
                }
            }
        }

        private void ReopenClosed()
        {
            if (_closed.Count == 0)
            {
                return;
            }
            string path = _closed[_closed.Count - 1];
            _closed.RemoveAt(_closed.Count - 1);
            OpenTab(path, TitleFromPath(path), true);
        }

        private void NavigateAddress()
        {
            string path = _address.Text;
            if (path == null)
            {
                return;
            }
            path = path.Trim();
            if (path.Length == 0)
            {
                return;
            }
            ExplorerTab tab = _tabs.ActiveTab;
            if (tab == null || tab.Host == null)
            {
                OpenTab(path, TitleFromPath(path), true);
                return;
            }
            tab.Host.Navigate(path);
        }

        private void Address_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                NavigateAddress();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Escape)
            {
                ExplorerTab tab = _tabs.ActiveTab;
                if (tab != null)
                {
                    _address.Text = tab.Path;
                }
                _hostPanel.Focus();
                e.Handled = true;
            }
        }

        private void CallHost(HostAction action)
        {
            ExplorerTab tab = _tabs.ActiveTab;
            if (tab != null && tab.Host != null)
            {
                action(tab.Host);
            }
        }

        private delegate void HostAction(ExplorerHost host);

        private static string TitleFromPath(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return "新标签";
            }
            if (string.Equals(path, Native.ThisPc, StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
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

        private void MainForm_DragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effect = DragDropEffects.Copy;
            }
        }

        private void MainForm_DragDrop(object sender, DragEventArgs e)
        {
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null)
            {
                return;
            }
            for (int i = 0; i < files.Length; i++)
            {
                string p = files[i];
                if (Directory.Exists(p))
                {
                    OpenTab(p, TitleFromPath(p), true);
                }
                else if (File.Exists(p))
                {
                    OpenTab(Path.GetDirectoryName(p), TitleFromPath(Path.GetDirectoryName(p)), true);
                }
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            bool ctrl = (keyData & Keys.Control) == Keys.Control;
            bool shift = (keyData & Keys.Shift) == Keys.Shift;
            bool alt = (keyData & Keys.Alt) == Keys.Alt;

            if (ctrl && !alt && key == Keys.T && !shift)
            {
                OpenTab(Native.ThisPc, "此电脑", true);
                return true;
            }
            if (ctrl && shift && key == Keys.K)
            {
                DuplicateActive();
                return true;
            }
            if (ctrl && !alt && key == Keys.W)
            {
                CloseActiveTab();
                return true;
            }
            if (ctrl && shift && key == Keys.T)
            {
                ReopenClosed();
                return true;
            }
            if (ctrl && key == Keys.Tab)
            {
                _tabs.SelectNext(shift);
                return true;
            }
            if (ctrl && !alt && key == Keys.L)
            {
                _address.Focus();
                _address.SelectAll();
                return true;
            }
            if (key == Keys.F4 && !ctrl && !alt)
            {
                _address.Focus();
                _address.SelectAll();
                return true;
            }
            if (key == Keys.F5)
            {
                CallHost(delegate(ExplorerHost h) { h.RefreshView(); });
                return true;
            }
            if (alt && key == Keys.Left)
            {
                CallHost(delegate(ExplorerHost h) { h.GoBack(); });
                return true;
            }
            if (alt && key == Keys.Right)
            {
                CallHost(delegate(ExplorerHost h) { h.GoForward(); });
                return true;
            }
            if (alt && key == Keys.Up)
            {
                CallHost(delegate(ExplorerHost h) { h.GoUp(); });
                return true;
            }
            if (ctrl && !shift && !alt && key >= Keys.D1 && key <= Keys.D8)
            {
                int n = (int)key - (int)Keys.D1;
                if (n < _tabs.Tabs.Count)
                {
                    _tabs.ActiveIndex = n;
                }
                return true;
            }
            if (ctrl && !shift && !alt && key == Keys.D9)
            {
                if (_tabs.Tabs.Count > 0)
                {
                    _tabs.ActiveIndex = _tabs.Tabs.Count - 1;
                }
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_smoke)
            {
                base.OnFormClosing(e);
                return;
            }
            _settings.Tabs.Clear();
            _settings.Pinned.Clear();
            for (int i = 0; i < _tabs.Tabs.Count; i++)
            {
                ExplorerTab t = _tabs.Tabs[i];
                _settings.Tabs.Add(t.Path ?? "");
                _settings.Pinned.Add(t.Pinned);
            }
            _settings.ActiveIndex = _tabs.ActiveIndex;
            _settings.ShowNavPane = _showNavPane;
            if (WindowState == FormWindowState.Maximized)
            {
                _settings.Maximized = true;
                _settings.WindowX = RestoreBounds.X;
                _settings.WindowY = RestoreBounds.Y;
                _settings.WindowW = RestoreBounds.Width;
                _settings.WindowH = RestoreBounds.Height;
            }
            else if (WindowState == FormWindowState.Normal)
            {
                _settings.Maximized = false;
                _settings.WindowX = Left;
                _settings.WindowY = Top;
                _settings.WindowW = Width;
                _settings.WindowH = Height;
            }
            _settings.Save();
            if (_ipc != null)
            {
                _ipc.ReleaseHandle();
            }
            base.OnFormClosing(e);
        }
    }

    internal sealed class IpcNativeWindow : NativeWindow
    {
        public const string Title = "ExplorerTabs.Ipc.v1";
        private readonly MainForm _form;

        public IpcNativeWindow(MainForm form)
        {
            _form = form;
            CreateParams cp = new CreateParams();
            cp.Caption = Title;
            cp.Parent = new IntPtr(Native.HWND_MESSAGE);
            CreateHandle(cp);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_COPYDATA)
            {
                Native.COPYDATASTRUCT cds = (Native.COPYDATASTRUCT)m.GetLParam(typeof(Native.COPYDATASTRUCT));
                if (cds.cbData > 0 && cds.lpData != IntPtr.Zero)
                {
                    string path = System.Runtime.InteropServices.Marshal.PtrToStringUni(cds.lpData, cds.cbData / 2);
                    if (path != null)
                    {
                        path = path.TrimEnd('\0').Trim();
                    }
                    _form.OpenFromIpc(path);
                }
                else
                {
                    _form.OpenFromIpc(null);
                }
                m.Result = new IntPtr(1);
                return;
            }
            base.WndProc(ref m);
        }
    }
}
