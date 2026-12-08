using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ExplorerTabs
{
    public sealed class ExplorerTab
    {
        public string Id;
        public string Title;
        public string Path;
        public bool Pinned;
        public Rectangle Bounds;
        public Rectangle CloseBounds;
    }

    public sealed class TabStrip : Control
    {
        private readonly List<ExplorerTab> _tabs = new List<ExplorerTab>();
        private int _active = -1;
        private int _hot = -1;
        private int _hotClose = -1;
        private int _dragIndex = -1;
        private Point _dragStart;
        private bool _dragging;

        public event EventHandler ActiveTabChanged;
        public event EventHandler NewTabClicked;
        public event EventHandler CloseTabClicked;
        public event EventHandler DuplicateClicked;
        public event EventHandler CloseOthersClicked;
        public event EventHandler MergeAllWindowsClicked;
        public event EventHandler TabsReordered;

        public TabStrip()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Height = 34;
            BackColor = Color.FromArgb(243, 243, 243);
            Font = new Font("Segoe UI", 9f);
            DoubleBuffered = true;
        }

        public IList<ExplorerTab> Tabs
        {
            get { return _tabs; }
        }

        public int ActiveIndex
        {
            get { return _active; }
            set
            {
                if (value < 0 || value >= _tabs.Count)
                {
                    return;
                }
                if (_active == value)
                {
                    return;
                }
                _active = value;
                Invalidate();
                if (ActiveTabChanged != null)
                {
                    ActiveTabChanged(this, EventArgs.Empty);
                }
            }
        }

        public void ForceActiveIndex(int value)
        {
            if (value < 0 || value >= _tabs.Count)
            {
                return;
            }
            _active = value;
            Invalidate();
            Update();
            if (ActiveTabChanged != null)
            {
                ActiveTabChanged(this, EventArgs.Empty);
            }
        }

        public ExplorerTab ActiveTab
        {
            get
            {
                if (_active >= 0 && _active < _tabs.Count)
                {
                    return _tabs[_active];
                }
                return null;
            }
        }

        public ExplorerTab AddTab(string path, string title, bool activate)
        {
            ExplorerTab tab = new ExplorerTab();
            tab.Id = Guid.NewGuid().ToString("N");
            tab.Path = path;
            tab.Title = string.IsNullOrEmpty(title) ? "新标签" : title;
            tab.Pinned = false;
            _tabs.Add(tab);
            LayoutTabs();
            if (activate || _active < 0)
            {
                ActiveIndex = _tabs.Count - 1;
            }
            else
            {
                Invalidate();
            }
            return tab;
        }

        public void RemoveTab(int index)
        {
            if (index < 0 || index >= _tabs.Count)
            {
                return;
            }
            _tabs.RemoveAt(index);
            if (_tabs.Count == 0)
            {
                _active = -1;
            }
            else if (_active >= _tabs.Count)
            {
                _active = _tabs.Count - 1;
            }
            else if (_active > index)
            {
                _active = _active - 1;
            }
            // Keep hover/drag indices in sync — stale _hotClose caused
            // IndexOutOfRange in DrawTab after closing a tab (esp. post-merge).
            _hot = AdjustIndexAfterRemove(_hot, index);
            _hotClose = AdjustIndexAfterRemove(_hotClose, index);
            if (_dragIndex == index)
            {
                _dragIndex = -1;
                _dragging = false;
            }
            else
            {
                _dragIndex = AdjustIndexAfterRemove(_dragIndex, index);
            }
            LayoutTabs();
            Invalidate();
            if (_active >= 0 && ActiveTabChanged != null)
            {
                ActiveTabChanged(this, EventArgs.Empty);
            }
        }

        private int AdjustIndexAfterRemove(int current, int removed)
        {
            if (current < 0)
            {
                return -1;
            }
            if (current == removed)
            {
                return -1;
            }
            if (current > removed)
            {
                current = current - 1;
            }
            if (current < 0 || current >= _tabs.Count)
            {
                return -1;
            }
            return current;
        }

        public void SelectNext(bool reverse)
        {
            if (_tabs.Count == 0)
            {
                return;
            }
            int next;
            if (reverse)
            {
                next = (_active - 1 + _tabs.Count) % _tabs.Count;
            }
            else
            {
                next = (_active + 1) % _tabs.Count;
            }
            ActiveIndex = next;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutTabs();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            using (Pen border = new Pen(Color.FromArgb(218, 218, 218)))
            {
                g.DrawLine(border, 0, Height - 1, Width, Height - 1);
            }

            for (int i = 0; i < _tabs.Count; i++)
            {
                DrawTab(g, _tabs[i], i == _active, i == _hot);
            }

            Rectangle plus = PlusBounds();
            bool plusHot = plus.Contains(PointToClient(Cursor.Position));
            Color plusBg = plusHot ? Color.FromArgb(225, 225, 225) : Color.Transparent;
            using (SolidBrush b = new SolidBrush(plusBg))
            {
                g.FillRectangle(b, plus);
            }
            using (Pen p = new Pen(Color.FromArgb(80, 80, 80), 1.5f))
            {
                int cx = plus.X + plus.Width / 2;
                int cy = plus.Y + plus.Height / 2;
                g.DrawLine(p, cx - 5, cy, cx + 5, cy);
                g.DrawLine(p, cx, cy - 5, cx, cy + 5);
            }
        }

        private void DrawTab(Graphics g, ExplorerTab tab, bool active, bool hot)
        {
            Rectangle r = tab.Bounds;
            if (r.Width <= 0)
            {
                return;
            }
            Color bg;
            if (active)
            {
                bg = Color.White;
            }
            else if (hot)
            {
                bg = Color.FromArgb(232, 232, 232);
            }
            else
            {
                bg = Color.FromArgb(243, 243, 243);
            }
            using (SolidBrush b = new SolidBrush(bg))
            {
                g.FillRectangle(b, r);
            }
            if (active)
            {
                using (Pen accent = new Pen(Color.FromArgb(0, 120, 215), 2f))
                {
                    g.DrawLine(accent, r.Left, r.Bottom - 2, r.Right, r.Bottom - 2);
                }
            }
            using (Pen edge = new Pen(Color.FromArgb(218, 218, 218)))
            {
                g.DrawLine(edge, r.Right - 1, r.Top + 6, r.Right - 1, r.Bottom - 6);
            }

            int textRight = r.Right - (tab.Pinned ? 8 : 22);
            Rectangle textRect = new Rectangle(r.X + 10, r.Y, Math.Max(0, textRight - r.X - 10), r.Height);
            TextFormatFlags flags = TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix;
            Color textColor = active ? Color.FromArgb(32, 32, 32) : Color.FromArgb(80, 80, 80);
            string title = tab.Title;
            if (tab.Pinned)
            {
                title = "📌 " + title;
            }
            TextRenderer.DrawText(g, title, Font, textRect, textColor, flags);

            if (!tab.Pinned)
            {
                Rectangle c = tab.CloseBounds;
                bool closeHot = _hotClose >= 0 && _hotClose < _tabs.Count && object.ReferenceEquals(_tabs[_hotClose], tab);
                if (closeHot)
                {
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(220, 220, 220)))
                    {
                        g.FillEllipse(b, c);
                    }
                }
                using (Pen p = new Pen(Color.FromArgb(90, 90, 90), 1.4f))
                {
                    int pad = 4;
                    g.DrawLine(p, c.Left + pad, c.Top + pad, c.Right - pad, c.Bottom - pad);
                    g.DrawLine(p, c.Right - pad, c.Top + pad, c.Left + pad, c.Bottom - pad);
                }
            }
        }

        private void LayoutTabs()
        {
            int plusW = 28;
            int pad = 4;
            int available = Math.Max(0, Width - plusW - pad * 2);
            int n = Math.Max(1, _tabs.Count);
            int w = available / n;
            if (w > 180)
            {
                w = 180;
            }
            if (w < 72)
            {
                w = 72;
            }
            int x = pad;
            for (int i = 0; i < _tabs.Count; i++)
            {
                ExplorerTab tab = _tabs[i];
                tab.Bounds = new Rectangle(x, 2, w, Height - 3);
                tab.CloseBounds = new Rectangle(tab.Bounds.Right - 20, tab.Bounds.Top + (tab.Bounds.Height - 14) / 2, 14, 14);
                x += w;
            }
        }

        private Rectangle PlusBounds()
        {
            int x = 4;
            if (_tabs.Count > 0)
            {
                x = _tabs[_tabs.Count - 1].Bounds.Right + 2;
            }
            return new Rectangle(x, 6, 22, Height - 12);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int hot = HitTab(e.Location);
            int hotClose = HitClose(e.Location);
            if (hot != _hot || hotClose != _hotClose)
            {
                _hot = hot;
                _hotClose = hotClose;
                Invalidate();
            }
            if (_dragging && _dragIndex >= 0 && _tabs.Count > 1)
            {
                int over = HitTab(e.Location);
                if (over >= 0 && over != _dragIndex)
                {
                    ExplorerTab item = _tabs[_dragIndex];
                    _tabs.RemoveAt(_dragIndex);
                    _tabs.Insert(over, item);
                    if (_active == _dragIndex)
                    {
                        _active = over;
                    }
                    else
                    {
                        if (_dragIndex < _active && over >= _active)
                        {
                            _active--;
                        }
                        else if (_dragIndex > _active && over <= _active)
                        {
                            _active++;
                        }
                    }
                    _dragIndex = over;
                    LayoutTabs();
                    Invalidate();
                    if (TabsReordered != null)
                    {
                        TabsReordered(this, EventArgs.Empty);
                    }
                }
            }
            else if (_dragIndex >= 0 && !_dragging)
            {
                int dx = Math.Abs(e.X - _dragStart.X);
                int dy = Math.Abs(e.Y - _dragStart.Y);
                if (dx > 4 || dy > 4)
                {
                    _dragging = true;
                }
            }
            Cursor = PlusBounds().Contains(e.Location) ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hot = -1;
            _hotClose = -1;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (PlusBounds().Contains(e.Location))
            {
                if (e.Button == MouseButtons.Left && NewTabClicked != null)
                {
                    NewTabClicked(this, EventArgs.Empty);
                }
                return;
            }
            int index = HitTab(e.Location);
            if (e.Button == MouseButtons.Right)
            {
                if (index >= 0)
                {
                    ActiveIndex = index;
                    ShowMenu(index, e.Location);
                }
                else
                {
                    ShowBarMenu(e.Location);
                }
                return;
            }
            if (index < 0)
            {
                return;
            }
            if (e.Button == MouseButtons.Middle)
            {
                RequestClose(index);
                return;
            }
            if (e.Button == MouseButtons.Left)
            {
                if (HitClose(e.Location) == index)
                {
                    RequestClose(index);
                    return;
                }
                ActiveIndex = index;
                _dragIndex = index;
                _dragStart = e.Location;
                _dragging = false;
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _dragIndex = -1;
            _dragging = false;
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (HitTab(e.Location) < 0 && NewTabClicked != null)
            {
                NewTabClicked(this, EventArgs.Empty);
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            SelectNext(e.Delta < 0);
        }

        private void ShowMenu(int index, Point location)
        {
            ExplorerTab tab = _tabs[index];
            ContextMenuStrip menu = new ContextMenuStrip();
            string tabId = tab.Id;
            menu.Items.Add("关闭标签", null, delegate { RequestCloseById(tabId); });
            menu.Items.Add("关闭其他标签", null, delegate
            {
                ActiveIndex = index;
                if (CloseOthersClicked != null)
                {
                    CloseOthersClicked(this, EventArgs.Empty);
                }
            });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(tab.Pinned ? "取消固定" : "固定标签", null, delegate
            {
                tab.Pinned = !tab.Pinned;
                Invalidate();
            });
            menu.Items.Add("复制路径", null, delegate
            {
                if (!string.IsNullOrEmpty(tab.Path))
                {
                    Clipboard.SetText(tab.Path);
                }
            });
            menu.Items.Add("复制标签", null, delegate
            {
                ActiveIndex = index;
                if (DuplicateClicked != null)
                {
                    DuplicateClicked(this, EventArgs.Empty);
                }
            });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("合并所有窗口", null, delegate
            {
                if (MergeAllWindowsClicked != null)
                {
                    MergeAllWindowsClicked(this, EventArgs.Empty);
                }
            });
            AppendExtensionsMenu(menu);
            menu.Show(this, location);
        }

        private void ShowBarMenu(Point location)
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add("新建标签", null, delegate
            {
                if (NewTabClicked != null)
                {
                    NewTabClicked(this, EventArgs.Empty);
                }
            });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("合并所有窗口", null, delegate
            {
                if (MergeAllWindowsClicked != null)
                {
                    MergeAllWindowsClicked(this, EventArgs.Empty);
                }
            });
            AppendExtensionsMenu(menu);
            menu.Show(this, location);
        }

        private static void AppendExtensionsMenu(ContextMenuStrip menu)
        {
            menu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem ext = new ToolStripMenuItem("扩展功能");
            ToolStripMenuItem copyAsPath = new ToolStripMenuItem("复制为路径");
            copyAsPath.Checked = ShellExtensions.IsCopyAsPathEnabled();
            copyAsPath.Click += delegate
            {
                try
                {
                    ShellExtensions.ToggleCopyAsPath();
                    copyAsPath.Checked = ShellExtensions.IsCopyAsPathEnabled();
                }
                catch
                {
                }
            };
            ext.DropDownItems.Add(copyAsPath);
            menu.Items.Add(ext);
        }

        private void RequestCloseById(string tabId)
        {
            if (string.IsNullOrEmpty(tabId))
            {
                return;
            }
            for (int i = 0; i < _tabs.Count; i++)
            {
                if (_tabs[i].Id == tabId)
                {
                    RequestClose(i);
                    return;
                }
            }
        }

        private void RequestClose(int index)
        {
            if (index < 0 || index >= _tabs.Count)
            {
                return;
            }
            if (_tabs[index].Pinned)
            {
                return;
            }
            // Select the tab being closed so CloseTabClicked/CloseActiveTab
            // operate on a known-good ActiveIndex, then clear hover state first
            // so paint cannot index a removed slot.
            _hot = -1;
            _hotClose = -1;
            if (_active != index)
            {
                ActiveIndex = index;
            }
            if (CloseTabClicked != null)
            {
                CloseTabClicked(this, EventArgs.Empty);
            }
            else
            {
                RemoveTab(index);
            }
        }

        private int HitTab(Point p)
        {
            for (int i = 0; i < _tabs.Count; i++)
            {
                if (_tabs[i].Bounds.Contains(p))
                {
                    return i;
                }
            }
            return -1;
        }

        private int HitClose(Point p)
        {
            for (int i = 0; i < _tabs.Count; i++)
            {
                if (!_tabs[i].Pinned && _tabs[i].CloseBounds.Contains(p))
                {
                    return i;
                }
            }
            return -1;
        }
    }
}
