using System;
using System.IO;

namespace SnapLine.Models
{
    public class AppSettings
    {
        // Almacenamiento
        public string CapturesDirectory { get; set; }
        public string ImageFormat { get; set; } // "PNG" o "JPEG"
        public int JpegQuality { get; set; }
        public string FileNamePrefix { get; set; }
        public int MaxHistoryCount { get; set; }

        // Tendedero
        public int AutoHideInitialSeconds { get; set; }
        public int AutoHideLeaveSeconds { get; set; }
        public bool EnableTopEdgeHover { get; set; }
        public int TopEdgeHoverDelayMs { get; set; }
        public bool RemoveOnDragDrop { get; set; }
        public double MaxTiltAngle { get; set; }
        public double RopeSag { get; set; }

        // Capturas y atajos
        public bool InterceptPrintScreen { get; set; }
        public bool EnableCtrlShiftS { get; set; }
        public bool AutoCopyOnCapture { get; set; }
        public bool ShowClotheslineOnCapture { get; set; }

        // Editor
        public double DefaultStrokeThickness { get; set; }
        public double DefaultFontSize { get; set; }
        public int DefaultPixelateBlockSize { get; set; }
        public string DefaultColorHex { get; set; }

        // Sistema
        public bool StartWithWindows { get; set; }

        public AppSettings()
        {
            ResetToDefaults();
        }

        public static string GetDefaultCapturesDirectory()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "SnapLine",
                "Capturas");
        }

        public void ResetToDefaults()
        {
            CapturesDirectory = GetDefaultCapturesDirectory();
            ImageFormat = "PNG";
            JpegQuality = 92;
            FileNamePrefix = "captura_";
            MaxHistoryCount = 20;

            AutoHideInitialSeconds = 7;
            AutoHideLeaveSeconds = 4;
            EnableTopEdgeHover = true;
            TopEdgeHoverDelayMs = 800;
            RemoveOnDragDrop = true;
            MaxTiltAngle = 3.2;
            RopeSag = 16.0;

            InterceptPrintScreen = true;
            EnableCtrlShiftS = true;
            AutoCopyOnCapture = false;
            ShowClotheslineOnCapture = true;

            DefaultStrokeThickness = 3.0;
            DefaultFontSize = 18.0;
            DefaultPixelateBlockSize = 12;
            DefaultColorHex = "#EF4444";

            StartWithWindows = false;
        }

        public AppSettings Clone()
        {
            return new AppSettings
            {
                CapturesDirectory = this.CapturesDirectory,
                ImageFormat = this.ImageFormat,
                JpegQuality = this.JpegQuality,
                FileNamePrefix = this.FileNamePrefix,
                MaxHistoryCount = this.MaxHistoryCount,
                AutoHideInitialSeconds = this.AutoHideInitialSeconds,
                AutoHideLeaveSeconds = this.AutoHideLeaveSeconds,
                EnableTopEdgeHover = this.EnableTopEdgeHover,
                TopEdgeHoverDelayMs = this.TopEdgeHoverDelayMs,
                RemoveOnDragDrop = this.RemoveOnDragDrop,
                MaxTiltAngle = this.MaxTiltAngle,
                RopeSag = this.RopeSag,
                InterceptPrintScreen = this.InterceptPrintScreen,
                EnableCtrlShiftS = this.EnableCtrlShiftS,
                AutoCopyOnCapture = this.AutoCopyOnCapture,
                ShowClotheslineOnCapture = this.ShowClotheslineOnCapture,
                DefaultStrokeThickness = this.DefaultStrokeThickness,
                DefaultFontSize = this.DefaultFontSize,
                DefaultPixelateBlockSize = this.DefaultPixelateBlockSize,
                DefaultColorHex = this.DefaultColorHex,
                StartWithWindows = this.StartWithWindows
            };
        }
    }
}
