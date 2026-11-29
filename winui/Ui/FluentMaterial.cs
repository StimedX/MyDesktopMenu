using System;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using WinRT;

namespace DesktopOrganizer
{
    internal static class FluentMaterial
    {
        public static bool IsLight(AppSettings settings)
        {
            Color c = settings.EffectiveColor();
            return (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0 > 0.55;
        }

        // Translucent card brushes that blend with acrylic while keeping an item
        // background; mica keeps the opaque theme card brushes instead.
        public static void CardInk(bool light, out SolidColorBrush bg, out SolidColorBrush stroke)
        {
            bg = new SolidColorBrush(light ? Color.FromArgb(0x66, 255, 255, 255) : Color.FromArgb(0x2E, 255, 255, 255));
            stroke = new SolidColorBrush(light ? Color.FromArgb(0x22, 0, 0, 0) : Color.FromArgb(0x22, 255, 255, 255));
        }

        public static void Ink(AppSettings settings, out SolidColorBrush fg, out SolidColorBrush fgSoft, out SolidColorBrush hover, out SolidColorBrush fieldBg, out SolidColorBrush line)
        {
            Color baseColor = settings.EffectiveColor();
            double lum = (0.2126 * baseColor.R + 0.7152 * baseColor.G + 0.0722 * baseColor.B) / 255.0;
            Color ink = lum > 0.55 ? Color.FromArgb(255, 0x1A, 0x1A, 0x1A) : Color.FromArgb(255, 255, 255, 255);
            fg = new SolidColorBrush(ink);
            fgSoft = new SolidColorBrush(Color.FromArgb(0x99, ink.R, ink.G, ink.B));
            hover = new SolidColorBrush(Color.FromArgb(0x18, ink.R, ink.G, ink.B));
            fieldBg = new SolidColorBrush(Color.FromArgb(0x14, ink.R, ink.G, ink.B));
            line = new SolidColorBrush(Color.FromArgb(0x22, ink.R, ink.G, ink.B));
        }

        public static void StyleHwnd(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            int style = Native.GetWindowLong(hwnd, Native.GWL_STYLE);
            Native.SetWindowLong(hwnd, Native.GWL_STYLE, style & ~(int)(Native.WS_CAPTION | Native.WS_THICKFRAME));
            Native.SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0,
                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | Native.SWP_FRAMECHANGED);
            int round = Native.DWMWCP_ROUND;
            Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref round, 4);
        }
    }

    internal sealed class BackdropHost : IDisposable
    {
        private readonly Window _window;
        private SystemBackdropConfiguration _cfg;
        private DesktopAcrylicController _acrylic;
        private MicaController _mica;
        private bool _attached;

        public BackdropHost(Window window)
        {
            _window = window;
            // Keep the active tint even when the window loses focus; the native
            // inactive fallback would repaint the panel a different color.
            _cfg = new SystemBackdropConfiguration { IsInputActive = true };
        }

        public bool Apply(AppSettings settings, Microsoft.UI.Xaml.Controls.Border root)
        {
            bool light = AppSettings.IsSystemLightTheme();
            _cfg.Theme = light ? SystemBackdropTheme.Light : SystemBackdropTheme.Dark;
            Detach();
            bool mica = settings.Material == Native.BACKDROP_MICA;
            if (mica && MicaController.IsSupported())
            {
                _mica = new MicaController();
                _attached = _mica.AddSystemBackdropTarget(_window.As<Microsoft.UI.Composition.ICompositionSupportsSystemBackdrop>());
                if (_attached)
                {
                    _mica.SetSystemBackdropConfiguration(_cfg);
                    root.Background = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0));
                    return true;
                }
                _mica.Dispose();
                _mica = null;
            }
            if (!mica && DesktopAcrylicController.IsSupported())
            {
                _acrylic = new DesktopAcrylicController();
                if (settings.UseThemeColor)
                {
                    _acrylic.Kind = DesktopAcrylicKind.Thin;
                }
                else
                {
                    _acrylic.TintColor = settings.CustomColor();
                    _acrylic.TintOpacity = (float)settings.Opacity;
                }
                _attached = _acrylic.AddSystemBackdropTarget(_window.As<Microsoft.UI.Composition.ICompositionSupportsSystemBackdrop>());
                if (_attached)
                {
                    _acrylic.SetSystemBackdropConfiguration(_cfg);
                    root.Background = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0));
                    return true;
                }
                _acrylic.Dispose();
                _acrylic = null;
            }
            root.Background = new SolidColorBrush(settings.EffectiveColor());
            return false;
        }

        private void Detach()
        {
            if (_acrylic != null) { _acrylic.Dispose(); _acrylic = null; }
            if (_mica != null) { _mica.Dispose(); _mica = null; }
            _attached = false;
        }

        public void Dispose()
        {
            Detach();
        }
    }
}