using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace DesktopOrganizer
{
    public class DesktopItem
    {
        public string Name;
        public string Path;
        public bool IsFolder;
        public bool IsRecycleBin;
    }

    internal static class DesktopManager
    {
        private static IntPtr FindDesktopDefView()
        {
            IntPtr progman = Native.FindWindow("Progman", null);
            IntPtr defview = Native.FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (defview != IntPtr.Zero) return defview;
            IntPtr worker = IntPtr.Zero;
            while (true)
            {
                worker = Native.FindWindowEx(IntPtr.Zero, worker, "WorkerW", null);
                if (worker == IntPtr.Zero) break;
                defview = Native.FindWindowEx(worker, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (defview != IntPtr.Zero) return defview;
            }
            return IntPtr.Zero;
        }

        public static bool AreIconsVisible()
        {
            IntPtr defview = FindDesktopDefView();
            if (defview == IntPtr.Zero) return true;
            IntPtr list = Native.FindWindowEx(defview, IntPtr.Zero, "SysListView32", null);
            return list == IntPtr.Zero || Native.IsWindowVisible(list);
        }

        public static void SetIconsVisible(bool visible)
        {
            IntPtr defview = FindDesktopDefView();
            if (defview == IntPtr.Zero) return;
            if (AreIconsVisible() != visible)
                Native.SendMessage(defview, Native.WM_COMMAND, (IntPtr)Native.TOGGLE_DESKTOP_ICONS, IntPtr.Zero);
        }

        public static List<DesktopItem> GetItems()
        {
            var items = new List<DesktopItem>();
            var dirs = new List<string>();
            string user = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string common = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
            if (!string.IsNullOrEmpty(user)) dirs.Add(user);
            if (!string.IsNullOrEmpty(common) && !string.Equals(common, user, StringComparison.OrdinalIgnoreCase)) dirs.Add(common);

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string dir in dirs)
            {
                string[] entries;
                try { entries = Directory.GetFileSystemEntries(dir); }
                catch { continue; }
                foreach (string path in entries)
                {
                    string name = System.IO.Path.GetFileName(path);
                    if (string.Equals(name, "desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!seen.Add(name)) continue;
                    try
                    {
                        FileAttributes fa = File.GetAttributes(path);
                        if ((fa & FileAttributes.Hidden) != 0 || (fa & FileAttributes.System) != 0) continue;
                        bool isFolder = (fa & FileAttributes.Directory) != 0;
                        string display = name;
                        if (!isFolder && name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                            display = name.Substring(0, name.Length - 4);
                        items.Add(new DesktopItem
                        {
                            Name = display,
                            Path = path,
                            IsFolder = isFolder
                        });
                    }
                    catch { }
                }
            }
            items.Sort(delegate(DesktopItem a, DesktopItem b)
            {
                if (a.IsFolder != b.IsFolder) return a.IsFolder ? -1 : 1;
                return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
            });
            foreach (string[] special in SpecialFolders)
            {
                if (!SpecialEnabled(special[0])) continue;
                string path = special[0] == RecycleGuid ? "shell:RecycleBinFolder" : "shell:::" + special[0];
                items.Add(new DesktopItem
                {
                    Name = ShellIcons.DisplayName(path) ?? special[2],
                    Path = path,
                    IsFolder = true,
                    IsRecycleBin = special[0] == RecycleGuid
                });
            }
            return items;
        }

        private const string RecycleGuid = "{645FF040-5081-101B-9F08-00AA002F954E}";

        // GUID, shell parsing name, fallback display name — mirrors the Win11
        // "Desktop Icon Settings" checkboxes (HideDesktopIcons\NewStartPanel).
        private static readonly string[][] SpecialFolders =
        {
            new[] { "{20D04FE0-3AEA-1069-A2D8-08002B30309D}", "shell:MyComputerFolder", "此电脑" },
            new[] { "{59031A47-3F72-44A7-89C5-5595FE6B30EE}", "shell:UsersFilesFolder", "用户的文件" },
            new[] { "{F02C1A0D-BE21-4350-88B0-7367FC96EF3C}", "shell:NetworkPlacesFolder", "网络" },
            new[] { "{5399E694-6CE5-4D6C-8FCE-1D8870FDCBA0}", "shell:ControlPanelFolder", "控制面板" },
            new[] { RecycleGuid, "shell:RecycleBinFolder", "回收站" },
        };

        private static bool SpecialEnabled(string guid)
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\NewStartPanel"))
                {
                    if (k != null)
                    {
                        object v = k.GetValue(guid);
                        if (v is int) return (int)v == 0;
                    }
                }
            }
            catch { }
            return guid == RecycleGuid;
        }
    }
}