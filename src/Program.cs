using System;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

[assembly: System.Reflection.AssemblyVersion("1.2.1.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.2.1.0")]
[assembly: System.Reflection.AssemblyProduct("MyDesktopMenu")]
[assembly: System.Reflection.AssemblyTitle("MyDesktopMenu")]

namespace DesktopOrganizer
{
    internal static class Program
    {
        private const string MutexName = "Local\\DesktopOrganizer.SingleInstance";
        private const string ShowEventName = "Local\\DesktopOrganizer.Show";
        private const string SettingsEventName = "Local\\DesktopOrganizer.Settings";
        private const string ExitEventName = "Local\\DesktopOrganizer.Exit";

        [STAThread]
        private static void Main(string[] args)
        {
            bool createdNew;
            using (var mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    SignalExisting(args);
                    return;
                }
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                var controller = new OrganizerController(app, args);
                controller.Start();
                app.Run();
                controller.Shutdown();
                GC.KeepAlive(mutex);
            }
        }

        private static void SignalExisting(string[] args)
        {
            string name = ShowEventName;
            foreach (string a in args)
            {
                if (string.Equals(a, "--settings", StringComparison.OrdinalIgnoreCase)) name = SettingsEventName;
                if (string.Equals(a, "--exit", StringComparison.OrdinalIgnoreCase)) name = ExitEventName;
            }
            try
            {
                using (var ev = EventWaitHandle.OpenExisting(name))
                    ev.Set();
            }
            catch { }
        }
    }

    internal class OrganizerController
    {
        private readonly Application _app;
        private readonly string[] _args;
        private AppSettings _settings;
        private PanelWindow _panel;
        private SettingsWindow _settingsWindow;
        private TaskbarButtonWindow _taskbarButton;
        private Forms.NotifyIcon _tray;
        private Forms.ContextMenuStrip _trayMenu;
        private DispatcherTimer _guard;
        private EventWaitHandle _showEvent;
        private EventWaitHandle _settingsEvent;
        private EventWaitHandle _exitEvent;
        private readonly System.Collections.Generic.List<RegisteredWaitHandle> _waits = new System.Collections.Generic.List<RegisteredWaitHandle>();
        private bool _exiting;
        private bool _restoreOnShutdown = true;
        private string _exePath;

        public OrganizerController(Application app, string[] args)
        {
            _app = app;
            _args = args;
        }

        public void Start()
        {
            _settings = AppSettings.Load();
            _exePath = System.Reflection.Assembly.GetExecutingAssembly().Location;

            _panel = new PanelWindow(_settings);
            _panel.OpenSettings = ShowSettings;
            _panel.PanelHidden = TrimMemory;

            _taskbarButton = new TaskbarButtonWindow();
            _taskbarButton.ToggleRequested = delegate { _panel.TogglePanel(); };
            _taskbarButton.ContextRequested = delegate { if (_trayMenu != null) _trayMenu.Show(); };
            _taskbarButton.Show();
            _panel.IgnoreClickHwnd = _taskbarButton.Hwnd;

            SetupTray();
            SetupIpc();

            _guard = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            _guard.Tick += delegate
            {
                if (_exiting) return;
                if (_settings.TakeOver && DesktopManager.AreIconsVisible()) DesktopManager.SetIconsVisible(false);
                if (!_panel.IsVisible) TrimMemory();
            };
            _guard.Start();

            AppDomain.CurrentDomain.ProcessExit += delegate { if (_restoreOnShutdown) RestoreIcons(); };

            if (_settings.AutoStart) SystemIntegration.SetAutoStart(true, _exePath);
            if (!_settings.FirstRunDone)
            {
                var consent = new ConsentWindow(_settings, delegate(bool take)
                {
                    _settings.FirstRunDone = true;
                    _settings.TakeOver = take;
                    _settings.Save();
                    ApplyTakeOver();
                });
                consent.Show();
            }
            else
            {
                ApplyTakeOver();
            }

            foreach (string a in _args)
            {
                if (string.Equals(a, "--show", StringComparison.OrdinalIgnoreCase))
                    _app.Dispatcher.BeginInvoke((Action)delegate { _panel.ShowPanel(); });
                if (string.Equals(a, "--settings", StringComparison.OrdinalIgnoreCase))
                    _app.Dispatcher.BeginInvoke((Action)ShowSettings);
            }
        }

        private void SetupTray()
        {
            _tray = new Forms.NotifyIcon();
            _tray.Text = "MyDesktopMenu";
            _tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location);
            _tray.Visible = true;
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("打开面板", null, delegate { _app.Dispatcher.BeginInvoke((Action)delegate { _panel.ShowPanel(); }); });
            menu.Items.Add("设置", null, delegate { _app.Dispatcher.BeginInvoke((Action)ShowSettings); });
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("退出（恢复桌面图标）", null, delegate { _app.Dispatcher.BeginInvoke((Action)Exit); });
            _tray.ContextMenuStrip = menu;
            _trayMenu = menu;
            _tray.DoubleClick += delegate { _app.Dispatcher.BeginInvoke((Action)delegate { _panel.TogglePanel(); }); };
        }

        private void SetupIpc()
        {
            _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\DesktopOrganizer.Show");
            _settingsEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\DesktopOrganizer.Settings");
            _exitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\DesktopOrganizer.Exit");
            _waits.Add(ThreadPool.RegisterWaitForSingleObject(_showEvent, delegate { _app.Dispatcher.BeginInvoke((Action)delegate { _panel.ShowPanel(); }); }, null, -1, false));
            _waits.Add(ThreadPool.RegisterWaitForSingleObject(_settingsEvent, delegate { _app.Dispatcher.BeginInvoke((Action)ShowSettings); }, null, -1, false));
            _waits.Add(ThreadPool.RegisterWaitForSingleObject(_exitEvent, delegate { _app.Dispatcher.BeginInvoke((Action)Exit); }, null, -1, false));
        }

        private void ShowSettings()
        {
            if (_settingsWindow != null && _settingsWindow.IsVisible)
            {
                _settingsWindow.Activate();
                return;
            }
            _settingsWindow = new SettingsWindow(_settings,
                delegate { _panel.ApplySettings(); },
                ApplyTakeOver,
                ApplyPolicy,
                CheckUpdate);
            _settingsWindow.Closed += delegate { _settingsWindow = null; _settings.Save(); TrimMemory(); };
            _settingsWindow.Show();
            _settingsWindow.Activate();
        }

        private void ApplyTakeOver()
        {
            DesktopManager.SetIconsVisible(!_settings.TakeOver);
            SystemIntegration.ApplyPolicy(_settings, _exePath);
        }

        private void ApplyPolicy()
        {
            SystemIntegration.ApplyPolicy(_settings, _exePath);
        }

        private void CheckUpdate()
        {
            var w = new UpdateWindow(_settings, System.Reflection.Assembly.GetExecutingAssembly().GetName().Version, delegate { Exit(false); });
            w.Show();
            w.Activate();
        }

        private void TrimMemory()
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            Native.EmptyWorkingSet(Native.GetCurrentProcess());
        }

        private void RestoreIcons()
        {
            try { DesktopManager.SetIconsVisible(true); }
            catch { }
        }

        public void Exit()
        {
            Exit(true);
        }

        public void Exit(bool restoreIcons)
        {
            if (_exiting) return;
            _exiting = true;
            _restoreOnShutdown = restoreIcons;
            _app.Dispatcher.BeginInvoke((Action)delegate
            {
                if (restoreIcons) RestoreIcons();
                if (_tray != null) { _tray.Visible = false; _tray.Dispose(); _tray = null; }
                _app.Shutdown();
            });
        }

        public void Shutdown()
        {
            if (_restoreOnShutdown) RestoreIcons();
            foreach (RegisteredWaitHandle w in _waits) w.Unregister(null);
            if (_showEvent != null) _showEvent.Dispose();
            if (_settingsEvent != null) _settingsEvent.Dispose();
            if (_exitEvent != null) _exitEvent.Dispose();
            if (_tray != null) { _tray.Visible = false; _tray.Dispose(); }
        }
    }
}