using System;
using System.IO;
using System.Threading;
using DesktopOrganizer;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace MyDesktopMenu.Ui
{
    public class UpdateWindow : Window
    {
        private readonly Version _current;
        private readonly Action _installAndRestart;
        private Border _root;
        private TextBlock _status;
        private TextBlock _notes;
        private ProgressBar _progress;
        private StackPanel _buttons;
        private SolidColorBrush _fg;
        private SolidColorBrush _fgSoft;
        private UpdateInfo _info;
        private string _setupPath;
        private DispatcherQueue _dq;
        private BackdropHost _backdrop;
        private IntPtr _hwnd;

        public UpdateWindow(AppSettings settings, Version current, Action installAndRestart)
        {
            _current = current;
            _installAndRestart = installAndRestart;
            _dq = DispatcherQueue.GetForCurrentThread();
            Title = "检查更新";
            IntPtr hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
            _hwnd = hwnd;
            Native.HideFromTaskbar(hwnd);
            this.AppWindow.IsShownInSwitchers = false;
            this.AppWindow.TitleBar.ExtendsContentIntoTitleBar = true;
            this.AppWindow.Resize(new Windows.Graphics.SizeInt32(460, 300));
            FluentMaterial.StyleHwnd(hwnd);
            Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            var da = DisplayArea.GetFromWindowId(this.AppWindow.Id, DisplayAreaFallback.Primary);
            var wa = da.WorkArea;
            this.AppWindow.Move(new Windows.Graphics.PointInt32(wa.X + (wa.Width - 460) / 2, wa.Y + (wa.Height - 300) / 2));
            _backdrop = new BackdropHost(this);

            FluentMaterial.Ink(settings, out _fg, out _fgSoft, out _, out _, out _);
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

            stack.Children.Add(new TextBlock { Text = "检查更新", FontSize = 18, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = _fg });
            _status = new TextBlock { Text = "正在检查更新…", FontSize = 13, Foreground = _fgSoft, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 14, 0, 0) };
            stack.Children.Add(_status);
            _notes = new TextBlock { FontSize = 12, Foreground = _fgSoft, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
            stack.Children.Add(_notes);
            _progress = new ProgressBar { Height = 4, Margin = new Thickness(0, 14, 0, 0), Visibility = Visibility.Collapsed, Minimum = 0, Maximum = 1 };
            stack.Children.Add(_progress);
            _buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
            stack.Children.Add(_buttons);

            _backdrop.Apply(settings, _root);
            _root.Loaded += delegate { FitHeight(); };
            BeginCheck();
            Activate();
        }

        // Window.Close() on code-only WinUI windows AVs during island teardown; hide instead
        private void HideNow()
        {
            Native.ShowWindow(_hwnd, Native.SW_HIDE);
        }

        // Grow with the release notes instead of clipping them at a fixed height.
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

        public void Recheck()
        {
            BeginCheck();
            Native.ShowWindow(_hwnd, Native.SW_SHOWNOACTIVATE);
            Activate();
        }

        private void BeginCheck()
        {
            SetButtons(false, null, null);
            _progress.Visibility = Visibility.Collapsed;
            _progress.Value = 0;
            _notes.Text = "";
            _status.Text = "正在从 GitHub 仓库检查更新…";
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    UpdateInfo info = UpdateService.FetchGitHub();
                    _dq.TryEnqueue(delegate { OnFetched(info); });
                }
                catch (Exception ex)
                {
                    _dq.TryEnqueue(delegate
                    {
                        _status.Text = "检查更新失败：" + ex.Message;
                        SetButtons(true, "关闭", null);
                    });
                }
            });
        }

        private void OnFetched(UpdateInfo info)
        {
            _info = info;
            Version remote;
            if (!Version.TryParse(info.version, out remote))
            {
                _status.Text = "更新源版本号格式不正确：" + info.version;
                SetButtons(true, "关闭", null);
                return;
            }
            if (remote <= _current)
            {
                _status.Text = string.Format("当前已是最新版本（v{0}）。", _current);
                SetButtons(true, "关闭", null);
                return;
            }
            _status.Text = string.Format("发现新版本 v{0}（当前 v{1}）", info.version, _current);
            _notes.Text = string.IsNullOrEmpty(info.notes) ? "" : info.notes;
            SetButtons(true, "立即更新", "取消");
        }

        private void SetButtons(bool showClose, string primaryText, string secondaryText)
        {
            _buttons.Children.Clear();
            if (secondaryText != null)
            {
                var sec = new Button { Content = secondaryText, FontSize = 13 };
                sec.Click += delegate { HideNow(); };
                _buttons.Children.Add(sec);
            }
            if (primaryText != null)
            {
                var pri = new Button
                {
                    Content = primaryText,
                    FontSize = 13,
                    Style = (Style)Application.Current.Resources["AccentButtonStyle"],
                    Margin = secondaryText != null ? new Thickness(10, 0, 0, 0) : new Thickness(0)
                };
                pri.Click += delegate
                {
                    if (primaryText == "立即更新") BeginDownload();
                    else HideNow();
                };
                _buttons.Children.Add(pri);
            }
            _buttons.Visibility = showClose || primaryText != null ? Visibility.Visible : Visibility.Collapsed;
            FitHeight();
        }

        private void BeginDownload()
        {
            SetButtons(false, null, null);
            _progress.Visibility = Visibility.Visible;
            _progress.Value = 0;
            _status.Text = "正在下载更新…";
            FitHeight();
            _setupPath = Path.Combine(Path.GetTempPath(), "MyDesktopMenu-Setup-" + _info.version + ".exe");
            string path = _setupPath;
            UpdateInfo info = _info;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    UpdateService.Download(info.url, path, delegate(double p)
                    {
                        _dq.TryEnqueue(delegate { _progress.Value = p; });
                    });
                    if (!string.IsNullOrEmpty(info.sha256))
                    {
                        string actual = UpdateService.Sha256File(path);
                        if (!string.Equals(actual, info.sha256, StringComparison.OrdinalIgnoreCase))
                            throw new Exception("安装包校验失败（SHA256 不匹配）");
                    }
                    _dq.TryEnqueue(delegate
                    {
                        _status.Text = "下载完成，正在启动安装器覆盖升级…";
                        _progress.Value = 1;
                        try
                        {
                            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path)
                            {
                                Arguments = "/SILENT /SUPPRESSMSGBOXES /NORESTART /restartapp=1",
                                UseShellExecute = true
                            });
                        }
                        catch (Exception ex)
                        {
                            _status.Text = "无法启动安装器：" + ex.Message;
                            SetButtons(true, "关闭", null);
                            return;
                        }
                        if (_installAndRestart != null) _installAndRestart();
                    });
                }
                catch (Exception ex)
                {
                    _dq.TryEnqueue(delegate
                    {
                        _status.Text = "下载更新失败：" + ex.Message;
                        _progress.Visibility = Visibility.Collapsed;
                        SetButtons(true, "关闭", null);
                    });
                }
            });
        }
    }
}