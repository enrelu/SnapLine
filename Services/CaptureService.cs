using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SnapLine.Services
{
    public static class CaptureService
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [DllImport("user32.dll")]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr dpiContext);

        private static readonly IntPtr DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = new IntPtr(-4);

        static CaptureService()
        {
            EnsureDpiAwareness();
        }

        public static void EnsureDpiAwareness()
        {
            try
            {
                if (SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2))
                {
                    return;
                }
            }
            catch
            {
            }

            try
            {
                SetProcessDPIAware();
            }
            catch
            {
            }
        }

        /// <summary>
        /// Captura la pantalla completa (incluyendo configuraciones multimonitor).
        /// </summary>
        public static Bitmap CaptureEntireScreen()
        {
            Rectangle bounds = SystemInformation.VirtualScreen;
            Bitmap bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);

            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bounds.Size, CopyPixelOperation.SourceCopy);
            }

            return bitmap;
        }

        /// <summary>
        /// Captura una region exacta en pixeles fisicos de la pantalla virtual.
        /// </summary>
        public static Bitmap CaptureRegion(Rectangle physicalRect)
        {
            if (physicalRect.Width <= 0 || physicalRect.Height <= 0)
                throw new ArgumentException("La region de captura no es valida.");

            Bitmap bitmap = new Bitmap(physicalRect.Width, physicalRect.Height, PixelFormat.Format32bppArgb);
            bitmap.SetResolution(96f, 96f);

            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.CopyFromScreen(physicalRect.Left, physicalRect.Top, 0, 0, physicalRect.Size, CopyPixelOperation.SourceCopy);
            }

            return bitmap;
        }

        /// <summary>
        /// Guarda un Bitmap completo en disco en el formato configurado (PNG o JPEG).
        /// </summary>
        public static void SaveBitmap(Bitmap bitmap, string destinationPath, string format = "PNG", int jpegQuality = 92)
        {
            if (bitmap == null) throw new ArgumentNullException("bitmap");

            bitmap.SetResolution(96f, 96f);

            string dir = Path.GetDirectoryName(destinationPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            if (!string.IsNullOrEmpty(format) && format.Equals("JPEG", StringComparison.OrdinalIgnoreCase))
            {
                ImageCodecInfo jpgEncoder = ImageCodecInfo.GetImageDecoders()
                    .FirstOrDefault(c => c.FormatID == ImageFormat.Jpeg.Guid);
                if (jpgEncoder != null)
                {
                    using (EncoderParameters encoderParams = new EncoderParameters(1))
                    {
                        encoderParams.Param[0] = new EncoderParameter(Encoder.Quality, (long)jpegQuality);
                        bitmap.Save(destinationPath, jpgEncoder, encoderParams);
                    }
                }
                else
                {
                    bitmap.Save(destinationPath, ImageFormat.Jpeg);
                }
            }
            else
            {
                bitmap.Save(destinationPath, ImageFormat.Png);
            }
        }

        /// <summary>
        /// Recorta una region rectangular del bitmap completo y la guarda en disco (PNG o JPEG).
        /// </summary>
        public static void SaveCroppedRegion(Bitmap fullScreenBitmap, Rectangle cropRect, string destinationPath, string format = "PNG", int jpegQuality = 92)
        {
            if (cropRect.Width <= 0 || cropRect.Height <= 0)
                throw new ArgumentException("El area seleccionada no es valida.");

            int x = Math.Max(0, cropRect.X);
            int y = Math.Max(0, cropRect.Y);
            int width = Math.Min(cropRect.Width, fullScreenBitmap.Width - x);
            int height = Math.Min(cropRect.Height, fullScreenBitmap.Height - y);

            if (width <= 0 || height <= 0) return;

            Rectangle safeRect = new Rectangle(x, y, width, height);

            using (Bitmap cropped = fullScreenBitmap.Clone(safeRect, fullScreenBitmap.PixelFormat))
            {
                SaveBitmap(cropped, destinationPath, format, jpegQuality);
            }
        }
    }
}
