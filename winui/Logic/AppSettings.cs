using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using Windows.UI;
using Microsoft.Win32;

namespace DesktopOrganizer
{
    [DataContract]
    public class AppSettings
    {
        [DataMember] public double PanelWidth = 640;
        [DataMember] public double PanelHeight = 740;
        [DataMember] public bool UseThemeColor = true;
        [DataMember] public byte ColorR = 0x2B;
        [DataMember] public byte ColorG = 0x2B;
        [DataMember] public byte ColorB = 0x2B;
        [DataMember] public double Opacity = 0.85;
        [DataMember] public bool FirstRunDone = false;
        [DataMember] public bool TakeOver = false;
        [DataMember] public bool AutoStart = false;
        [DataMember] public int Material = 3;
        [DataMember] public bool Preview = true;
        [DataMember] public int SettingsX = int.MinValue;
        [DataMember] public int SettingsY = int.MinValue;
        [DataMember] public System.Collections.Generic.List<string> ManualOrder = new System.Collections.Generic.List<string>();

        public const double DefaultWidth = 640;
        public const double DefaultHeight = 740;
        public const double DefaultOpacity = 0.85;

        [OnDeserializing]
        private void OnDeserializing(StreamingContext ctx)
        {
            PanelWidth = DefaultWidth;
            PanelHeight = DefaultHeight;
            UseThemeColor = true;
            ColorR = 0x2B; ColorG = 0x2B; ColorB = 0x2B;
            Opacity = DefaultOpacity;
            FirstRunDone = false;
            TakeOver = false;
            AutoStart = false;
            Material = 3;
            Preview = true;
            SettingsX = int.MinValue;
            SettingsY = int.MinValue;
        }

        private static string SettingsPath
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MyDesktopMenu");
                string path = Path.Combine(dir, "settings.json");
                if (!File.Exists(path))
                {
                    string old = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DesktopOrganizer", "settings.json");
                    if (File.Exists(old))
                    {
                        try
                        {
                            Directory.CreateDirectory(dir);
                            File.Copy(old, path, true);
                        }
                        catch { }
                    }
                }
                return path;
            }
        }

        public static AppSettings Load()
        {
            try
            {
                string path = SettingsPath;
                if (File.Exists(path))
                {
                    var ser = new DataContractJsonSerializer(typeof(AppSettings));
                    string text = File.ReadAllText(path);
                    using (var ms = new System.IO.MemoryStream(System.Text.Encoding.UTF8.GetBytes(text)))
                    {
                        var s = (AppSettings)ser.ReadObject(ms);
                        if (s != null) { if (s.ManualOrder == null) s.ManualOrder = new System.Collections.Generic.List<string>(); s.Clamp(); return s; }
                    }
                }
            }
            catch { }
            return new AppSettings();
        }

        public void Save()
        {
            try
            {
                string path = SettingsPath;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var ser = new DataContractJsonSerializer(typeof(AppSettings));
                using (FileStream fs = File.Create(path))
                    ser.WriteObject(fs, this);
            }
            catch { }
        }

        public void Clamp()
        {
            if (PanelWidth < 480) PanelWidth = 480;
            if (PanelWidth > 960) PanelWidth = 960;
            if (PanelHeight < 480) PanelHeight = 480;
            if (PanelHeight > 1000) PanelHeight = 1000;
            if (Opacity < 0.30) Opacity = 0.30;
            if (Opacity > 1.0) Opacity = 1.0;
        }

        public void ResetDefaults()
        {
            PanelWidth = DefaultWidth;
            PanelHeight = DefaultHeight;
            UseThemeColor = true;
            ColorR = 0x2B; ColorG = 0x2B; ColorB = 0x2B;
            Opacity = DefaultOpacity;
            Material = 3;
            Preview = true;
        }

        public static bool IsSystemLightTheme()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key != null)
                    {
                        object v = key.GetValue("AppsUseLightTheme");
                        if (v is int) return (int)v != 0;
                    }
                }
            }
            catch { }
            return false;
        }

        public Color EffectiveColor()
        {
            if (UseThemeColor)
                return IsSystemLightTheme() ? Color.FromArgb(255, 0xF3, 0xF3, 0xF3) : Color.FromArgb(255, 0x2B, 0x2B, 0x2B);
            return Color.FromArgb(255, ColorR, ColorG, ColorB);
        }

        public Color CustomColor()
        {
            return Color.FromArgb(255, ColorR, ColorG, ColorB);
        }
    }
}