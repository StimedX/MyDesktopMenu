using System;
using System.Threading;
using DesktopOrganizer;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using MyDesktopMenu.Ui;

namespace MyDesktopMenu
{
    internal static class Program
    {
        private const string MutexName = "Local\\DesktopOrganizer.SingleInstance";
        private const string ShowEventName = "Local\\DesktopOrganizer.Show";
        private const string ToggleEventName = "Local\\DesktopOrganizer.Toggle";
        private const string SettingsEventName = "Local\\DesktopOrganizer.Settings";
        private const string ExitEventName = "Local\\DesktopOrganizer.Exit";

        [STAThread]
        private static void Main(string[] args)
        {
            // Transient property-sheet host: no AUMID, no single-instance mutex, so the
            // sheet carries this process' default identity instead of the app's.
            if (args.Length >= 2 && args[0] == "--properties")
            {
                PropertiesHost.Run(args[1]);
                return;
            }
            TaskbarPin.SetAumid();
            bool createdNew;
            using (var mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    SignalExisting(args);
                    return;
                }
                WinRT.ComWrappersSupport.InitializeComWrappers();
                Application.Start(p =>
                {
                    var ctx = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
                    SynchronizationContext.SetSynchronizationContext(ctx);
                    new App(args);
                });
                GC.KeepAlive(mutex);
            }
        }

