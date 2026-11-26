using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace DesktopOrganizer
{
    internal static class FileOps
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SHFILEOPSTRUCT
        {
            public IntPtr hwnd;
            public uint wFunc;
            public string pFrom;
            public string pTo;
            public ushort fFlags;
            public bool fAnyOperationsAborted;
            public IntPtr hNameMappings;
            public string lpszProgressTitle;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHFileOperation(ref SHFILEOPSTRUCT op);

        private const uint FO_MOVE = 1, FO_COPY = 2, FO_DELETE = 3, FO_RENAME = 4;
        private const ushort FOF_ALLOWUNDO = 0x40, FOF_NOCONFIRMATION = 0x10, FOF_NOERRORUI = 0x400, FOF_RENAMEONCOLLISION = 0x8;

        private static string Multi(IEnumerable<string> paths)
        {
            var sb = new System.Text.StringBuilder();
            foreach (string p in paths) sb.Append(p).Append('\0');
            sb.Append('\0');
            return sb.ToString();
        }

        public static bool Recycle(IEnumerable<string> paths)
        {
            var op = new SHFILEOPSTRUCT { wFunc = FO_DELETE, pFrom = Multi(paths), fFlags = FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_NOERRORUI };
            return SHFileOperation(ref op) == 0 && !op.fAnyOperationsAborted;
        }

        public static bool Copy(IEnumerable<string> src, string destDir)
        {
            var op = new SHFILEOPSTRUCT { wFunc = FO_COPY, pFrom = Multi(src), pTo = destDir + "\0\0", fFlags = FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_NOERRORUI | FOF_RENAMEONCOLLISION };
            return SHFileOperation(ref op) == 0;
        }

        public static bool Move(IEnumerable<string> src, string destDir)
        {
            var op = new SHFILEOPSTRUCT { wFunc = FO_MOVE, pFrom = Multi(src), pTo = destDir + "\0\0", fFlags = FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_NOERRORUI };
            return SHFileOperation(ref op) == 0;
        }

        public static bool Rename(string path, string newName)
        {
            string dest = Path.Combine(Path.GetDirectoryName(path), newName);
            var op = new SHFILEOPSTRUCT { wFunc = FO_RENAME, pFrom = path + "\0\0", pTo = dest + "\0\0", fFlags = FOF_NOCONFIRMATION | FOF_NOERRORUI };
            return SHFileOperation(ref op) == 0;
        }

        public static void Properties(string path)
        {
            try
            {
                var sei = new SHELLEXECUTEINFO();
                sei.cbSize = Marshal.SizeOf(sei);
                sei.lpVerb = "properties";
                sei.lpFile = path;
                sei.nShow = 5;
                sei.fMask = 0x0000000C; // SEE_MASK_INVOKEIDLIST | SEE_MASK_FLAG_NO_UI
                ShellExecuteEx(ref sei);
            }
            catch { }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SHELLEXECUTEINFO
        {
            public int cbSize;
            public uint fMask;
            public IntPtr hwnd;
            public string lpVerb;
            public string lpFile;
            public string lpParameters;
            public string lpDirectory;
            public int nShow;
            public IntPtr hInstApp;
            public IntPtr lpIDList;
            public string lpClass;
            public IntPtr hkeyClass;
            public uint dwHotKey;
            public IntPtr hIcon;
            public IntPtr hProcess;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern bool ShellExecuteEx(ref SHELLEXECUTEINFO sei);

        // Shell "New" menu sources: HKCR\.ext\ShellNew (NullFile / FileName template).
        public static List<KeyValuePair<string, string>> NewMenuTypes()
        {
            var list = new List<KeyValuePair<string, string>>();
            try
            {
                using (var root = Registry.ClassesRoot)
                {
                    foreach (string ext in root.GetSubKeyNames())
                    {
                        if (!ext.StartsWith(".")) continue;
                        if (ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase)) continue;
                        if (ext.Equals(".library-ms", StringComparison.OrdinalIgnoreCase)) continue;
                        if (ext.Equals(".searchconnector-ms", StringComparison.OrdinalIgnoreCase)) continue;
                        try
                        {
                            using (var k = OpenShellNew(root, ext))
                            {
                                if (k == null) continue;
                                bool nullFile = k.GetValue("NullFile") != null;
                                string template = k.GetValue("FileName") as string;
                                byte[] data = k.GetValue("Data") as byte[];
                                // Office entries carry only a Command value; still list them.
                                bool command = k.GetValue("Command") != null;
                                if (!nullFile && string.IsNullOrEmpty(template) && data == null && !command) continue;
                                string name = Expand(k.GetValue("MenuText") as string);
                                if (string.IsNullOrEmpty(name)) name = Expand(k.GetValue("ItemName") as string);
                                if (string.IsNullOrEmpty(name)) name = Expand(FriendlyName(root, ext));
                                if (name == null) continue;
                                list.Add(new KeyValuePair<string, string>(ext, name));
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
            EnsureType(list, ".txt", "文本文档");
            EnsureType(list, ".bmp", "BMP 图像");
            EnsureType(list, ".rtf", "RTF 文件");
            EnsureType(list, ".zip", "ZIP 压缩文件夹");
            list.Sort(delegate(KeyValuePair<string, string> a, KeyValuePair<string, string> b) { return string.Compare(a.Value, b.Value, StringComparison.CurrentCultureIgnoreCase); });
            return list;
        }

        private static void EnsureType(List<KeyValuePair<string, string>> list, string ext, string name)
        {
            if (!list.Exists(delegate(KeyValuePair<string, string> x) { return x.Key.Equals(ext, StringComparison.OrdinalIgnoreCase); }))
                list.Add(new KeyValuePair<string, string>(ext, name));
        }

        public static string CreateShortcut(string dir)
        {
            try
            {
                string path = Unique(Path.Combine(dir, "新建 快捷方式.lnk"), false);
                var link = (IShellLinkW)new ShellLink();
                try
                {
                    link.SetPath("");
                    ((IPersistFile)link).Save(path, true);
                }
                finally { Marshal.ReleaseComObject(link); }
                Properties(path);
                return path;
            }
            catch { return null; }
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

        private static RegistryKey OpenShellNew(RegistryKey root, string ext)
        {
            try
            {
                var direct = root.OpenSubKey(ext + "\\ShellNew");
                if (direct != null) return direct;
            }
            catch { }
            try
            {
                using (var e = root.OpenSubKey(ext))
                {
                    string progid = e?.GetValue(null) as string;
                    if (string.IsNullOrEmpty(progid)) return null;
                    // WPS/ET nest ShellNew under the extension's progid subkey.
                    var nested = root.OpenSubKey(ext + "\\" + progid + "\\ShellNew");
                    if (nested != null) return nested;
                    return root.OpenSubKey(progid + "\\ShellNew");
                }
            }
            catch { return null; }
        }

        private static string FriendlyName(RegistryKey root, string ext)
        {
            try
            {
                using (var k = root.OpenSubKey(ext))
                {
                    string progid = k.GetValue(null) as string;
                    if (string.IsNullOrEmpty(progid)) return ext.TrimStart('.').ToUpperInvariant() + " 文件";
                    using (var p = root.OpenSubKey(progid))
                    {
                        string friendly = p?.GetValue(null) as string;
                        return string.IsNullOrEmpty(friendly) ? progid : friendly;
                    }
                }
            }
            catch { return null; }
        }

        public static string CreateNew(string dir, string ext, string menuText)
        {
            try
            {
                // Explorer names new items "新建 <menu text>" (with the space).
                string baseName = "新建 " + menuText;
                if (ext == ".folder")
                {
                    string d = Unique(Path.Combine(dir, baseName), true);
                    Directory.CreateDirectory(d);
                    return d;
                }
                string target = Unique(Path.Combine(dir, baseName + ext), false);
                if (ext.Equals(".bmp", StringComparison.OrdinalIgnoreCase))
                {
                    using (var bmp = new System.Drawing.Bitmap(1, 1)) bmp.Save(target, System.Drawing.Imaging.ImageFormat.Bmp);
                    return target;
                }
                if (ext.Equals(".rtf", StringComparison.OrdinalIgnoreCase))
                {
                    File.WriteAllText(target, "{\\rtf1\\ansi\\ansicpg936\\deff0 {\\fonttbl{\\f0 SimSun;}}\\f0\\fs24 }");
                    return target;
                }
                if (ext.Equals(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    using (var z = System.IO.Compression.ZipFile.Open(target, System.IO.Compression.ZipArchiveMode.Create)) { }
                    return target;
                }
                using (var sn = OpenShellNew(Registry.ClassesRoot, ext))
                {
                    byte[] data = sn?.GetValue("Data") as byte[];
                    if (data != null && data.Length > 0) { File.WriteAllBytes(target, data); return target; }
                }
                string template = TemplateFor(ext);
                if (template != null && File.Exists(template)) File.Copy(template, target);
                else File.WriteAllBytes(target, new byte[0]);
                return target;
            }
            catch { return null; }
        }

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        private static extern int SHLoadIndirectString(string pszSource, System.Text.StringBuilder pszOutBuf, uint cchOutBuf, IntPtr ppvReserved);

        private static string Expand(string s)
        {
            if (string.IsNullOrEmpty(s) || s[0] != '@') return s;
            var sb = new System.Text.StringBuilder(512);
            try
            {
                SHLoadIndirectString(s, sb, (uint)sb.Capacity, IntPtr.Zero);
                return sb.ToString();
            }
            catch { return s; }
        }

        private static string TemplateFor(string ext)
        {
            try
            {
                using (var k = Registry.ClassesRoot.OpenSubKey(ext + "\\ShellNew"))
                {
                    string f = k?.GetValue("FileName") as string;
                    if (string.IsNullOrEmpty(f)) return null;
                    if (File.Exists(f)) return f;
                    string tpl = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft", "Windows", "Templates", f);
                    return File.Exists(tpl) ? tpl : null;
                }
            }
            catch { return null; }
        }

        private static string Unique(string path, bool isDir)
        {
            if (isDir ? !Directory.Exists(path) : !File.Exists(path)) return path;
            string dir = Path.GetDirectoryName(path);
            string name = Path.GetFileNameWithoutExtension(path);
            string ext = isDir ? "" : Path.GetExtension(path);
            for (int i = 2; ; i++)
            {
                string cand = Path.Combine(dir, name + " (" + i + ")" + ext);
                if (isDir ? !Directory.Exists(cand) : !File.Exists(cand)) return cand;
            }
        }
    }
}