using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Data;
using System.Windows.Media;

namespace DesktopOrganizer
{
    public class SettingsWindow : Window
    {
        private readonly AppSettings _settings;
        private readonly Action _applyPanel;
        private readonly Action _applyTakeOver;
        private readonly Action _applyPolicy;
        private readonly Action _checkUpdate;
        private IntPtr _hwnd;
        private Border _root;
        private SolidColorBrush _fg;
        private SolidColorBrush _fgSoft;
        private SolidColorBrush _hover;
        private SolidColorBrush _fieldBg;
        private SolidColorBrush _line;
        private Slider _widthSlider;
        private Slider _heightSlider;
        private Slider _opacitySlider;
        private Slider _rSlider;
        private Slider _gSlider;
        private Slider _bSlider;
        private CheckBox _takeOver;
        private CheckBox _autoStart;
        private ComboBox _materialCombo;
        private ComboBox _colorModeCombo;
        private ComboBox _previewCombo;
        private SolidColorBrush _cardBg;
        private readonly System.Collections.Generic.List<Border> _cards = new System.Collections.Generic.List<Border>();
        private readonly System.Collections.Generic.List<ComboBox> _combos = new System.Collections.Generic.List<ComboBox>();
        private StackPanel _customColorPanel;
        private UIElement _opacitySection;
        private UIElement _opacityRow;
        private TextBlock _opacityHint;
        private Border _preview;
        private TextBlock _widthVal;
        private TextBlock _heightVal;
        private TextBlock _opacityVal;
        private TextBlock _hexVal;
        private TextBox _updateUrl;
        private bool _loading = true;
        private readonly System.Collections.Generic.List<TextBlock> _texts = new System.Collections.Generic.List<TextBlock>();
        private readonly System.Collections.Generic.List<TextBlock> _cardTexts = new System.Collections.Generic.List<TextBlock>();
        private readonly System.Collections.Generic.List<CheckBox> _checks = new System.Collections.Generic.List<CheckBox>();
        private readonly System.Collections.Generic.List<Border> _buttonBorders = new System.Collections.Generic.List<Border>();

        public SettingsWindow(AppSettings settings, Action applyPanel, Action applyTakeOver, Action applyPolicy, Action checkUpdate)
        {
            _settings = settings;
            _applyPanel = applyPanel;
            _applyTakeOver = applyTakeOver;
            _applyPolicy = applyPolicy;
            _checkUpdate = checkUpdate;
            Title = "MyDesktopMenu · 设置";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            Width = 460;
            Height = 680;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            _root = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Background = Brushes.Transparent };
            var layout = new DockPanel { Margin = new Thickness(24, 20, 24, 16) };
            _root.Child = layout;
            Content = _root;

