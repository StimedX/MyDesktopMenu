using System;
using System.IO;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace DesktopOrganizer
{
    [DataContract]
    public class UpdateInfo
    {
        [DataMember] public string version = "";
        [DataMember] public string url = "";
        [DataMember] public string sha256 = "";
        [DataMember] public string notes = "";
    }

    internal static class UpdateService
    {
        public static UpdateInfo Fetch(string url)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Timeout = 10000;
            req.ReadWriteTimeout = 10000;
            req.UserAgent = "DesktopOrganizer";
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var stream = resp.GetResponseStream())
            {
                var ser = new DataContractJsonSerializer(typeof(UpdateInfo));
                var info = (UpdateInfo)ser.ReadObject(stream);
                if (info == null || string.IsNullOrEmpty(info.version) || string.IsNullOrEmpty(info.url))
                    throw new Exception("更新源格式不正确");
                return info;
            }
        }

        public static void Download(string url, string dest, Action<double> progress)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Timeout = 30000;
            req.ReadWriteTimeout = 30000;
            req.UserAgent = "DesktopOrganizer";
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var src = resp.GetResponseStream())
            using (var fs = File.Create(dest))
            {
                long total = resp.ContentLength;
                long done = 0;
                var buf = new byte[64 * 1024];
                int n;
                while ((n = src.Read(buf, 0, buf.Length)) > 0)
                {
                    fs.Write(buf, 0, n);
                    done += n;
                    if (progress != null && total > 0) progress((double)done / total);
                }
            }
        }

        public static string Sha256File(string path)
        {
            using (var sha = SHA256.Create())
            using (var fs = File.OpenRead(path))
            {
                byte[] hash = sha.ComputeHash(fs);
                var sb = new System.Text.StringBuilder();
                foreach (byte b in hash) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }
    }

    public class UpdateWindow : Window
    {
        private readonly AppSettings _settings;
        private readonly Version _current;
        private readonly Action _installAndRestart;
        private Border _root;
        private TextBlock _status;
        private TextBlock _notes;
        private ProgressBar _progress;
        private StackPanel _buttons;
        private SolidColorBrush _fg;
        private SolidColorBrush _fgSoft;
        private SolidColorBrush _hover;
        private SolidColorBrush _line;
        private UpdateInfo _info;
        private string _setupPath;

        public UpdateWindow(AppSettings settings, Version current, Action installAndRestart)
        {
            _settings = settings;
            _current = current;
            _installAndRestart = installAndRestart;
            Title = "检查更新";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            Width = 460;
            Height = 300;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            SolidColorBrush fieldBg;
            FluentMaterial.Ink(settings, out _fg, out _fgSoft, out _hover, out fieldBg, out _line);
            _root = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), BorderBrush = _line, Background = Brushes.Transparent };
            var stack = new StackPanel { Margin = new Thickness(26, 22, 26, 20) };
            _root.Child = stack;
            Content = _root;

            stack.Children.Add(new TextBlock { Text = "检查更新", FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = _fg });
            _status = new TextBlock { Text = "正在检查更新…", FontSize = 13, Foreground = _fgSoft, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 14, 0, 0) };
            stack.Children.Add(_status);
            _notes = new TextBlock { FontSize = 12, Foreground = _fgSoft, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), MaxHeight = 90 };
            stack.Children.Add(_notes);
            _progress = new ProgressBar { Height = 4, Margin = new Thickness(0, 14, 0, 0), Visibility = Visibility.Collapsed, Minimum = 0, Maximum = 1 };
            stack.Children.Add(_progress);
            _buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
            stack.Children.Add(_buttons);

            SourceInitialized += delegate
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                FluentMaterial.Apply(hwnd, settings, _root);
            };
            Loaded += delegate { BeginCheck(); };
        }

        private void BeginCheck()
        {
            SetButtons(false, null, null);
            if (string.IsNullOrEmpty(_settings.UpdateUrl))
            {
                _status.Text = "尚未配置更新源地址。请在设置底部的「更新源地址」中填写 version.json 的 URL（例如 GitHub Releases 地址），之后即可一键检查并升级。";
                SetButtons(true, "关闭", null);
                return;
            }
            _status.Text = "正在检查更新…";
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    UpdateInfo info = UpdateService.Fetch(_settings.UpdateUrl);
                    Dispatcher.BeginInvoke((Action)delegate { OnFetched(info); });
                }
                catch (Exception ex)
                {
                    Dispatcher.BeginInvoke((Action)delegate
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
                var sec = MakeButton(secondaryText, false);
                sec.MouseLeftButtonUp += delegate { Close(); };
                _buttons.Children.Add(sec);
            }
            if (primaryText != null)
            {
                var pri = MakeButton(primaryText, true);
                if (secondaryText != null) pri.Margin = new Thickness(10, 0, 0, 0);
                pri.MouseLeftButtonUp += delegate
                {
                    if (primaryText == "立即更新") BeginDownload();
                    else Close();
                };
                _buttons.Children.Add(pri);
            }
            _buttons.Visibility = showClose || primaryText != null ? Visibility.Visible : Visibility.Collapsed;
        }

        private void BeginDownload()
        {
            SetButtons(false, null, null);
            _progress.Visibility = Visibility.Visible;
            _progress.Value = 0;
            _status.Text = "正在下载更新…";
            _setupPath = Path.Combine(Path.GetTempPath(), "DesktopOrganizer-Setup-" + _info.version + ".exe");
            string path = _setupPath;
            UpdateInfo info = _info;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    UpdateService.Download(info.url, path, delegate(double p)
                    {
                        Dispatcher.BeginInvoke((Action)delegate { _progress.Value = p; });
                    });
                    if (!string.IsNullOrEmpty(info.sha256))
                    {
                        string actual = UpdateService.Sha256File(path);
                        if (!string.Equals(actual, info.sha256, StringComparison.OrdinalIgnoreCase))
                            throw new Exception("安装包校验失败（SHA256 不匹配）");
                    }
                    Dispatcher.BeginInvoke((Action)delegate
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
                    Dispatcher.BeginInvoke((Action)delegate
                    {
                        _status.Text = "下载更新失败：" + ex.Message;
                        _progress.Visibility = Visibility.Collapsed;
                        SetButtons(true, "关闭", null);
                    });
                }
            });
        }

        private Border MakeButton(string text, bool primary)
        {
            var tb = new TextBlock { Text = text, FontSize = 13 };
            var btn = new Border
            {
                Child = tb,
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(16, 8, 16, 8),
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
                btn.BorderBrush = _line;
                tb.Foreground = _fg;
                btn.MouseEnter += delegate { btn.Background = _hover; };
                btn.MouseLeave += delegate { btn.Background = Brushes.Transparent; };
            }
            return btn;
        }
    }
}