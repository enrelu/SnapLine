using System;
using System.IO;
using System.Reflection;
using System.Web.Script.Serialization;
using Microsoft.Win32;
using SnapLine.Models;

namespace SnapLine.Services
{
    public class SettingsService
    {
        private const string StartupRunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string StartupValueName = "SnapLine";

        private readonly string _appFolder;
        private readonly string _settingsFile;
        private readonly JavaScriptSerializer _serializer;

        public AppSettings Current { get; private set; }

        public event Action SettingsChanged;

        public SettingsService()
        {
            _appFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SnapLine");
            _settingsFile = Path.Combine(_appFolder, "settings.json");
            _serializer = new JavaScriptSerializer();

            if (!Directory.Exists(_appFolder))
            {
                Directory.CreateDirectory(_appFolder);
            }

            Current = new AppSettings();
            Load();
        }

        public void Load()
        {
            if (!File.Exists(_settingsFile))
            {
                Current = new AppSettings();
                SyncStartupFromRegistry();
                Save(false);
                return;
            }

            try
            {
                string json = File.ReadAllText(_settingsFile);
                AppSettings loaded = _serializer.Deserialize<AppSettings>(json);
                if (loaded != null)
                {
                    Current = loaded;
                    Sanitize(Current);
                }
                else
                {
                    Current = new AppSettings();
                }
            }
            catch
            {
                Current = new AppSettings();
            }

            SyncStartupFromRegistry();
        }

        public void Update(AppSettings newSettings)
        {
            if (newSettings == null) return;

            Current = newSettings.Clone();
            Sanitize(Current);
            ApplyStartWithWindows(Current.StartWithWindows);
            Save(true);
        }

        private void Save(bool raiseEvent)
        {
            try
            {
                if (!Directory.Exists(_appFolder))
                {
                    Directory.CreateDirectory(_appFolder);
                }

                string json = _serializer.Serialize(Current);
                File.WriteAllText(_settingsFile, json);
            }
            catch
            {
                // Ignorar errores secundarios de escritura
            }

            if (raiseEvent)
            {
                var handler = SettingsChanged;
                if (handler != null)
                {
                    handler();
                }
            }
        }

        private void Sanitize(AppSettings s)
        {
            if (string.IsNullOrWhiteSpace(s.CapturesDirectory))
            {
                s.CapturesDirectory = AppSettings.GetDefaultCapturesDirectory();
            }

            if (string.IsNullOrWhiteSpace(s.ImageFormat) ||
                (!s.ImageFormat.Equals("PNG", StringComparison.OrdinalIgnoreCase) &&
                 !s.ImageFormat.Equals("JPEG", StringComparison.OrdinalIgnoreCase)))
            {
                s.ImageFormat = "PNG";
            }
            else
            {
                s.ImageFormat = s.ImageFormat.ToUpperInvariant();
            }

            s.JpegQuality = Clamp(s.JpegQuality, 50, 100);
            if (string.IsNullOrWhiteSpace(s.FileNamePrefix))
            {
                s.FileNamePrefix = "captura_";
            }
            else
            {
                foreach (char c in Path.GetInvalidFileNameChars())
                {
                    s.FileNamePrefix = s.FileNamePrefix.Replace(c.ToString(), "");
                }
                if (string.IsNullOrWhiteSpace(s.FileNamePrefix))
                {
                    s.FileNamePrefix = "captura_";
                }
            }

            s.MaxHistoryCount = Clamp(s.MaxHistoryCount, 3, 60);
            s.AutoHideInitialSeconds = Clamp(s.AutoHideInitialSeconds, 0, 60);
            s.AutoHideLeaveSeconds = Clamp(s.AutoHideLeaveSeconds, 1, 30);
            s.TopEdgeHoverDelayMs = Clamp(s.TopEdgeHoverDelayMs, 150, 3000);
            s.MaxTiltAngle = ClampDouble(s.MaxTiltAngle, 0.0, 8.0);
            s.RopeSag = ClampDouble(s.RopeSag, 0.0, 28.0);

            s.DefaultStrokeThickness = ClampDouble(s.DefaultStrokeThickness, 1.0, 16.0);
            s.DefaultFontSize = ClampDouble(s.DefaultFontSize, 10.0, 48.0);
            s.DefaultPixelateBlockSize = Clamp(s.DefaultPixelateBlockSize, 4, 32);

            if (string.IsNullOrWhiteSpace(s.DefaultColorHex) || !s.DefaultColorHex.StartsWith("#"))
            {
                s.DefaultColorHex = "#EF4444";
            }
        }

        private void SyncStartupFromRegistry()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(StartupRunKeyPath, false))
                {
                    if (key != null)
                    {
                        object val = key.GetValue(StartupValueName);
                        Current.StartWithWindows = (val != null);
                    }
                }
            }
            catch
            {
                // Ignorar si no hay permisos de registro
            }
        }

        private void ApplyStartWithWindows(bool enable)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(StartupRunKeyPath, true))
                {
                    if (key == null) return;

                    if (enable)
                    {
                        string exePath = Assembly.GetExecutingAssembly().Location;
                        key.SetValue(StartupValueName, "\"" + exePath + "\"");
                    }
                    else
                    {
                        if (key.GetValue(StartupValueName) != null)
                        {
                            key.DeleteValue(StartupValueName, false);
                        }
                    }
                }
            }
            catch
            {
                // Ignorar si no hay permisos de registro
            }
        }

        private static int Clamp(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        private static double ClampDouble(double value, double min, double max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }
}
