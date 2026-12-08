using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ExplorerTabs
{
    internal static class Program
    {
        private const string MutexName = "Local\\ExplorerTabs.Plugin.v2";
        public const string IpcTitle = "ExplorerTabs.Plugin.Ipc.v2";
        public const string LaunchToken = "*LAUNCH*";

        [STAThread]
        private static void Main(string[] args)
        {
            string command = FirstArg(args);
            bool silent = HasArg(args, "/silent") || HasArg(args, "--silent") || HasArg(args, "/S");

            if (string.IsNullOrEmpty(command))
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                if (!Setup.IsRunningFromInstallDir() || !Setup.IsInstalled())
                {
                    using (InstallForm form = new InstallForm())
                    {
                        form.ShowDialog();
                    }
                    return;
                }
                command = "/launch";
            }

            if (IsCmd(command, "/setup") || IsCmd(command, "/install") || IsCmd(command, "--install"))
            {
                Application.EnableVisualStyles();
                try
                {
                    Setup.Install(silent);
                }
                catch (Exception ex)
                {
                    if (!silent)
                    {
                        MessageBox.Show("安装失败：\n" + ex.Message, Setup.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                    Environment.ExitCode = 1;
                }
                return;
            }
            if (IsCmd(command, "/uninst") || IsCmd(command, "/uninstall") || IsCmd(command, "--uninstall"))
            {
                Application.EnableVisualStyles();
                try
                {
                    Setup.Uninstall(silent);
                }
                catch (Exception ex)
                {
                    if (!silent)
                    {
                        MessageBox.Show("卸载失败：\n" + ex.Message, Setup.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                    Environment.ExitCode = 1;
                }
                return;
            }

            string openPath = null;
            bool trayOnly = IsCmd(command, "/tray");
            bool launchExplorer = IsCmd(command, "/launch") || string.IsNullOrEmpty(command);
            if (IsCmd(command, "/tab") || IsCmd(command, "/newtab"))
            {
                launchExplorer = false;
                if (args.Length >= 2)
                {
                    openPath = args[1].Trim('"');
                }
            }
            else if (!string.IsNullOrEmpty(command) && !command.StartsWith("/", StringComparison.Ordinal) && !command.StartsWith("--", StringComparison.Ordinal))
            {
                launchExplorer = false;
                openPath = command.Trim('"');
            }

            bool created;
            using (Mutex mutex = new Mutex(true, MutexName, out created))
            {
                if (!created)
                {
                    bool sent = false;
                    if (!string.IsNullOrEmpty(openPath))
                    {
                        sent = SendToExisting(openPath);
                    }
                    else if (launchExplorer && !trayOnly)
                    {
                        sent = SendToExisting(LaunchToken);
                    }
                    if (!sent && launchExplorer && !trayOnly)
                    {
                        OpenFolderWindow();
                    }
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new PluginAppContext(openPath, launchExplorer && !trayOnly));
            }
        }

        private static string FirstArg(string[] args)
        {
            if (args == null || args.Length == 0)
            {
                return null;
            }
            return args[0];
        }

        private static bool IsCmd(string command, string name)
        {
            return string.Equals(command, name, StringComparison.OrdinalIgnoreCase);
        }

        private static bool HasArg(string[] args, string name)
        {
            if (args == null)
            {
                return false;
            }
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool SendToExisting(string path)
        {
            IntPtr hwnd = Win32.FindWindow(null, IpcTitle);
            if (hwnd == IntPtr.Zero)
            {
                Thread.Sleep(200);
                hwnd = Win32.FindWindow(null, IpcTitle);
            }
            if (hwnd == IntPtr.Zero)
            {
                return false;
            }
            string payload = path ?? "";
            byte[] bytes = Encoding.Unicode.GetBytes(payload + "\0");
            GCHandle handle = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            try
            {
                Win32.COPYDATASTRUCT cds = new Win32.COPYDATASTRUCT();
                cds.dwData = new IntPtr(1);
                cds.cbData = bytes.Length;
                cds.lpData = handle.AddrOfPinnedObject();
                Win32.SendMessage(hwnd, Win32.WM_COPYDATA, IntPtr.Zero, ref cds);
            }
            finally
            {
                handle.Free();
            }
            return true;
        }

        public static void OpenFolderWindow()
        {
            try
            {
                System.Diagnostics.Process.Start("explorer.exe", "/n,");
            }
            catch
            {
                try
                {
                    System.Diagnostics.Process.Start("explorer.exe", "shell:MyComputerFolder");
                }
                catch
                {
                }
            }
        }
    }

    internal sealed class PluginAppContext : ApplicationContext
    {
        private readonly Attacher _attacher;
        private readonly NotifyIcon _tray;
        private readonly IpcWindow _ipc;

        public PluginAppContext(string initialPath, bool launchExplorer)
        {
            try
            {
                Setup.RepairRegistration();
            }
            catch
            {
            }
            _attacher = new Attacher();
            _ipc = new IpcWindow(this);

            _tray = new NotifyIcon();
            try
            {
                _tray.Icon = LoadTrayIcon();
            }
            catch
            {
                try
                {
                    _tray.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                }
                catch
                {
                    _tray.Icon = SystemIcons.Application;
                }
            }
            _tray.Text = Setup.ProductName;
            _tray.Visible = true;
                        ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add("打开资源管理器", null, delegate { OpenExplorerWindow(); });
            menu.Items.Add("重新扫描窗口", null, delegate { _attacher.Scan(true); });
            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem extMenu = new ToolStripMenuItem("扩展功能");
            ToolStripMenuItem copyAsPathItem = new ToolStripMenuItem("复制为路径");
            copyAsPathItem.Click += delegate
            {
                try
                {
                    ShellExtensions.ToggleCopyAsPath();
                    copyAsPathItem.Checked = ShellExtensions.IsCopyAsPathEnabled();
                }
                catch (Exception ex)
                {
                    MessageBox.Show("切换扩展失败：\n" + ex.Message, Setup.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            };
            extMenu.DropDownItems.Add(copyAsPathItem);
            menu.Items.Add(extMenu);
            menu.Opening += delegate
            {
                copyAsPathItem.Checked = ShellExtensions.IsCopyAsPathEnabled();
            };

            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("卸载插件", null, delegate
            {
                try
                {
                    Setup.Uninstall(false);
                    ExitThread();
                }
                catch (Exception ex)
                {
                    MessageBox.Show("卸载失败：\n" + ex.Message, Setup.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            });
            menu.Items.Add("退出插件（不卸载）", null, delegate { ExitThread(); });
            _tray.ContextMenuStrip = menu;
            _tray.DoubleClick += delegate { OpenExplorerWindow(); };

            if (!string.IsNullOrEmpty(initialPath))
            {
                System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
                t.Interval = 600;
                t.Tick += delegate
                {
                    t.Stop();
                    t.Dispose();
                    _attacher.OpenPath(initialPath);
                };
                t.Start();
            }
            else if (launchExplorer)
            {
                OpenExplorerWindow();
            }
        }

        public void HandleIpc(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                _attacher.Scan(true);
                return;
            }
            if (string.Equals(path, Program.LaunchToken, StringComparison.Ordinal))
            {
                OpenExplorerWindow();
                return;
            }
            _attacher.OpenPath(path);
        }

        private void OpenExplorerWindow()
        {
            Program.OpenFolderWindow();
            int n = 0;
            System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
            t.Interval = 250;
            t.Tick += delegate
            {
                n++;
                _attacher.Scan(true);
                if (n >= 10)
                {
                    t.Stop();
                    t.Dispose();
                }
            };
            t.Start();
        }


        private static Icon LoadTrayIcon()
        {
            string dir = Path.GetDirectoryName(Application.ExecutablePath) ?? "";
            string[] candidates = new string[]
            {
                Path.Combine(dir, "tray.ico"),
                Path.Combine(dir, "pack", "tray.ico"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tray.ico")
            };
            for (int i = 0; i < candidates.Length; i++)
            {
                if (File.Exists(candidates[i]))
                {
                    // Prefer a larger source so the tray glyph stays bold after system downscale.
                    int wh = SystemInformation.SmallIconSize.Width;
                    if (wh < 24)
                    {
                        wh = 32;
                    }
                    using (Icon fileIcon = new Icon(candidates[i], 256, 256))
                    using (Icon sized = new Icon(fileIcon, wh, wh))
                    {
                        return (Icon)sized.Clone();
                    }
                }
            }
            Icon exeIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            if (exeIcon != null)
            {
                return exeIcon;
            }
            return SystemIcons.Application;
        }

        protected override void ExitThreadCore()
        {
            try
            {
                _attacher.Dispose();
            }
            catch
            {
            }
            try
            {
                _tray.Visible = false;
                _tray.Dispose();
            }
            catch
            {
            }
            try
            {
                _ipc.ReleaseHandle();
            }
            catch
            {
            }
            base.ExitThreadCore();
        }
    }

    internal sealed class IpcWindow : NativeWindow
    {
        private readonly PluginAppContext _app;

        public IpcWindow(PluginAppContext app)
        {
            _app = app;
            CreateParams cp = new CreateParams();
            cp.Caption = Program.IpcTitle;
            cp.Parent = new IntPtr(Win32.HWND_MESSAGE);
            CreateHandle(cp);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Win32.WM_COPYDATA)
            {
                Win32.COPYDATASTRUCT cds = (Win32.COPYDATASTRUCT)m.GetLParam(typeof(Win32.COPYDATASTRUCT));
                string path = "";
                if (cds.cbData > 0 && cds.lpData != IntPtr.Zero)
                {
                    path = Marshal.PtrToStringUni(cds.lpData, cds.cbData / 2);
                    if (path != null)
                    {
                        path = path.TrimEnd('\0').Trim();
                    }
                }
                _app.HandleIpc(path);
                m.Result = new IntPtr(1);
                return;
            }
            base.WndProc(ref m);
        }
    }
}
