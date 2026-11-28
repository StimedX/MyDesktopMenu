using System;
using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;

namespace DesktopOrganizer
{
    internal sealed class TrayIcon : IDisposable
    {
        public Action OpenPanel;
        public Action OpenSettings;
        public Action OpenAbout;
        public Action ExitApp;

        private IntPtr _hwnd;
        private Native.WndProcDelegate _wndProc;
        private IntPtr _hIcon;
        private DispatcherQueue _dq;
        private bool _added;

        public TrayIcon(string customIcoPath = null)
        {
            _dq = DispatcherQueue.GetForCurrentThread();
            _wndProc = WndProc;
            var wc = new Native.WNDCLASS
            {
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
                hInstance = Native.GetModuleHandle(null),
                lpszClassName = "MdmTrayMessage"
            };
            Native.RegisterClass(ref wc);
            _hwnd = Native.CreateWindowEx(0, "MdmTrayMessage", "", 0, 0, 0, 0, 0,
                new IntPtr(-3), IntPtr.Zero, wc.hInstance, IntPtr.Zero);

            _hIcon = LoadIcon(customIcoPath);
            var nid = new Native.NOTIFYICONDATA
            {
                cbSize = Marshal.SizeOf(typeof(Native.NOTIFYICONDATA)),
                hWnd = _hwnd,
                uID = 1,
                uFlags = Native.NIF_MESSAGE | Native.NIF_ICON | Native.NIF_TIP,
                uCallbackMessage = Native.WM_TRAYCALLBACK,
                hIcon = _hIcon,
                szTip = "MyDesktopMenu"
            };
            _added = Native.Shell_NotifyIcon(Native.NIM_ADD, ref nid);
        }

        private static IntPtr LoadIcon(string customIcoPath)
        {
            if (!string.IsNullOrEmpty(customIcoPath))
            {
                IntPtr h = Native.LoadImage(IntPtr.Zero, customIcoPath, Native.IMAGE_ICON, 0, 0, Native.LR_LOADFROMFILE | Native.LR_DEFAULTSIZE);
                if (h != IntPtr.Zero) return h;
            }
            ushort idx = 0;
            return Native.ExtractAssociatedIcon(IntPtr.Zero, Environment.ProcessPath, ref idx);
        }

        public void SetIcon(string customIcoPath)
        {
            IntPtr h = LoadIcon(customIcoPath);
            if (h == IntPtr.Zero) return;
            var nid = new Native.NOTIFYICONDATA
            {
                cbSize = Marshal.SizeOf(typeof(Native.NOTIFYICONDATA)),
                hWnd = _hwnd,
                uID = 1,
                uFlags = Native.NIF_ICON,
                hIcon = h
            };
            if (Native.Shell_NotifyIcon(Native.NIM_MODIFY, ref nid))
            {
                if (_hIcon != IntPtr.Zero) Native.DestroyIcon(_hIcon);
                _hIcon = h;
            }
            else
            {
                Native.DestroyIcon(h);
            }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam)
        {
            if (msg == Native.WM_TRAYCALLBACK)
            {
                int ev = lParam.ToInt32() & 0xFFFF;
                if (ev == Native.WM_LBUTTONDBLCLK)
                {
                    if (OpenPanel != null) _dq.TryEnqueue(delegate { OpenPanel(); });
                }
                else if (ev == Native.WM_RBUTTONUP || ev == Native.WM_LBUTTONUP)
                {
                    ShowMenu();
                }
                return IntPtr.Zero;
            }
            return Native.DefWindowProc(hwnd, msg, wParam, lParam);
        }

        public void ShowMenu()
        {
            IntPtr menu = Native.CreatePopupMenu();
            Native.AppendMenu(menu, Native.MF_STRING, new IntPtr(1), "打开面板");
            Native.AppendMenu(menu, Native.MF_STRING, new IntPtr(2), "设置");
            Native.AppendMenu(menu, Native.MF_STRING, new IntPtr(4), "关于 MyDesktopMenu");
            Native.AppendMenu(menu, Native.MF_SEPARATOR, IntPtr.Zero, null);
            Native.AppendMenu(menu, Native.MF_STRING, new IntPtr(3), "退出（恢复桌面图标）");
            Native.ForceForeground(_hwnd);
            Native.POINT pt;
            Native.GetCursorPos(out pt);
            uint cmd = Native.TrackPopupMenuEx(menu, Native.TPM_RETURNCMD | Native.TPM_RIGHTBUTTON, pt.x, pt.y, _hwnd, IntPtr.Zero);
            Native.DestroyMenu(menu);
            if (cmd == 1 && OpenPanel != null) _dq.TryEnqueue(delegate { OpenPanel(); });
            else if (cmd == 2 && OpenSettings != null) _dq.TryEnqueue(delegate { OpenSettings(); });
            else if (cmd == 4 && OpenAbout != null) _dq.TryEnqueue(delegate { OpenAbout(); });
            else if (cmd == 3 && ExitApp != null) _dq.TryEnqueue(delegate { ExitApp(); });
        }

        public void Dispose()
        {
            if (_added)
            {
                var nid = new Native.NOTIFYICONDATA
                {
                    cbSize = Marshal.SizeOf(typeof(Native.NOTIFYICONDATA)),
                    hWnd = _hwnd,
                    uID = 1
                };
                Native.Shell_NotifyIcon(Native.NIM_DELETE, ref nid);
            }
            if (_hIcon != IntPtr.Zero) Native.DestroyIcon(_hIcon);
            if (_hwnd != IntPtr.Zero) Native.DestroyWindow(_hwnd);
        }
    }
}