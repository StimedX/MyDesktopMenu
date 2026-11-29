using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using DesktopOrganizer;
using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.UI;

namespace MyDesktopMenu.Ui
{
    internal class WrapPanel : Panel
    {
        public double ItemWidth = 96;
        public double ItemHeight = 84;

        protected override Windows.Foundation.Size MeasureOverride(Windows.Foundation.Size availableSize)
        {
            double x = 0, y = 0;
            double width = double.IsInfinity(availableSize.Width) ? ItemWidth * 8 : availableSize.Width;
            foreach (UIElement child in Children)
            {
                child.Measure(new Windows.Foundation.Size(ItemWidth, ItemHeight));
                if (x + ItemWidth > width && x > 0) { x = 0; y += ItemHeight; }
                x += ItemWidth;
            }
            return new Windows.Foundation.Size(width, y + ItemHeight);
        }

        protected override Windows.Foundation.Size ArrangeOverride(Windows.Foundation.Size finalSize)
        {
            double x = 0, y = 0;
            foreach (UIElement child in Children)
            {
                if (x + ItemWidth > finalSize.Width && x > 0) { x = 0; y += ItemHeight; }
                child.Arrange(new Windows.Foundation.Rect(x, y, ItemWidth, ItemHeight));
                x += ItemWidth;
            }
            return finalSize;
        }
    }

    public partial class PanelWindow : Window
    {
        private readonly AppSettings _settings;
        private List<DesktopItem> _all = new List<DesktopItem>();
        private WrapPanel _grid;
        private TextBox _search;
        private TextBlock _placeholder;
        private TextBlock _count;
        private TextBlock _empty;
        private Border _root;
        private Grid _layout;
        private Border _searchBorder;
        private FontIcon _searchIcon;
        private Border _bottomBar;
        private double _finalTop;
        private bool _hiding;
        private bool _suppressDeactivateHide;
        private bool _menuOpen;
        private Button _keySink;
        private bool _shown;
        private IntPtr _hwnd;
        private DispatcherQueue _dq;
        private readonly List<FileSystemWatcher> _watchers = new List<FileSystemWatcher>();
        private DispatcherQueueTimer _refreshTimer;
        private DispatcherQueueTimer _taskbarTimer;
        private bool _taskbarHidePending;
        private bool _lastPreview;
        private IntPtr _mouseHook;
        private Native.LowLevelMouseProc _mouseProc;
        private BackdropHost _backdrop;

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
            _dq = DispatcherQueue.GetForCurrentThread();
            // Taskbar clicks dismiss like the Start menu, except our own launcher
            // button whose toggle IPC arrives within this window and cancels it.
            _taskbarTimer = _dq.CreateTimer();
            _taskbarTimer.Interval = TimeSpan.FromMilliseconds(250);
            _taskbarTimer.Tick += delegate
            {
                _taskbarTimer.Stop();
                if (_taskbarHidePending) { _taskbarHidePending = false; HidePanel(); }
            };
            _hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
            Native.HideFromTaskbar(_hwnd);
            AppIcon.ApplyToWindow(this.AppWindow, _settings);
            Title = "MyDesktopMenu";
            this.AppWindow.IsShownInSwitchers = false;
            this.AppWindow.TitleBar.ExtendsContentIntoTitleBar = true;
            FluentMaterial.StyleHwnd(_hwnd);
            Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            _backdrop = new BackdropHost(this);

