using System;
using DesktopOrganizer;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace MyDesktopMenu.Ui
{
    // First-run onboarding shown after install (any launch path). Lets the user pick
    // takeover / autostart / taskbar pin / panel size before the panel is used.
    public class ConsentWindow : Window
    {
        private readonly AppSettings _settings;
        private readonly Action _onDone;
        private Border _root;
        private bool _done;
        private BackdropHost _backdrop;
        private IntPtr _hwnd;
        private ToggleSwitch _takeOver;
        private ToggleSwitch _autoStart;
        private ComboBox _size;
        private TextBlock _pinStatus;

        public ConsentWindow(AppSettings settings, Action onDone)
        {
            _settings = settings;
            _onDone = onDone;
            Title = "MyDesktopMenu · 引导";
            IntPtr hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
            _hwnd = hwnd;
            Native.HideFromTaskbar(hwnd);
            this.AppWindow.IsShownInSwitchers = false;
            this.AppWindow.TitleBar.ExtendsContentIntoTitleBar = true;
            this.AppWindow.Resize(new Windows.Graphics.SizeInt32(480, 560));
            FluentMaterial.StyleHwnd(hwnd);
            Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            CenterOnScreen();
            _backdrop = new BackdropHost(this);

            SolidColorBrush fg, fgSoft, hover, fieldBg, line;
            FluentMaterial.Ink(settings, out fg, out fgSoft, out hover, out fieldBg, out line);

            _root = new Border
            {
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                BorderBrush = line,
                Background = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0))
            };
            var stack = new StackPanel { Margin = new Thickness(28, 24, 28, 22) };
            _root.Child = stack;
            Content = _root;
            _root.RequestedTheme = FluentMaterial.IsLight(settings) ? ElementTheme.Light : ElementTheme.Dark;

            stack.Children.Add(new TextBlock { Text = "欢迎使用 MyDesktopMenu", FontSize = 19, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = fg });
            stack.Children.Add(new TextBlock
            {
                Text = "开始前的几个基本设置，之后可随时在“设置”中更改。",
                FontSize = 13,
                Foreground = fgSoft,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 0)
            });

            _takeOver = MakeToggle(true);
            stack.Children.Add(Row("接管桌面", "隐藏桌面图标，文件收纳进面板；退出即恢复", _takeOver, fg, fgSoft));
            _autoStart = MakeToggle(false);
            stack.Children.Add(Row("开机自启动", "登录进入桌面时自动接管", _autoStart, fg, fgSoft));

            var pinBtn = new Button { Content = "固定到任务栏", FontSize = 13, MinWidth = 120 };
            _pinStatus = new TextBlock { FontSize = 12, Foreground = fgSoft, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
            pinBtn.Click += async delegate
            {
                pinBtn.IsEnabled = false;
                bool ok = await TaskbarPin.PinAsync();
                if (!ok) _pinStatus.Text = "未能固定：可稍后在设置中固定";
                await RefreshPin(pinBtn);
            };
            _ = RefreshPin(pinBtn);
            var pinRow = Row("固定到任务栏", "原生固定按钮，一键开关面板", pinBtn, fg, fgSoft);
            stack.Children.Add(pinRow);
            stack.Children.Add(_pinStatus);

            _size = new ComboBox { FontSize = 13, MinWidth = 168, VerticalAlignment = VerticalAlignment.Center };
            _size.Items.Add("默认（640 × 740）");
            _size.Items.Add("紧凑（520 × 600）");
            _size.Items.Add("宽松（800 × 900）");
            _size.SelectedIndex = 0;
            stack.Children.Add(Row("面板大小", "也可稍后在设置中用滑条微调", _size, fg, fgSoft));

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
            var done = new Button { Content = "完成", FontSize = 13, Style = (Style)Application.Current.Resources["AccentButtonStyle"] };
            done.Click += delegate { Finish(); };
            buttons.Children.Add(done);
            stack.Children.Add(buttons);

            _backdrop.Apply(settings, _root);
            _root.KeyDown += delegate(object s, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
            {
                if (e.Key == Windows.System.VirtualKey.Escape) Finish();
            };
            Activate();
        }

        private static ToggleSwitch MakeToggle(bool on)
        {
            return new ToggleSwitch { IsOn = on, OnContent = null, OffContent = null, MinWidth = 0, VerticalAlignment = VerticalAlignment.Center };
        }

        private UIElement Row(string title, string desc, FrameworkElement ctrl, SolidColorBrush fg, SolidColorBrush fgSoft)
        {
            var row = new Border
            {
                CornerRadius = new CornerRadius(4),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 6)
            };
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
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(new TextBlock { Text = title, FontSize = 13, Foreground = fg });
            sp.Children.Add(new TextBlock { Text = desc, FontSize = 12, Foreground = fgSoft, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
            Grid.SetColumn(sp, 0);
            g.Children.Add(sp);
            Grid.SetColumn(ctrl, 1);
            g.Children.Add(ctrl);
            row.Child = g;
            return row;
        }

        private async System.Threading.Tasks.Task RefreshPin(Button pinBtn)
        {
            bool pinned = await TaskbarPin.IsPinnedAsync();
            pinBtn.Content = pinned ? "已固定" : "固定到任务栏";
            pinBtn.IsEnabled = !pinned;
            _pinStatus.Text = pinned ? "已固定：可像普通应用一样拖动排序" : "";
        }

        private void CenterOnScreen()
        {
            var da = DisplayArea.GetFromWindowId(this.AppWindow.Id, DisplayAreaFallback.Primary);
            var wa = da.WorkArea;
            this.AppWindow.Move(new Windows.Graphics.PointInt32(wa.X + (wa.Width - 480) / 2, wa.Y + (wa.Height - 560) / 2));
        }

        private void Finish()
        {
            if (_done) return;
            _done = true;
            _settings.TakeOver = _takeOver.IsOn;
            _settings.AutoStart = _autoStart.IsOn;
            switch (_size.SelectedIndex)
            {
                case 1: _settings.PanelWidth = 520; _settings.PanelHeight = 600; break;
                case 2: _settings.PanelWidth = 800; _settings.PanelHeight = 900; break;
                default: _settings.PanelWidth = AppSettings.DefaultWidth; _settings.PanelHeight = AppSettings.DefaultHeight; break;
            }
            _settings.Clamp();
            Native.ShowWindow(_hwnd, Native.SW_HIDE);
            if (_onDone != null) _onDone();
        }
    }
}