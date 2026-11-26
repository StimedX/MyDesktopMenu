using System;
using Microsoft.Win32;

namespace DesktopOrganizer
{
    internal static class SystemIntegration
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string AdvancedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
        private const string AppRunName = "MyDesktopMenu";
        private const string LegacyRunName = "DesktopOrganizer";

        public static void SetAutoStart(bool enable, string exePath)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    key.DeleteValue(LegacyRunName, false);
                    if (enable) key.SetValue(AppRunName, "\"" + exePath + "\"");
                    else key.DeleteValue(AppRunName, false);
                }
            }
            catch { }
        }

        public static void SetHideIconsPolicy(bool preHide)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(AdvancedKey))
                {
                    if (preHide) key.SetValue("HideIcons", 1, RegistryValueKind.DWord);
                    else key.SetValue("HideIcons", 0, RegistryValueKind.DWord);
                }
            }
            catch { }
        }

        public static void ApplyPolicy(AppSettings s, string exePath)
        {
            SetAutoStart(s.AutoStart, exePath);
            SetHideIconsPolicy(s.TakeOver && s.AutoStart);
        }
    }
}