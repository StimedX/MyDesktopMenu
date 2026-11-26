using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace DesktopOrganizer
{
    internal static class ShellIcons
    {
        private class Entry
        {
            public byte[] Png;
            public DateTime Stamp;
        }

        private static readonly Dictionary<string, Entry> Cache = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        private static readonly object Gate = new object();

        public static void ClearCache()
        {
            lock (Gate) Cache.Clear();
        }

        public static byte[] GetRecycleBin()
        {
            lock (Gate)
            {
                Entry e;
                if (Cache.TryGetValue("shell:RecycleBinFolder", out e)) return e.Png;
            }
            string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "imageres.dll");
            var large = new IntPtr[1];
            var small = new IntPtr[1];
            Native.ExtractIconEx(file, -55, large, small, 1);
            if (small[0] != IntPtr.Zero) Native.DestroyIcon(small[0]);
            byte[] png = large[0] == IntPtr.Zero ? null : PngFromHIcon(large[0]);
            if (large[0] != IntPtr.Zero) Native.DestroyIcon(large[0]);
            lock (Gate) Cache["shell:RecycleBinFolder"] = new Entry { Png = png, Stamp = DateTime.MinValue };
            return png;
        }

        public static void LoadAsync(string path, bool preview, int size, Action<byte[]> done)
        {
            string key = path + "|" + (preview ? 1 : 0) + "|" + size;
            DateTime stamp = SafeStamp(path);
            lock (Gate)
            {
                Entry e;
                if (Cache.TryGetValue(key, out e) && e.Stamp == stamp)
                {
                    byte[] s = e.Png;
                    done(s);
                    return;
                }
            }
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                byte[] png = null;
                try { png = Load(path, preview, size); }
                catch { }
                lock (Gate)
                {
                    if (Cache.Count > 400) Cache.Clear();
                    Cache[key] = new Entry { Png = png, Stamp = stamp };
                }
                done(png);
            });
        }

        private static DateTime SafeStamp(string path)
        {
            try { return File.GetLastWriteTimeUtc(path); }
            catch { return DateTime.MinValue; }
        }

        private static byte[] Load(string path, bool preview, int size)
        {
            string target = ResolveShortcut(path);
            string image = target != null ? target : path;
            // GetImage hands back icon results as alpha-less DDBs (black background) for
            // folders and .ico even with THUMBNAILONLY; only real thumbnails are safe there.
            string ext = Path.GetExtension(image);
            bool thumbable = preview && !Directory.Exists(image)
                && !ext.Equals(".ico", StringComparison.OrdinalIgnoreCase)
                && !ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase);
            if (thumbable)
            {
                byte[] png = ShellImage(image, size, 0x08 | 0x01);
                if (png != null) return png;
            }
            if (ext.Equals(".ico", StringComparison.OrdinalIgnoreCase)
                || ext.Equals(".exe", StringComparison.OrdinalIgnoreCase)
                || ext.Equals(".dll", StringComparison.OrdinalIgnoreCase)
                || ext.Equals(".scr", StringComparison.OrdinalIgnoreCase))
            {
                byte[] png = ExtractLarge(image, 0);
                if (png != null) return png;
            }
            byte[] icon = FileIcon(image);
            if (icon == null && !ReferenceEquals(image, path)) icon = FileIcon(path);
            if (icon == null) icon = GenericIcon();
            return icon;
        }

        private static byte[] GenericIcon()
        {
            try
            {
                using (var bmp = System.Drawing.SystemIcons.Application.ToBitmap())
                    return ToPng(bmp);
            }
            catch { return null; }
        }

        private static byte[] ExtractLarge(string path, int index)
        {
            var large = new IntPtr[1];
            var small = new IntPtr[1];
            Native.ExtractIconEx(path, index, large, small, 1);
            if (small[0] != IntPtr.Zero) Native.DestroyIcon(small[0]);
            if (large[0] == IntPtr.Zero) return null;
            byte[] png = PngFromHIcon(large[0]);
            Native.DestroyIcon(large[0]);
            return png;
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

        private static byte[] ShellImage(string path, int size, uint flags)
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
                try { return PngFromHBitmap(hbmp); }
                finally { Native.DeleteObject(hbmp); }
            }
            catch { return null; }
            finally { if (item != null) Marshal.ReleaseComObject(item); }
        }

        private static byte[] FileIcon(string path)
        {
            var info = new Native.SHFILEINFO();
            uint attrs = Directory.Exists(path) ? Native.FILE_ATTRIBUTE_DIRECTORY : Native.FILE_ATTRIBUTE_NORMAL;
            Native.SHGetFileInfo(path, attrs, ref info, (uint)Marshal.SizeOf(info), Native.SHGFI_ICON | Native.SHGFI_LARGEICON);
            byte[] png = info.hIcon == IntPtr.Zero ? null : PngFromHIcon(info.hIcon);
            if (info.hIcon != IntPtr.Zero) Native.DestroyIcon(info.hIcon);
            if (png != null) return png;
            var info2 = new Native.SHFILEINFO();
            Native.SHGetFileInfo(path, attrs, ref info2, (uint)Marshal.SizeOf(info2), Native.SHGFI_ICON | Native.SHGFI_LARGEICON | Native.SHGFI_USEFILEATTRIBUTES);
            if (info2.hIcon == IntPtr.Zero) return ExtractLarge(path, 0);
            png = PngFromHIcon(info2.hIcon);
            Native.DestroyIcon(info2.hIcon);
            return png;
        }

        public static byte[] TypeIconPng(string ext)
        {
            try
            {
                var info = new Native.SHFILEINFO();
                bool isFolder = ext.Equals(".folder", StringComparison.OrdinalIgnoreCase);
                string probe = isFolder ? "" : "new" + ext;
                uint attrs = isFolder ? Native.FILE_ATTRIBUTE_DIRECTORY : Native.FILE_ATTRIBUTE_NORMAL;
                Native.SHGetFileInfo(probe, attrs, ref info, (uint)Marshal.SizeOf(info), Native.SHGFI_ICON | Native.SHGFI_LARGEICON | Native.SHGFI_USEFILEATTRIBUTES);
                if (info.hIcon == IntPtr.Zero) return null;
                byte[] png = PngFromHIcon(info.hIcon);
                Native.DestroyIcon(info.hIcon);
                return png;
            }
            catch { return null; }
        }

        public static byte[] PngFromHBitmapAlpha(IntPtr hbmp)
        {
            try
            {
                Native.BITMAP bm;
                Native.GetObject(hbmp, Marshal.SizeOf(typeof(Native.BITMAP)), out bm);
                int w = bm.bmWidth, h = bm.bmHeight;
                if (w <= 0 || h <= 0) return null;
                var bmi = new Native.BITMAPINFO
                {
                    bmiHeader = new Native.BITMAPINFOHEADER
                    {
                        biSize = (uint)Marshal.SizeOf(typeof(Native.BITMAPINFOHEADER)),
                        biWidth = w,
                        biHeight = -h,
                        biPlanes = 1,
                        biBitCount = 32,
                        biCompression = 0
                    },
                    bmiColors = new uint[4]
                };
                var bits = new byte[w * h * 4];
                IntPtr sdc = Native.GetDC(IntPtr.Zero);
                int got = Native.GetDIBits(sdc, hbmp, 0, (uint)h, bits, ref bmi, Native.DIB_RGB_COLORS);
                Native.ReleaseDC(IntPtr.Zero, sdc);
                if (got == 0) return null;
                var pin = GCHandle.Alloc(bits, GCHandleType.Pinned);
                try
                {
                    using (var bmp = new System.Drawing.Bitmap(w, h, w * 4, System.Drawing.Imaging.PixelFormat.Format32bppArgb, pin.AddrOfPinnedObject()))
                        return ToPng(bmp);
                }
                finally { pin.Free(); }
            }
            catch { return null; }
        }

        private static byte[] PngFromHBitmap(IntPtr hbmp)
        {
            try
            {
                using (var bmp = System.Drawing.Image.FromHbitmap(hbmp))
                    return ToPng(bmp);
            }
            catch { return null; }
        }

        private static byte[] PngFromHIcon(IntPtr hIcon)
        {
            try
            {
                using (var icon = System.Drawing.Icon.FromHandle(hIcon))
                using (var bmp = icon.ToBitmap())
                {
                    // PNG-compressed frames decode to a fully-transparent bitmap here; treat
                    // that as a failure so callers fall back instead of showing nothing.
                    bool any = false;
                    for (int y = 0; y < bmp.Height && !any; y += 2)
                        for (int x = 0; x < bmp.Width; x += 2)
                            if (bmp.GetPixel(x, y).A > 0) { any = true; break; }
                    if (!any) return null;
                    return ToPng(bmp);
                }
            }
            catch { return null; }
        }

        private static byte[] ToPng(System.Drawing.Image img)
        {
            using (var ms = new MemoryStream())
            {
                img.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                return ms.ToArray();
            }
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