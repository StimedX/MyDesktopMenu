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
            _cfg = new SystemBackdropConfiguration { IsInputActive = true };
            window.Activated += delegate(object s, WindowActivatedEventArgs e)
            {
                _cfg.IsInputActive = e.WindowActivationState != WindowActivationState.Deactivated;
            };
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