        private static void SignalExisting(string[] args)
        {
            string name = ShowEventName;
            foreach (string a in args)
            {
                if (string.Equals(a, "--toggle", StringComparison.OrdinalIgnoreCase)) name = ToggleEventName;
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

    public partial class App : Application
    {
        private readonly string[] _args;

        public App(string[] args)
        {
            InitializeComponent();
            _args = args;
        }

        protected override void OnLaunched(LaunchActivatedEventArgs args)
        {
            var controller = new OrganizerController(_args);
            controller.Start();
        }
    }

    internal class OrganizerController
    {
        private readonly string[] _args;
        private AppSettings _settings;
        private PanelWindow _panel;
        private SettingsWindow _settingsWindow;
        private AboutWindow _aboutWindow;
        private ConsentWindow _consentWindow;
        private UpdateWindow _updateWindow;
        private TrayIcon _tray;
        private DispatcherQueue _dq;
        private DispatcherQueueTimer _guard;
        private EventWaitHandle _showEvent;
        private EventWaitHandle _toggleEvent;
        private EventWaitHandle _settingsEvent;
        private EventWaitHandle _exitEvent;
        private readonly System.Collections.Generic.List<RegisteredWaitHandle> _waits = new System.Collections.Generic.List<RegisteredWaitHandle>();
        private bool _exiting;
        private bool _restoreOnShutdown = true;
        private string _exePath;

        public OrganizerController(string[] args)
        {
            _args = args;
        }

        public void Start()
        {
            _dq = DispatcherQueue.GetForCurrentThread();
            _settings = AppSettings.Load();
            _exePath = Environment.ProcessPath;

            _panel = new PanelWindow(_settings);
            _panel.OpenSettings = ShowSettings;
            _panel.PanelHidden = TrimMemory;

            TaskbarPin.EnsureStartShortcut(_exePath, AppIcon.ResolvePath(_settings));

            SetupTray();
            SetupIpc();

            _guard = _dq.CreateTimer();
            _guard.Interval = TimeSpan.FromSeconds(5);
            _guard.Tick += delegate
            {
                if (_exiting) return;
                if (_settings.TakeOver && DesktopManager.AreIconsVisible()) DesktopManager.SetIconsVisible(false);
            };
            _guard.Start();

            AppDomain.CurrentDomain.ProcessExit += delegate { if (_restoreOnShutdown) RestoreIcons(); };

            if (_settings.AutoStart) SystemIntegration.SetAutoStart(true, _exePath);
            bool forceGuide = false;
            foreach (string a in _args) if (string.Equals(a, "--guide", StringComparison.OrdinalIgnoreCase)) forceGuide = true;
            if (!_settings.FirstRunDone || forceGuide)
            {
                _consentWindow = new ConsentWindow(_settings, delegate
                {
                    _settings.FirstRunDone = true;
                    _settings.Save();
                    SystemIntegration.SetAutoStart(_settings.AutoStart, _exePath);
                    ApplyTakeOver();
                    ApplyPolicy();
                });
            }
            else
            {
                ApplyTakeOver();
            }

            foreach (string a in _args)
            {
                if (string.Equals(a, "--show", StringComparison.OrdinalIgnoreCase))
                    _dq.TryEnqueue(delegate { _panel.ShowPanel(); });
                if (string.Equals(a, "--settings", StringComparison.OrdinalIgnoreCase))
                    _dq.TryEnqueue(ShowSettings);
            }
        }

        private void SetupTray()
        {
            _tray = new TrayIcon(AppIcon.ResolvePath(_settings));
            _tray.OpenPanel = delegate { if (_panel != null) _panel.ShowPanel(); };
            _tray.OpenSettings = ShowSettings;
            _tray.OpenAbout = ShowAbout;
            _tray.ExitApp = delegate { Exit(true); };
        }

        private void ShowAbout()
        {
            if (_aboutWindow != null)
            {
                _aboutWindow.Reopen();
                return;
            }
            _aboutWindow = new AboutWindow(_settings);
        }

        private void SetupIpc()
        {
            _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\DesktopOrganizer.Show");
            _toggleEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\DesktopOrganizer.Toggle");
            _settingsEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\DesktopOrganizer.Settings");
            _exitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\DesktopOrganizer.Exit");
            _waits.Add(ThreadPool.RegisterWaitForSingleObject(_showEvent, delegate { _dq.TryEnqueue(delegate { _panel.ShowPanel(); }); }, null, -1, false));
            _waits.Add(ThreadPool.RegisterWaitForSingleObject(_toggleEvent, delegate { _dq.TryEnqueue(delegate { _panel.TogglePanel(); }); }, null, -1, false));
            _waits.Add(ThreadPool.RegisterWaitForSingleObject(_settingsEvent, delegate { _dq.TryEnqueue(ShowSettings); }, null, -1, false));
            _waits.Add(ThreadPool.RegisterWaitForSingleObject(_exitEvent, delegate { _dq.TryEnqueue(delegate { Exit(true); }); }, null, -1, false));
        }

        private void ShowSettings()
        {
            if (_settingsWindow != null)
            {
                _settingsWindow.Reopen();
                return;
            }
            _settingsWindow = new SettingsWindow(_settings,
                delegate { _panel.ApplySettings(); },
                ApplyTakeOver,
                ApplyPolicy,
                CheckUpdate,
                ApplyIcon);
            _settingsWindow.Dismissed = delegate { _settings.Save(); TrimMemory(); };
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

        private void ApplyIcon()
        {
            string p = AppIcon.ResolvePath(_settings);
            if (_tray != null) _tray.SetIcon(p);
            if (_panel != null) AppIcon.ApplyToWindow(_panel.AppWindow, _settings);
            TaskbarPin.EnsureStartShortcut(_exePath, p);
            Native.SHChangeNotify(Native.SHCNE_ASSOCCHANGED, Native.SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
        }

        private void CheckUpdate()
        {
            if (_updateWindow != null)
            {
                _updateWindow.Recheck();
                return;
            }
            _updateWindow = new UpdateWindow(_settings, System.Reflection.Assembly.GetExecutingAssembly().GetName().Version, delegate { Exit(false); });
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

        public void Exit(bool restoreIcons)
        {
            if (_exiting) return;
            _exiting = true;
            _restoreOnShutdown = restoreIcons;
            _dq.TryEnqueue(delegate
            {
                if (restoreIcons) RestoreIcons();
                if (_tray != null) { _tray.Dispose(); _tray = null; }
                foreach (RegisteredWaitHandle w in _waits) w.Unregister(null);
                if (_showEvent != null) _showEvent.Dispose();
                if (_toggleEvent != null) _toggleEvent.Dispose();
                if (_settingsEvent != null) _settingsEvent.Dispose();
                if (_exitEvent != null) _exitEvent.Dispose();
                // Application.Exit() leaves the process alive with hidden WinUI windows
                Environment.Exit(0);
            });
        }
    }
}