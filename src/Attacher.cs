using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace ExplorerTabs
{
    internal sealed class Attacher : IDisposable
    {
        private readonly Dictionary<long, ExplorerSession> _sessions = new Dictionary<long, ExplorerSession>();
        private readonly Timer _scanTimer;
        private readonly Win32.WinEventDelegate _hookProc;
        private IntPtr _hookCreate;
        private IntPtr _hookLoc;
        private IntPtr _hookMin;
        private IntPtr _hookMoveSize;
        private bool _busy;

        public Attacher()
        {
            _hookProc = OnWinEvent;
            _hookCreate = Win32.SetWinEventHook(Win32.EVENT_OBJECT_CREATE, Win32.EVENT_OBJECT_SHOW, IntPtr.Zero, _hookProc, 0, 0, Win32.WINEVENT_OUTOFCONTEXT);
            _hookLoc = Win32.SetWinEventHook(Win32.EVENT_OBJECT_LOCATIONCHANGE, Win32.EVENT_OBJECT_LOCATIONCHANGE, IntPtr.Zero, _hookProc, 0, 0, Win32.WINEVENT_OUTOFCONTEXT);
            _hookMin = Win32.SetWinEventHook(Win32.EVENT_SYSTEM_MINIMIZEEND, Win32.EVENT_SYSTEM_MINIMIZEEND, IntPtr.Zero, _hookProc, 0, 0, Win32.WINEVENT_OUTOFCONTEXT);
            _hookMoveSize = Win32.SetWinEventHook(Win32.EVENT_SYSTEM_MOVESIZEEND, Win32.EVENT_SYSTEM_MOVESIZEEND, IntPtr.Zero, _hookProc, 0, 0, Win32.WINEVENT_OUTOFCONTEXT);
            ExplorerSession.MergeAllHandler = MergeAllInto;
            _scanTimer = new Timer();
            _scanTimer.Interval = 800;
            _scanTimer.Tick += delegate { Scan(false); };
            _scanTimer.Start();
            Scan(true);
        }

        public void OpenPath(string path)
        {
            Scan(true);
            ExplorerSession session = FindTargetSession();
            if (session == null)
            {
                try
                {
                    System.Diagnostics.Process.Start("explorer.exe", "\"" + path + "\"");
                }
                catch
                {
                }
                return;
            }
            // Defer like +: shell context menu / IPC runs while Explorer is busy dismissing the menu.
            session.OpenTabDeferred(path, ExplorerBridge.TitleFromPath(path));
        }

        private ExplorerSession FindTargetSession()
        {
            IntPtr fg = Win32.GetForegroundWindow();
            if (fg != IntPtr.Zero)
            {
                IntPtr root = Win32.GetAncestor(fg, Win32.GA_ROOT);
                if (root == IntPtr.Zero)
                {
                    root = fg;
                }
                ExplorerSession match;
                if (_sessions.TryGetValue(root.ToInt64(), out match) && match != null)
                {
                    return match;
                }
                if (_sessions.TryGetValue(fg.ToInt64(), out match) && match != null)
                {
                    return match;
                }
                Dictionary<long, ExplorerSession>.Enumerator it = _sessions.GetEnumerator();
                while (it.MoveNext())
                {
                    IntPtr hwnd = it.Current.Value.ExplorerHwnd;
                    if (hwnd == fg || hwnd == root)
                    {
                        return it.Current.Value;
                    }
                }
            }
            Dictionary<long, ExplorerSession>.Enumerator en = _sessions.GetEnumerator();
            if (en.MoveNext())
            {
                return en.Current.Value;
            }
            return null;
        }

        public void Scan(bool relayout)
        {
            if (_busy)
            {
                return;
            }
            _busy = true;
            try
            {
                List<long> live = new List<long>();
                Win32.EnumWindows(delegate(IntPtr hwnd, IntPtr lParam)
                {
                    if (!Win32.IsExplorerWindow(hwnd))
                    {
                        return true;
                    }
                    long key = hwnd.ToInt64();
                    live.Add(key);
                    if (!_sessions.ContainsKey(key))
                    {
                        try
                        {
                            _sessions[key] = new ExplorerSession(hwnd);
                        }
                        catch
                        {
                        }
                    }
                    else
                    {
                        try
                        {
                            if (relayout)
                            {
                                _sessions[key].RequestLayout(true);
                            }
                            else
                            {
                                // Tick is cheap: layouts only on placement change or overlap.
                                _sessions[key].Tick();
                            }
                        }
                        catch
                        {
                        }
                    }
                    return true;
                }, IntPtr.Zero);

                List<long> dead = new List<long>();
                Dictionary<long, ExplorerSession>.Enumerator it = _sessions.GetEnumerator();
                while (it.MoveNext())
                {
                    if (live.IndexOf(it.Current.Key) < 0 || !Win32.IsWindow(new IntPtr(it.Current.Key)))
                    {
                        dead.Add(it.Current.Key);
                    }
                }
                for (int i = 0; i < dead.Count; i++)
                {
                    try
                    {
                        _sessions[dead[i]].Dispose();
                    }
                    catch
                    {
                    }
                    _sessions.Remove(dead[i]);
                }
            }
            finally
            {
                _busy = false;
            }
        }

        public void Dispose()
        {
            if (object.ReferenceEquals(ExplorerSession.MergeAllHandler, (Action<ExplorerSession>)MergeAllInto))
            {
                ExplorerSession.MergeAllHandler = null;
            }
            _scanTimer.Stop();
            _scanTimer.Dispose();
            if (_hookCreate != IntPtr.Zero)
            {
                Win32.UnhookWinEvent(_hookCreate);
            }
            if (_hookLoc != IntPtr.Zero)
            {
                Win32.UnhookWinEvent(_hookLoc);
            }
            if (_hookMin != IntPtr.Zero)
            {
                Win32.UnhookWinEvent(_hookMin);
            }
            if (_hookMoveSize != IntPtr.Zero)
            {
                Win32.UnhookWinEvent(_hookMoveSize);
            }
            Dictionary<long, ExplorerSession>.Enumerator it = _sessions.GetEnumerator();
            while (it.MoveNext())
            {
                try
                {
                    it.Current.Value.Dispose();
                }
                catch
                {
                }
            }
            _sessions.Clear();
        }

        private void MergeAllInto(ExplorerSession target)
        {
            if (target == null)
            {
                return;
            }
            IntPtr targetHwnd = target.ExplorerHwnd;
            List<string> addPaths = new List<string>();
            List<string> addTitles = new List<string>();
            List<IntPtr> closeHwnds = new List<IntPtr>();
            List<long> removeKeys = new List<long>();

            Dictionary<long, ExplorerSession>.Enumerator it = _sessions.GetEnumerator();
            while (it.MoveNext())
            {
                ExplorerSession other = it.Current.Value;
                if (other == null || object.ReferenceEquals(other, target))
                {
                    continue;
                }
                IntPtr hwnd = other.ExplorerHwnd;
                if (hwnd == IntPtr.Zero || hwnd == targetHwnd)
                {
                    continue;
                }
                List<string> paths = new List<string>();
                List<string> titles = new List<string>();
                try
                {
                    other.CollectTabLocations(paths, titles);
                }
                catch
                {
                }
                for (int i = 0; i < paths.Count; i++)
                {
                    string path = paths[i];
                    string title = i < titles.Count ? titles[i] : ExplorerBridge.TitleFromPath(path);
                    if (string.IsNullOrEmpty(path))
                    {
                        continue;
                    }
                    if (target.HasTabPath(path))
                    {
                        continue;
                    }
                    bool already = false;
                    for (int j = 0; j < addPaths.Count; j++)
                    {
                        if (ExplorerBridge.SameFolder(addPaths[j], path))
                        {
                            already = true;
                            break;
                        }
                    }
                    if (already)
                    {
                        continue;
                    }
                    addPaths.Add(path);
                    addTitles.Add(title);
                }
                closeHwnds.Add(hwnd);
                removeKeys.Add(it.Current.Key);
            }

            // Also pick up Explorer windows not yet attached as sessions.
            try
            {
                List<ExplorerWindow> windows = ExplorerBridge.GetWindows();
                for (int i = 0; i < windows.Count; i++)
                {
                    ExplorerWindow ew = windows[i];
                    if (ew == null || ew.Hwnd == IntPtr.Zero || ew.Hwnd == targetHwnd)
                    {
                        continue;
                    }
                    bool known = false;
                    for (int c = 0; c < closeHwnds.Count; c++)
                    {
                        if (closeHwnds[c] == ew.Hwnd)
                        {
                            known = true;
                            break;
                        }
                    }
                    if (known)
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
                    if (string.IsNullOrEmpty(path))
                    {
                        path = "shell:MyComputerFolder";
                    }
                    string title = string.IsNullOrEmpty(ew.LocationName) ? ExplorerBridge.TitleFromPath(path) : ew.LocationName;
                    if (!target.HasTabPath(path))
                    {
                        bool already = false;
                        for (int j = 0; j < addPaths.Count; j++)
                        {
                            if (ExplorerBridge.SameFolder(addPaths[j], path))
                            {
                                already = true;
                                break;
                            }
                        }
                        if (!already)
                        {
                            addPaths.Add(path);
                            addTitles.Add(title);
                        }
                    }
                    closeHwnds.Add(ew.Hwnd);
                }
            }
            catch
            {
            }

            for (int i = 0; i < addPaths.Count; i++)
            {
                try
                {
                    target.OpenTab(addPaths[i], addTitles[i], false);
                }
                catch
                {
                }
            }

            for (int i = 0; i < removeKeys.Count; i++)
            {
                long key = removeKeys[i];
                ExplorerSession session;
                if (_sessions.TryGetValue(key, out session))
                {
                    try
                    {
                        session.Dispose();
                    }
                    catch
                    {
                    }
                    _sessions.Remove(key);
                }
            }

            for (int i = 0; i < closeHwnds.Count; i++)
            {
                ExplorerSession.CloseExplorerHwnd(closeHwnds[i]);
            }
        }

        private ExplorerSession FindSessionFromHwnd(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero)
            {
                return null;
            }
            ExplorerSession session;
            if (_sessions.TryGetValue(hwnd.ToInt64(), out session))
            {
                return session;
            }
            IntPtr root = Win32.GetAncestor(hwnd, Win32.GA_ROOT);
            if (root != IntPtr.Zero && root != hwnd && _sessions.TryGetValue(root.ToInt64(), out session))
            {
                return session;
            }
            return null;
        }

        private void Relayout(IntPtr hwnd, bool force)
        {
            ExplorerSession session = FindSessionFromHwnd(hwnd);
            if (session == null)
            {
                return;
            }
            try
            {
                if (force)
                {
                    session.RequestLayout(true);
                }
                else
                {
                    session.Tick();
                }
            }
            catch
            {
            }
        }

        private void OnWinEvent(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
        {
            if (idObject != Win32.OBJID_WINDOW)
            {
                return;
            }
            try
            {
                // Size/show/placement only — never react to ShellTab/DUIView/DefView LOCATIONCHANGE
                // (those fire on scroll/nav and caused MoveWindow paint corruption / ghosting).
                if (eventType == Win32.EVENT_SYSTEM_MINIMIZEEND || eventType == Win32.EVENT_SYSTEM_MOVESIZEEND)
                {
                    if (Win32.IsExplorerWindow(hwnd) || FindSessionFromHwnd(hwnd) != null)
                    {
                        Relayout(hwnd, true);
                    }
                    return;
                }

                if (!Win32.IsExplorerWindow(hwnd))
                {
                    return;
                }

                if (eventType == Win32.EVENT_OBJECT_CREATE || eventType == Win32.EVENT_OBJECT_SHOW)
                {
                    Scan(false);
                    Relayout(hwnd, true);
                }
                else if (eventType == Win32.EVENT_OBJECT_LOCATIONCHANGE)
                {
                    // Top-level: Tick checks client-size / placement / overlap — no forced MoveWindow.
                    Relayout(hwnd, false);
                }
            }
            catch
            {
            }
        }
    }
}
