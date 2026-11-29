using System;
using System.Collections.Generic;
using DesktopOrganizer;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace MyDesktopMenu.Ui
{
    public class SettingsWindow : Window
    {
        private readonly AppSettings _settings;
        private readonly Action _applyPanel;
        private readonly Action _applyTakeOver;
        private readonly Action _applyPolicy;
        private readonly Action _checkUpdate;
        private readonly Action _applyIcon;
        private Border _root;
        private SolidColorBrush _fg;
        private SolidColorBrush _fgSoft;
        private SolidColorBrush _line;
        private Slider _widthSlider;
        private Slider _heightSlider;
        private Slider _opacitySlider;
        private Slider _rSlider;
        private Slider _gSlider;
        private Slider _bSlider;
        private ToggleSwitch _takeOver;
        private ToggleSwitch _autoStart;
        private ComboBox _materialCombo;
        private ComboBox _colorModeCombo;
        private ComboBox _previewCombo;
        private StackPanel _customColorPanel;
        private UIElement _opacitySection;
        private UIElement _opacityRow;
        private TextBlock _opacityHint;
        private Border _preview;
        private TextBlock _widthVal;
        private TextBlock _heightVal;
        private TextBlock _opacityVal;
        private TextBlock _hexVal;
        private Button _pinBtn;
        private TextBlock _pinStatus;
        private Button _iconResetBtn;
        private TextBlock _iconStatus;
        private bool _loading = true;
        private bool _dragging;
        private Native.POINT _dragStart;
        private Windows.Graphics.PointInt32 _winStart;
        private BackdropHost _backdrop;
        private IntPtr _hwnd;
        private readonly List<TextBlock> _texts = new List<TextBlock>();
        private readonly List<Border> _cards = new List<Border>();

        public Action Dismissed;

        public SettingsWindow(AppSettings settings, Action applyPanel, Action applyTakeOver, Action applyPolicy, Action checkUpdate, Action applyIcon)
        {
            _settings = settings;
            _applyPanel = applyPanel;
            _applyTakeOver = applyTakeOver;
            _applyPolicy = applyPolicy;
            _checkUpdate = checkUpdate;
            _applyIcon = applyIcon;
            Title = "MyDesktopMenu · 设置";
            IntPtr hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
            _hwnd = hwnd;
            Native.HideFromTaskbar(hwnd);
            this.AppWindow.IsShownInSwitchers = false;
            this.AppWindow.TitleBar.ExtendsContentIntoTitleBar = true;
            this.AppWindow.Resize(new Windows.Graphics.SizeInt32(460, 680));
            FluentMaterial.StyleHwnd(hwnd);
            Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            var presenter = this.AppWindow.Presenter as OverlappedPresenter;
            if (presenter != null)
            {
                presenter.IsMaximizable = false;
                presenter.IsResizable = false;
            }
            CenterOnWorkArea();
            _backdrop = new BackdropHost(this);

            _root = new Border
            {
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                Background = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0))
            };
            var layout = new Grid();
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _root.Child = layout;
            Content = _root;
            _root.RequestedTheme = FluentMaterial.IsLight(_settings) ? ElementTheme.Light : ElementTheme.Dark;

            // Win11-style drag on the top strip. A system modal move loop would nest
            // the CoreMessaging pump and failfast, so move the window per pointer tick.
            var header = new Grid
            {
                Height = 44,
                Padding = new Thickness(24, 12, 24, 0),
                Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0))
            };
            var title = new TextBlock { Text = "设置", FontSize = 20, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
            _texts.Add(title);
            header.Children.Add(title);
            header.PointerPressed += delegate(object s, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
            {
                if (!e.GetCurrentPoint(header).Properties.IsLeftButtonPressed) return;
                Native.GetCursorPos(out _dragStart);
                _winStart = this.AppWindow.Position;
                _dragging = true;
                header.CapturePointer(e.Pointer);
                e.Handled = true;
            };
            header.PointerMoved += delegate(object s, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
            {
                if (!_dragging) return;
                Native.POINT c;
                Native.GetCursorPos(out c);
                this.AppWindow.Move(new Windows.Graphics.PointInt32(_winStart.X + c.x - _dragStart.x, _winStart.Y + c.y - _dragStart.y));
            };
            header.PointerReleased += delegate(object s, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e) { _dragging = false; };
            header.PointerCaptureLost += delegate(object s, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e) { _dragging = false; };
            Grid.SetRow(header, 0);
            layout.Children.Add(header);

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(24, 12, 24, 16) };
            Grid.SetRow(buttons, 2);
            var reset = new Button { Content = "恢复默认", FontSize = 13 };
            reset.Click += delegate
            {
                _settings.ResetDefaults();
                _settings.Save();
                LoadValues();
                Commit();
            };
            buttons.Children.Add(reset);
            var done = new Button { Content = "完成", FontSize = 13, Margin = new Thickness(8, 0, 0, 0), Style = (Style)Application.Current.Resources["AccentButtonStyle"] };
            done.Click += delegate { HideNow(); };
            buttons.Children.Add(done);
            layout.Children.Add(buttons);

            var body = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollMode = ScrollMode.Enabled, Content = body, Margin = new Thickness(24, 0, 24, 0) };
            Grid.SetRow(scroll, 1);
            layout.Children.Add(scroll);

            body.Children.Add(SectionLabel("接管与启动"));
            _takeOver = MakeToggle();
            _takeOver.Toggled += delegate { if (!_loading) { _settings.TakeOver = _takeOver.IsOn; _settings.FirstRunDone = true; CommitPolicy(); } };
            body.Children.Add(CardRow("接管桌面", "隐藏桌面图标，文件收纳进面板", _takeOver));
            _autoStart = MakeToggle();
            _autoStart.Toggled += delegate { if (!_loading) { _settings.AutoStart = _autoStart.IsOn; CommitPolicy(); } };
            body.Children.Add(CardRow("开机自启动", "登录进入桌面时即已接管", _autoStart));

            body.Children.Add(SectionLabel("任务栏"));
            _pinBtn = new Button { Content = "固定到任务栏", FontSize = 13, MinWidth = 120 };
            _pinBtn.Click += async delegate
            {
                _pinBtn.IsEnabled = false;
                bool ok = await TaskbarPin.PinAsync();
                if (!ok) _pinStatus.Text = "未能固定：可在开始菜单右键 MyDesktopMenu 手动固定";
                RefreshPinStatus();
            };
            body.Children.Add(CardRow("固定到任务栏", "原生固定按钮，支持拖动重排与原生动画", _pinBtn));
            _pinStatus = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
            _texts.Add(_pinStatus);
            body.Children.Add(_pinStatus);
            RefreshPinStatus();

            body.Children.Add(SectionLabel("应用图标"));
            var iconBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var iconPickBtn = new Button { Content = "选择图标…", FontSize = 13 };
            iconPickBtn.Click += delegate
            {
                string file = Native.PickIconFile(_hwnd);
                if (file == null) return;
                try
                {
                    AppIcon.Import(file);
                }
                catch
                {
                    _iconStatus.Text = "导入失败：文件不是有效的图标或图片";
                    return;
                }
                _settings.CustomIcon = true;
                _settings.Save();
                if (_applyIcon != null) _applyIcon();
                UpdateIconUi();
            };
            iconBtns.Children.Add(iconPickBtn);
            _iconResetBtn = new Button { Content = "恢复默认", FontSize = 13, Margin = new Thickness(8, 0, 0, 0) };
            _iconResetBtn.Click += delegate
            {
                _settings.CustomIcon = false;
                _settings.Save();
                AppIcon.Reset();
                if (_applyIcon != null) _applyIcon();
                UpdateIconUi();
            };
            iconBtns.Children.Add(_iconResetBtn);
            body.Children.Add(CardRow("自定义图标", "应用于托盘与任务栏按钮，支持 ico/png/jpg/bmp", iconBtns));
            _iconStatus = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
            _texts.Add(_iconStatus);
            body.Children.Add(_iconStatus);

            body.Children.Add(SectionLabel("面板大小"));
            _widthVal = new TextBlock();
            body.Children.Add(SliderRow("宽度", 480, 960, out _widthSlider, _widthVal, " px"));
            _heightVal = new TextBlock();
            body.Children.Add(SliderRow("高度", 480, 1000, out _heightSlider, _heightVal, " px"));

            body.Children.Add(SectionLabel("面板材质"));
            _materialCombo = MakeCombo(new string[] { "亚克力（开始菜单同款）", "云母（设置面板同款）" }, delegate(int i)
            {
                _settings.Material = i == 1 ? Native.BACKDROP_MICA : Native.BACKDROP_ACRYLIC;
                Commit();
            });
            body.Children.Add(CardRow("面板材质", "与 Win11 开始菜单/设置相同的原生背景", _materialCombo));

            body.Children.Add(SectionLabel("面板颜色"));
            _colorModeCombo = MakeCombo(new string[] { "跟随系统（默认，纯原生）", "自定义颜色" }, delegate(int i)
            {
                _settings.UseThemeColor = i == 0;
                Commit();
            });
            body.Children.Add(CardRow("面板颜色", "跟随开始菜单颜色，或自定义取色", _colorModeCombo));

            _customColorPanel = new StackPanel();
            var swatches = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            string[] presets = { "#2B2B2B", "#202020", "#F3F3F3", "#1F3A5F", "#14403C", "#3A2A55", "#4A2530", "#23402A" };
            foreach (string hex in presets)
            {
                Color c = ParseHex(hex);
                var sw = new Border
                {
                    Width = 28,
                    Height = 28,
                    CornerRadius = new CornerRadius(14),
                    Background = new SolidColorBrush(c),
                    BorderThickness = new Thickness(1),
                    Margin = new Thickness(0, 0, 8, 0)
                };
                sw.PointerReleased += delegate(object s, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
                {
                    if (e.GetCurrentPoint(sw).Properties.PointerUpdateKind != Microsoft.UI.Input.PointerUpdateKind.LeftButtonReleased) return;
                    _settings.ColorR = c.R; _settings.ColorG = c.G; _settings.ColorB = c.B;
                    _settings.UseThemeColor = false;
                    LoadValues();
                    Commit();
                };
                swatches.Children.Add(sw);
            }
            _customColorPanel.Children.Add(swatches);
            _customColorPanel.Children.Add(ColorSliderRow("红", out _rSlider));
            _customColorPanel.Children.Add(ColorSliderRow("绿", out _gSlider));
            _customColorPanel.Children.Add(ColorSliderRow("蓝", out _bSlider));
            var previewRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
            _preview = new Border { Width = 48, Height = 24, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1) };
            _hexVal = new TextBlock { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            _texts.Add(_hexVal);
            previewRow.Children.Add(_preview);
            previewRow.Children.Add(_hexVal);
            _customColorPanel.Children.Add(previewRow);
            body.Children.Add(_customColorPanel);

            body.Children.Add(SectionLabel("文件预览"));
            _previewCombo = MakeCombo(new string[] { "图片预览（默认）", "不预览" }, delegate(int i)
            {
                _settings.Preview = i == 0;
                Commit();
            });
            body.Children.Add(CardRow("文件预览", "面板内与桌面一致的缩略图与快捷方式角标", _previewCombo));

            _opacitySection = SectionLabel("透明度");
            body.Children.Add(_opacitySection);
            _opacityVal = new TextBlock();
            _opacityRow = SliderRow("色罩浓度", 30, 100, out _opacitySlider, _opacityVal, " %");
            body.Children.Add(_opacityRow);
            _opacityHint = new TextBlock
            {
                Text = "跟随系统颜色时使用 Win11 原生透明度，无需调节。",
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 0)
            };
            _texts.Add(_opacityHint);
            body.Children.Add(_opacityHint);

            body.Children.Add(SectionLabel("更新"));
            var checkBtn = new Button { Content = "检查更新", FontSize = 13, HorizontalAlignment = HorizontalAlignment.Left };
            checkBtn.Click += delegate { if (_checkUpdate != null) _checkUpdate(); };
            body.Children.Add(checkBtn);

            LoadValues();
            ApplyTheme();
            _backdrop.Apply(_settings, _root);
            _root.KeyDown += delegate(object s, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
            {
                if (e.Key == Windows.System.VirtualKey.Escape) HideNow();
            };
            Activate();
        }

        // Window.Close() on code-only WinUI windows AVs during island teardown; hide instead
        private void HideNow()
        {
            Native.ShowWindow(_hwnd, Native.SW_HIDE);
            if (Dismissed != null) Dismissed();
        }

        public void Reopen()
        {
            LoadValues();
            ApplyTheme();
            _backdrop.Apply(_settings, _root);
            CenterOnWorkArea();
            Native.ShowWindow(_hwnd, Native.SW_SHOWNOACTIVATE);
            Activate();
        }

        private void CenterOnWorkArea()
        {
            var da = DisplayArea.GetFromWindowId(this.AppWindow.Id, DisplayAreaFallback.Primary);
            var wa = da.WorkArea;
            this.AppWindow.Move(new Windows.Graphics.PointInt32(wa.X + (wa.Width - 460) / 2, wa.Y + (wa.Height - 680) / 2));
        }

        private static Color ParseHex(string hex)
        {
            hex = hex.TrimStart('#');
            return Color.FromArgb(255,
                Convert.ToByte(hex.Substring(0, 2), 16),
                Convert.ToByte(hex.Substring(2, 2), 16),
                Convert.ToByte(hex.Substring(4, 2), 16));
        }

        private ComboBox MakeCombo(string[] options, Action<int> onChange)
        {
            var cb = new ComboBox { FontSize = 13, MinWidth = 168, VerticalAlignment = VerticalAlignment.Center };
            foreach (string o in options) cb.Items.Add(o);
            cb.SelectionChanged += delegate { if (!_loading && onChange != null) onChange(cb.SelectedIndex); };
            return cb;
        }

        private static ToggleSwitch MakeToggle()
        {
            return new ToggleSwitch
            {
                OnContent = null,
                OffContent = null,
                MinWidth = 0,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        private void UpdateIconUi()
        {
            bool custom = AppIcon.ResolvePath(_settings) != null;
            _iconStatus.Text = custom ? "当前：自定义图标" : "当前：默认图标";
            _iconResetBtn.IsEnabled = custom;
        }

        private UIElement CardRow(string title, string desc, FrameworkElement control)
        {
            var row = new Border
            {
                CornerRadius = new CornerRadius(4),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 4)
            };
            _cards.Add(row);
            StyleCard(row);
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(new TextBlock { Text = title, FontSize = 13 });
            if (desc != null)
                sp.Children.Add(new TextBlock { Text = desc, FontSize = 12, Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap, Foreground = (SolidColorBrush)Application.Current.Resources["TextFillColorSecondaryBrush"] });
            Grid.SetColumn(sp, 0);
            g.Children.Add(sp);
            Grid.SetColumn(control, 1);
            g.Children.Add(control);
            row.Child = g;
            return row;
        }

        private void StyleCard(Border row)
        {
            if (_settings.Material == Native.BACKDROP_MICA)
            {
                row.Background = (SolidColorBrush)Application.Current.Resources["CardBackgroundFillColorDefaultBrush"];
                row.BorderBrush = (SolidColorBrush)Application.Current.Resources["CardStrokeColorDefaultBrush"];
            }
            else
            {
                FluentMaterial.CardInk(FluentMaterial.IsLight(_settings), out SolidColorBrush bg, out SolidColorBrush st);
                row.Background = bg;
                row.BorderBrush = st;
            }
        }

        private UIElement ColorSliderRow(string label, out Slider slider)
        {
            var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var lbl = new TextBlock { Text = label, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            _texts.Add(lbl);
            Grid.SetColumn(lbl, 0);
            row.Children.Add(lbl);
            slider = new Slider { Minimum = 0, Maximum = 255, StepFrequency = 1, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(slider, 1);
            row.Children.Add(slider);
            slider.ValueChanged += delegate
            {
                if (_loading) return;
                _settings.ColorR = (byte)_rSlider.Value;
                _settings.ColorG = (byte)_gSlider.Value;
                _settings.ColorB = (byte)_bSlider.Value;
                _settings.UseThemeColor = false;
                Commit();
            };
            return row;
        }

        private TextBlock SectionLabel(string text)
        {
            var tb = new TextBlock
            {
                Text = text,
                FontSize = 14,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Margin = new Thickness(0, 14, 0, 6)
            };
            _texts.Add(tb);
            return tb;
        }

        private UIElement SliderRow(string label, double min, double max, out Slider slider, TextBlock valueText, string unit)
        {
            slider = new Slider { Minimum = min, Maximum = max, StepFrequency = 1, Width = 168, VerticalAlignment = VerticalAlignment.Center };
            valueText.FontSize = 12;
            _texts.Add(valueText);
            valueText.Width = 52;
            valueText.VerticalAlignment = VerticalAlignment.Center;
            valueText.TextAlignment = TextAlignment.Right;
            var ctrl = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            ctrl.Children.Add(slider);
            ctrl.Children.Add(valueText);
            string u = unit;
            TextBlock vt = valueText;
            Slider sl = slider;
            slider.ValueChanged += delegate
            {
                vt.Text = ((int)sl.Value) + u;
                if (_loading || _widthSlider == null || _heightSlider == null || _opacitySlider == null) return;
                _settings.PanelWidth = _widthSlider.Value;
                _settings.PanelHeight = _heightSlider.Value;
                _settings.Opacity = _opacitySlider.Value / 100.0;
                Commit();
            };
            return CardRow(label, null, ctrl);
        }

        private void LoadValues()
        {
            _loading = true;
            _widthSlider.Value = _settings.PanelWidth;
            _heightSlider.Value = _settings.PanelHeight;
            _opacitySlider.Value = Math.Round(_settings.Opacity * 100);
            _materialCombo.SelectedIndex = _settings.Material == Native.BACKDROP_MICA ? 1 : 0;
            _colorModeCombo.SelectedIndex = _settings.UseThemeColor ? 0 : 1;
            _previewCombo.SelectedIndex = _settings.Preview ? 0 : 1;
            _takeOver.IsOn = _settings.TakeOver;
            _autoStart.IsOn = _settings.AutoStart;
            _rSlider.Value = _settings.ColorR;
            _gSlider.Value = _settings.ColorG;
            _bSlider.Value = _settings.ColorB;
            _loading = false;
            UpdateColorUi();
            UpdateIconUi();
        }

        private async void RefreshPinStatus()
        {
            bool pinned = await TaskbarPin.IsPinnedAsync();
            // The shell API cannot unpin, so a pinned button is a disabled "已固定" state.
            _pinBtn.Content = pinned ? "已固定" : "固定到任务栏";
            _pinBtn.IsEnabled = !pinned;
            _pinStatus.Text = pinned ? "已固定：可像普通应用一样拖动排序" : "未固定：点击按钮固定（系统会请求确认）";
        }

        private void UpdateColorUi()
        {
            _customColorPanel.Visibility = _settings.UseThemeColor ? Visibility.Collapsed : Visibility.Visible;
            _opacitySection.Visibility = _settings.UseThemeColor ? Visibility.Collapsed : Visibility.Visible;
            _opacityRow.Visibility = _settings.UseThemeColor ? Visibility.Collapsed : Visibility.Visible;
            _opacityHint.Visibility = _settings.UseThemeColor ? Visibility.Visible : Visibility.Collapsed;
            Color c = _settings.CustomColor();
            _preview.Background = new SolidColorBrush(c);
            _preview.BorderBrush = _line;
            _hexVal.Text = string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
        }

        private void Commit()
        {
            _settings.Clamp();
            _settings.Save();
            UpdateColorUi();
            ApplyTheme();
            if (_applyPanel != null) _applyPanel();
            _backdrop.Apply(_settings, _root);
        }

        // Takeover/autostart are policy-only; re-applying material/theme here made
        // the settings window flicker on every toggle.
        private void CommitPolicy()
        {
            _settings.Save();
            if (_applyTakeOver != null) _applyTakeOver();
            if (_applyPolicy != null) _applyPolicy();
        }

        private void ApplyTheme()
        {
            FluentMaterial.Ink(_settings, out _fg, out _fgSoft, out _, out _, out _line);
            _root.RequestedTheme = FluentMaterial.IsLight(_settings) ? ElementTheme.Light : ElementTheme.Dark;
            _root.BorderBrush = _line;
            foreach (TextBlock tb in _texts) tb.Foreground = _fg;
            foreach (Border card in _cards) StyleCard(card);
            _opacityHint.Foreground = _fgSoft;
        }
    }
}