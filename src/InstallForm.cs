using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace ExplorerTabs
{
    internal sealed class InstallForm : Form
    {
        public InstallForm()
        {
            bool installed = Setup.IsInstalled();

            Text = Setup.ProductName;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 9f);
            BackColor = Color.White;
            ClientSize = new Size(448, 240);
            try
            {
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch
            {
                Icon = SystemIcons.Application;
            }

            Label body = new Label();
            body.Dock = DockStyle.Fill;
            body.Padding = new Padding(8, 4, 8, 4);
            body.ForeColor = Color.FromArgb(56, 56, 56);
            if (installed)
            {
                body.Text =
                    "页夹已经安装。打开的仍是系统自带的文件资源管理器，窗口上会多一排标签。\n\n" +
                    "安装位置：\n" + Setup.InstallDir();
            }
            else
            {
                body.Text =
                    "页夹给 Windows 文件资源管理器加上浏览器式标签页。\n\n" +
                    "不需要管理员权限。安装后桌面和开始菜单会出现「页夹」，" +
                    "也可以在文件夹上右键「在新标签页中打开」。";
            }

            Panel bar = new Panel();
            bar.Dock = DockStyle.Bottom;
            bar.Height = 52;
            bar.Padding = new Padding(12, 10, 12, 10);
            bar.BackColor = Color.FromArgb(240, 240, 240);

            Button btnClose = MakeButton("关闭", 80);
            btnClose.DialogResult = DialogResult.Cancel;
            btnClose.Anchor = AnchorStyles.Top | AnchorStyles.Right;

            Button btnPrimary = MakeButton(installed ? "打开" : "安装", 88);
            btnPrimary.Anchor = AnchorStyles.Top | AnchorStyles.Right;

            Button btnUninstall = MakeButton("卸载", 80);
            btnUninstall.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            btnUninstall.Visible = installed;

            bar.Resize += delegate
            {
                int y = (bar.ClientSize.Height - btnClose.Height) / 2;
                btnClose.Location = new Point(bar.ClientSize.Width - bar.Padding.Right - btnClose.Width, y);
                btnPrimary.Location = new Point(btnClose.Left - 8 - btnPrimary.Width, y);
                btnUninstall.Location = new Point(bar.Padding.Left, y);
            };

            if (installed)
            {
                btnPrimary.Click += delegate { OpenApp(); };
                btnUninstall.Click += delegate { DoUninstall(); };
            }
            else
            {
                btnPrimary.Click += delegate { DoInstall(btnPrimary); };
            }

            bar.Controls.Add(btnUninstall);
            bar.Controls.Add(btnPrimary);
            bar.Controls.Add(btnClose);

            Panel content = new Panel();
            content.Dock = DockStyle.Fill;
            content.Padding = new Padding(16, 16, 16, 8);
            content.Controls.Add(body);

            Controls.Add(content);
            Controls.Add(bar);
            AcceptButton = btnPrimary;
            CancelButton = btnClose;
        }

        private static Button MakeButton(string text, int width)
        {
            Button b = new Button();
            b.Text = text;
            b.Size = new Size(width, 28);
            b.FlatStyle = FlatStyle.System;
            b.UseVisualStyleBackColor = true;
            return b;
        }

        private void DoInstall(Button btn)
        {
            btn.Enabled = false;
            try
            {
                Setup.Install(true);
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                btn.Enabled = true;
                MessageBox.Show(this, "安装失败：\n" + ex.Message, Setup.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OpenApp()
        {
            try
            {
                Process.Start(Setup.InstallExe(), "/launch");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, Setup.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            DialogResult = DialogResult.OK;
            Close();
        }

        private void DoUninstall()
        {
            try
            {
                Setup.Uninstall(false);
                DialogResult = DialogResult.Abort;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "卸载失败：\n" + ex.Message, Setup.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
