using System;
using Microsoft.Win32;

namespace ExplorerTabs
{
    /// <summary>
    /// Optional Explorer shell extensions managed by 页夹 (HKCU only).
    /// Separate from ShellVerbs (「在新标签页打开」).
    /// </summary>
    internal static class ShellExtensions
    {
        private const string CopyAsPathShellKey =
            @"Software\Classes\AllFilesystemObjects\shell\windows.copyaspath";
        private const string PrefKey = @"Software\ExplorerTabs";
        private const string PrefCopyAsPath = "CopyAsPathEnabled";

        public static bool IsCopyAsPathEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(CopyAsPathShellKey))
                {
                    return key != null;
                }
            }
            catch
            {
                return false;
            }
        }

        public static void SetCopyAsPathEnabled(bool enabled)
        {
            if (enabled)
            {
                EnableCopyAsPath();
            }
            else
            {
                DisableCopyAsPath();
            }
            WritePref(enabled);
        }

        public static void ToggleCopyAsPath()
        {
            SetCopyAsPathEnabled(!IsCopyAsPathEnabled());
        }

        /// <summary>First install / repair: enable by default unless user previously turned it off.</summary>
        public static void ApplyPreferredOnInstall()
        {
            bool? pref = ReadPref();
            if (pref == false)
            {
                DisableCopyAsPath();
                return;
            }
            EnableCopyAsPath();
            WritePref(true);
        }

        public static void RemoveOnUninstall()
        {
            DisableCopyAsPath();
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(PrefKey, true))
                {
                    if (key != null)
                    {
                        key.DeleteValue(PrefCopyAsPath, false);
                    }
                }
            }
            catch
            {
            }
        }

        private static void EnableCopyAsPath()
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(CopyAsPathShellKey))
            {
                if (key == null)
                {
                    return;
                }
                key.SetValue("CanonicalName", "{707C7BC6-685A-4A4D-A275-3966A5A3EFAA}");
                key.SetValue("CommandStateHandler", "{3B1599F9-E00A-4BBF-AD3E-B3F99FA87779}");
                key.SetValue("CommandStateSync", "");
                key.SetValue("Description", "@shell32.dll,-30336");
                key.SetValue("Icon", "imageres.dll,-5302");
                key.SetValue("InvokeCommandOnSelection", 1, RegistryValueKind.DWord);
                key.SetValue("MUIVerb", "@shell32.dll,-30329");
                key.SetValue("VerbHandler", "{f3d06e7c-1e45-4a26-847e-f9fcdee59be0}");
                key.SetValue("VerbName", "copyaspath");
            }
        }

        private static void DisableCopyAsPath()
        {
            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(CopyAsPathShellKey, false);
            }
            catch
            {
            }
        }

        private static bool? ReadPref()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(PrefKey))
                {
                    if (key == null)
                    {
                        return null;
                    }
                    object v = key.GetValue(PrefCopyAsPath);
                    if (v == null)
                    {
                        return null;
                    }
                    if (v is int)
                    {
                        return ((int)v) != 0;
                    }
                    int n;
                    if (int.TryParse(v.ToString(), out n))
                    {
                        return n != 0;
                    }
                }
            }
            catch
            {
            }
            return null;
        }

        private static void WritePref(bool enabled)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(PrefKey))
                {
                    if (key != null)
                    {
                        key.SetValue(PrefCopyAsPath, enabled ? 1 : 0, RegistryValueKind.DWord);
                    }
                }
            }
            catch
            {
            }
        }
    }
}
