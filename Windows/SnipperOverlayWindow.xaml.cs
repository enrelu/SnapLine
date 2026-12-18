using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SnapLine.Services;
using Point = System.Windows.Point;

namespace SnapLine.Windows
{
    public partial class SnipperOverlayWindow : Window
    {
        private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("gdi32.dll")]
        public static extern bool DeleteObject(IntPtr hObject);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN = 0x0100;
        private const int VK_ESCAPE = 0x1B;
        private const int VK_TAB = 0x09;
        private const int VK_S = 0x53;

        private readonly Bitmap _fullScreenBitmap;
        private readonly Action<string> _onCaptured;
        private readonly StorageService _storageService;

        private LowLevelKeyboardProc _keyProc;
        private IntPtr _keyHookId = IntPtr.Zero;
        private bool _isClosing = false;
        private bool _isSelecting = false;
        private bool _scrollMode = false;
        private Point _startPoint;
        private Rect _currentSelectionRect;

        public SnipperOverlayWindow(
            Bitmap fullScreenBitmap,
            StorageService storageService,
            Action<string> onCaptured,
            bool startInScrollMode = false)
        {
            InitializeComponent();

            _fullScreenBitmap = fullScreenBitmap;
            _storageService = storageService;
            _onCaptured = onCaptured;
            _scrollMode = startInScrollMode;

            SetupWindowDimensions();
            DisplayCapturedImage();
            UpdateScrollModeVisuals();
            InstallKeyboardHook();
        }

        private void InstallKeyboardHook()
        {
            _keyProc = KeyboardHookCallback;
            using (Process curProcess = Process.GetCurrentProcess())
            using (ProcessModule curModule = curProcess.MainModule)
            {
                _keyHookId = SetWindowsHookEx(WH_KEYBOARD_LL, _keyProc, GetModuleHandle(curModule.ModuleName), 0);
            }
        }

