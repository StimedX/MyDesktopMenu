using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Windows.UI.Shell;

namespace DesktopOrganizer
{
    internal static class TaskbarPin
    {
        public const string Aumid = "MyDesktopMenu.DesktopOrganizer";

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        private static extern void SetCurrentProcessExplicitAppUserModelID(string appId);

        public static void SetAumid()
        {
            try { SetCurrentProcessExplicitAppUserModelID(Aumid); } catch { }
        }

        // A Start app-list entry carrying the same AUMID is mandatory for TaskbarManager pinning.
        public static void EnsureStartShortcut(string exePath, string iconPath = null)
        {
            try
            {
                string dir = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
                string lnk = Path.Combine(dir, "MyDesktopMenu.lnk");
                var link = (IShellLinkW)new ShellLink();
                try
                {
                    link.SetPath(exePath);
                    link.SetArguments("--toggle");
                    link.SetDescription("MyDesktopMenu");
                    link.SetIconLocation(string.IsNullOrEmpty(iconPath) ? exePath : iconPath, 0);
                    var store = (IPropertyStore)link;
                    var key = PkeyAppUserModelId;
                    var pv = PropVariant.FromString(Aumid);
                    store.SetValue(ref key, ref pv);
                    pv.Clear();
                    store.Commit();
                    ((IPersistFile)link).Save(lnk, true);
                }
                finally { Marshal.ReleaseComObject(link); }
            }
            catch { }
        }

        public static async Task<bool> IsPinnedAsync()
        {
            try
            {
                var tbm = TaskbarManager.GetDefault();
                if (tbm == null || !tbm.IsSupported) return false;
                return await tbm.IsCurrentAppPinnedAsync();
            }
            catch { return false; }
        }

        // Must be called from a foreground UI thread on explicit user action; shows consent.
        public static async Task<bool> PinAsync()
        {
            try
            {
                var tbm = TaskbarManager.GetDefault();
                if (tbm == null || !tbm.IsSupported || !tbm.IsPinningAllowed) return false;
                if (await tbm.IsCurrentAppPinnedAsync()) return true;
                return await tbm.RequestPinCurrentAppAsync();
            }
            catch { return false; }
        }

        private static readonly PropertyKey PkeyAppUserModelId = new PropertyKey
        {
            fmtid = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"),
            pid = 5
        };

        [StructLayout(LayoutKind.Sequential)]
        private struct PropertyKey
        {
            public Guid fmtid;
            public int pid;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PropVariant
        {
            public ushort vt;
            public ushort r1;
            public ushort r2;
            public ushort r3;
            public IntPtr ptr;

            public static PropVariant FromString(string s)
            {
                return new PropVariant { vt = 31, ptr = Marshal.StringToCoTaskMemUni(s) };
            }
            public void Clear()
            {
                if (vt == 31 && ptr != IntPtr.Zero) Marshal.FreeCoTaskMem(ptr);
                ptr = IntPtr.Zero;
            }
        }

        [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
        private class ShellLink { }

        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellLinkW
        {
            [PreserveSig] int GetPath([MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszFile, int cch, IntPtr pfd, uint fFlags);
            [PreserveSig] int GetIDList(out IntPtr ppidl);
            [PreserveSig] int SetIDList(IntPtr pidl);
            [PreserveSig] int GetDescription([MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszName, int cch);
            [PreserveSig] int SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            [PreserveSig] int GetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszDir, int cch);
            [PreserveSig] int SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
            [PreserveSig] int GetArguments([MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszArgs, int cch);
            [PreserveSig] int SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
            [PreserveSig] int GetHotkey(out ushort pwHotkey);
            [PreserveSig] int SetHotkey(ushort wHotkey);
            [PreserveSig] int GetShowCmd(out int piShowCmd);
            [PreserveSig] int SetShowCmd(int iShowCmd);
            [PreserveSig] int GetIconLocation([MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszIconPath, int cch, out int piIcon);
            [PreserveSig] int SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
            [PreserveSig] int SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
            [PreserveSig] int Resolve(IntPtr hwnd, uint fFlags);
            [PreserveSig] int SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
        }

        [ComImport, Guid("0000010b-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPersistFile
        {
            [PreserveSig] int GetClassID(out Guid pClassID);
            [PreserveSig] int IsDirty();
            [PreserveSig] int Load([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, uint dwMode);
            [PreserveSig] int Save([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, bool fRemember);
            [PreserveSig] int SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string pszFileName);
            [PreserveSig] int GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string ppszFileName);
        }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPropertyStore
        {
            [PreserveSig] int GetCount(out uint cProps);
            [PreserveSig] int GetAt(uint iProp, out PropertyKey pkey);
            [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant pv);
            [PreserveSig] int SetValue(ref PropertyKey key, ref PropVariant pv);
            [PreserveSig] int Commit();
        }
    }
}