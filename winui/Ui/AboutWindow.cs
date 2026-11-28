using System;
using DesktopOrganizer;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace MyDesktopMenu.Ui
{
    public class AboutWindow : Window
    {
        private Border _root;
        private IntPtr _hwnd;
        private BackdropHost _backdrop;
        private readonly AppSettings _settings;

        public AboutWindow(AppSettings settings)
        {
            _settings = settings;
            Title = "关于 MyDesktopMenu";
            IntPtr hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
            _hwnd = hwnd;
            Native.HideFromTaskbar(hwnd);
            this.AppWindow.IsShownInSwitchers = false;
            this.AppWindow.TitleBar.ExtendsContentIntoTitleBar = true;
            FluentMaterial.StyleHwnd(hwnd);
            Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            _backdrop = new BackdropHost(this);

            SolidColorBrush fg, fgSoft, line;
            FluentMaterial.Ink(settings, out fg, out fgSoft, out _, out _, out line);
            _root = new Border
            {
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                Background = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0))
            };
            var stack = new StackPanel { Margin = new Thickness(26, 22, 26, 20) };
            _root.Child = stack;
            Content = _root;
            _root.RequestedTheme = AppSettings.IsSystemLightTheme() ? ElementTheme.Light : ElementTheme.Dark;

            stack.Children.Add(new TextBlock { Text = "MyDesktopMenu", FontSize = 20, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = fg });
            stack.Children.Add(new TextBlock
            {
                Text = "版本 v" + System.Reflection.Assembly.GetExecutingAssembly().GetName().Version.ToString(3),
                FontSize = 12,
                Foreground = fgSoft,
                Margin = new Thickness(0, 4, 0, 0)
            });
            stack.Children.Add(new TextBlock
            {
                Text = "Win11 桌面收纳工具：任务栏启动按钮 + 开始菜单式面板接管桌面图标。" +
                       "面板内提供与桌面一致的原生右键菜单、新建子菜单、缩略图与快捷方式角标，" +
                       "支持手动拖拽排序、搜索过滤与多视图尺寸；设置可调面板大小、材质、颜色与应用图标。" +
                       "更新通过 GitHub Releases 静默覆盖升级。",
                FontSize = 13,
                Foreground = fg,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 14, 0, 0)
            });
            var link = new HyperlinkButton
            {
                Content = "github.com/StimedX/MyDesktopMenu",
                NavigateUri = new Uri("https://github.com/StimedX/MyDesktopMenu"),
                Margin = new Thickness(0, 10, 0, 0),
                Padding = new Thickness(0)
            };
            stack.Children.Add(link);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
            var done = new Button { Content = "确定", FontSize = 13, Style = (Style)Application.Current.Resources["AccentButtonStyle"] };
            done.Click += delegate { Native.ShowWindow(_hwnd, Native.SW_HIDE); };
            buttons.Children.Add(done);
            stack.Children.Add(buttons);

            _root.BorderBrush = line;
            _backdrop.Apply(settings, _root);
            // Pre-load Measure underestimates templated controls (buttons); re-fit once loaded.
            _root.Loaded += delegate { FitHeight(); };
            FitHeight();
            Activate();
        }

        public void Reopen()
        {
            _backdrop.Apply(_settings, _root);
            FitHeight();
            Native.ShowWindow(_hwnd, Native.SW_SHOWNOACTIVATE);
            Activate();
        }

        private void FitHeight()
        {
            // Measure is in DIPs but AppWindow.Resize takes physical pixels; without
            // scaling by the window DPI the content is clipped at >100% display scale.
            double s = Native.GetDpiForWindow(_hwnd) / 96.0;
            if (s <= 0) s = 1.0;
            _root.Measure(new Windows.Foundation.Size(460, double.PositiveInfinity));
            int w = (int)Math.Ceiling(460 * s);
            int h = (int)Math.Ceiling(_root.DesiredSize.Height * s) + 2;
            var da = DisplayArea.GetFromWindowId(this.AppWindow.Id, DisplayAreaFallback.Primary);
            var wa = da.WorkArea;
            h = Math.Min(h, wa.Height - 24);
            this.AppWindow.Resize(new Windows.Graphics.SizeInt32(w, h));
            this.AppWindow.Move(new Windows.Graphics.PointInt32(wa.X + (wa.Width - w) / 2, wa.Y + (wa.Height - h) / 2));
        }
    }
}