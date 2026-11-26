using System;
using DesktopOrganizer;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace MyDesktopMenu.Ui
{
    public class ConsentWindow : Window
    {
        private readonly AppSettings _settings;
        private readonly Action<bool> _onChoice;
        private Border _root;
        private bool _chosen;
        private BackdropHost _backdrop;
        private IntPtr _hwnd;

        public ConsentWindow(AppSettings settings, Action<bool> onChoice)
        {
            _settings = settings;
            _onChoice = onChoice;
            Title = "MyDesktopMenu";
            IntPtr hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
            _hwnd = hwnd;
            Native.HideFromTaskbar(hwnd);
            this.AppWindow.IsShownInSwitchers = false;
            this.AppWindow.TitleBar.ExtendsContentIntoTitleBar = true;
            this.AppWindow.Resize(new Windows.Graphics.SizeInt32(480, 340));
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
            var stack = new StackPanel { Margin = new Thickness(28, 26, 28, 22) };
            _root.Child = stack;
            Content = _root;
            _root.RequestedTheme = AppSettings.IsSystemLightTheme() ? ElementTheme.Light : ElementTheme.Dark;

            stack.Children.Add(new TextBlock { Text = "MyDesktopMenu 即将接管你的桌面", FontSize = 19, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = fg });
            stack.Children.Add(new TextBlock
            {
                Text = "同意后，保存到桌面的文件将不再显示在桌面上，而是收纳进任务栏面板。文件仍保存在桌面文件夹中，路径不变，退出软件即恢复显示。\n\n拒绝后桌面保持原样，面板仍可查看与打开桌面文件。此选择可随时在设置中更改。",
                FontSize = 13,
                Foreground = fgSoft,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 14, 0, 0),
                LineHeight = 22
            });

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 22, 0, 0) };
            var reject = new Button { Content = "暂不接管", FontSize = 13 };
            reject.Click += delegate { Choose(false); };
            var accept = new Button { Content = "同意并接管桌面", FontSize = 13, Style = (Style)Application.Current.Resources["AccentButtonStyle"], Margin = new Thickness(10, 0, 0, 0) };
            accept.Click += delegate { Choose(true); };
            buttons.Children.Add(reject);
            buttons.Children.Add(accept);
            stack.Children.Add(buttons);

            _backdrop.Apply(settings, _root);
            _root.KeyDown += delegate(object s, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
            {
                if (e.Key == Windows.System.VirtualKey.Escape) Choose(false);
            };
            Activate();
        }

        private void CenterOnScreen()
        {
            var da = DisplayArea.GetFromWindowId(this.AppWindow.Id, DisplayAreaFallback.Primary);
            var wa = da.WorkArea;
            this.AppWindow.Move(new Windows.Graphics.PointInt32(wa.X + (wa.Width - 480) / 2, wa.Y + (wa.Height - 340) / 2));
        }

        private void Choose(bool takeOver)
        {
            if (_chosen) return;
            _chosen = true;
            // Window.Close() on code-only WinUI windows AVs during island teardown; hide instead
            Native.ShowWindow(_hwnd, Native.SW_HIDE);
            if (_onChoice != null) _onChoice(takeOver);
        }
    }
}