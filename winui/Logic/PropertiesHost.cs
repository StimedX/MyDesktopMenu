using System;
using System.Diagnostics;
using System.Threading;

namespace DesktopOrganizer
{
    // A transient --properties instance hosts the shell property sheet in its own
    // process (default AUMID), so the sheet never groups under the app's launcher
    // taskbar button. It pumps messages until the sheet closes, then exits.
    internal static class PropertiesHost
    {
        // A differently-named copy of the binary so the hosted sheet's taskbar identity
        // (which follows the executable) is distinct from the launcher button.
        public static string HostExePath()
        {
            string dir = AppContext.BaseDirectory;
            string host = System.IO.Path.Combine(dir, "MyDesktopMenu.ShellHost.exe");
            string src = Environment.ProcessPath;
            try
            {
                if (!System.IO.File.Exists(host) ||
                    System.IO.File.GetLastWriteTimeUtc(host) < System.IO.File.GetLastWriteTimeUtc(src))
                    System.IO.File.Copy(src, host, true);
            }
            catch { }
            return System.IO.File.Exists(host) ? host : src;
        }

        public static void Run(string path)
        {
            Native.CoInitializeEx(IntPtr.Zero, Native.COINIT_APARTMENTTHREADED);
            ShellMenu.OpenProperties(path);

            IntPtr sheet = IntPtr.Zero;
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 3000)
            {
                Pump();
                sheet = FindSheet();
                if (sheet != IntPtr.Zero) break;
                Thread.Sleep(30);
            }
            if (sheet == IntPtr.Zero) return;
            while (Native.IsWindow(sheet))
            {
                Pump();
                Thread.Sleep(30);
            }
        }

        private static void Pump()
        {
            Native.MSG msg;
            while (Native.PeekMessage(out msg, IntPtr.Zero, 0, 0, Native.PM_REMOVE))
            {
                Native.TranslateMessage(ref msg);
                Native.DispatchMessage(ref msg);
            }
        }

        private static IntPtr FindSheet()
        {
            uint pid = Native.GetCurrentProcessId();
            IntPtr found = IntPtr.Zero;
            Native.EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                uint p;
                Native.GetWindowThreadProcessIdOut(h, out p);
                if (p != pid) return true;
                var sb = new System.Text.StringBuilder(256);
                Native.GetClassName(h, sb, 256);
                if (sb.ToString() == "#32770") { found = h; return false; }
                return true;
            }, IntPtr.Zero);
            return found;
        }
    }
}