            var title = new TextBlock { Text = "设置", FontSize = 20, FontWeight = FontWeights.SemiBold };
            _texts.Add(title);
            DockPanel.SetDock(title, Dock.Top);
            layout.Children.Add(title);

            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 12, 0, 0)
            };
            DockPanel.SetDock(buttons, Dock.Bottom);
            buttons.Children.Add(MakeButton("恢复默认", delegate
            {
                _settings.ResetDefaults();
                _settings.Save();
                LoadValues();
                Commit(false);
            }));
            var done = MakeButton("完成", delegate { Close(); });
            done.Margin = new Thickness(8, 0, 0, 0);
            buttons.Children.Add(done);
            layout.Children.Add(buttons);

            var body = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = body };
            layout.Children.Add(scroll);

            body.Children.Add(SectionLabel("接管与启动"));
            _takeOver = new CheckBox { Content = "接管桌面（隐藏桌面图标，文件收纳进面板）", FontSize = 13, Margin = new Thickness(0, 4, 0, 6) };
            _checks.Add(_takeOver);
            _takeOver.Checked += delegate { if (!_loading) { _settings.TakeOver = true; _settings.FirstRunDone = true; Commit(true); } };
            _takeOver.Unchecked += delegate { if (!_loading) { _settings.TakeOver = false; _settings.FirstRunDone = true; Commit(true); } };
            body.Children.Add(_takeOver);
            _autoStart = new CheckBox { Content = "开机自启动（登录进入桌面时即已接管）", FontSize = 13, Margin = new Thickness(0, 0, 0, 4) };
            _checks.Add(_autoStart);
            _autoStart.Checked += delegate { if (!_loading) { _settings.AutoStart = true; Commit(true); } };
            _autoStart.Unchecked += delegate { if (!_loading) { _settings.AutoStart = false; Commit(true); } };
            body.Children.Add(_autoStart);

            body.Children.Add(SectionLabel("面板大小"));
            _widthVal = new TextBlock();
            body.Children.Add(SliderRow("宽度", 480, 960, out _widthSlider, _widthVal, " px"));
            _heightVal = new TextBlock();
            body.Children.Add(SliderRow("高度", 480, 1000, out _heightSlider, _heightVal, " px"));

            body.Children.Add(SectionLabel("面板材质"));
            _materialCombo = MakeCombo(new string[] { "亚克力（开始菜单同款）", "云母（设置面板同款）" }, delegate(int i)
            {
                _settings.Material = i == 1 ? Native.BACKDROP_MICA : Native.BACKDROP_ACRYLIC;
                Commit(false);
            });
            body.Children.Add(CardRow("", "面板材质", "与 Win11 开始菜单/设置相同的原生背景", _materialCombo));

            body.Children.Add(SectionLabel("面板颜色"));
            _colorModeCombo = MakeCombo(new string[] { "跟随系统（默认，纯原生）", "自定义颜色" }, delegate(int i)
            {
                _settings.UseThemeColor = i == 0;
                Commit(false);
            });
            body.Children.Add(CardRow("", "面板颜色", "跟随开始菜单颜色，或自定义取色", _colorModeCombo));

            _customColorPanel = new StackPanel();
            var swatches = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            string[] presets = { "#2B2B2B", "#202020", "#F3F3F3", "#1F3A5F", "#14403C", "#3A2A55", "#4A2530", "#23402A" };
            foreach (string hex in presets)
            {
                Color c = (Color)ColorConverter.ConvertFromString(hex);
                var sw = new Border
                {
                    Width = 28,
                    Height = 28,
                    CornerRadius = new CornerRadius(14),
                    Background = new SolidColorBrush(c),
                    BorderThickness = new Thickness(1),
                    Margin = new Thickness(0, 0, 8, 0),
                    Cursor = Cursors.Hand
                };
                sw.MouseLeftButtonUp += delegate
                {
                    _settings.ColorR = c.R; _settings.ColorG = c.G; _settings.ColorB = c.B;
                    _settings.UseThemeColor = false;
                    LoadValues();
                    Commit(false);
                };
                swatches.Children.Add(sw);
            }
            _customColorPanel.Children.Add(swatches);
            _customColorPanel.Children.Add(ColorSliderRow("红", ref _rSlider));
            _customColorPanel.Children.Add(ColorSliderRow("绿", ref _gSlider));
            _customColorPanel.Children.Add(ColorSliderRow("蓝", ref _bSlider));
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
                Commit(false);
            });
            body.Children.Add(CardRow("", "文件预览", "面板内与桌面相同的缩略图；快捷方式不带箭头", _previewCombo));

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
            var verText = new TextBlock
            {
                Text = "当前版本 v" + System.Reflection.Assembly.GetExecutingAssembly().GetName().Version.ToString(),
                FontSize = 12,
                Margin = new Thickness(0, 2, 0, 8)
            };
            _texts.Add(verText);
            body.Children.Add(verText);
            var checkBtn = MakeButton("检查更新", delegate { if (_checkUpdate != null) _checkUpdate(); });
            checkBtn.HorizontalAlignment = HorizontalAlignment.Left;
            body.Children.Add(checkBtn);
            var urlLabel = new TextBlock { Text = "更新源地址（version.json 的 URL）", FontSize = 12, Margin = new Thickness(0, 12, 0, 4) };
            _texts.Add(urlLabel);
            body.Children.Add(urlLabel);
            _updateUrl = new TextBox
            {
                FontSize = 12,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 6, 8, 6),
                AcceptsReturn = false
            };
            _updateUrl.LostFocus += delegate
            {
                _settings.UpdateUrl = _updateUrl.Text.Trim();
                _settings.Save();
            };
            body.Children.Add(_updateUrl);

            LoadValues();
            ApplyTheme();

            SourceInitialized += delegate
            {
                _hwnd = new WindowInteropHelper(this).Handle;
                FluentMaterial.Apply(_hwnd, _settings, _root);
            };
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Escape) Close(); };
        }

        private ComboBox MakeCombo(string[] options, Action<int> onChange)
        {
            var cb = new ComboBox
            {
                FontSize = 13,
                MinWidth = 168,
                Height = 32,
                BorderThickness = new Thickness(1),
                Template = BuildComboTemplate(),
                VerticalAlignment = VerticalAlignment.Center
            };
            foreach (string o in options) cb.Items.Add(o);
            cb.SelectionChanged += delegate { if (!_loading && onChange != null) onChange(cb.SelectedIndex); };
            _combos.Add(cb);
            return cb;
        }

        private static ControlTemplate BuildComboTemplate()
        {
            var rs = new RelativeSource(RelativeSourceMode.TemplatedParent);
            var ct = new ControlTemplate(typeof(ComboBox));
            var bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            bd.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            bd.SetBinding(Border.BackgroundProperty, new Binding("Background") { RelativeSource = rs });
            bd.SetBinding(Border.BorderBrushProperty, new Binding("BorderBrush") { RelativeSource = rs });
            var grid = new FrameworkElementFactory(typeof(Grid));
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetBinding(ContentPresenter.ContentProperty, new Binding("SelectionBoxItem") { RelativeSource = rs });
            cp.SetValue(ContentPresenter.MarginProperty, new Thickness(10, 0, 28, 0));
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            var chev = new FrameworkElementFactory(typeof(System.Windows.Shapes.Path));
            chev.SetValue(System.Windows.Shapes.Path.DataProperty, Geometry.Parse("M 0 0 L 4 4 L 8 0"));
            chev.SetValue(System.Windows.Shapes.Path.StrokeThicknessProperty, 1.4);
            chev.SetBinding(System.Windows.Shapes.Path.StrokeProperty, new Binding("Foreground") { RelativeSource = rs });
            chev.SetValue(System.Windows.Shapes.Path.HorizontalAlignmentProperty, HorizontalAlignment.Right);
            chev.SetValue(System.Windows.Shapes.Path.VerticalAlignmentProperty, VerticalAlignment.Center);
            chev.SetValue(System.Windows.Shapes.Path.MarginProperty, new Thickness(0, 0, 10, 0));
            chev.SetValue(System.Windows.Shapes.Path.IsHitTestVisibleProperty, false);
            var tb = new FrameworkElementFactory(typeof(System.Windows.Controls.Primitives.ToggleButton));
            tb.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, new Binding("IsDropDownOpen") { RelativeSource = rs, Mode = BindingMode.TwoWay });
            tb.SetValue(System.Windows.Controls.Primitives.ToggleButton.FocusableProperty, false);
            var tt = new ControlTemplate(typeof(System.Windows.Controls.Primitives.ToggleButton));
            var tbd = new FrameworkElementFactory(typeof(Border));
            tbd.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            tt.VisualTree = tbd;
            tb.SetValue(System.Windows.Controls.Primitives.ToggleButton.TemplateProperty, tt);
            var popup = new FrameworkElementFactory(typeof(System.Windows.Controls.Primitives.Popup), "PART_Popup");
            popup.SetValue(System.Windows.Controls.Primitives.Popup.AllowsTransparencyProperty, true);
            popup.SetValue(System.Windows.Controls.Primitives.Popup.PlacementProperty, System.Windows.Controls.Primitives.PlacementMode.Bottom);
            popup.SetBinding(System.Windows.Controls.Primitives.Popup.PlacementTargetProperty, new Binding(".") { RelativeSource = rs });
            popup.SetBinding(System.Windows.Controls.Primitives.Popup.IsOpenProperty, new Binding("IsDropDownOpen") { RelativeSource = rs });
            var pbd = new FrameworkElementFactory(typeof(Border));
            pbd.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            pbd.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            pbd.SetBinding(Border.BackgroundProperty, new Binding("Tag") { RelativeSource = rs });
            pbd.SetBinding(Border.BorderBrushProperty, new Binding("BorderBrush") { RelativeSource = rs });
            pbd.SetValue(Border.MarginProperty, new Thickness(0, 2, 0, 0));
            pbd.SetValue(Border.PaddingProperty, new Thickness(0, 4, 0, 4));
            pbd.AppendChild(new FrameworkElementFactory(typeof(ItemsPresenter)));
            popup.AppendChild(pbd);
            grid.AppendChild(cp);
            grid.AppendChild(chev);
            grid.AppendChild(tb);
            grid.AppendChild(popup);
            bd.AppendChild(grid);
            ct.VisualTree = bd;
            return ct;
        }

        private UIElement CardRow(string glyph, string title, string desc, UIElement control)
        {
            var row = new Border
            {
                CornerRadius = new CornerRadius(4),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 4),
                Background = Brushes.Transparent
            };
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var ic = new TextBlock
            {
                Text = glyph,
                FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize = 16,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 12, 0)
            };
            _cardTexts.Add(ic);
            Grid.SetColumn(ic, 0);
            g.Children.Add(ic);
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var t = new TextBlock { Text = title, FontSize = 13 };
            _cardTexts.Add(t);
            var d = new TextBlock { Text = desc, FontSize = 12, Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap };
            _cardTexts.Add(d);
            sp.Children.Add(t);
            sp.Children.Add(d);
            Grid.SetColumn(sp, 1);
            g.Children.Add(sp);
            Grid.SetColumn(control, 2);
            g.Children.Add(control);
            row.Child = g;
            _cards.Add(row);
            return row;
        }

        private UIElement ColorSliderRow(string label, ref Slider slider)
        {
            var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var lbl = new TextBlock { Text = label, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            _texts.Add(lbl);
            Grid.SetColumn(lbl, 0);
            row.Children.Add(lbl);
            slider = new Slider { Minimum = 0, Maximum = 255, IsSnapToTickEnabled = true, TickFrequency = 1, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(slider, 1);
            row.Children.Add(slider);
            slider.ValueChanged += delegate
            {
                if (_loading) return;
                _settings.ColorR = (byte)_rSlider.Value;
                _settings.ColorG = (byte)_gSlider.Value;
                _settings.ColorB = (byte)_bSlider.Value;
                _settings.UseThemeColor = false;
                Commit(false);
            };
            return row;
        }

        private TextBlock SectionLabel(string text)
        {
            var tb = new TextBlock
            {
                Text = text,
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 14, 0, 6)
            };
            _texts.Add(tb);
            return tb;
        }

        private UIElement SliderRow(string label, double min, double max, out Slider slider, TextBlock valueText, string unit)
        {
            var row = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
            var lbl = new TextBlock { Text = label, FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
            _texts.Add(lbl);
            Grid.SetColumn(lbl, 0);
            row.Children.Add(lbl);
            slider = new Slider { Minimum = min, Maximum = max, IsSnapToTickEnabled = true, TickFrequency = 1, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(slider, 1);
            row.Children.Add(slider);
            valueText.FontSize = 12;
            _texts.Add(valueText);
            valueText.VerticalAlignment = VerticalAlignment.Center;
            valueText.TextAlignment = TextAlignment.Right;
            Grid.SetColumn(valueText, 2);
            row.Children.Add(valueText);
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
                Commit(false);
            };
            return row;
        }

        private Border MakeButton(string text, Action onClick)
        {
            var tb = new TextBlock { Text = text, FontSize = 13 };
            _texts.Add(tb);
            var btn = new Border
            {
                Child = tb,
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(16, 8, 16, 8),
                BorderThickness = new Thickness(1),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand
            };
            btn.MouseEnter += delegate { btn.Background = _hover; };
            btn.MouseLeave += delegate { btn.Background = Brushes.Transparent; };
            btn.MouseLeftButtonUp += delegate { onClick(); };
            btn.Tag = tb;
            _buttonBorders.Add(btn);
            return btn;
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
            _takeOver.IsChecked = _settings.TakeOver;
            _autoStart.IsChecked = _settings.AutoStart;
            _rSlider.Value = _settings.ColorR;
            _gSlider.Value = _settings.ColorG;
            _bSlider.Value = _settings.ColorB;
            _updateUrl.Text = _settings.UpdateUrl;
            _loading = false;
            UpdateColorUi();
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

        private void Commit(bool takeOverChanged)
        {
            _settings.Clamp();
            _settings.Save();
            UpdateColorUi();
            ApplyTheme();
            if (_applyPanel != null) _applyPanel();
            if (takeOverChanged && _applyTakeOver != null) _applyTakeOver();
            if (takeOverChanged && _applyPolicy != null) _applyPolicy();
            FluentMaterial.Apply(_hwnd, _settings, _root);
        }

        private void ApplyTheme()
        {
            FluentMaterial.Ink(_settings, out _fg, out _fgSoft, out _hover, out _fieldBg, out _line);
            _root.BorderBrush = _line;
            foreach (TextBlock tb in _texts) tb.Foreground = _fg;
            foreach (CheckBox cb in _checks) cb.Foreground = _fg;
            foreach (Border bb in _buttonBorders) bb.BorderBrush = _line;
            _opacityHint.Foreground = _fgSoft;
            _updateUrl.Foreground = _fg;
            _updateUrl.BorderBrush = _line;
            _updateUrl.CaretBrush = _fg;
            bool light = AppSettings.IsSystemLightTheme();
            _cardBg = new SolidColorBrush(light ? Color.FromRgb(0xFB, 0xFB, 0xFB) : Color.FromRgb(0x2D, 0x2D, 0x2D));
            _cardBg.Freeze();
            Color cardInk = light ? Color.FromRgb(0x1A, 0x1A, 0x1A) : Colors.White;
            var cardFg = new SolidColorBrush(cardInk);
            var cardLine = new SolidColorBrush(Color.FromArgb(0x22, cardInk.R, cardInk.G, cardInk.B));
            cardFg.Freeze(); cardLine.Freeze();
            foreach (TextBlock tb in _cardTexts) tb.Foreground = cardFg;
            foreach (Border card in _cards)
            {
                card.Background = _cardBg;
                card.BorderBrush = cardLine;
            }
            foreach (ComboBox cb in _combos)
            {
                cb.Foreground = cardFg;
                cb.Background = _cardBg;
                cb.BorderBrush = cardLine;
                cb.Tag = _cardBg;
                var st = new Style(typeof(ComboBoxItem));
                st.Setters.Add(new Setter(ComboBoxItem.PaddingProperty, new Thickness(10, 6, 10, 6)));
                st.Setters.Add(new Setter(ComboBoxItem.ForegroundProperty, cardFg));
                cb.ItemContainerStyle = st;
            }
        }
    }
}