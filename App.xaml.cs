using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Forms;
using SnapLine.Services;
using SnapLine.Windows;
using Application = System.Windows.Application;
using MessageBox = System.Windows.MessageBox;

namespace SnapLine
{
    public partial class App : Application
    {
        static App()
        {
            CaptureService.EnsureDpiAwareness();
        }

        private Mutex _mutex;
        private SettingsService _settingsService;
        private StorageService _storageService;
        private ClotheslineWindow _clotheslineWindow;
        private SettingsWindow _settingsWindow;
        private HotKeyManager _hotKeyManager;
        private NotifyIcon _notifyIcon;
        private bool _isSnipping = false;
        private System.Windows.Threading.DispatcherTimer _topEdgeDetectorTimer;
        private DateTime? _topEdgeHoverStart = null;

        public SettingsService SettingsService
        {
            get { return _settingsService; }
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            DispatcherUnhandledException += (s, args) =>
            {
                MessageBox.Show(
                    "Se produjo un error inesperado:\n\n" + args.Exception.Message,
                    "SnapLine - Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                args.Handled = true;
            };

            // Prevenir multiples instancias
            const string mutexName = "SnapLine_App_SingleInstance_Mutex";
            bool isNewInstance;
            _mutex = new Mutex(true, mutexName, out isNewInstance);
            if (!isNewInstance)
            {
                MessageBox.Show("SnapLine ya se está ejecutando en segundo plano.", "SnapLine", MessageBoxButton.OK, MessageBoxImage.Information);
                Shutdown();
                return;
            }

            _settingsService = new SettingsService();
            _storageService = new StorageService(_settingsService);

            // La ventana de la cuerda se crea pero permanece OCULTA al inicio
            _clotheslineWindow = new ClotheslineWindow(_storageService, _settingsService);

            SetupTrayIcon();
            SetupHotKeys();
            SetupTopEdgeHoverDetection();
        }

        private void SetupHotKeys()
        {
            _hotKeyManager = new HotKeyManager(_settingsService);
            _hotKeyManager.HotKeyPressed += OnGlobalHotKeyPressed;
            _hotKeyManager.Start();
        }

        private void SetupTopEdgeHoverDetection()
        {
            _topEdgeDetectorTimer = new System.Windows.Threading.DispatcherTimer();
            _topEdgeDetectorTimer.Interval = TimeSpan.FromMilliseconds(80);
            _topEdgeDetectorTimer.Tick += (s, e) =>
            {
                if (!_settingsService.Current.EnableTopEdgeHover)
                {
                    _topEdgeHoverStart = null;
                    return;
                }

                // Posicion absoluta del cursor del raton en pantalla
                System.Drawing.Point cursor = System.Windows.Forms.Cursor.Position;

                // Si el raton esta en el borde superior de la pantalla (Y <= 2 px)
                if (cursor.Y <= 2)
                {
                    if (_topEdgeHoverStart == null)
                    {
                        _topEdgeHoverStart = DateTime.Now;
                    }
                    else if ((DateTime.Now - _topEdgeHoverStart.Value).TotalMilliseconds >= _settingsService.Current.TopEdgeHoverDelayMs)
                    {
                        _topEdgeHoverStart = null;

                        if (_clotheslineWindow != null && _clotheslineWindow.Visibility != Visibility.Visible)
                        {
                            _clotheslineWindow.ShowAndSlideIn();
                        }
                    }
                }
                else
                {
                    _topEdgeHoverStart = null;
                }
            };
            _topEdgeDetectorTimer.Start();
        }

        private void SetupTrayIcon()
        {
            _notifyIcon = new NotifyIcon();
            _notifyIcon.Text = "SnapLine - Clothesline Screenshot Manager";
            _notifyIcon.Icon = GenerateAppIcon();
            _notifyIcon.Visible = true;

            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add("📷 Nueva captura (Impr Pant)", null, (s, e) => TriggerCapture(false));
            menu.Items.Add("📜 Captura con scroll", null, (s, e) => TriggerCapture(true));
            menu.Items.Add("🧺 Ver tendedero de fotos", null, (s, e) => _clotheslineWindow.ShowAndSlideIn());
            menu.Items.Add("📁 Abrir carpeta de capturas", null, (s, e) => OpenCapturesFolder());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("⚙ Ajustes...", null, (s, e) => OpenSettings());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("❌ Salir de SnapLine", null, (s, e) => ExitApplication());

            _notifyIcon.ContextMenuStrip = menu;
            _notifyIcon.DoubleClick += (s, e) => _clotheslineWindow.ShowAndSlideIn();
        }

        public void OpenSettings()
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_settingsWindow != null && _settingsWindow.IsLoaded)
                {
                    _settingsWindow.Activate();
                    return;
                }

