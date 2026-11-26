using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DesktopOrganizer
{
    internal static class FluentMaterial
    {
        public static void Apply(IntPtr hwnd, AppSettings settings, Border root)
        {
            if (hwnd == IntPtr.Zero) return;
            var m = new Native.MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
            Native.DwmExtendFrameIntoClientArea(hwnd, ref m);
            int round = Native.DWMWCP_ROUND;
            Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref round, 4);
            int backdrop = settings.Material == Native.BACKDROP_MICA ? Native.BACKDROP_MICA : Native.BACKDROP_ACRYLIC;
            Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_SYSTEMBACKDROP_TYPE, ref backdrop, 4);
            if (root == null) return;
            if (settings.UseThemeColor)
            {
                root.Background = Brushes.Transparent;
            }
            else
            {
                Color c = settings.CustomColor();
                byte a = (byte)Math.Round(settings.Opacity * 255.0);
                root.Background = new SolidColorBrush(Color.FromArgb(a, c.R, c.G, c.B));
            }
        }

        public static void Ink(AppSettings settings, out SolidColorBrush fg, out SolidColorBrush fgSoft, out SolidColorBrush hover, out SolidColorBrush fieldBg, out SolidColorBrush line)
        {
            Color baseColor = settings.EffectiveColor();
            double lum = (0.2126 * baseColor.R + 0.7152 * baseColor.G + 0.0722 * baseColor.B) / 255.0;
            Color ink = lum > 0.55 ? Color.FromRgb(0x1A, 0x1A, 0x1A) : Colors.White;
            fg = new SolidColorBrush(ink);
            fgSoft = new SolidColorBrush(Color.FromArgb(0x99, ink.R, ink.G, ink.B));
            hover = new SolidColorBrush(Color.FromArgb(0x18, ink.R, ink.G, ink.B));
            fieldBg = new SolidColorBrush(Color.FromArgb(0x14, ink.R, ink.G, ink.B));
            line = new SolidColorBrush(Color.FromArgb(0x22, ink.R, ink.G, ink.B));
            fg.Freeze(); fgSoft.Freeze(); hover.Freeze(); fieldBg.Freeze(); line.Freeze();
        }
    }
}