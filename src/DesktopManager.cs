using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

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
            items.Add(new DesktopItem
            {
                Name = "回收站",
                Path = "shell:RecycleBinFolder",
                IsFolder = true,
                IsRecycleBin = true
            });
            return items;
        }
    }
}