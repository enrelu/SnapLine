using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SnapLine.Services;

namespace SnapLine.Windows
{
    public partial class ScrollingCaptureWindow : Window
    {
        private delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN = 0x0100;
        private const int VK_RETURN = 0x0D;
        private const int VK_ESCAPE = 0x1B;
        private const int MaxStitchedHeight = 18000;

        private readonly Rectangle _physicalCaptureRect;
        private readonly Rect _dipCaptureRect;
        private readonly StorageService _storageService;
        private readonly Action<string> _onCompleted;

        private Bitmap _accumulatedBitmap;
        private Bitmap _lastFrameBitmap;
        private bool _isClosing = false;
        private bool _isCapturing = false;

        private DispatcherTimer _pollTimer;
        private HookProc _keyProc;
        private IntPtr _keyHookId = IntPtr.Zero;

        public ScrollingCaptureWindow(
            Bitmap initialFrame,
            Rectangle physicalCaptureRect,
            Rect dipCaptureRect,
            StorageService storageService,
            Action<string> onCompleted)
        {
            InitializeComponent();

            _physicalCaptureRect = physicalCaptureRect;
            _dipCaptureRect = dipCaptureRect;
            _storageService = storageService;
            _onCompleted = onCompleted;

            _accumulatedBitmap = (Bitmap)initialFrame.Clone();
            _lastFrameBitmap = (Bitmap)initialFrame.Clone();

            SetupOverlayLayout();
            InstallKeyboardHook();
            StartAutoStitchPolling();
            UpdateStatus("Haz scroll hacia abajo (rueda, touchpad o barra) y pulsa Enter");
        }

        private void SetupOverlayLayout()
        {
            Left = SystemParameters.VirtualScreenLeft;
            Top = SystemParameters.VirtualScreenTop;
            Width = SystemParameters.VirtualScreenWidth;
            Height = SystemParameters.VirtualScreenHeight;

            // Marco 3 px POR FUERA del area capturada para no contaminar la imagen
            CaptureFrameBorder.Width = Math.Max(10, _dipCaptureRect.Width + 6.0);
            CaptureFrameBorder.Height = Math.Max(10, _dipCaptureRect.Height + 6.0);
            Canvas.SetLeft(CaptureFrameBorder, _dipCaptureRect.X - 3.0);
            Canvas.SetTop(CaptureFrameBorder, _dipCaptureRect.Y - 3.0);

            // Posicionar la mini barra debajo del marco (o arriba si esta cerca del borde inferior)
            double barEstHeight = 48;
            double barEstWidth = 430;
            double barLeft = _dipCaptureRect.X + (_dipCaptureRect.Width - barEstWidth) / 2.0;
            barLeft = Math.Max(12, Math.Min(barLeft, Width - barEstWidth - 12));

            double barTop;
            if (_dipCaptureRect.Bottom + 12 + barEstHeight <= Height)
            {
                barTop = _dipCaptureRect.Bottom + 12;
            }
            else if (_dipCaptureRect.Top - 12 - barEstHeight >= 0)
            {
                barTop = _dipCaptureRect.Top - 12 - barEstHeight;
            }
            else
            {
                barTop = 16;
            }

            Canvas.SetLeft(ControlBar, barLeft);
            Canvas.SetTop(ControlBar, barTop);
        }

        private void StartAutoStitchPolling()
        {
            // Sondeo rapido cada 140 ms: funciona con rueda de raton, touchpad, barra de scroll o teclado
            _pollTimer = new DispatcherTimer();
            _pollTimer.Interval = TimeSpan.FromMilliseconds(140);
            _pollTimer.Tick += PollTimer_Tick;
            _pollTimer.Start();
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
                if (vkCode == VK_RETURN)
                {
                    Dispatcher.BeginInvoke(new Action(FinishAndSave));
                    return (IntPtr)1;
                }
                else if (vkCode == VK_ESCAPE)
                {
                    Dispatcher.BeginInvoke(new Action(CancelCapture));
                    return (IntPtr)1;
                }
            }

            return CallNextHookEx(_keyHookId, nCode, wParam, lParam);
        }

        private void PollTimer_Tick(object sender, EventArgs e)
        {
            TryCaptureAndStitch();
        }

        private void TryCaptureAndStitch()
        {
            if (_isClosing || _isCapturing || _accumulatedBitmap == null) return;

            if (_accumulatedBitmap.Height >= MaxStitchedHeight)
            {
                UpdateStatus("Altura máxima alcanzada — pulsa Enter para guardar");
                return;
            }

            _isCapturing = true;
            try
            {
                using (Bitmap newFrame = CaptureService.CaptureRegion(_physicalCaptureRect))
                {
                    ScrollingStitcher.StitchResult result = ScrollingStitcher.StitchVertical(_accumulatedBitmap, _lastFrameBitmap, newFrame);

                    if (!result.ReachedEnd && result.AddedPixels > 0)
                    {
                        Bitmap oldAcc = _accumulatedBitmap;
                        _accumulatedBitmap = result.CombinedBitmap;
                        if (oldAcc != null && !ReferenceEquals(oldAcc, _accumulatedBitmap))
                        {
                            oldAcc.Dispose();
                        }

                        if (_lastFrameBitmap != null) _lastFrameBitmap.Dispose();
                        _lastFrameBitmap = (Bitmap)newFrame.Clone();

                        UpdateStatus(string.Format("+{0} px añadidos • Sigue bajando o pulsa Enter", result.AddedPixels));
                    }
                }
            }
            catch
            {
            }
            finally
            {
                _isCapturing = false;
            }
        }

        private void UpdateStatus(string hint)
        {
            if (_accumulatedBitmap == null) return;
            StatusText.Text = string.Format("{0} × {1} px", _accumulatedBitmap.Width, _accumulatedBitmap.Height);
            if (!string.IsNullOrEmpty(hint))
            {
                HintText.Text = hint;
            }
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            FinishAndSave();
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            CancelCapture();
        }

        private void FinishAndSave()
        {
            if (_isClosing) return;

            // Hacer una ultima pasada antes de cerrar para capturar el punto final exacto
            if (_pollTimer != null) _pollTimer.Stop();
            TryCaptureAndStitch();

            _isClosing = true;
            RemoveKeyboardHook();

            try
            {
                string filePath = _storageService.GenerateNewCaptureFilePath();
                var settings = _storageService.SettingsService.Current;
                CaptureService.SaveBitmap(_accumulatedBitmap, filePath, settings.ImageFormat, settings.JpegQuality);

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
                            Clipboard.SetImage(bmp);
                        }
                    }
                    catch
                    {
                    }
                }

                Close();
                if (_onCompleted != null)
                {
                    _onCompleted(filePath);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error al guardar captura con scroll: " + ex.Message, "SnapLine", MessageBoxButton.OK, MessageBoxImage.Error);
                Close();
            }
        }

        private void CancelCapture()
        {
            if (_isClosing) return;
            _isClosing = true;

            if (_pollTimer != null) _pollTimer.Stop();
            RemoveKeyboardHook();
            Close();
        }

        protected override void OnClosed(EventArgs e)
        {
            base.OnClosed(e);
            _isClosing = true;
            if (_pollTimer != null) _pollTimer.Stop();
            RemoveKeyboardHook();
            if (_accumulatedBitmap != null) { _accumulatedBitmap.Dispose(); _accumulatedBitmap = null; }
            if (_lastFrameBitmap != null) { _lastFrameBitmap.Dispose(); _lastFrameBitmap = null; }
        }
    }
}