                _settingsWindow = new SettingsWindow(_settingsService, _storageService);
                _settingsWindow.Closed += (s, e) => { _settingsWindow = null; };
                _settingsWindow.Show();
                _settingsWindow.Activate();
            }));
        }

        private Icon GenerateAppIcon()
        {
            using (Bitmap bmp = new Bitmap(32, 32))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);

                    // Tarjeta polaroid blanca
                    g.FillRectangle(Brushes.White, 3, 5, 26, 23);
                    g.DrawRectangle(new Pen(Color.FromArgb(160, 160, 160), 1), 3, 5, 26, 23);

                    // Foto interior azul
                    g.FillRectangle(Brushes.DodgerBlue, 6, 8, 20, 15);

                    // Pinza de madera arriba
                    g.FillRectangle(Brushes.SandyBrown, 13, 1, 6, 8);
                    g.DrawRectangle(Pens.SaddleBrown, 13, 1, 6, 8);
                }
                return Icon.FromHandle(bmp.GetHicon());
            }
        }

        private void OnGlobalHotKeyPressed()
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                TriggerCapture();
            }));
        }

        private void TriggerCapture(bool startInScrollMode = false)
        {
            if (_isSnipping) return;

            _isSnipping = true;

            try
            {
                // Capturar la pantalla completa
                Bitmap screenBmp = CaptureService.CaptureEntireScreen();

                // Abrir el selector de area con la pantalla congelada
                SnipperOverlayWindow snipper = new SnipperOverlayWindow(screenBmp, _storageService, (filePath) =>
                {
                    if (!string.IsNullOrEmpty(filePath))
                    {
                        _storageService.AddCapture(filePath);
                    }

                    if (string.IsNullOrEmpty(filePath) || _settingsService.Current.ShowClotheslineOnCapture)
                    {
                        _clotheslineWindow.ShowAndSlideIn();
                    }
                }, startInScrollMode);

                snipper.Closed += (s, e) =>
                {
                    _isSnipping = false;
                };

                snipper.Show();
                snipper.Activate();
                snipper.Focus();
            }
            catch (Exception ex)
            {
                _isSnipping = false;
                MessageBox.Show("Error al iniciar captura: " + ex.Message, "SnapLine", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OpenCapturesFolder()
        {
            try
            {
                _storageService.EnsureDirectoriesExist();
                if (Directory.Exists(_storageService.CapturesDirectory))
                {
                    Process.Start("explorer.exe", _storageService.CapturesDirectory);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error al abrir carpeta: " + ex.Message);
            }
        }

        private void ExitApplication()
        {
            if (_topEdgeDetectorTimer != null)
            {
                _topEdgeDetectorTimer.Stop();
            }

            if (_hotKeyManager != null)
            {
                _hotKeyManager.Dispose();
            }

            if (_notifyIcon != null)
            {
                _notifyIcon.Visible = false;
                _notifyIcon.Dispose();
            }

            if (_mutex != null)
            {
                try
                {
                    _mutex.ReleaseMutex();
                }
                catch
                {
                }
            }
            Shutdown();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            ExitApplication();
            base.OnExit(e);
        }
    }
}
