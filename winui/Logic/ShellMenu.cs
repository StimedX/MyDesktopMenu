using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace DesktopOrganizer
{
    internal static class ShellMenu
    {
        private delegate IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

        [DllImport("user32.dll")]
        private static extern IntPtr CallWindowProc(IntPtr proc, IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);

        private const int GWL_WNDPROC = -4;

        public static void Show(IntPtr owner, string path, Action finished, Action rename = null)
        {
            IShellFolder folder = null;
            IntPtr pidl = IntPtr.Zero;
            IntPtr hMenu = IntPtr.Zero;
            object ctxObj = null;
            WndProc hook = null;
            IntPtr origProc = IntPtr.Zero;
            try
            {
                int hr = SHGetDesktopFolder(out folder);
                if (hr != 0 || folder == null) return;
                if (path != null)
                {
                    // Desktop-root ParseDisplayName mis-resolves absolute paths to
                    // This PC; bind the parsed pidl to its parent and use the child.
                    uint attr = 0;
                    hr = SHParseDisplayName(path, IntPtr.Zero, out pidl, 0, out attr);
                    if (hr != 0 || pidl == IntPtr.Zero) return;
                    Guid sf = typeof(IShellFolder).GUID;
                    IShellFolder parent;
                    IntPtr child;
                    hr = SHBindToParent(pidl, ref sf, out parent, out child);
                    if (hr != 0 || parent == null) return;
                    Guid iid = typeof(IContextMenu).GUID;
                    hr = parent.GetUIObjectOf(owner, 1, new IntPtr[] { child }, ref iid, IntPtr.Zero, out ctxObj);
                    Marshal.ReleaseComObject(parent);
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
                // CMF_CANRENAME: the shell only emits the Rename command when asked.
                hr = ctx.QueryContextMenu(hMenu, 0, first, 0x7FFF, path != null ? 0x10u : 0u);
                if (hr < 0) return;

                // The shell's rename verb is a no-op outside Explorer's own view, so
                // locate its command id (language-independent) and route it to the
                // panel's rename dialog instead of InvokeCommand.
                uint renameId = 0;
                uint propertiesId = 0;
                uint deleteId = 0;
                if (rename != null || path != null)
                {
                    int n = GetMenuItemCount(hMenu);
                    for (int i = 0; i < n; i++)
                    {
                        uint id = GetMenuItemID(hMenu, i);
                        if (id < first || id == 0xFFFFFFFF) continue;
                        var vb = new System.Text.StringBuilder(64);
                        if (ctx.GetCommandString(id - first, 0, IntPtr.Zero, vb, (uint)vb.Capacity) == 0)
                        {
                            string verb = vb.ToString();
                            if (rename != null && renameId == 0 && verb == "rename") renameId = id;
                            if (path != null && propertiesId == 0 && verb == "properties") propertiesId = id;
                        }
                        if (renameId == 0 && rename != null)
                        {
                            var lb = new System.Text.StringBuilder(256);
                            GetMenuString(hMenu, id, lb, lb.Capacity, MF_BYCOMMAND);
                            string t = lb.ToString().Replace("&", "");
                            if (t.StartsWith("重命名") || t.StartsWith("Rename")) renameId = id;
                        }
                        if (propertiesId == 0 && path != null)
                        {
                            var lb2 = new System.Text.StringBuilder(256);
                            GetMenuString(hMenu, id, lb2, lb2.Capacity, MF_BYCOMMAND);
                            string t2 = lb2.ToString().Replace("&", "");
                            if (t2.StartsWith("属性") || t2.StartsWith("Properties")) propertiesId = id;
                        }
                        if (deleteId == 0 && path != null)
                        {
                            var lb3 = new System.Text.StringBuilder(256);
                            GetMenuString(hMenu, id, lb3, lb3.Capacity, MF_BYCOMMAND);
                            string t3 = lb3.ToString().Replace("&", "");
                            if (t3 == "删除" || t3 == "Delete" || vb.ToString() == "delete") deleteId = id;
                        }
                    }
                }

                var ctx2 = ctxObj as IContextMenu2;
                var ctx3 = ctxObj as IContextMenu3;
                hook = delegate(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam)
                {
                    if (msg == WM_INITMENUPOPUP || msg == WM_MEASUREITEM || msg == WM_DRAWITEM || msg == WM_MENUCHAR)
                    {
                        if (ctx3 != null)
                        {
                            IntPtr res;
                            if (ctx3.HandleMenuMsg2((uint)msg, wParam, lParam, out res) == 0)
                                return res;
                        }
                        else if (ctx2 != null && msg != WM_MENUCHAR)
                        {
                            if (ctx2.HandleMenuMsg((uint)msg, wParam, lParam) == 0)
                                return IntPtr.Zero;
                        }
                    }
                    return CallWindowProc(origProc, hwnd, msg, wParam, lParam);
                };
                origProc = SetWindowLongPtr(owner, GWL_WNDPROC, Marshal.GetFunctionPointerForDelegate(hook));
                Native.ForceForeground(owner);
                if (Native.GetForegroundWindow() != owner) return;
                POINT pt;
                GetCursorPos(out pt);
                uint cmd = TrackPopupMenuEx(hMenu, TPM_RETURNCMD | TPM_RIGHTBUTTON, pt.x, pt.y, owner, IntPtr.Zero);
                if (cmd >= first)
                {
                    if (renameId != 0 && cmd == renameId)
                    {
                        rename();
                    }
                    else if (propertiesId != 0 && cmd == propertiesId)
                    {
                        // Host the sheet in a separate, differently-named executable so
                        // its taskbar identity differs from the launcher (grouping follows
                        // the executable), and it looks/behave like a native property sheet.
                        try
                        {
                            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                            {
                                FileName = PropertiesHost.HostExePath(),
                                Arguments = "--properties \"" + path + "\"",
                                UseShellExecute = true
                            });
                        }
                        catch { }
                    }
                    else if (deleteId != 0 && cmd == deleteId)
                    {
                        // Recycle in-process so no foreign dialog deactivates the panel;
                        // deleting from the panel should not collapse it.
                        try { FileOps.Recycle(new[] { path }); } catch { }
                    }
                    else
                    {
                        var info = new CMINVOKECOMMANDINFO();
                        info.cbSize = Marshal.SizeOf(info);
                        info.hwnd = owner;
                        info.lpVerb = (IntPtr)(cmd - first);
                        info.nShow = SW_SHOWNORMAL;
                        ctx.InvokeCommand(ref info);
                        Native.HideShellDialogsFromTaskbar();
                    }
                }
            }
            catch { }
            finally
            {
                if (origProc != IntPtr.Zero) SetWindowLongPtr(owner, GWL_WNDPROC, origProc);
                GC.KeepAlive(hook);
                if (hMenu != IntPtr.Zero) DestroyMenu(hMenu);
                if (pidl != IntPtr.Zero) Marshal.FreeCoTaskMem(pidl);
                if (ctxObj != null) Marshal.ReleaseComObject(ctxObj);
                if (folder != null) Marshal.ReleaseComObject(folder);
                if (finished != null) finished();
            }
        }

        // Open the file property sheet in the CALLING process (used by the transient
        // --properties host so the sheet carries that process' identity, not the app's).
        public static void OpenProperties(string path)
        {
            IShellFolder folder = null;
            IntPtr pidl = IntPtr.Zero;
            object ctxObj = null;
            try
            {
                int hr = SHGetDesktopFolder(out folder);
                if (hr != 0 || folder == null) return;
                uint attr = 0;
                hr = SHParseDisplayName(path, IntPtr.Zero, out pidl, 0, out attr);
                if (hr != 0 || pidl == IntPtr.Zero) return;
                Guid sf = typeof(IShellFolder).GUID;
                IShellFolder parent;
                IntPtr child;
                hr = SHBindToParent(pidl, ref sf, out parent, out child);
                if (hr != 0 || parent == null) return;
                Guid iid = typeof(IContextMenu).GUID;
                hr = parent.GetUIObjectOf(IntPtr.Zero, 1, new IntPtr[] { child }, ref iid, IntPtr.Zero, out ctxObj);
                Marshal.ReleaseComObject(parent);
                if (hr != 0 || ctxObj == null) return;
                var ctx = (IContextMenu)ctxObj;
                var info = new CMINVOKECOMMANDINFO();
                info.cbSize = Marshal.SizeOf(info);
                info.hwnd = IntPtr.Zero;
                info.lpVerb = Marshal.StringToHGlobalAnsi("properties");
                info.nShow = SW_SHOWNORMAL;
                ctx.InvokeCommand(ref info);
                Marshal.FreeHGlobal(info.lpVerb);
            }
            catch { }
            finally
            {
                if (pidl != IntPtr.Zero) Marshal.FreeCoTaskMem(pidl);
                if (ctxObj != null) Marshal.ReleaseComObject(ctxObj);
                if (folder != null) Marshal.ReleaseComObject(folder);
            }
        }

        public class NewItem
        {
            public string Text;
            public uint Id;
            public byte[] Icon;
        }

        // Extract the shell's own "New" submenu so the panel matches Explorer exactly.
        // Returns display texts + command ids + native item icons; caller keeps ctx alive.
        public static List<NewItem> QueryNewMenu(IntPtr owner, out object ctxOut, out uint firstOut)
        {
            ctxOut = null; firstOut = 1;
            var list = new List<NewItem>();
            IShellFolder folder = null;
            IntPtr hMenu = IntPtr.Zero;
            try
            {
                int hr = SHGetDesktopFolder(out folder);
                if (hr != 0 || folder == null) return list;
                Guid iid = typeof(IContextMenu).GUID;
                IntPtr bgObj;
                hr = folder.CreateViewObject(owner, ref iid, out bgObj);
                if (hr != 0 || bgObj == IntPtr.Zero) return list;
                object ctxObj = Marshal.GetObjectForIUnknown(bgObj);
                var ctx = (IContextMenu)ctxObj;
                hMenu = CreatePopupMenu();
                if (hMenu == IntPtr.Zero) { Marshal.ReleaseComObject(ctxObj); return list; }
                const uint first = 1;
                hr = ctx.QueryContextMenu(hMenu, 0, first, 0x7FFF, 0);
                if (hr < 0) { Marshal.ReleaseComObject(ctxObj); return list; }
                int count = GetMenuItemCount(hMenu);
                for (int i = 0; i < count; i++)
                {
                    var sb = new System.Text.StringBuilder(256);
                    GetMenuString(hMenu, (uint)i, sb, sb.Capacity, MF_BYPOSITION);
                    string label = sb.ToString().Replace("&", "");
                    if (!label.StartsWith("新建")) continue;
                    IntPtr sub = GetSubMenu(hMenu, i);
                    if (sub == IntPtr.Zero) continue;
                    // The shell populates the New submenu lazily on WM_INITMENUPOPUP.
                    var c3 = ctxObj as IContextMenu3;
                    var c2 = ctxObj as IContextMenu2;
                    if (c3 != null) { IntPtr r; c3.HandleMenuMsg2(WM_INITMENUPOPUP, sub, (IntPtr)i, out r); }
                    else if (c2 != null) c2.HandleMenuMsg(WM_INITMENUPOPUP, sub, (IntPtr)i);
                    int n = GetMenuItemCount(sub);
                    for (int j = 0; j < n; j++)
                    {
                        uint state = GetMenuState(sub, (uint)j, MF_BYPOSITION);
                        if ((state & MF_SEPARATOR) != 0) continue;
                        var t = new System.Text.StringBuilder(256);
                        GetMenuString(sub, (uint)j, t, t.Capacity, MF_BYPOSITION);
                        string text = t.ToString().Replace("&", "");
                        if (text.Length == 0) continue;
                        if (text.StartsWith("新建")) continue;
                        if (GetSubMenu(sub, j) != IntPtr.Zero) continue;
                        uint id = GetMenuItemID(sub, j);
                        if (id == 0 || id == 0xFFFFFFFF) continue;
                        var mi = new MENUITEMINFO();
                        mi.cbSize = Marshal.SizeOf(mi);
                        mi.fMask = MIM_BITMAP;
                        byte[] icon = null;
                        if (GetMenuItemInfo(sub, (uint)j, true, ref mi) && mi.hbmpItem != IntPtr.Zero)
                            icon = ShellIcons.PngFromHBitmapAlpha(mi.hbmpItem);
                        list.Add(new NewItem { Text = text, Id = id, Icon = icon });
                    }
                    break;
                }
                ctxOut = ctxObj;
                firstOut = first;
                return list;
            }
            catch { return list; }
            finally
            {
                if (hMenu != IntPtr.Zero) DestroyMenu(hMenu);
                if (folder != null) Marshal.ReleaseComObject(folder);
            }
        }

        public static void InvokeNew(object ctxObj, uint cmd, uint first, IntPtr owner)
        {
            try
            {
                var ctx = (IContextMenu)ctxObj;
                var info = new CMINVOKECOMMANDINFO();
                info.cbSize = Marshal.SizeOf(info);
                info.hwnd = owner;
                info.lpVerb = (IntPtr)(cmd - first);
                info.nShow = SW_SHOWNORMAL;
                ctx.InvokeCommand(ref info);
            }
            catch { }
        }

        private const uint MF_BYPOSITION = 0x400;
        private const uint MF_BYCOMMAND = 0x0;
        private const uint MF_SEPARATOR = 0x800;
        private const uint MIM_BITMAP = 0x80;

        [StructLayout(LayoutKind.Sequential)]
        private struct MENUITEMINFO
        {
            public int cbSize;
            public uint fMask;
            public uint fType;
            public uint fState;
            public uint wID;
            public IntPtr hSubMenu;
            public IntPtr hbmpChecked;
            public IntPtr hbmpUnchecked;
            public IntPtr dwItemData;
            public IntPtr dwTypeData;
            public uint cch;
            public IntPtr hbmpItem;
        }

        [DllImport("user32.dll")]
        private static extern bool GetMenuItemInfo(IntPtr hMenu, uint uItem, bool fByPosition, ref MENUITEMINFO lpmii);

        [DllImport("user32.dll")]
        private static extern int GetMenuItemCount(IntPtr hMenu);

        [DllImport("user32.dll")]
        private static extern IntPtr GetSubMenu(IntPtr hMenu, int pos);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetMenuString(IntPtr hMenu, uint uIDItem, System.Text.StringBuilder lpString, int nMaxCount, uint uFlag);

        [DllImport("user32.dll")]
        private static extern uint GetMenuItemID(IntPtr hMenu, int pos);

        [DllImport("user32.dll")]
        private static extern uint GetMenuState(IntPtr hMenu, uint uId, uint uFlags);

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

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        private static extern int SHParseDisplayName(string pszName, IntPtr pbc, out IntPtr ppidl, uint sfgaoIn, out uint psfgaoOut);

        [DllImport("shell32.dll", PreserveSig = false)]
        private static extern int SHBindToParent(IntPtr pidl, ref Guid riid, out IShellFolder ppshf, out IntPtr ppidlLast);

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
            [PreserveSig] int GetCommandString(uint idCmd, uint uType, IntPtr pReserved, System.Text.StringBuilder pszName, uint cchMax);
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