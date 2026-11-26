using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace DesktopOrganizer
{
    public class PanelWindow : Window
    {
        private readonly AppSettings _settings;
        private List<DesktopItem> _all = new List<DesktopItem>();
        private WrapPanel _grid;
        private TextBox _search;
        private TextBlock _placeholder;
        private TextBlock _count;
        private TextBlock _empty;
        private Border _root;
        private Border _searchBorder;
        private Border _bottomBar;
        private double _finalTop;
        private bool _hiding;
        private IntPtr _hwnd;
        private readonly List<FileSystemWatcher> _watchers = new List<FileSystemWatcher>();
        private DispatcherTimer _refreshTimer;
        private bool _lastPreview;
        private IntPtr _mouseHook;
        private Native.LowLevelMouseProc _mouseProc;

        private SolidColorBrush _fg;
        private SolidColorBrush _fgSoft;
        private SolidColorBrush _hover;
        private SolidColorBrush _fieldBg;
        private SolidColorBrush _line;

        public Action OpenSettings;
        public Action PanelHidden;
        public IntPtr IgnoreClickHwnd;

        public PanelWindow(AppSettings settings)
        {
            _settings = settings;
            _lastPreview = settings.Preview;
            Title = "MyDesktopMenu";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowActivated = false;
            Width = settings.PanelWidth;
            Height = settings.PanelHeight;
            WindowStartupLocation = WindowStartupLocation.Manual;

            _root = new Border
            {
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                Background = Brushes.Transparent
            };
            FontFamily = new FontFamily("Segoe UI Variable Text, Microsoft YaHei UI");
            var layout = new DockPanel();
            _root.Child = layout;
            Content = _root;

            BuildSearch(layout);
            BuildBottomBar(layout);
            BuildGrid(layout);

            _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            _refreshTimer.Tick += delegate { _refreshTimer.Stop(); RefreshItems(); };

            SetupWatchers();
            RefreshItems();
            ApplyTheme();

            SourceInitialized += delegate
            {
                _hwnd = new WindowInteropHelper(this).Handle;
                var m = new Native.MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
                Native.DwmExtendFrameIntoClientArea(_hwnd, ref m);
                int round = Native.DWMWCP_ROUND;
                Native.DwmSetWindowAttribute(_hwnd, Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref round, 4);
                ApplyMaterial();
            };
            Deactivated += delegate { if (IsVisible && !_hiding) HidePanel(); };
            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) { HidePanel(); e.Handled = true; }
            };
        }

        private void BuildSearch(DockPanel layout)
        {
            _searchBorder = new Border
            {
                CornerRadius = new CornerRadius(15),
                Height = 30,
                Margin = new Thickness(24, 18, 24, 10),
                BorderThickness = new Thickness(1)
            };
            DockPanel.SetDock(_searchBorder, Dock.Top);
            var inner = new Grid();
            _search = new TextBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                FontSize = 14,
                VerticalContentAlignment = VerticalAlignment.Center,
                Margin = new Thickness(14, 0, 14, 0),
                AcceptsReturn = false
            };
            _placeholder = new TextBlock
            {
                Text = "搜索桌面文件",
                FontSize = 14,
                IsHitTestVisible = false,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(16, 0, 0, 0)
            };
            _search.TextChanged += delegate
            {
                _placeholder.Visibility = _search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                RebuildGrid();
            };
            inner.Children.Add(_search);
            inner.Children.Add(_placeholder);
            _searchBorder.Child = inner;
            layout.Children.Add(_searchBorder);
        }

        private void BuildBottomBar(DockPanel layout)
        {
            _bottomBar = new Border
            {
                Height = 56,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(24, 0, 16, 0)
            };
            DockPanel.SetDock(_bottomBar, Dock.Bottom);
            var row = new DockPanel();
            _count = new TextBlock
            {
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(_count, Dock.Left);
            row.Children.Add(_count);

            var gear = new TextBlock
            {
                Text = "",
                FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize = 16,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            var label = new TextBlock { Text = "设置", FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(gear);
            sp.Children.Add(label);
            var btn = new Border
            {
                Child = sp,
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(12, 8, 12, 8),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            btn.MouseEnter += delegate { btn.Background = _hover; };
            btn.MouseLeave += delegate { btn.Background = Brushes.Transparent; };
            btn.MouseLeftButtonUp += delegate
            {
                HidePanel();
                if (OpenSettings != null) OpenSettings();
            };
            row.Children.Add(btn);
            _bottomBar.Child = row;
            layout.Children.Add(_bottomBar);
        }

        private void BuildGrid(DockPanel layout)
        {
            var area = new Grid { Background = Brushes.Transparent };
            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(24, 0, 24, 8)
            };
            _grid = new WrapPanel { Orientation = Orientation.Horizontal };
            scroll.Content = _grid;
            area.Children.Add(scroll);
            _empty = new TextBlock
            {
                Text = "桌面上还没有文件",
                FontSize = 14,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            area.Children.Add(_empty);
            area.MouseRightButtonUp += delegate
            {
                ShowShellMenu(null);
            };
            layout.Children.Add(area);
        }

        private void SetupWatchers()
        {
            string user = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string common = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
            var dirs = new List<string>();
            if (!string.IsNullOrEmpty(user)) dirs.Add(user);
            if (!string.IsNullOrEmpty(common) && !string.Equals(common, user, StringComparison.OrdinalIgnoreCase)) dirs.Add(common);
            foreach (string dir in dirs)
            {
                try
                {
                    var w = new FileSystemWatcher(dir);
                    w.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName;
                    w.IncludeSubdirectories = false;
                    FileSystemEventHandler h = delegate { ScheduleRefresh(); };
                    w.Created += h; w.Deleted += h; w.Renamed += delegate { ScheduleRefresh(); };
                    w.EnableRaisingEvents = true;
                    _watchers.Add(w);
                }
                catch { }
            }
        }

        private void ScheduleRefresh()
        {
            Dispatcher.BeginInvoke((Action)delegate
            {
                _refreshTimer.Stop();
                _refreshTimer.Start();
            });
        }

        public void RefreshItems()
        {
            _all = DesktopManager.GetItems();
            RebuildGrid();
        }

        private void RebuildGrid()
        {
            _grid.Children.Clear();
            string q = _search.Text.Trim();
            int shown = 0;
            foreach (DesktopItem item in _all)
            {
                if (q.Length > 0 && item.Name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) < 0) continue;
                _grid.Children.Add(MakeTile(item));
                shown++;
            }
            _count.Text = string.Format("{0} 个项目", shown);
            if (shown == 0)
            {
                _empty.Text = q.Length > 0 ? "没有匹配的文件" : "桌面上还没有文件";
                _empty.Visibility = Visibility.Visible;
            }
            else _empty.Visibility = Visibility.Collapsed;
        }

        private Border MakeTile(DesktopItem item)
        {
            var sp = new StackPanel();
            var img = new Image
            {
                Width = 32,
                Height = 32,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 6, 0, 0),
                SnapsToDevicePixels = true
            };
            sp.Children.Add(img);
            if (item.IsRecycleBin)
            {
                img.Source = ShellIcons.GetRecycleBin();
            }
            else
            {
                ShellIcons.LoadAsync(item.Path, _settings.Preview, 64, delegate(ImageSource src)
                {
                    Dispatcher.BeginInvoke((Action)delegate { if (src != null) img.Source = src; });
                });
            }
            sp.Children.Add(new TextBlock
            {
                Text = item.Name,
                FontSize = 12,
                Foreground = _fg,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxHeight = 32,
                Margin = new Thickness(4, 4, 4, 0)
            });
            var tile = new Border
            {
                Width = 96,
                Height = 84,
                CornerRadius = new CornerRadius(4),
                Background = Brushes.Transparent,
                Child = sp,
                Cursor = Cursors.Hand,
                ToolTip = item.IsRecycleBin ? "回收站" : item.Path
            };
            tile.MouseEnter += delegate { tile.Background = _hover; };
            tile.MouseLeave += delegate { tile.Background = Brushes.Transparent; };
            tile.MouseLeftButtonUp += delegate { OpenItem(item); };
            tile.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                ShowShellMenu(item.IsRecycleBin ? null : item.Path);
            };
            return tile;
        }

        private void ShowShellMenu(string path)
        {
            if (_hwnd == IntPtr.Zero) return;
            HwndSource src = HwndSource.FromHwnd(_hwnd);
            ShellMenu.Show(_hwnd, src, path, delegate { ScheduleRefresh(); });
        }

        private void OpenItem(DesktopItem item)
        {
            try
            {
                if (item.IsRecycleBin)
                    Process.Start("explorer.exe", "shell:RecycleBinFolder");
                else
                    Process.Start(new ProcessStartInfo(item.Path) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "无法打开：" + ex.Message, "MyDesktopMenu", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            HidePanel();
        }

        public void ApplySettings()
        {
            Width = _settings.PanelWidth;
            Height = _settings.PanelHeight;
            if (_lastPreview != _settings.Preview)
            {
                _lastPreview = _settings.Preview;
                ShellIcons.ClearCache();
            }
            ApplyTheme();
            if (IsVisible) Position();
        }

        private void ApplyTheme()
        {
            Color baseColor = _settings.EffectiveColor();
            double lum = (0.2126 * baseColor.R + 0.7152 * baseColor.G + 0.0722 * baseColor.B) / 255.0;
            Color ink = lum > 0.55 ? Color.FromRgb(0x1A, 0x1A, 0x1A) : Colors.White;
            _fg = new SolidColorBrush(ink);
            _fgSoft = new SolidColorBrush(Color.FromArgb(0x99, ink.R, ink.G, ink.B));
            _hover = new SolidColorBrush(Color.FromArgb(0x18, ink.R, ink.G, ink.B));
            _fieldBg = new SolidColorBrush(Color.FromArgb(0x14, ink.R, ink.G, ink.B));
            _line = new SolidColorBrush(Color.FromArgb(0x22, ink.R, ink.G, ink.B));
            _fg.Freeze(); _fgSoft.Freeze(); _hover.Freeze(); _fieldBg.Freeze(); _line.Freeze();

            _root.BorderBrush = _line;
            _searchBorder.Background = _fieldBg;
            _searchBorder.BorderBrush = _line;
            _search.Foreground = _fg;
            _search.CaretBrush = _fg;
            _placeholder.Foreground = _fgSoft;
            _count.Foreground = _fgSoft;
            _empty.Foreground = _fgSoft;
            _bottomBar.BorderBrush = _line;
            _bottomBar.Background = new SolidColorBrush(Color.FromArgb(0x10, ink.R, ink.G, ink.B));
            RebuildGrid();
            ApplyMaterial();
        }

        private void ApplyMaterial()
        {
            if (_hwnd == IntPtr.Zero) return;
            int backdrop = _settings.Material == Native.BACKDROP_MICA ? Native.BACKDROP_MICA : Native.BACKDROP_ACRYLIC;
            int hr = Native.DwmSetWindowAttribute(_hwnd, Native.DWMWA_SYSTEMBACKDROP_TYPE, ref backdrop, 4);
            if (hr != 0)
            {
                // No system backdrop on this OS: fall back to an opaque surface.
                Color c0 = _settings.EffectiveColor();
                _root.Background = new SolidColorBrush(c0);
                return;
            }
            if (_settings.UseThemeColor)
            {
                _root.Background = new SolidColorBrush(Color.FromArgb(16, 0, 0, 0));
            }
            else
            {
                Color c = _settings.CustomColor();
                byte a = (byte)Math.Round(_settings.Opacity * 255.0);
                _root.Background = new SolidColorBrush(Color.FromArgb(a, c.R, c.G, c.B));
            }
            Color baseColor = _settings.EffectiveColor();
            double lum = (0.2126 * baseColor.R + 0.7152 * baseColor.G + 0.0722 * baseColor.B) / 255.0;
            uint tint = _settings.UseThemeColor ? (lum > 0.55 ? 0xB3FFFFFFu : 0xB3000000u) : 0x01000000u;
            ApplyAcrylic(tint);
        }

        private void ApplyAcrylic(uint tint)
        {
            if (_hwnd == IntPtr.Zero) return;
            var policy = new Native.ACCENTPOLICY
            {
                AccentState = Native.ACCENT_ENABLE_ACRYLICBLURBEHIND,
                AccentFlags = 0x20,
                GradientColor = tint,
                AnimationId = 0
            };
            int size = Marshal.SizeOf(typeof(Native.ACCENTPOLICY));
            IntPtr p = Marshal.AllocHGlobal(size);
            Marshal.StructureToPtr(policy, p, false);
            var data = new Native.WINCOMPATTRDATA { Attribute = Native.WCA_ACCENT_POLICY, Data = p, DataSize = size };
            Native.SetWindowCompositionAttribute(_hwnd, ref data);
            Marshal.FreeHGlobal(p);
        }

        private void Position()
        {
            Rect wa = SystemParameters.WorkArea;
            Left = wa.Left + (wa.Width - Width) / 2;
            Top = wa.Bottom - Height - 12;
        }

        public void ShowPanel()
        {
            _hiding = false;
            RefreshItems();
            Position();
            _finalTop = Top;
            Top = _finalTop + 48;
            _search.Text = "";
            _root.Opacity = 0.1;
            Show();
            InstallMouseHook();
            _search.Focus();
            // Activating during Show makes the shell raise the taskbar above our
            // topmost button; deferring past the show transaction avoids that.
            Dispatcher.BeginInvoke((Action)delegate { Activate(); }, DispatcherPriority.Background);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            _root.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(300)) { EasingFunction = ease });
            BeginAnimation(TopProperty, new DoubleAnimation(_finalTop, TimeSpan.FromMilliseconds(300)) { EasingFunction = ease });
        }

        public void HidePanel()
        {
            if (!IsVisible || _hiding) return;
            _hiding = true;
            var easeIn = new CubicEase { EasingMode = EasingMode.EaseIn };
            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(200)) { EasingFunction = easeIn };
            BeginAnimation(TopProperty, new DoubleAnimation(_finalTop + 32, TimeSpan.FromMilliseconds(200)) { EasingFunction = easeIn });
            fade.Completed += delegate
            {
                if (!_hiding) return;
                Hide();
                UninstallMouseHook();
                BeginAnimation(TopProperty, null);
                Top = _finalTop;
                _hiding = false;
                if (PanelHidden != null) PanelHidden();
            };
            _root.BeginAnimation(OpacityProperty, fade);
        }

        public void TogglePanel()
        {
            if (IsVisible) HidePanel();
            else ShowPanel();
        }

        private void InstallMouseHook()
        {
            if (_mouseHook != IntPtr.Zero) return;
            _mouseProc = MouseHookCallback;
            _mouseHook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, _mouseProc, Native.GetModuleHandle(null), 0);
        }

        private void UninstallMouseHook()
        {
            if (_mouseHook == IntPtr.Zero) return;
            Native.UnhookWindowsHookEx(_mouseHook);
            _mouseHook = IntPtr.Zero;
        }

        private IntPtr MouseHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && IsVisible && !_hiding)
            {
                int m = wParam.ToInt32();
                if (m == Native.WM_LBUTTONDOWN || m == Native.WM_RBUTTONDOWN || m == Native.WM_MBUTTONDOWN)
                {
                    var info = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.MSLLHOOKSTRUCT));
                    bool exempt = m == Native.WM_LBUTTONDOWN && IgnoreClickHwnd != IntPtr.Zero &&
                        Native.WindowFromPoint(info.pt) == IgnoreClickHwnd;
                    // left-down on the taskbar button belongs to the toggle, not to outside-click dismissal
                    if (exempt)
                        return Native.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
                    Point tl = PointToScreen(new Point(0, 0));
                    Point br = PointToScreen(new Point(Width, Height));
                    if (info.pt.x < tl.X || info.pt.x > br.X || info.pt.y < tl.Y || info.pt.y > br.Y)
                        Dispatcher.BeginInvoke((Action)delegate { HidePanel(); });
                }
            }
            return Native.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
        }
    }
}