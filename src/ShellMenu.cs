using System;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace DesktopOrganizer
{
    internal static class ShellMenu
    {
        public static void Show(IntPtr owner, HwndSource source, string path, Action finished)
        {
            IShellFolder folder = null;
            IntPtr pidl = IntPtr.Zero;
            IntPtr hMenu = IntPtr.Zero;
            object ctxObj = null;
            HwndSourceHook hook = null;
            try
            {
                int hr = SHGetDesktopFolder(out folder);
                if (hr != 0 || folder == null) return;
                if (path != null)
                {
                    uint eaten = 0, attr = 0;
                    hr = folder.ParseDisplayName(owner, IntPtr.Zero, path, out eaten, out pidl, ref attr);
                    if (hr != 0 || pidl == IntPtr.Zero) return;
                    Guid iid = typeof(IContextMenu).GUID;
                    hr = folder.GetUIObjectOf(owner, 1, new IntPtr[] { pidl }, ref iid, IntPtr.Zero, out ctxObj);
                }
                else
                {
                    Guid iid = typeof(IContextMenu).GUID;
                    IntPtr bgObj;
                    hr = folder.CreateViewObject(owner, ref iid, out bgObj);
                    if (hr != 0 || bgObj == IntPtr.Zero) return;
                    ctxObj = Marshal.GetObjectForIUnknown(bgObj);
                }
                if (hr != 0 || ctxObj == null) return;
                var ctx = (IContextMenu)ctxObj;
                hMenu = CreatePopupMenu();
                if (hMenu == IntPtr.Zero) return;
                const uint first = 1;
                hr = ctx.QueryContextMenu(hMenu, 0, first, 0x7FFF, 0);
                if (hr < 0) return;

                var ctx2 = ctxObj as IContextMenu2;
                var ctx3 = ctxObj as IContextMenu3;
                hook = delegate(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
                {
                    if (msg == WM_INITMENUPOPUP || msg == WM_MEASUREITEM || msg == WM_DRAWITEM || msg == WM_MENUCHAR)
                    {
                        if (ctx3 != null)
                        {
                            IntPtr res;
                            if (ctx3.HandleMenuMsg2((uint)msg, wParam, lParam, out res) == 0)
                            {
                                handled = true;
                                return res;
                            }
                        }
                        else if (ctx2 != null && msg != WM_MENUCHAR)
                        {
                            if (ctx2.HandleMenuMsg((uint)msg, wParam, lParam) == 0) handled = true;
                        }
                    }
                    return IntPtr.Zero;
                };
                source.AddHook(hook);
                Native.ForceForeground(owner);
                if (Native.GetForegroundWindow() != owner) return;
                POINT pt;
                GetCursorPos(out pt);
                uint cmd = TrackPopupMenuEx(hMenu, TPM_RETURNCMD | TPM_RIGHTBUTTON, pt.x, pt.y, owner, IntPtr.Zero);
                if (cmd >= first)
                {
                    var info = new CMINVOKECOMMANDINFO();
                    info.cbSize = Marshal.SizeOf(info);
                    info.hwnd = owner;
                    info.lpVerb = (IntPtr)(cmd - first);
                    info.nShow = SW_SHOWNORMAL;
                    ctx.InvokeCommand(ref info);
                }
            }
            catch { }
            finally
            {
                if (hook != null && source != null) source.RemoveHook(hook);
                if (hMenu != IntPtr.Zero) DestroyMenu(hMenu);
                if (pidl != IntPtr.Zero) Marshal.FreeCoTaskMem(pidl);
                if (ctxObj != null) Marshal.ReleaseComObject(ctxObj);
                if (folder != null) Marshal.ReleaseComObject(folder);
                if (finished != null) finished();
            }
        }

        private const int WM_INITMENUPOPUP = 0x0117;
        private const int WM_MEASUREITEM = 0x002C;
        private const int WM_DRAWITEM = 0x002B;
        private const int WM_MENUCHAR = 0x0120;
        private const uint TPM_RETURNCMD = 0x0100;
        private const uint TPM_RIGHTBUTTON = 0x0002;
        private const int SW_SHOWNORMAL = 1;

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int x, y; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        private struct CMINVOKECOMMANDINFO
        {
            public int cbSize;
            public uint fMask;
            public IntPtr hwnd;
            public IntPtr lpVerb;
            public string lpParameters;
            public string lpDirectory;
            public int nShow;
            public uint dwHotKey;
            public IntPtr hIcon;
        }

        [DllImport("shell32.dll", PreserveSig = false)]
        private static extern int SHGetDesktopFolder(out IShellFolder ppshf);

        [DllImport("user32.dll")]
        private static extern IntPtr CreatePopupMenu();

        [DllImport("user32.dll")]
        private static extern bool DestroyMenu(IntPtr hMenu);

        [DllImport("user32.dll")]
        private static extern uint TrackPopupMenuEx(IntPtr hMenu, uint flags, int x, int y, IntPtr hwnd, IntPtr lptpm);

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT pt);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hwnd);

        [ComImport, Guid("000214E6-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellFolder
        {
            [PreserveSig] int ParseDisplayName(IntPtr hwnd, IntPtr pbc, [MarshalAs(UnmanagedType.LPWStr)] string pszDisplayName, out uint pchEaten, out IntPtr ppidl, ref uint pdwAttributes);
            [PreserveSig] int EnumObjects(IntPtr hwnd, uint grfFlags, out IntPtr ppenumIDList);
            [PreserveSig] int BindToObject(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);
            [PreserveSig] int BindToStorage(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);
            [PreserveSig] int CompareIDs(IntPtr lParam, IntPtr pidl1, IntPtr pidl2);
            [PreserveSig] int CreateViewObject(IntPtr hwndOwner, ref Guid riid, out IntPtr ppv);
            [PreserveSig] int GetAttributesOf(uint cidl, IntPtr[] apidl, ref uint rgfInOut);
            [PreserveSig] int GetUIObjectOf(IntPtr hwndOwner, uint cidl, [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] IntPtr[] apidl, ref Guid riid, IntPtr rgfReserved, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
            [PreserveSig] int GetDisplayNameOf(IntPtr pidl, uint uFlags, out IntPtr pName);
            [PreserveSig] int SetNameOf(IntPtr hwnd, IntPtr pidl, [MarshalAs(UnmanagedType.LPWStr)] string pszName, uint uFlags, out IntPtr ppidlOut);
        }

        [ComImport, Guid("000214E4-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IContextMenu
        {
            [PreserveSig] int QueryContextMenu(IntPtr hMenu, uint indexMenu, uint idCmdFirst, uint idCmdLast, uint uFlags);
            [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFO pici);
            [PreserveSig] int GetCommandString(uint idCmd, uint uType, IntPtr pReserved, IntPtr pszName, uint cchMax);
        }

        [ComImport, Guid("000214F4-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IContextMenu2
        {
            [PreserveSig] int QueryContextMenu(IntPtr hMenu, uint indexMenu, uint idCmdFirst, uint idCmdLast, uint uFlags);
            [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFO pici);
            [PreserveSig] int GetCommandString(uint idCmd, uint uType, IntPtr pReserved, IntPtr pszName, uint cchMax);
            [PreserveSig] int HandleMenuMsg(uint uMsg, IntPtr wParam, IntPtr lParam);
        }

        [ComImport, Guid("BCFCE0A0-EC17-11D0-8D10-00A0C90F2719"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IContextMenu3
        {
            [PreserveSig] int QueryContextMenu(IntPtr hMenu, uint indexMenu, uint idCmdFirst, uint idCmdLast, uint uFlags);
            [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFO pici);
            [PreserveSig] int GetCommandString(uint idCmd, uint uType, IntPtr pReserved, IntPtr pszName, uint cchMax);
            [PreserveSig] int HandleMenuMsg(uint uMsg, IntPtr wParam, IntPtr lParam);
            [PreserveSig] int HandleMenuMsg2(uint uMsg, IntPtr wParam, IntPtr lParam, out IntPtr plResult);
        }
    }
}