        private void RemoveKeyboardHook()
        {
            if (_keyHookId != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_keyHookId);
                _keyHookId = IntPtr.Zero;
            }
        }

        private IntPtr KeyboardHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && wParam == (IntPtr)WM_KEYDOWN && !_isClosing)
            {
                int vkCode = Marshal.ReadInt32(lParam);
                if (vkCode == VK_ESCAPE)
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (!_isClosing)
                        {
                            _isClosing = true;
                            _isSelecting = false;
                            ReleaseMouseCapture();
                            Close();
                        }
                    }));
                    return (IntPtr)1;
                }
                else if (vkCode == VK_S)
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (!_isClosing) ToggleScrollMode();
                    }));
                    return (IntPtr)1;
                }
                else if (vkCode == VK_TAB)
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (!_isClosing)
                        {
                            _isClosing = true;
                            _isSelecting = false;
                            ReleaseMouseCapture();
                            Close();
                            if (_onCaptured != null) _onCaptured(null);
                        }
                    }));
                    return (IntPtr)1;
                }
            }

            return CallNextHookEx(_keyHookId, nCode, wParam, lParam);
        }

        private void SetupWindowDimensions()
        {
            Left = SystemParameters.VirtualScreenLeft;
            Top = SystemParameters.VirtualScreenTop;
            Width = SystemParameters.VirtualScreenWidth;
            Height = SystemParameters.VirtualScreenHeight;

            ScreenImage.Width = Width;
            ScreenImage.Height = Height;

            FullMaskGeometry.Rect = new Rect(0, 0, Width, Height);

            // Centrar la barra de ayuda unicamente en el monitor donde esta el cursor/foco
            PositionHintOnActiveMonitor();
        }

        private void PositionHintOnActiveMonitor()
        {
            try
            {
                Rectangle virtualBounds = SystemInformation.VirtualScreen;
                Screen activeScreen = Screen.FromPoint(System.Windows.Forms.Cursor.Position);
                Rectangle monBounds = activeScreen.Bounds;

                double scaleX = virtualBounds.Width > 0 ? (Width / virtualBounds.Width) : 1.0;
                double scaleY = virtualBounds.Height > 0 ? (Height / virtualBounds.Height) : 1.0;

                double monLeftDip = (monBounds.Left - virtualBounds.Left) * scaleX;
                double monTopDip = (monBounds.Top - virtualBounds.Top) * scaleY;
                double monWidthDip = monBounds.Width * scaleX;

                ActiveMonitorHintHost.Width = Math.Max(300, monWidthDip);
                ActiveMonitorHintHost.Margin = new Thickness(monLeftDip, monTopDip + 22, 0, 0);
            }
            catch
            {
                ActiveMonitorHintHost.Width = Width;
                ActiveMonitorHintHost.Margin = new Thickness(0, 22, 0, 0);
            }
        }

        private void DisplayCapturedImage()
        {
            if (_fullScreenBitmap == null) return;

            IntPtr hBitmap = _fullScreenBitmap.GetHbitmap();
            try
            {
                BitmapSource source = Imaging.CreateBitmapSourceFromHBitmap(
                    hBitmap,
                    IntPtr.Zero,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
                source.Freeze();
                ScreenImage.Source = source;
            }
            finally
            {
                DeleteObject(hBitmap);
            }
        }

        private void ToggleScrollMode()
        {
            _scrollMode = !_scrollMode;
            UpdateScrollModeVisuals();
        }

        private void UpdateScrollModeVisuals()
        {
            if (_scrollMode)
            {
                SelectionBorder.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x10, 0xB9, 0x81));
                ScrollModeDot.Fill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x10, 0xB9, 0x81));
                ScrollModeText.Text = "Modo scroll: ON (S)";
                ScrollModeText.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x6E, 0xE7, 0xB7));
            }
            else
            {
                SelectionBorder.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x3B, 0x82, 0xF6));
                ScrollModeDot.Fill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x64, 0x74, 0x8B));
                ScrollModeText.Text = "Modo scroll (S)";
                ScrollModeText.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xCB, 0xD5, 0xE1));
            }
        }

        private void ScrollModeToggleButton_Click(object sender, RoutedEventArgs e)
        {
            ToggleScrollMode();
            e.Handled = true;
        }

        private void Window_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed)
            {
                // Ignorar clics sobre el boton de conmutar Modo Scroll
                DependencyObject dep = e.OriginalSource as DependencyObject;
                while (dep != null)
                {
                    if (dep is System.Windows.Controls.Button) return;
                    dep = VisualTreeHelper.GetParent(dep);
                }

                _isSelecting = true;
                _startPoint = e.GetPosition(this);
                CaptureMouse();

                SelectionBorder.Visibility = Visibility.Visible;
                DimensionBadge.Visibility = Visibility.Visible;
                UpdateSelection(e.GetPosition(this));
            }
        }

        private void Window_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (_isSelecting)
            {
                UpdateSelection(e.GetPosition(this));
            }
        }

        private void Window_MouseUp(object sender, MouseButtonEventArgs e)
        {
            if (_isSelecting)
            {
                _isSelecting = false;
                ReleaseMouseCapture();

                if (_currentSelectionRect.Width >= 10 && _currentSelectionRect.Height >= 10)
                {
                    FinalizeCapture();
                }
                else
                {
                    Close();
                }
            }
        }

        private void UpdateSelection(Point currentPos)
        {
            double x = Math.Min(_startPoint.X, currentPos.X);
            double y = Math.Min(_startPoint.Y, currentPos.Y);
            double w = Math.Abs(_startPoint.X - currentPos.X);
            double h = Math.Abs(_startPoint.Y - currentPos.Y);

            _currentSelectionRect = new Rect(x, y, w, h);

            SelectionMaskGeometry.Rect = _currentSelectionRect;

            SelectionBorder.Margin = new Thickness(x, y, 0, 0);
            SelectionBorder.Width = w;
            SelectionBorder.Height = h;

            double scaleX = Width > 0 ? ((double)_fullScreenBitmap.Width / Width) : 1.0;
            double scaleY = Height > 0 ? ((double)_fullScreenBitmap.Height / Height) : 1.0;

            string suffix = _scrollMode ? " • Scroll" : "";
            DimensionText.Text = string.Format("{0} × {1} px{2}", (int)Math.Round(w * scaleX), (int)Math.Round(h * scaleY), suffix);

            double badgeY = (y + h + 8 + 30 > Height) ? (y - 30) : (y + h + 8);
            DimensionBadge.Margin = new Thickness(x, Math.Max(4, badgeY), 0, 0);
        }

        private void FinalizeCapture()
        {
            try
            {
                double scaleX = Width > 0 ? ((double)_fullScreenBitmap.Width / Width) : 1.0;
                double scaleY = Height > 0 ? ((double)_fullScreenBitmap.Height / Height) : 1.0;

                int cropX = Math.Max(0, (int)Math.Round(_currentSelectionRect.X * scaleX));
                int cropY = Math.Max(0, (int)Math.Round(_currentSelectionRect.Y * scaleY));
                int cropW = Math.Min((int)Math.Round(_currentSelectionRect.Width * scaleX), _fullScreenBitmap.Width - cropX);
                int cropH = Math.Min((int)Math.Round(_currentSelectionRect.Height * scaleY), _fullScreenBitmap.Height - cropY);

                if (cropW <= 0 || cropH <= 0)
                {
                    Close();
                    return;
                }

                Rectangle cropRect = new Rectangle(cropX, cropY, cropW, cropH);

                if (_scrollMode)
                {
                    // Iniciar modo captura con scroll partiendo del primer tramo ya capturado
                    Rectangle virtualBounds = SystemInformation.VirtualScreen;
                    Rectangle physicalRect = new Rectangle(
                        virtualBounds.Left + cropX,
                        virtualBounds.Top + cropY,
                        cropW,
                        cropH);

                    using (Bitmap initialFrame = _fullScreenBitmap.Clone(cropRect, _fullScreenBitmap.PixelFormat))
                    {
                        initialFrame.SetResolution(96f, 96f);
                        Rect dipRect = _currentSelectionRect;

                        Close();

                        ScrollingCaptureWindow scrollWin = new ScrollingCaptureWindow(
                            initialFrame,
                            physicalRect,
                            dipRect,
                            _storageService,
                            _onCaptured);
                        scrollWin.Show();
                        scrollWin.Activate();
                        scrollWin.Focus();
                    }
                    return;
                }

                // Captura normal instantanea (por defecto)
                string filePath = _storageService.GenerateNewCaptureFilePath();
                var settings = _storageService.SettingsService.Current;
                CaptureService.SaveCroppedRegion(
                    _fullScreenBitmap,
                    cropRect,
                    filePath,
                    settings.ImageFormat,
                    settings.JpegQuality);

                if (settings.AutoCopyOnCapture && System.IO.File.Exists(filePath))
                {
                    try
                    {
                        byte[] bytes = System.IO.File.ReadAllBytes(filePath);
                        using (var ms = new System.IO.MemoryStream(bytes))
                        {
                            var bmp = new BitmapImage();
                            bmp.BeginInit();
                            bmp.CacheOption = BitmapCacheOption.OnLoad;
                            bmp.StreamSource = ms;
                            bmp.EndInit();
                            bmp.Freeze();
                            System.Windows.Clipboard.SetImage(bmp);
                        }
                    }
                    catch
                    {
                    }
                }

                Close();
                if (_onCaptured != null)
                {
                    _onCaptured(filePath);
                }
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show("Error al guardar captura: " + ex.Message, "SnapLine", MessageBoxButton.OK, MessageBoxImage.Error);
                Close();
            }
        }

        private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                _isSelecting = false;
                ReleaseMouseCapture();
                Close();
            }
            else if (e.Key == Key.S)
            {
                ToggleScrollMode();
                e.Handled = true;
            }
            else if (e.Key == Key.Tab)
            {
                _isSelecting = false;
                ReleaseMouseCapture();
                Close();
                if (_onCaptured != null)
                {
                    _onCaptured(null);
                }
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            base.OnClosed(e);
            _isClosing = true;
            RemoveKeyboardHook();
            if (_fullScreenBitmap != null)
            {
                _fullScreenBitmap.Dispose();
            }
        }
    }
}
