using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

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
            bool isLink = path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase);
            if (path.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
            {
                byte[] shell = ShellImage(path, size, 0x04u | 0x01u);
                if (shell != null) return shell;
            }
            // Real thumbnails only (folder content previews, images); types without a
            // thumbnail provider fail here and keep the crisp shell icon below.
            if (preview)
            {
                byte[] thumb = ShellImage(path, size, 0x08u | 0x01u);
                if (thumb != null) return Finish(thumb, size, isLink);
            }
            byte[] icon = FileIcon(path);
            if (icon == null) icon = GenericIcon();
            return icon;
        }

        public static string DisplayName(string path)
        {
            IShellItem item = null;
            try
            {
                Guid iid = typeof(IShellItem).GUID;
                if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out item) != 0 || item == null) return null;
                string name;
                item.GetDisplayName(0, out name);
                return name;
            }
            catch { return null; }
            finally { if (item != null) Marshal.ReleaseComObject(item); }
        }

        // Shell thumbnails keep their aspect ratio and .lnk images carry no overlay;
        // Explorer composes both onto a square tile, so do the same here.
        private static byte[] Finish(byte[] png, int size, bool isLink)
        {
            try
            {
                using (var src = new System.Drawing.Bitmap(new MemoryStream(png)))
                using (var canvas = new System.Drawing.Bitmap(size, size))
                {
                    using (var g = System.Drawing.Graphics.FromImage(canvas))
                    {
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                        float scale = Math.Min((float)size / src.Width, (float)size / src.Height);
                        int w = (int)Math.Round(src.Width * scale);
                        int h = (int)Math.Round(src.Height * scale);
                        g.DrawImage(src, (size - w) / 2, (size - h) / 2, w, h);
                        if (isLink)
                        {
                            System.Drawing.Bitmap ov = OverlayBadge();
                            if (ov != null) g.DrawImage(ov, 0, 0, size, size);
                        }
                    }
                    return ToPng(canvas);
                }
            }
            catch { return png; }
        }

        private static System.Drawing.Bitmap _overlay;

        private static System.Drawing.Bitmap OverlayBadge()
        {
            lock (Gate)
            {
                if (_overlay != null) return _overlay;
                string file = "shell32.dll";
                int index = 29;
                try
                {
                    using (var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Shell Icons"))
                    {
                        string v = key == null ? null : key.GetValue("29") as string;
                        if (!string.IsNullOrEmpty(v))
                        {
                            v = Environment.ExpandEnvironmentVariables(v);
                            int comma = v.LastIndexOf(',');
                            int ix;
                            if (comma > 0 && int.TryParse(v.Substring(comma + 1), out ix))
                            {
                                file = v.Substring(0, comma);
                                index = ix;
                            }
                        }
                    }
                }
                catch { }
                var large = new IntPtr[1];
                var small = new IntPtr[1];
                Native.ExtractIconEx(file, index, large, small, 1);
                if (small[0] != IntPtr.Zero) Native.DestroyIcon(small[0]);
                if (large[0] == IntPtr.Zero) return null;
                try
                {
                    using (var ic = System.Drawing.Icon.FromHandle(large[0]))
                        _overlay = ic.ToBitmap();
                }
                catch { _overlay = null; }
                finally { Native.DestroyIcon(large[0]); }
                return _overlay;
            }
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
                try { return PngFromHBitmapAlpha(hbmp); }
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
                bool any = false, premul = false;
                for (int i = 0; i < bits.Length; i += 4)
                {
                    byte a = bits[i + 3];
                    if (a == 0) continue;
                    any = true;
                    if (a < 255 && (bits[i] > a || bits[i + 1] > a || bits[i + 2] > a)) premul = true;
                }
                // Alpha-less DDB (shell icon fallback on some builds): unusable here,
                // callers fall back to HICON extraction which keeps alpha.
                if (!any) return null;
                if (premul)
                    for (int i = 0; i < bits.Length; i += 4)
                    {
                        byte a = bits[i + 3];
                        if (a > 0 && a < 255)
                        {
                            bits[i] = (byte)Math.Min(255, bits[i] * 255 / a);
                            bits[i + 1] = (byte)Math.Min(255, bits[i + 1] * 255 / a);
                            bits[i + 2] = (byte)Math.Min(255, bits[i + 2] * 255 / a);
                        }
                    }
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

    }
}