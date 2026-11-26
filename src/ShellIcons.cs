using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DesktopOrganizer
{
    internal static class ShellIcons
    {
        private class Entry
        {
            public ImageSource Source;
            public DateTime Stamp;
        }

        private static readonly Dictionary<string, Entry> Cache = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        private static readonly object Gate = new object();

        public static void ClearCache()
        {
            lock (Gate) Cache.Clear();
        }

        public static ImageSource GetRecycleBin()
        {
            lock (Gate)
            {
                Entry e;
                if (Cache.TryGetValue("shell:RecycleBinFolder", out e)) return e.Source;
            }
            string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "imageres.dll");
            var large = new IntPtr[1];
            var small = new IntPtr[1];
            Native.ExtractIconEx(file, -55, large, small, 1);
            if (small[0] != IntPtr.Zero) Native.DestroyIcon(small[0]);
            ImageSource src = large[0] == IntPtr.Zero ? null : FromHIcon(large[0]);
            if (large[0] != IntPtr.Zero) Native.DestroyIcon(large[0]);
            lock (Gate) Cache["shell:RecycleBinFolder"] = new Entry { Source = src, Stamp = DateTime.MinValue };
            return src;
        }

        public static void LoadAsync(string path, bool preview, int size, Action<ImageSource> done)
        {
            string key = path + "|" + (preview ? 1 : 0) + "|" + size;
            DateTime stamp = SafeStamp(path);
            lock (Gate)
            {
                Entry e;
                if (Cache.TryGetValue(key, out e) && e.Stamp == stamp)
                {
                    ImageSource s = e.Source;
                    done(s);
                    return;
                }
            }
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                ImageSource src = null;
                try { src = Load(path, preview, size); }
                catch { }
                lock (Gate)
                {
                    if (Cache.Count > 400) Cache.Clear();
                    Cache[key] = new Entry { Source = src, Stamp = stamp };
                }
                done(src);
            });
        }

        private static DateTime SafeStamp(string path)
        {
            try { return File.GetLastWriteTimeUtc(path); }
            catch { return DateTime.MinValue; }
        }

        private static ImageSource Load(string path, bool preview, int size)
        {
            string target = ResolveShortcut(path);
            string image = target != null ? target : path;
            if (preview)
            {
                ImageSource src = ShellImage(image, size, 0x01 | 0x10);
                if (src == null) src = ShellImage(image, size, 0x01);
                if (src != null) return src;
            }
            return FileIcon(image);
        }

        private static string ResolveShortcut(string path)
        {
            if (!path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return null;
            IShellLinkW link = null;
            try
            {
                link = (IShellLinkW)new ShellLink();
                ((IPersistFile)link).Load(path, 0);
                var sb = new StringBuilder(260);
                link.GetPath(sb, sb.Capacity, IntPtr.Zero, 0);
                string target = sb.ToString();
                if (target.Length > 0 && (File.Exists(target) || Directory.Exists(target))) return target;
                return null;
            }
            catch { return null; }
            finally { if (link != null) Marshal.ReleaseComObject(link); }
        }

        private static ImageSource ShellImage(string path, int size, uint flags)
        {
            IShellItem item = null;
            try
            {
                Guid iid = typeof(IShellItem).GUID;
                int hr = SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out item);
                if (hr != 0 || item == null) return null;
                var factory = (IShellItemImageFactory)item;
                var sz = new SIZE { cx = size, cy = size };
                IntPtr hbmp;
                hr = factory.GetImage(sz, flags, out hbmp);
                if (hr != 0 || hbmp == IntPtr.Zero) return null;
                try
                {
                    BitmapSource src = Imaging.CreateBitmapSourceFromHBitmap(hbmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    src.Freeze();
                    return src;
                }
                finally { Native.DeleteObject(hbmp); }
            }
            catch { return null; }
            finally { if (item != null) Marshal.ReleaseComObject(item); }
        }

        private static ImageSource FileIcon(string path)
        {
            var info = new Native.SHFILEINFO();
            uint attrs = Directory.Exists(path) ? Native.FILE_ATTRIBUTE_DIRECTORY : Native.FILE_ATTRIBUTE_NORMAL;
            Native.SHGetFileInfo(path, attrs, ref info, (uint)Marshal.SizeOf(info), Native.SHGFI_ICON | Native.SHGFI_LARGEICON);
            if (info.hIcon == IntPtr.Zero) return null;
            ImageSource src = FromHIcon(info.hIcon);
            Native.DestroyIcon(info.hIcon);
            return src;
        }

        private static ImageSource FromHIcon(IntPtr hIcon)
        {
            try
            {
                using (System.Drawing.Icon icon = System.Drawing.Icon.FromHandle(hIcon))
                using (System.Drawing.Bitmap bmp = icon.ToBitmap())
                {
                    IntPtr hBmp = bmp.GetHbitmap();
                    try
                    {
                        BitmapSource src = Imaging.CreateBitmapSourceFromHBitmap(hBmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                        src.Freeze();
                        return src;
                    }
                    finally { Native.DeleteObject(hBmp); }
                }
            }
            catch { return null; }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        private static extern int SHCreateItemFromParsingName(string path, IntPtr bind, ref Guid iid, out IShellItem item);

        [StructLayout(LayoutKind.Sequential)]
        private struct SIZE { public int cx, cy; }

        [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            [PreserveSig] int BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
            [PreserveSig] int GetParent(out IShellItem ppsi);
            [PreserveSig] int GetDisplayName(uint sigdnName, [MarshalAs(UnmanagedType.LPWStr)] out string ppszName);
            [PreserveSig] int GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);
            [PreserveSig] int Compare(IShellItem psi, uint hint, out int piOrder);
        }

        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItemImageFactory
        {
            [PreserveSig] int GetImage(SIZE size, uint flags, out IntPtr phbm);
        }

        [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
        private class ShellLink { }

        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellLinkW
        {
            [PreserveSig] int GetPath([MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cch, IntPtr pfd, uint fFlags);
            [PreserveSig] int GetIDList(out IntPtr ppidl);
            [PreserveSig] int SetIDList(IntPtr pidl);
            [PreserveSig] int GetDescription([MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cch);
            [PreserveSig] int SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            [PreserveSig] int GetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cch);
            [PreserveSig] int SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
            [PreserveSig] int GetArguments([MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cch);
            [PreserveSig] int SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
            [PreserveSig] int GetHotkey(out ushort pwHotkey);
            [PreserveSig] int SetHotkey(ushort wHotkey);
            [PreserveSig] int GetShowCmd(out int piShowCmd);
            [PreserveSig] int SetShowCmd(int iShowCmd);
            [PreserveSig] int GetIconLocation([MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cch, out int piIcon);
            [PreserveSig] int SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
            [PreserveSig] int SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
            [PreserveSig] int Resolve(IntPtr hwnd, uint fFlags);
            [PreserveSig] int SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
        }

        [ComImport, Guid("0000010b-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPersistFile
        {
            [PreserveSig] int GetClassID(out Guid pClassID);
            [PreserveSig] int IsDirty();
            [PreserveSig] int Load([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, uint dwMode);
            [PreserveSig] int Save([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, bool fRemember);
            [PreserveSig] int SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string pszFileName);
            [PreserveSig] int GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string ppszFileName);
        }
    }
}