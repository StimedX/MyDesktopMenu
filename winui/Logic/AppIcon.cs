using System;
using System.IO;

namespace DesktopOrganizer
{
    internal static class AppIcon
    {
        public static string CustomIcoPath
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MyDesktopMenu", "custom.ico");
            }
        }

        // null = built-in icon extracted from the exe
        public static string ResolvePath(AppSettings settings)
        {
            if (settings.CustomIcon && File.Exists(CustomIcoPath)) return CustomIcoPath;
            return null;
        }

        // The taskbar caches running-app icons per AUMID for the whole Explorer
        // session; an explicit window icon makes it pick up the current one.
        public static void ApplyToWindow(Microsoft.UI.Windowing.AppWindow window, AppSettings settings)
        {
            try
            {
                string p = ResolvePath(settings) ?? Path.Combine(AppContext.BaseDirectory, "app.ico");
                if (File.Exists(p)) window.SetIcon(p);
            }
            catch { }
        }

        public static void Import(string sourcePath)
        {
            string dst = CustomIcoPath;
            Directory.CreateDirectory(Path.GetDirectoryName(dst));
            if (string.Equals(Path.GetExtension(sourcePath), ".ico", StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(sourcePath, dst, true);
                return;
            }
            using (var src = System.Drawing.Image.FromFile(sourcePath))
            {
                int[] sizes = { 256, 64, 48, 32, 16 };
                var pngs = new byte[sizes.Length][];
                for (int i = 0; i < sizes.Length; i++)
                {
                    using (var bmp = new System.Drawing.Bitmap(sizes[i], sizes[i]))
                    {
                        using (var g = System.Drawing.Graphics.FromImage(bmp))
                        {
                            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
                            g.DrawImage(src, 0, 0, sizes[i], sizes[i]);
                        }
                        using (var ms = new MemoryStream())
                        {
                            bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                            pngs[i] = ms.ToArray();
                        }
                    }
                }
                using (var fs = File.Create(dst))
                using (var bw = new BinaryWriter(fs))
                {
                    bw.Write((ushort)0);
                    bw.Write((ushort)1);
                    bw.Write((ushort)sizes.Length);
                    int offset = 6 + 16 * sizes.Length;
                    for (int i = 0; i < sizes.Length; i++)
                    {
                        int s = sizes[i];
                        bw.Write((byte)(s >= 256 ? 0 : s));
                        bw.Write((byte)(s >= 256 ? 0 : s));
                        bw.Write((byte)0);
                        bw.Write((byte)0);
                        bw.Write((ushort)1);
                        bw.Write((ushort)32);
                        bw.Write((uint)pngs[i].Length);
                        bw.Write((uint)offset);
                        offset += pngs[i].Length;
                    }
                    foreach (byte[] p in pngs) bw.Write(p);
                }
            }
        }

        public static void Reset()
        {
            try { if (File.Exists(CustomIcoPath)) File.Delete(CustomIcoPath); }
            catch { }
        }
    }
}