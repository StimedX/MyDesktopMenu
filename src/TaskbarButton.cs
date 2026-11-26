using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace DesktopOrganizer
{
    internal class TaskbarButtonWindow : Window
    {
        public Action ToggleRequested;
        public Action ContextRequested;

        private Border _bg;
        private Image _glyph;
        private ScaleTransform _scale;
        private IntPtr _hwnd;
        private DispatcherTimer _timer;
        private bool _pressed;
        private bool _hover;
        private bool _tracking;
        private int _tick;
        private Rect _startRect = Rect.Empty;
        private int _nextScanTick;
        private bool _floating;
        private double _dockLeft;
        private Native.RECT _lastTray;
        private IntPtr _winHookFg;
        private IntPtr _winHookLoc;
        private Native.WinEventDelegate _winProc;

        public IntPtr Hwnd { get { return _hwnd; } }

        public TaskbarButtonWindow()
        {
            Title = "MyDesktopMenu";
            Width = 40;
            Height = 40;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowActivated = false;
            Focusable = false;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = -32000;
            Top = -32000;

            _scale = new ScaleTransform(1, 1);
            _glyph = new Image
            {
                Width = 24,
                Height = 24,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                RenderTransform = _scale,
                SnapsToDevicePixels = true
            };
            try
            {
                using (System.Drawing.Icon icon = System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location))
                {
                    BitmapSource src = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    src.Freeze();
                    _glyph.Source = src;
                }
            }
            catch { }
            _bg = new Border
            {
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(Color.FromArgb(8, 255, 255, 255)),
                Child = _glyph
            };
            Content = _bg;

            SourceInitialized += delegate
            {
                _hwnd = new WindowInteropHelper(this).Handle;
                int ex = Native.GetWindowLong(_hwnd, Native.GWL_EXSTYLE);
                Native.SetWindowLong(_hwnd, Native.GWL_EXSTYLE, ex | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE);
                HwndSource hs = HwndSource.FromHwnd(_hwnd);
                if (hs != null) hs.AddHook(WndProc);
                Reposition();
                Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
                _winProc = delegate(IntPtr h, uint ev, IntPtr hwnd, int idObject, int idChild, uint evThread, uint evTime)
                {
                    bool relevant = ev == Native.EVENT_SYSTEM_FOREGROUND;
                    if (!relevant && ev == Native.EVENT_OBJECT_LOCATIONCHANGE && hwnd != IntPtr.Zero)
                    {
                        var sb = new System.Text.StringBuilder(64);
                        Native.GetClassName(hwnd, sb, 64);
                        string cls = sb.ToString();
                        relevant = cls == "Shell_TrayWnd" || cls == "XamlExplorerHostIslandWindow";
                    }
                    if (relevant) Dispatcher.BeginInvoke((Action)delegate { ZGuard(); });
                };
                _winHookFg = Native.SetWinEventHook(Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _winProc, 0, 0, Native.WINEVENT_OUTOFCONTEXT);
                _winHookLoc = Native.SetWinEventHook(Native.EVENT_OBJECT_LOCATIONCHANGE, Native.EVENT_OBJECT_LOCATIONCHANGE, IntPtr.Zero, _winProc, 0, 0, Native.WINEVENT_OUTOFCONTEXT);
            };

            Closed += delegate
            {
                if (_winHookFg != IntPtr.Zero) Native.UnhookWinEvent(_winHookFg);
                if (_winHookLoc != IntPtr.Zero) Native.UnhookWinEvent(_winHookLoc);
            };

            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _timer.Tick += delegate
            {
                if (_hwnd == IntPtr.Zero) return;
                IntPtr tray = Native.FindWindow("Shell_TrayWnd", null);
                bool trayVisible = tray != IntPtr.Zero && Native.IsWindowVisible(tray);
                if (!trayVisible)
                {
                    if (IsVisible) Hide();
                    return;
                }
                if (!IsVisible) Show();
                ZGuard();
                _tick++;
                if (_tick % 8 == 0) Reposition();
                UpdateVertical();
            };
            _timer.Start();
        }

        // Win11 taskbar is a XAML island above Shell_TrayWnd; HWND_TOPMOST alone loses to it,
        // so insert directly above whichever taskbar window is currently higher than us.
        private void ZGuard()
        {
            if (_hwnd == IntPtr.Zero) return;
            int btnIdx = -1, guardIdx = -1, idx = 0;
            IntPtr guardHwnd = IntPtr.Zero;
            var sb = new System.Text.StringBuilder(64);
            Native.EnumWindowsProc cb = delegate(IntPtr h, IntPtr l)
            {
                if (h == _hwnd) btnIdx = idx;
                else if (guardIdx < 0)
                {
                    sb.Length = 0;
                    Native.GetClassName(h, sb, 64);
                    string cls = sb.ToString();
                    if (cls == "Shell_TrayWnd" || cls == "XamlExplorerHostIslandWindow")
                    {
                        guardIdx = idx;
                        guardHwnd = h;
                    }
                }
                idx++;
                return true;
            };
            Native.EnumWindows(cb, IntPtr.Zero);
            if (guardIdx >= 0)
            {
                if (btnIdx > guardIdx)
                    Native.SetWindowPos(_hwnd, guardHwnd, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == 0x0200)
            {
                if (!_hover) { _hover = true; Paint(); }
                if (!_tracking)
                {
                    _tracking = true;
                    var tme = new Native.TRACKMOUSEEVENT { cbSize = Marshal.SizeOf(typeof(Native.TRACKMOUSEEVENT)), dwFlags = Native.TME_LEAVE, hwndTrack = hwnd, dwHoverTime = 0 };
                    Native.TrackMouseEvent(ref tme);
                }
            }
            else if (msg == 0x02A3)
            {
                _tracking = false;
                _hover = false;
                _pressed = false;
                Paint();
            }
            else if (msg == 0x0201)
            {
                _pressed = true;
                Paint();
                Native.SetCapture(hwnd);
                handled = true;
            }
            else if (msg == 0x0202)
            {
                Native.ReleaseCapture();
                bool inside = ClientRectContains(hwnd, lParam);
                _pressed = false;
                Paint();
                handled = true;
                if (inside && ToggleRequested != null) ToggleRequested();
            }
            else if (msg == 0x0204)
            {
                handled = true;
                if (ContextRequested != null) ContextRequested();
            }
            return IntPtr.Zero;
        }

        private static bool ClientRectContains(IntPtr hwnd, IntPtr lParam)
        {
            int x = (short)(lParam.ToInt64() & 0xFFFF);
            int y = (short)((lParam.ToInt64() >> 16) & 0xFFFF);
            Native.RECT r;
            Native.GetClientRect(hwnd, out r);
            return x >= r.Left && x < r.Right && y >= r.Top && y < r.Bottom;
        }

        private void Paint()
        {
            bool light = IsTaskbarLight();
            // alpha 8 base keeps the whole 40x40 hit-testable despite the transparent icon
            byte a = _pressed ? (light ? (byte)0x4D : (byte)0x0D) : (_hover ? (light ? (byte)0x66 : (byte)0x14) : (byte)8);
            _bg.Background = new SolidColorBrush(Color.FromArgb(a, 255, 255, 255));
            double s = _pressed ? 0.85 : 1.0;
            _scale.ScaleX = s;
            _scale.ScaleY = s;
        }

        private static bool IsTaskbarLight()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key != null)
                    {
                        object v = key.GetValue("SystemUsesLightTheme");
                        if (v is int) return (int)v != 0;
                    }
                }
            }
            catch { }
            return false;
        }

        private void Reposition()
        {
            IntPtr tray = Native.FindWindow("Shell_TrayWnd", null);
            if (tray == IntPtr.Zero) return;
            Native.RECT tr;
            Native.GetWindowRect(tray, out tr);
            bool trayChanged = tr.Left != _lastTray.Left || tr.Top != _lastTray.Top || tr.Right != _lastTray.Right || tr.Bottom != _lastTray.Bottom;
            _lastTray = tr;
            if (_tick >= _nextScanTick || trayChanged)
            {
                _nextScanTick = _tick + 8;
                double gl = ScanStartGlyphLeft(tr);
                if (gl >= 0) _startRect = new Rect(gl - 7, tr.Top, 40, tr.Bottom - tr.Top);
            }
            Rect target = _startRect;
            double left;
            if (target != Rect.Empty && target.Left - 44 >= tr.Left)
                left = target.Left - 44;
            else
            {
                IntPtr notify = Native.FindWindowEx(tray, IntPtr.Zero, "TrayNotifyWnd", null);
                Native.RECT nr;
                if (notify != IntPtr.Zero && Native.GetWindowRect(notify, out nr))
                    left = nr.Left - 44;
                else
                    left = tr.Right - 140;
            }
            double top = tr.Top + (tr.Bottom - tr.Top - Height) / 2;
            _dockLeft = left;
            if (!_floating && Math.Abs(Left - left) > 0.5) Left = left;
            if (!_floating && Math.Abs(Top - top) > 0.5) Top = top;
        }

        // While the Start menu is open the shell composites the taskbar above every
        // foreign topmost window, and the centered Start panel also covers the slot
        // above it. Park the button above the taskbar's left corner (always free)
        // until the taskbar returns to our Z band, then dock back into the slot.
        private void UpdateVertical()
        {
            IntPtr tray = Native.FindWindow("Shell_TrayWnd", null);
            if (tray == IntPtr.Zero) return;
            Native.RECT tr;
            Native.GetWindowRect(tray, out tr);
            double dockTop = tr.Top + (tr.Bottom - tr.Top - Height) / 2;
            var pt = new Native.POINT { x = (int)(_dockLeft + Width / 2), y = (int)(dockTop + Height / 2) };
            IntPtr hit = Native.WindowFromPoint(pt);
            if (hit == _hwnd) _floating = false;
            else if (hit == tray) _floating = true;
            if (_floating && _tick % 4 == 0)
            {
                IntPtr h = Native.GetWindow(_hwnd, 2);
                for (int i = 0; i < 12 && h != IntPtr.Zero; i++)
                {
                    if (h == tray) { _floating = false; break; }
                    h = Native.GetWindow(h, 2);
                }
            }
            if (_floating)
            {
                double fl = tr.Left + 4, ft = tr.Top - Height - 2;
                if (Math.Abs(Left - fl) > 0.5) Left = fl;
                if (Math.Abs(Top - ft) > 0.5) Top = ft;
            }
            else
            {
                if (Math.Abs(Left - _dockLeft) > 0.5) Left = _dockLeft;
                if (Math.Abs(Top - dockTop) > 0.5) Top = dockTop;
            }
        }

        // The Win11 taskbar exposes no UIA tree on recent builds; locate the Start
        // button by scanning the taskbar row for the leftmost blue Windows glyph.
        private double ScanStartGlyphLeft(Native.RECT tr)
        {
            int w = tr.Right - tr.Left;
            if (w <= 0) return -1;
            int y = tr.Top + (tr.Bottom - tr.Top) / 2 - 4;
            IntPtr dc = Native.GetDC(IntPtr.Zero);
            IntPtr mdc = Native.CreateCompatibleDC(dc);
            IntPtr bmp = Native.CreateCompatibleBitmap(dc, w, 9);
            IntPtr old = Native.SelectObject(mdc, bmp);
            Native.BitBlt(mdc, 0, 0, w, 9, dc, tr.Left, y, Native.SRCCOPY);
            double found = -1;
            int run = 0;
            double skipL = Left, skipR = Left + Width;
            for (int x = 0; x < w; x++)
            {
                double sx = tr.Left + x;
                bool blue = false;
                if (sx < skipL || sx >= skipR)
                {
                    for (int row = 0; row < 9 && !blue; row++)
                    {
                        uint c = Native.GetPixel(mdc, x, row);
                        int r = (int)(c & 0xFF), g = (int)((c >> 8) & 0xFF), b = (int)((c >> 16) & 0xFF);
                        blue = b > 150 && b - r > 60 && g > 80;
                    }
                }
                if (blue)
                {
                    run++;
                    if (run == 6) { found = sx - 5; break; }
                }
                else run = 0;
            }
            Native.SelectObject(mdc, old);
            Native.DeleteObject(bmp);
            Native.DeleteDC(mdc);
            Native.ReleaseDC(IntPtr.Zero, dc);
            return found;
        }
    }
}