            _root = new Border
            {
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                Background = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0))
            };
            var layout = new Grid();
            // Alpha-1 (visually invisible) so empty panel areas stay hit-testable
            // and root-level drag events keep arriving outside tiles.
            layout.Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _root.Child = layout;
            _layout = layout;
            Content = _root;

            BuildSearch(layout);
            BuildBottomBar(layout);
            BuildGrid(layout);

            _refreshTimer = _dq.CreateTimer();
            _refreshTimer.Interval = TimeSpan.FromMilliseconds(300);
            _refreshTimer.Tick += delegate { _refreshTimer.Stop(); RefreshItems(); };

            SetupWatchers();
            RefreshItems();
            ApplyTheme();
            Resize();
            Activate();
            Native.ShowWindow(_hwnd, Native.SW_HIDE);

            Activated += delegate(object s, WindowActivatedEventArgs e)
            {
                if (e.WindowActivationState == WindowActivationState.Deactivated && _shown && !_hiding)
                {
                    if (_suppressDeactivateHide) { _suppressDeactivateHide = false; return; }
                    // A native shell menu / rename dialog is open: keep the panel.
                    if (_menuOpen) return;
                    // Modal shell dialogs (delete/progress) disable their owner and keep
                    // the panel; modeless shell windows (properties) are independent app
                    // windows and must dismiss it like any outside activation.
                    IntPtr fg = Native.GetForegroundWindow();
                    uint fpid;
                    Native.GetWindowThreadProcessIdOut(fg, out fpid);
                    if (fpid == Native.GetCurrentProcessId() && !Native.IsWindowEnabled(_hwnd)) return;
                    // An outside click that deactivates us must dismiss menus too,
                    // otherwise the flyout and panel stay pinned on top.
                    CloseOpenPopups();
                    HidePanel();
                }
                else if (e.WindowActivationState != WindowActivationState.Deactivated)
                {
                    // The taskbar-click suppression must not linger into later
                    // deactivations (it pinned the panel on the first open).
                    _suppressDeactivateHide = false;
                }
            };
            _root.KeyDown += delegate(object s, KeyRoutedEventArgs e)
            {
                if (e.Key == Windows.System.VirtualKey.Escape) { HidePanel(); e.Handled = true; }
            };
            InstallKeys();
            InstallDrag();
            _keySink = new Button { Width = 1, Height = 1, Opacity = 0, IsTabStop = true, Padding = new Thickness(0), BorderThickness = new Thickness(0), Background = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0)) };
            Grid.SetRow(_keySink, 1);
            layout.Children.Add(_keySink);
        }

        private double Scale { get { return _root.XamlRoot != null ? _root.XamlRoot.RasterizationScale : 1.0; } }

        private void Resize()
        {
            double s = Scale;
            this.AppWindow.Resize(new Windows.Graphics.SizeInt32((int)(_settings.PanelWidth * s), (int)(_settings.PanelHeight * s)));
        }

        private void BuildSearch(Grid layout)
        {
            _searchBorder = new Border
            {
                CornerRadius = new CornerRadius(15),
                Height = 30,
                Margin = new Thickness(24, 10, 24, 10),
                BorderThickness = new Thickness(1)
            };
            var inner = new Grid();
            var searchIcon = new FontIcon
            {
                Glyph = "",
                FontSize = 14,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 0, 0),
                IsHitTestVisible = false
            };
            _search = new TextBox
            {
                FontSize = 14,
                MinHeight = 0,
                Margin = new Thickness(32, 0, 10, 0),
                Padding = new Thickness(6, 4, 6, 4),
                AcceptsReturn = false,
                TextWrapping = TextWrapping.NoWrap,
                IsSpellCheckEnabled = false,
                IsTextPredictionEnabled = false,
                BorderThickness = new Thickness(0),
                Background = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0)),
                VerticalAlignment = VerticalAlignment.Center
            };
            _placeholder = new TextBlock
            {
                Text = "搜索桌面文件",
                FontSize = 14,
                IsHitTestVisible = false,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(36, 0, 0, 0)
            };
            _search.TextChanged += delegate
            {
                _placeholder.Visibility = _search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                RebuildGrid();
            };
            searchIcon.Glyph = "\uE721";
            _searchIcon = searchIcon;
            inner.Children.Add(searchIcon);
            inner.Children.Add(_search);
            inner.Children.Add(_placeholder);
            _searchBorder.Child = inner;

            var head = new Grid();
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var title = new TextBlock
            {
                Text = "我的桌面",
                FontSize = 14,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Margin = new Thickness(24, 14, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = (SolidColorBrush)Application.Current.Resources["TextFillColorPrimaryBrush"]
            };
            Grid.SetColumn(title, 0);
            head.Children.Add(title);
            var close = new Button
            {
                Content = "",
                FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize = 12,
                Width = 28,
                Height = 28,
                Padding = new Thickness(0),
                Background = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0)),
                BorderThickness = new Thickness(0),
                CornerRadius = new CornerRadius(4),
                Margin = new Thickness(0, 10, 16, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            close.Content = "\uE711";
            close.Click += delegate { HidePanel(); };
            Grid.SetColumn(close, 1);
            head.Children.Add(close);

            var col = new StackPanel();
            col.Children.Add(head);
            col.Children.Add(_searchBorder);
            Grid.SetRow(col, 0);
            layout.Children.Add(col);
        }

        private void BuildBottomBar(Grid layout)
        {
            _bottomBar = new Border
            {
                Height = 56,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(24, 0, 16, 0)
            };
            Grid.SetRow(_bottomBar, 2);
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _count = new TextBlock { FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(_count, 0);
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
                Background = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0)),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            btn.PointerEntered += delegate { btn.Background = _hover; };
            btn.PointerExited += delegate { btn.Background = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0)); };
            btn.PointerReleased += delegate(object s, PointerRoutedEventArgs e)
            {
                if (e.GetCurrentPoint(btn).Properties.PointerUpdateKind == Microsoft.UI.Input.PointerUpdateKind.LeftButtonReleased)
                {
                    HidePanel();
                    if (OpenSettings != null) OpenSettings();
                }
            };
            Grid.SetColumn(btn, 1);
            row.Children.Add(btn);
            _bottomBar.Child = row;
            layout.Children.Add(_bottomBar);
        }

        private void BuildGrid(Grid layout)
        {
            var area = new Grid { Background = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0)) };
            Grid.SetRow(area, 1);
            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(24, 0, 24, 8),
                VerticalScrollMode = ScrollMode.Enabled
            };
            _grid = new WrapPanel();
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
            area.PointerReleased += delegate(object s, PointerRoutedEventArgs e)
            {
                if (e.GetCurrentPoint(area).Properties.PointerUpdateKind == Microsoft.UI.Input.PointerUpdateKind.RightButtonReleased)
                    ShowBackgroundMenu(e.GetCurrentPoint(_root).Position);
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
            _dq.TryEnqueue(delegate
            {
                _refreshTimer.Stop();
                _refreshTimer.Start();
            });
        }

        public void RefreshItems()
        {
            // Rebuilding mid-drag destroys the captured tile and strands the ghost.
            if (_dragItem != null) { _refreshPending = true; return; }
            _all = DesktopManager.GetItems();
            // Prune stale entries (deleted/renamed-away) so a recreated same-name file
            // appends last instead of reviving an old middle position; then append new.
            var present = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var it in _all) present.Add(it.Name);
            _settings.ManualOrder.RemoveAll(n => !present.Contains(n));
            var known = new System.Collections.Generic.HashSet<string>(_settings.ManualOrder, StringComparer.OrdinalIgnoreCase);
            foreach (var it in _all)
                if (known.Add(it.Name)) _settings.ManualOrder.Add(it.Name);
            RebuildGrid();
        }

        private void RebuildGrid()
        {
            if (_grid == null || _search == null || _count == null || _empty == null) return;
            ApplyViewSize();
            _grid.Children.Clear();
            string q = _search.Text.Trim();
            int shown = 0;
            foreach (DesktopItem item in SortedItems())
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
            int icon = _viewSize == 0 ? 24 : _viewSize == 2 ? 48 : 32;
            double tw = _viewSize == 0 ? 76 : _viewSize == 2 ? 116 : 96;
            double th = _viewSize == 0 ? 70 : _viewSize == 2 ? 100 : 84;
            var sp = new StackPanel();
            var img = new Image
            {
                Width = icon,
                Height = icon,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, _viewSize == 0 ? 4 : 6, 0, 0)
            };
            sp.Children.Add(img);
            if (item.IsRecycleBin)
            {
                img.Source = FromPng(ShellIcons.GetRecycleBin());
            }
            else
            {
                ShellIcons.LoadAsync(item.Path, _settings.Preview, 64, delegate(byte[] png)
                {
                    _dq.TryEnqueue(delegate { if (png != null) img.Source = FromPng(png); });
                });
            }
            sp.Children.Add(new TextBlock
            {
                Text = item.Name,
                FontSize = _viewSize == 2 ? 13 : 12,
                Foreground = (SolidColorBrush)Application.Current.Resources["TextFillColorPrimaryBrush"],
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxHeight = _viewSize == 0 ? 26 : _viewSize == 2 ? 40 : 32,
                Margin = new Thickness(_viewSize == 0 ? 2 : 4, _viewSize == 0 ? 2 : 4, _viewSize == 0 ? 2 : 4, 0)
            });
            var tile = new Border
            {
                Width = tw,
                Height = th,
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0)),
                Child = sp,
                Tag = item
            };
            ToolTipService.SetToolTip(tile, item.IsRecycleBin ? "回收站" : item.Path);
            tile.PointerEntered += delegate { _hoverItem = item; tile.Background = (SolidColorBrush)Application.Current.Resources["SubtleFillColorSecondaryBrush"]; };
            tile.PointerMoved += delegate { _hoverItem = item; };
            tile.PointerPressed += delegate(object s, PointerRoutedEventArgs e)
            {
                if (e.GetCurrentPoint(tile).Properties.IsLeftButtonPressed)
                    BeginPress(item, e.GetCurrentPoint(_grid).Position);
            };
            tile.PointerPressed += delegate { tile.Background = (SolidColorBrush)Application.Current.Resources["SubtleFillColorTertiaryBrush"]; };
            tile.PointerExited += delegate { tile.Background = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0)); };
            tile.PointerReleased += delegate(object s, PointerRoutedEventArgs e)
            {
                var p = e.GetCurrentPoint(tile);
                if (p.Properties.PointerUpdateKind == Microsoft.UI.Input.PointerUpdateKind.LeftButtonReleased)
                {
                    // Drag commits are handled at the root; a release here without
                    // an active drag is a plain click.
                    if (_dragItem != null) return;
                    OpenItem(item);
                }
                else if (p.Properties.PointerUpdateKind == Microsoft.UI.Input.PointerUpdateKind.RightButtonReleased)
                {
                    e.Handled = true;
                    _hoverItem = item;
                    if (_keySink != null) _keySink.Focus(FocusState.Programmatic);
                    ShowShellMenu(item.IsRecycleBin ? null : item.Path);
                }
            };
            return tile;
        }

        internal static BitmapImage FromPng(byte[] png)
        {
            if (png == null) return null;
            try
            {
                var bmp = new BitmapImage();
                // A managed MemoryStream wrapper can be collected before WinUI's async
                // decode finishes; an InMemoryRandomAccessStream is owned by the image.
                var ras = new Windows.Storage.Streams.InMemoryRandomAccessStream();
                var writer = new Windows.Storage.Streams.DataWriter(ras);
                writer.WriteBytes(png);
                writer.StoreAsync().AsTask().GetAwaiter().GetResult();
                writer.DetachStream();
                ras.Seek(0);
                bmp.SetSource(ras);
                return bmp;
            }
            catch { return null; }
        }

        private void ShowShellMenu(string path)
        {
            if (_hwnd == IntPtr.Zero) return;
            // The native shell menu is modal but not a XAML popup; track it so the
            // dismiss logic treats the whole right-click gesture as "menu open".
            SetMenuOpen(true);
            ShellMenu.Show(_hwnd, path, delegate { ScheduleRefresh(); },
                delegate { if (_hoverItem != null) RenameDialog(_hoverItem); });
            SetMenuOpen(false);
            // The selected verb may have activated a foreign/modeless window (properties)
            // while the menu was still modal; re-check now and shortly after.
            DismissIfForeignActive();
            var t = _dq.CreateTimer();
            t.Interval = TimeSpan.FromMilliseconds(500);
            t.Tick += delegate { t.Stop(); Native.HideShellDialogsFromTaskbar(); DismissIfForeignActive(); };
            t.Start();
        }

        private void DismissIfForeignActive()
        {
            if (!_shown || _hiding || _menuOpen) return;
            IntPtr fg = Native.GetForegroundWindow();
            if (fg == _hwnd || fg == IntPtr.Zero) return;
            uint pid;
            Native.GetWindowThreadProcessIdOut(fg, out pid);
            if (pid != Native.GetCurrentProcessId() || Native.IsWindowEnabled(_hwnd))
                HidePanel();
        }

        private void OpenItem(DesktopItem item)
        {
            try
            {
                if (item.IsRecycleBin || item.Path.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
                    Process.Start("explorer.exe", item.Path);
                else
                    Process.Start(new ProcessStartInfo(item.Path) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                var dlg = new ContentDialog
                {
                    Title = "MyDesktopMenu",
                    Content = "无法打开：" + ex.Message,
                    CloseButtonText = "确定",
                    XamlRoot = _root.XamlRoot
                };
                var _ = dlg.ShowAsync();
            }
            HidePanel();
        }

        public void ApplySettings()
        {
            Resize();
            if (_lastPreview != _settings.Preview)
            {
                _lastPreview = _settings.Preview;
                ShellIcons.ClearCache();
            }
            ApplyTheme();
            if (_shown) Position();
        }

        private void ApplyTheme()
        {
            if (_searchBorder == null || _bottomBar == null) return;
            FluentMaterial.Ink(_settings, out _fg, out _fgSoft, out _hover, out _fieldBg, out _line);
            Color baseColor = _settings.EffectiveColor();
            double lum = (0.2126 * baseColor.R + 0.7152 * baseColor.G + 0.0722 * baseColor.B) / 255.0;
            _root.RequestedTheme = lum > 0.55 ? ElementTheme.Light : ElementTheme.Dark;

            _root.BorderBrush = _line;
            Color ink0 = lum > 0.55 ? Color.FromArgb(255, 0x1A, 0x1A, 0x1A) : Color.FromArgb(255, 255, 255, 255);
            _searchBorder.Background = new SolidColorBrush(Color.FromArgb(0x14, ink0.R, ink0.G, ink0.B));
            _searchBorder.BorderBrush = _line;
            // Keep the focused/typing search field translucent so it matches acrylic/mica
            // instead of flashing the default opaque white TextControlBackgroundFocused.
            var fieldBrush = new SolidColorBrush(Color.FromArgb(0x14, ink0.R, ink0.G, ink0.B));
            _search.Background = fieldBrush;
            _search.Resources["TextControlBackground"] = fieldBrush;
            _search.Resources["TextControlBackgroundPointerOver"] = fieldBrush;
            _search.Resources["TextControlBackgroundFocused"] = fieldBrush;
            // Start-menu style: no accent focus underline; keep a subtle neutral border.
            var borderBrush = new SolidColorBrush(Color.FromArgb(0x24, ink0.R, ink0.G, ink0.B));
            _search.Resources["TextControlBorderBrush"] = borderBrush;
            _search.Resources["TextControlBorderBrushPointerOver"] = borderBrush;
            _search.Resources["TextControlBorderBrushFocused"] = borderBrush;
            if (_searchIcon != null) _searchIcon.Foreground = _fgSoft;
            _search.Foreground = _fg;
            _placeholder.Foreground = _fgSoft;
            _count.Foreground = _fgSoft;
            _empty.Foreground = _fgSoft;
            _bottomBar.BorderBrush = _line;
            Color ink = lum > 0.55 ? Color.FromArgb(255, 0x1A, 0x1A, 0x1A) : Color.FromArgb(255, 255, 255, 255);
            _bottomBar.Background = new SolidColorBrush(Color.FromArgb(0x10, ink.R, ink.G, ink.B));
            RebuildGrid();
            ApplyMaterial();
        }

        private void ApplyMaterial()
        {
            _backdrop.Apply(_settings, _root);
        }

        private void Position()
        {
            var da = DisplayArea.GetFromWindowId(this.AppWindow.Id, DisplayAreaFallback.Primary);
            var wa = da.WorkArea;
            double s = Scale;
            int w = (int)(_settings.PanelWidth * s), h = (int)(_settings.PanelHeight * s);
            int left = wa.X + (wa.Width - w) / 2;
            int top = wa.Y + wa.Height - h - (int)(12 * s);
            this.AppWindow.Move(new Windows.Graphics.PointInt32(left, top));
        }

        public void ShowPanel()
        {
            _taskbarHidePending = false;
            _taskbarTimer.Stop();
            _hiding = false;
            RefreshItems();
            Position();
            Native.RECT r;
            Native.GetWindowRect(_hwnd, out r);
            _finalTop = r.Top;
            _search.Text = "";
            Resize();
            Native.ShowWindow(_hwnd, Native.SW_SHOWNOACTIVATE);
            _shown = true;
            InstallMouseHook();
            // Do not auto-focus the search box; it activates on click or on first keystroke.
            if (_keySink != null) _keySink.Focus(FocusState.Programmatic);
            // Activating during Show makes the shell raise the taskbar above our
            // topmost button; deferring past the show transaction avoids that.
            _dq.TryEnqueue(DispatcherQueuePriority.Low, delegate { Native.ForceForeground(_hwnd); });
            AnimateIn();
        }

        private void AnimateIn()
        {
            var visual = Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.GetElementVisual(_root);
            var comp = visual.Compositor;
            var ease = comp.CreateCubicBezierEasingFunction(new Vector2(0f, 0f), new Vector2(0.2f, 1f));
            visual.Offset = new Vector3(0, 48, 0);
            visual.Opacity = 0.1f;
            var off = comp.CreateVector3KeyFrameAnimation();
            off.InsertKeyFrame(1f, Vector3.Zero, ease);
            off.Duration = TimeSpan.FromMilliseconds(300);
            visual.StartAnimation("Offset", off);
            var op = comp.CreateScalarKeyFrameAnimation();
            op.InsertKeyFrame(1f, 1f, ease);
            op.Duration = TimeSpan.FromMilliseconds(300);
            visual.StartAnimation("Opacity", op);
        }

        public void HidePanel()
        {
            if (!_shown || _hiding) return;
            _hiding = true;
            CancelDrag();
            var visual = Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.GetElementVisual(_root);
            var comp = visual.Compositor;
            var ease = comp.CreateCubicBezierEasingFunction(new Vector2(0.4f, 0f), new Vector2(1f, 1f));
            var off = comp.CreateVector3KeyFrameAnimation();
            off.InsertKeyFrame(1f, new Vector3(0, 32, 0), ease);
            off.Duration = TimeSpan.FromMilliseconds(200);
            var op = comp.CreateScalarKeyFrameAnimation();
            op.InsertKeyFrame(1f, 0f, ease);
            op.Duration = TimeSpan.FromMilliseconds(200);
            var batch = comp.CreateScopedBatch(CompositionBatchTypes.Animation);
            batch.Completed += delegate
            {
                _dq.TryEnqueue(delegate
                {
                    if (!_hiding) return;
                    Native.ShowWindow(_hwnd, Native.SW_HIDE);
                    _shown = false;
                    UninstallMouseHook();
                    visual.Offset = Vector3.Zero;
                    visual.Opacity = 1f;
                    _hiding = false;
                    if (PanelHidden != null) PanelHidden();
                });
            };
            visual.StartAnimation("Offset", off);
            visual.StartAnimation("Opacity", op);
            batch.End();
        }

        public void TogglePanel()
        {
            _taskbarHidePending = false;
            _taskbarTimer.Stop();
            if (_shown) HidePanel();
            else ShowPanel();
        }

        private void CloseOpenPopups()
        {
            try
            {
                if (_root.XamlRoot == null) return;
                foreach (var p in Microsoft.UI.Xaml.Media.VisualTreeHelper.GetOpenPopupsForXamlRoot(_root.XamlRoot))
                    p.IsOpen = false;
            }
            catch { }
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
            if (nCode >= 0 && _shown && !_hiding)
            {
                int m = wParam.ToInt32();
                if (m == Native.WM_LBUTTONDOWN || m == Native.WM_RBUTTONDOWN || m == Native.WM_MBUTTONDOWN)
                {
                    // While a menu/submenu/rename is open, clicks belong to it — unless
                    // they land in another process's window, which must dismiss all.
                    if (MenuBlocking())
                    {
                        var mi = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.MSLLHOOKSTRUCT));
                        IntPtr under = Native.WindowFromPoint(mi.pt);
                        uint upid;
                        Native.GetWindowThreadProcessIdOut(under, out upid);
                        if (under != _hwnd && upid != Native.GetCurrentProcessId())
                            _dq.TryEnqueue(delegate { CloseOpenPopups(); HidePanel(); });
                        return Native.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
                    }
                    var info = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.MSLLHOOKSTRUCT));
                    bool exempt = m == Native.WM_LBUTTONDOWN && IgnoreClickHwnd != IntPtr.Zero &&
                        Native.WindowFromPoint(info.pt) == IgnoreClickHwnd;
                    // A click on the taskbar (the pinned launcher) belongs to the toggle IPC,
                    // not to outside-click dismissal; also swallow the resulting deactivation.
                    IntPtr tray = Native.FindWindow("Shell_TrayWnd", null);
                    if (!exempt && tray != IntPtr.Zero)
                    {
                        Native.RECT tr;
                        Native.GetWindowRect(tray, out tr);
                        if (info.pt.x >= tr.Left && info.pt.x <= tr.Right && info.pt.y >= tr.Top && info.pt.y <= tr.Bottom)
                        {
                            _suppressDeactivateHide = true;
                            _taskbarHidePending = true;
                            _taskbarTimer.Start();
                            return Native.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
                        }
                    }
                    if (exempt)
                        return Native.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
                    // A right-click on the panel opens a context menu; it must never be
                    // treated as outside-dismissal (immediate or after hover alike).
                    if (m == Native.WM_RBUTTONDOWN)
                    {
                        Native.RECT pr;
                        Native.GetWindowRect(_hwnd, out pr);
                        if (info.pt.x >= pr.Left && info.pt.x <= pr.Right && info.pt.y >= pr.Top && info.pt.y <= pr.Bottom)
                            return Native.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
                    }
                    // Dismiss based on the ROOT window under the cursor: WinUI content is
                    // a child island, so WindowFromPoint != _hwnd even for inside clicks.
                    // A foreign/modeless window covering the panel is still "outside".
                    IntPtr underWnd = Native.WindowFromPoint(info.pt);
                    IntPtr rootWnd = Native.GetAncestor(underWnd, Native.GA_ROOT);
                    if (rootWnd != _hwnd)
                    {
                        uint upid;
                        Native.GetWindowThreadProcessIdOut(rootWnd, out upid);
                        // Own-process windows are exempt only while a modal shell dialog
                        // disables us; modeless ones (properties) count as outside.
                        if (upid != Native.GetCurrentProcessId() || Native.IsWindowEnabled(_hwnd))
                            _dq.TryEnqueue(delegate { HidePanel(); });
                    }
                }
            }
            return Native.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
        }
    }
}