using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace DesktopOrganizer
{
    public class ConsentWindow : Window
    {
        private readonly AppSettings _settings;
        private readonly Action<bool> _onChoice;
        private Border _root;
        private bool _chosen;

        public ConsentWindow(AppSettings settings, Action<bool> onChoice)
        {
            _settings = settings;
            _onChoice = onChoice;
            Title = "MyDesktopMenu";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            Width = 480;
            Height = 340;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            SolidColorBrush fg, fgSoft, hover, fieldBg, line;
            FluentMaterial.Ink(settings, out fg, out fgSoft, out hover, out fieldBg, out line);

            _root = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), BorderBrush = line, Background = Brushes.Transparent };
            var stack = new StackPanel { Margin = new Thickness(28, 26, 28, 22) };
            _root.Child = stack;
            Content = _root;

            stack.Children.Add(new TextBlock { Text = "MyDesktopMenu 即将接管你的桌面", FontSize = 19, FontWeight = FontWeights.SemiBold, Foreground = fg });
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
            var reject = MakeButton("暂不接管", false, fg, line, hover);
            reject.MouseLeftButtonUp += delegate { Choose(false); };
            var accept = MakeButton("同意并接管桌面", true, fg, line, hover);
            accept.Margin = new Thickness(10, 0, 0, 0);
            accept.MouseLeftButtonUp += delegate { Choose(true); };
            buttons.Children.Add(reject);
            buttons.Children.Add(accept);
            stack.Children.Add(buttons);

            SourceInitialized += delegate
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                FluentMaterial.Apply(hwnd, settings, _root);
            };
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Escape) Choose(false); };
        }

        private Border MakeButton(string text, bool primary, SolidColorBrush fg, SolidColorBrush line, SolidColorBrush hover)
        {
            var tb = new TextBlock { Text = text, FontSize = 13 };
            var btn = new Border
            {
                Child = tb,
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(18, 9, 18, 9),
                BorderThickness = new Thickness(1),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand
            };
            if (primary)
            {
                btn.Background = new SolidColorBrush(Color.FromRgb(0x00, 0x67, 0xC0));
                btn.BorderBrush = new SolidColorBrush(Color.FromRgb(0x00, 0x5A, 0xA8));
                tb.Foreground = Brushes.White;
            }
            else
            {
                btn.Background = Brushes.Transparent;
                btn.BorderBrush = line;
                tb.Foreground = fg;
                btn.MouseEnter += delegate { btn.Background = hover; };
                btn.MouseLeave += delegate { btn.Background = Brushes.Transparent; };
            }
            return btn;
        }

        private void Choose(bool takeOver)
        {
            if (_chosen) return;
            _chosen = true;
            Close();
            if (_onChoice != null) _onChoice(takeOver);
        }
    }
}