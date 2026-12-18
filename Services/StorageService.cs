using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using System.Windows;
using SnapLine.Models;

namespace SnapLine.Services
{
    public class StorageService
    {
        private readonly SettingsService _settingsService;
        private readonly string _appFolder;
        private readonly string _historyFile;
        private readonly JavaScriptSerializer _serializer;

        public ObservableCollection<CaptureItem> ActiveCaptures { get; private set; }

        public SettingsService SettingsService
        {
            get { return _settingsService; }
        }

        public string CapturesDirectory
        {
            get { return _settingsService.Current.CapturesDirectory; }
        }

        public StorageService(SettingsService settingsService)
        {
            _settingsService = settingsService;
            _appFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SnapLine");
            _historyFile = Path.Combine(_appFolder, "history.json");
            _serializer = new JavaScriptSerializer();

            EnsureDirectoriesExist();
            ActiveCaptures = new ObservableCollection<CaptureItem>();
            LoadHistory();

            _settingsService.SettingsChanged += OnSettingsChanged;
        }

        private void OnSettingsChanged()
        {
            EnsureDirectoriesExist();

            if (Application.Current != null)
            {
                Application.Current.Dispatcher.Invoke(() =>
                {
                    int maxCount = _settingsService.Current.MaxHistoryCount;
                    while (ActiveCaptures.Count > maxCount)
                    {
                        ActiveCaptures.RemoveAt(ActiveCaptures.Count - 1);
                    }

                    double maxTilt = _settingsService.Current.MaxTiltAngle;
                    foreach (CaptureItem item in ActiveCaptures)
                    {
                        item.ApplyMaxTilt(maxTilt);
                    }
                });
            }

            SaveHistory();
        }

        public void EnsureDirectoriesExist()
        {
            if (!Directory.Exists(_appFolder))
            {
                Directory.CreateDirectory(_appFolder);
            }

            string capturesDir = CapturesDirectory;
            if (!string.IsNullOrWhiteSpace(capturesDir) && !Directory.Exists(capturesDir))
            {
                try
                {
                    Directory.CreateDirectory(capturesDir);
                }
                catch
                {
                    // Fallback al directorio por defecto si la ruta personalizada falla
                    _settingsService.Current.CapturesDirectory = AppSettings.GetDefaultCapturesDirectory();
                    if (!Directory.Exists(_settingsService.Current.CapturesDirectory))
                    {
                        Directory.CreateDirectory(_settingsService.Current.CapturesDirectory);
                    }
                }
            }
        }

        public string GenerateNewCaptureFilePath()
        {
            EnsureDirectoriesExist();
            string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");
            string prefix = _settingsService.Current.FileNamePrefix;
            string ext = _settingsService.Current.ImageFormat.Equals("JPEG", StringComparison.OrdinalIgnoreCase) ? "jpg" : "png";
            return Path.Combine(CapturesDirectory, string.Format("{0}{1}.{2}", prefix, timestamp, ext));
        }

        public CaptureItem AddCapture(string filePath)
        {
            var item = new CaptureItem(filePath, _settingsService.Current.MaxTiltAngle);
            int maxHistory = _settingsService.Current.MaxHistoryCount;

            Application.Current.Dispatcher.Invoke(() =>
            {
                ActiveCaptures.Insert(0, item);

                while (ActiveCaptures.Count > maxHistory)
                {
                    ActiveCaptures.RemoveAt(ActiveCaptures.Count - 1);
                }
            });

            SaveHistory();
            return item;
        }

        public void RemoveFromClothesline(CaptureItem item)
        {
            if (item == null) return;

            Application.Current.Dispatcher.Invoke(() =>
            {
                ActiveCaptures.Remove(item);
            });

            SaveHistory();
        }

        public void LoadHistory()
        {
            if (!File.Exists(_historyFile)) return;

            try
            {
                string json = File.ReadAllText(_historyFile);
                var paths = _serializer.Deserialize<string[]>(json);
                if (paths != null)
                {
                    ActiveCaptures.Clear();
                    int maxHistory = _settingsService.Current.MaxHistoryCount;
                    double maxTilt = _settingsService.Current.MaxTiltAngle;

                    foreach (var path in paths.Take(maxHistory))
                    {
                        if (File.Exists(path))
                        {
                            ActiveCaptures.Add(new CaptureItem(path, maxTilt));
                        }
                    }
                }
            }
            catch
            {
                // Si el archivo JSON esta corrupto se reinicia limpiamente
            }
        }

        public void SaveHistory()
        {
            try
            {
                var paths = ActiveCaptures.Select(c => c.FilePath).ToArray();
                string json = _serializer.Serialize(paths);
                File.WriteAllText(_historyFile, json);
            }
            catch
            {
                // Ignorar excepciones secundarias al guardar historial
            }
        }
    }
}
