using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using SnapLine.Models;
using SnapLine.Services;
using Path = System.IO.Path;
using Point = System.Windows.Point;

namespace SnapLine.Windows
{
    public partial class AnnotationEditorWindow : Window
    {
        private readonly CaptureItem _item;
        private readonly StorageService _storageService;
        private readonly SettingsService _settingsService;

        private Brush _selectedBrush;
        private string _selectedColorHex;
        private double _selectedThickness = 3.0;
        private double _selectedFontSize = 18.0;
        private int _selectedPixelateBlockSize = 12;
        private double _currentZoom = 1.0;

        private bool _isDrawing = false;
        private Point _startPoint;
        private UIElement _previewElement = null;
        private Polyline _activeFreehand = null;
        private Point _lastFreehandPoint;

        private readonly Stack<UIElement> _drawnElements = new Stack<UIElement>();
        private readonly Stack<UIElement> _redoElements = new Stack<UIElement>();
        private TextBox _activeTextBox = null;
        private System.Windows.Threading.DispatcherTimer _toastTimer;

        private readonly double[] _thicknessPresets = new[] { 2.0, 3.0, 5.0, 8.0, 12.0 };
        private readonly int[] _pixelatePresets = new[] { 6, 10, 14, 18, 24 };
        private readonly double[] _fontSizePresets = new[] { 14.0, 18.0, 24.0, 30.0, 38.0 };

        public AnnotationEditorWindow(CaptureItem item, StorageService storageService, SettingsService settingsService)
        {
            InitializeComponent();

            _item = item;
            _storageService = storageService;
            _settingsService = settingsService;

            ApplyDefaultSettings();
            InitializeColorPalette();
            RebuildSizeSelectorForActiveTool();
            LoadImage();
            UpdateUndoRedoButtons();
        }

        private void ApplyDefaultSettings()
        {
            var s = _settingsService.Current;
            _selectedThickness = s.DefaultStrokeThickness;
            _selectedFontSize = s.DefaultFontSize;
            _selectedPixelateBlockSize = s.DefaultPixelateBlockSize;
            _selectedColorHex = s.DefaultColorHex;

            try
            {
                var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(_selectedColorHex));
                brush.Freeze();
                _selectedBrush = brush;
            }
            catch
            {
                _selectedColorHex = "#EF4444";
                _selectedBrush = new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44));
                _selectedBrush.Freeze();
            }
        }

        private void InitializeColorPalette()
        {
            ColorPalettePanel.Children.Clear();

            var colors = new[]
            {
                new { Name = "Rojo", Hex = "#EF4444" },
                new { Name = "Naranja", Hex = "#F97316" },
                new { Name = "Ámbar", Hex = "#F59E0B" },
                new { Name = "Esmeralda", Hex = "#10B981" },
                new { Name = "Azul", Hex = "#3B82F6" },
                new { Name = "Púrpura", Hex = "#A855F7" },
                new { Name = "Blanco", Hex = "#FFFFFF" },
                new { Name = "Negro", Hex = "#0F172A" }
            };

            foreach (var col in colors)
            {
                var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(col.Hex));
                brush.Freeze();

                Border border = new Border
                {
                    Width = 22,
                    Height = 22,
                    CornerRadius = new CornerRadius(11),
                    Background = brush,
                    BorderBrush = new SolidColorBrush(Color.FromRgb(0x47, 0x55, 0x69)),
                    BorderThickness = new Thickness(1.5),
                    Margin = new Thickness(2.5, 0, 2.5, 0),
                    Cursor = Cursors.Hand,
                    ToolTip = col.Name,
                    Tag = col.Hex
                };

                border.MouseLeftButtonDown += (s, e) =>
                {
                    Border clicked = s as Border;
                    if (clicked != null)
                    {
                        _selectedColorHex = clicked.Tag as string;
                        _selectedBrush = clicked.Background;
                        UpdatePaletteSelection();
                    }
                };

                ColorPalettePanel.Children.Add(border);
            }

            UpdatePaletteSelection();
        }

        private void UpdatePaletteSelection()
        {
            foreach (UIElement child in ColorPalettePanel.Children)
            {
                Border b = child as Border;
                if (b != null)
                {
                    string hex = b.Tag as string;
                    bool isSelected = hex != null && hex.Equals(_selectedColorHex, StringComparison.OrdinalIgnoreCase);
                    if (isSelected)
                    {
                        b.BorderBrush = Brushes.White;
                        b.BorderThickness = new Thickness(2.5);
                        b.Width = 24;
                        b.Height = 24;
                        b.CornerRadius = new CornerRadius(12);
                    }
                    else
                    {
                        b.BorderBrush = new SolidColorBrush(Color.FromRgb(0x47, 0x55, 0x69));
                        b.BorderThickness = new Thickness(1.5);
                        b.Width = 21;
                        b.Height = 21;
                        b.CornerRadius = new CornerRadius(10.5);
                    }
                }
            }
        }

        private void ToolRadio_Checked(object sender, RoutedEventArgs e)
        {
            if (SizeButtonsPanel == null) return;
            RebuildSizeSelectorForActiveTool();
            UpdateToolHint();
        }

        private void UpdateToolHint()
        {
            if (ToolHintLabel == null) return;

            if (RectToolRadio.IsChecked == true)
                ToolHintLabel.Text = "Arrastra para dibujar un recuadro hueco";
            else if (FilledRectToolRadio.IsChecked == true)
                ToolHintLabel.Text = "Arrastra para cubrir información con un bloque sólido del color activo";
            else if (PixelateToolRadio.IsChecked == true)
                ToolHintLabel.Text = "Arrastra sobre la zona que deseas pixelar o censurar";
            else if (CircleToolRadio.IsChecked == true)
                ToolHintLabel.Text = "Arrastra para dibujar un círculo o elipse (Shift = círculo perfecto)";
            else if (LineToolRadio.IsChecked == true)
                ToolHintLabel.Text = "Arrastra para trazar una línea recta (Shift = ángulos de 45°/90°)";
            else if (FreehandToolRadio.IsChecked == true)
                ToolHintLabel.Text = "Arrastra libremente para dibujar a mano alzada";
            else if (ArrowToolRadio.IsChecked == true)
                ToolHintLabel.Text = "Arrastra para dibujar una flecha (Shift = ángulos de 45°/90°)";
            else if (TextToolRadio.IsChecked == true)
                ToolHintLabel.Text = "Haz clic en el lienzo para escribir texto (Enter para confirmar)";
        }

        /// <summary>
        /// Construye el selector visual oscuro de tamaño (grosor de trazo, bloque de pixelado o fuente).
        /// </summary>
        private void RebuildSizeSelectorForActiveTool()
        {
            if (SizeButtonsPanel == null) return;

            SizeButtonsPanel.Children.Clear();
            Style dotStyle = (Style)FindResource("SizeDotButtonStyle");

            bool isPixelate = PixelateToolRadio != null && PixelateToolRadio.IsChecked == true;
            bool isText = TextToolRadio != null && TextToolRadio.IsChecked == true;
            bool isFilledRect = FilledRectToolRadio != null && FilledRectToolRadio.IsChecked == true;

            ColorGroupBorder.Opacity = isPixelate ? 0.35 : 1.0;
            ColorGroupBorder.IsHitTestVisible = !isPixelate;

            if (isFilledRect)
            {
                SizeGroupBorder.Visibility = Visibility.Collapsed;
                return;
            }
            SizeGroupBorder.Visibility = Visibility.Visible;

            if (isPixelate)
            {
                SizeSelectorLabel.Text = "Bloque";
                int closestIdx = FindClosestIndex(_pixelatePresets, _selectedPixelateBlockSize);
                for (int i = 0; i < _pixelatePresets.Length; i++)
                {
                    int blockSize = _pixelatePresets[i];
                    double squareSize = 6 + (i * 2.2);

                    RadioButton rb = new RadioButton
                    {
                        Style = dotStyle,
                        GroupName = "SizePresets",
                        IsChecked = (i == closestIdx),
                        ToolTip = string.Format("Bloque de {0} × {0} px", blockSize),
                        Content = new Rectangle
                        {
                            Width = squareSize,
                            Height = squareSize,
                            Fill = new SolidColorBrush(Color.FromRgb(0x93, 0xC5, 0xFD)),
                            RadiusX = 1.5,
                            RadiusY = 1.5
                        }
                    };
                    rb.Checked += (s, e) =>
                    {
                        _selectedPixelateBlockSize = blockSize;
                        SizeValueBadge.Text = string.Format("{0} px", blockSize);
                    };
                    SizeButtonsPanel.Children.Add(rb);
                }
                SizeValueBadge.Text = string.Format("{0} px", _selectedPixelateBlockSize);
            }
            else if (isText)
            {
                SizeSelectorLabel.Text = "Fuente";
                int closestIdx = FindClosestIndex(_fontSizePresets, _selectedFontSize);
                string[] labels = new[] { "XS", "S", "M", "L", "XL" };
                for (int i = 0; i < _fontSizePresets.Length; i++)
                {
                    double fontSize = _fontSizePresets[i];
                    RadioButton rb = new RadioButton
                    {
                        Style = dotStyle,
                        GroupName = "SizePresets",
                        IsChecked = (i == closestIdx),
                        ToolTip = string.Format("Tamaño de fuente {0} px", (int)fontSize),
                        Content = new TextBlock
                        {
                            Text = labels[i],
                            FontSize = 10.5,
                            FontWeight = FontWeights.SemiBold,
                            Foreground = new SolidColorBrush(Color.FromRgb(0xE2, 0xE8, 0xF0))
                        }
                    };
                    rb.Checked += (s, e) =>
                    {
                        _selectedFontSize = fontSize;
                        SizeValueBadge.Text = string.Format("{0} px", (int)fontSize);
                    };
                    SizeButtonsPanel.Children.Add(rb);
                }
                SizeValueBadge.Text = string.Format("{0} px", (int)_selectedFontSize);
            }
            else
            {
                SizeSelectorLabel.Text = "Grosor";
                int closestIdx = FindClosestIndex(_thicknessPresets, _selectedThickness);
                for (int i = 0; i < _thicknessPresets.Length; i++)
                {
                    double thick = _thicknessPresets[i];
                    double dotDiameter = 4.5 + (i * 2.5);
                    RadioButton rb = new RadioButton
                    {
                        Style = dotStyle,
                        GroupName = "SizePresets",
                        IsChecked = (i == closestIdx),
                        ToolTip = string.Format("Grosor {0} px", (int)thick),
                        Content = new Ellipse
                        {
                            Width = dotDiameter,
                            Height = dotDiameter,
                            Fill = new SolidColorBrush(Color.FromRgb(0xE2, 0xE8, 0xF0))
                        }
                    };
                    rb.Checked += (s, e) =>
                    {
                        _selectedThickness = thick;
                        SizeValueBadge.Text = string.Format("{0} px", (int)thick);
                    };
                    SizeButtonsPanel.Children.Add(rb);
                }
                SizeValueBadge.Text = string.Format("{0} px", (int)_selectedThickness);
            }
        }

        private static int FindClosestIndex(double[] values, double target)
        {
            int best = 0;
            double bestDiff = double.MaxValue;
            for (int i = 0; i < values.Length; i++)
            {
                double diff = Math.Abs(values[i] - target);
                if (diff < bestDiff)
                {
                    bestDiff = diff;
                    best = i;
                }
            }
            return best;
        }

        private static int FindClosestIndex(int[] values, int target)
        {
            int best = 0;
            int bestDiff = int.MaxValue;
            for (int i = 0; i < values.Length; i++)
            {
                int diff = Math.Abs(values[i] - target);
                if (diff < bestDiff)
                {
                    bestDiff = diff;
                    best = i;
                }
            }
            return best;
        }

        private void LoadImage()
        {
            if (File.Exists(_item.FilePath))
            {
                byte[] bytes = File.ReadAllBytes(_item.FilePath);
                using (var ms = new MemoryStream(bytes))
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.StreamSource = ms;
                    bmp.EndInit();
                    bmp.Freeze();

                    ScreenshotImage.Source = bmp;
                    ScreenshotImage.Width = bmp.PixelWidth;
                    ScreenshotImage.Height = bmp.PixelHeight;
                    DrawingCanvas.Width = bmp.PixelWidth;
                    DrawingCanvas.Height = bmp.PixelHeight;

                    FileNameBadge.Text = Path.GetFileName(_item.FilePath);
                    DimensionsLabel.Text = string.Format("{0} × {1} px", bmp.PixelWidth, bmp.PixelHeight);
                    UpdateToolHint();
                }
            }
        }

        private void DrawingCanvas_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed) return;

            // Si el usuario hace clic dentro del cuadro de texto activo, no confirmarlo ni cerrarlo
            if (_activeTextBox != null)
            {
                DependencyObject source = e.OriginalSource as DependencyObject;
                while (source != null)
                {
                    if (source == _activeTextBox) return;
                    source = VisualTreeHelper.GetParent(source);
                }
            }

            CommitActiveText();

            _startPoint = e.GetPosition(DrawingCanvas);

            if (TextToolRadio.IsChecked == true)
            {
                StartTextInput(_startPoint);
                e.Handled = true;
                return;
            }

            _isDrawing = true;
            DrawingCanvas.CaptureMouse();

            if (FreehandToolRadio.IsChecked == true)
            {
                _activeFreehand = new Polyline
                {
                    Stroke = _selectedBrush,
                    StrokeThickness = _selectedThickness,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    StrokeLineJoin = PenLineJoin.Round
                };
                _activeFreehand.Points.Add(_startPoint);
                _activeFreehand.Points.Add(new Point(_startPoint.X + 0.1, _startPoint.Y + 0.1));
                _lastFreehandPoint = _startPoint;
                DrawingCanvas.Children.Add(_activeFreehand);
            }
        }

        private void DrawingCanvas_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_isDrawing) return;

            Point currentPoint = e.GetPosition(DrawingCanvas);

            if (FreehandToolRadio.IsChecked == true && _activeFreehand != null)
            {
                if ((currentPoint - _lastFreehandPoint).Length >= 1.5)
                {
                    _activeFreehand.Points.Add(currentPoint);
                    _lastFreehandPoint = currentPoint;
                }
                return;
            }

            bool shiftHeld = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;

            if (_previewElement != null)
            {
                DrawingCanvas.Children.Remove(_previewElement);
                _previewElement = null;
            }

            if (RectToolRadio.IsChecked == true)
            {
                Point p2 = shiftHeld ? SnapToSquare(_startPoint, currentPoint) : currentPoint;
                _previewElement = CreateRectangle(_startPoint, p2, false);
            }
            else if (FilledRectToolRadio.IsChecked == true)
            {
                Point p2 = shiftHeld ? SnapToSquare(_startPoint, currentPoint) : currentPoint;
                _previewElement = CreateRectangle(_startPoint, p2, true);
            }
            else if (PixelateToolRadio.IsChecked == true)
            {
                _previewElement = CreatePixelatePreview(_startPoint, currentPoint);
            }
            else if (CircleToolRadio.IsChecked == true)
            {
                Point p2 = shiftHeld ? SnapToSquare(_startPoint, currentPoint) : currentPoint;
                _previewElement = CreateEllipse(_startPoint, p2);
            }
            else if (LineToolRadio.IsChecked == true)
            {
                Point p2 = shiftHeld ? SnapToAngle45(_startPoint, currentPoint) : currentPoint;
                _previewElement = CreateLine(_startPoint, p2);
            }
            else if (ArrowToolRadio.IsChecked == true)
            {
                Point p2 = shiftHeld ? SnapToAngle45(_startPoint, currentPoint) : currentPoint;
                _previewElement = CreateArrow(_startPoint, p2);
            }

            if (_previewElement != null)
            {
                DrawingCanvas.Children.Add(_previewElement);
            }
        }

        private void DrawingCanvas_MouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isDrawing) return;

            _isDrawing = false;
            DrawingCanvas.ReleaseMouseCapture();

            if (FreehandToolRadio.IsChecked == true && _activeFreehand != null)
            {
                PushDrawnElement(_activeFreehand);
                _activeFreehand = null;
                return;
            }

            if (PixelateToolRadio.IsChecked == true)
            {
                if (_previewElement != null)
                {
                    DrawingCanvas.Children.Remove(_previewElement);
                    _previewElement = null;
                }

                Point endPoint = e.GetPosition(DrawingCanvas);
                UIElement pixelPatch = CreatePixelatedPatch(_startPoint, endPoint, _selectedPixelateBlockSize);
                if (pixelPatch != null)
                {
                    DrawingCanvas.Children.Add(pixelPatch);
                    PushDrawnElement(pixelPatch);
                }
                return;
            }

            if (_previewElement != null)
            {
                PushDrawnElement(_previewElement);
                _previewElement = null;
            }
        }

        private void PushDrawnElement(UIElement element)
        {
            _drawnElements.Push(element);
            _redoElements.Clear();
            UpdateUndoRedoButtons();
        }

        private void UpdateUndoRedoButtons()
        {
            if (UndoButton != null) UndoButton.IsEnabled = _drawnElements.Count > 0;
            if (RedoButton != null) RedoButton.IsEnabled = _redoElements.Count > 0;
            if (ClearAllButton != null) ClearAllButton.IsEnabled = _drawnElements.Count > 0;
        }

        private static Point SnapToSquare(Point start, Point end)
        {
            double dx = end.X - start.X;
            double dy = end.Y - start.Y;
            double side = Math.Max(Math.Abs(dx), Math.Abs(dy));
            return new Point(start.X + Math.Sign(dx) * side, start.Y + Math.Sign(dy) * side);
        }

        private static Point SnapToAngle45(Point start, Point end)
        {
            double dx = end.X - start.X;
            double dy = end.Y - start.Y;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 1) return end;

            double angle = Math.Atan2(dy, dx);
            double snapped = Math.Round(angle / (Math.PI / 4.0)) * (Math.PI / 4.0);
            return new Point(start.X + Math.Cos(snapped) * len, start.Y + Math.Sin(snapped) * len);
        }

        private Rectangle CreateRectangle(Point p1, Point p2, bool isFilled)
        {
            double x = Math.Min(p1.X, p2.X);
            double y = Math.Min(p1.Y, p2.Y);
            double w = Math.Abs(p1.X - p2.X);
            double h = Math.Abs(p1.Y - p2.Y);

            var rect = new Rectangle
            {
                Width = Math.Max(1, w),
                Height = Math.Max(1, h),
                Stroke = isFilled ? null : _selectedBrush,
                StrokeThickness = isFilled ? 0 : _selectedThickness,
                Fill = isFilled ? _selectedBrush : Brushes.Transparent,
                RadiusX = isFilled ? 2 : 0,
                RadiusY = isFilled ? 2 : 0
            };

            Canvas.SetLeft(rect, x);
            Canvas.SetTop(rect, y);
            return rect;
        }

        private Rectangle CreatePixelatePreview(Point p1, Point p2)
        {
            double x = Math.Min(p1.X, p2.X);
            double y = Math.Min(p1.Y, p2.Y);
            double w = Math.Abs(p1.X - p2.X);
            double h = Math.Abs(p1.Y - p2.Y);

            var rect = new Rectangle
            {
                Width = Math.Max(1, w),
                Height = Math.Max(1, h),
                Stroke = new SolidColorBrush(Color.FromRgb(0x38, 0xBD, 0xF8)),
                StrokeThickness = 1.5,
                StrokeDashArray = new DoubleCollection { 4, 3 },
                Fill = new SolidColorBrush(Color.FromArgb(45, 56, 189, 248))
            };

            Canvas.SetLeft(rect, x);
            Canvas.SetTop(rect, y);
            return rect;
        }

        /// <summary>
        /// Genera un parche pixelado real a partir del estado actual del lienzo.
        /// </summary>
        private Image CreatePixelatedPatch(Point p1, Point p2, int blockSize)
        {
            int canvasW = (int)DrawingCanvas.Width;
            int canvasH = (int)DrawingCanvas.Height;
            if (canvasW <= 0 || canvasH <= 0) return null;

            int x = Math.Max(0, (int)Math.Floor(Math.Min(p1.X, p2.X)));
            int y = Math.Max(0, (int)Math.Floor(Math.Min(p1.Y, p2.Y)));
            int right = Math.Min(canvasW, (int)Math.Ceiling(Math.Max(p1.X, p2.X)));
            int bottom = Math.Min(canvasH, (int)Math.Ceiling(Math.Max(p1.Y, p2.Y)));

            int w = right - x;
            int h = bottom - y;
            if (w < 4 || h < 4) return null;

            // Renderizar el lienzo actual sin zoom para obtener los pixeles exactos subyacentes
            RenderTargetBitmap canvasBmp = RenderCanvasAtNativeScale();
            CroppedBitmap cropped = new CroppedBitmap(canvasBmp, new Int32Rect(x, y, w, h));

            int stride = w * 4;
            byte[] pixels = new byte[h * stride];
            cropped.CopyPixels(pixels, stride, 0);

            int step = Math.Max(4, blockSize);
            for (int by = 0; by < h; by += step)
            {
                int blockH = Math.Min(step, h - by);
                for (int bx = 0; bx < w; bx += step)
                {
                    int blockW = Math.Min(step, w - bx);
                    long sumB = 0, sumG = 0, sumR = 0, sumA = 0;
                    int count = 0;

                    for (int py = by; py < by + blockH; py++)
                    {
                        int rowOffset = py * stride;
                        for (int px = bx; px < bx + blockW; px++)
                        {
                            int idx = rowOffset + (px * 4);
                            sumB += pixels[idx];
                            sumG += pixels[idx + 1];
                            sumR += pixels[idx + 2];
                            sumA += pixels[idx + 3];
                            count++;
                        }
                    }

                    byte avgB = (byte)(sumB / count);
                    byte avgG = (byte)(sumG / count);
                    byte avgR = (byte)(sumR / count);
                    byte avgA = (byte)(sumA / count);

                    for (int py = by; py < by + blockH; py++)
                    {
                        int rowOffset = py * stride;
                        for (int px = bx; px < bx + blockW; px++)
                        {
                            int idx = rowOffset + (px * 4);
                            pixels[idx] = avgB;
                            pixels[idx + 1] = avgG;
                            pixels[idx + 2] = avgR;
                            pixels[idx + 3] = avgA;
                        }
                    }
                }
            }

            WriteableBitmap wb = new WriteableBitmap(w, h, 96, 96, PixelFormats.Pbgra32, null);
            wb.WritePixels(new Int32Rect(0, 0, w, h), pixels, stride, 0);
            wb.Freeze();

            Image img = new Image
            {
                Source = wb,
                Width = w,
                Height = h,
                Stretch = Stretch.Fill,
                SnapsToDevicePixels = true
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.NearestNeighbor);

            Canvas.SetLeft(img, x);
            Canvas.SetTop(img, y);
            return img;
        }

        private Ellipse CreateEllipse(Point p1, Point p2)
        {
            double x = Math.Min(p1.X, p2.X);
            double y = Math.Min(p1.Y, p2.Y);
            double w = Math.Abs(p1.X - p2.X);
            double h = Math.Abs(p1.Y - p2.Y);

            var el = new Ellipse
            {
                Width = Math.Max(1, w),
                Height = Math.Max(1, h),
                Stroke = _selectedBrush,
                StrokeThickness = _selectedThickness,
                Fill = Brushes.Transparent
            };

            Canvas.SetLeft(el, x);
            Canvas.SetTop(el, y);
            return el;
        }

        private Line CreateLine(Point start, Point end)
        {
            return new Line
            {
                X1 = start.X,
                Y1 = start.Y,
                X2 = end.X,
                Y2 = end.Y,
                Stroke = _selectedBrush,
                StrokeThickness = _selectedThickness,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
        }

        private System.Windows.Shapes.Path CreateArrow(Point start, Point end)
        {
            PathGeometry geometry = new PathGeometry();
            PathFigure figure = new PathFigure { StartPoint = start, IsClosed = false };
            figure.Segments.Add(new LineSegment(end, true));
            geometry.Figures.Add(figure);

            Vector dir = end - start;
            if (dir.Length > 5)
            {
                dir.Normalize();
                Vector normal = new Vector(-dir.Y, dir.X);

                double arrowLength = Math.Max(13, _selectedThickness * 3.8);
                double arrowWidth = Math.Max(7, _selectedThickness * 2.2);

                Point arrowLeft = end - dir * arrowLength + normal * arrowWidth;
                Point arrowRight = end - dir * arrowLength - normal * arrowWidth;

                PathFigure headFigure = new PathFigure { StartPoint = arrowLeft, IsClosed = true, IsFilled = true };
                headFigure.Segments.Add(new LineSegment(end, true));
                headFigure.Segments.Add(new LineSegment(arrowRight, true));
                geometry.Figures.Add(headFigure);
            }

            return new System.Windows.Shapes.Path
            {
                Data = geometry,
                Stroke = _selectedBrush,
                Fill = _selectedBrush,
                StrokeThickness = _selectedThickness,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round
            };
        }

        private void StartTextInput(Point pos)
        {
            double maxX = Math.Max(0, DrawingCanvas.Width - 110);
            double maxY = Math.Max(0, DrawingCanvas.Height - 40);
            double clampedX = Math.Max(0, Math.Min(pos.X, maxX));
            double clampedY = Math.Max(0, Math.Min(pos.Y, maxY));

            TextBox tb = new TextBox
            {
                Foreground = _selectedBrush,
                CaretBrush = _selectedBrush,
                Background = Brushes.Transparent,
                BorderBrush = _selectedBrush,
                BorderThickness = new Thickness(1),
                FontSize = _selectedFontSize,
                FontWeight = FontWeights.Bold,
                Padding = new Thickness(2, 0, 2, 0),
                MinWidth = 100,
                AcceptsReturn = true
            };

            Panel.SetZIndex(tb, 100);
            Canvas.SetLeft(tb, clampedX);
            Canvas.SetTop(tb, clampedY);

            tb.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0)
                {
                    CommitActiveText();
                    e.Handled = true;
                }
                else if (e.Key == Key.Escape)
                {
                    CancelActiveText();
                    e.Handled = true;
                }
            };

            _activeTextBox = tb;
            DrawingCanvas.Children.Add(tb);

            // Enfocar tras completar el evento MouseDown para evitar que ScrollViewer robe el foco
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, new Action(() =>
            {
                if (_activeTextBox == tb)
                {
                    tb.Focus();
                    Keyboard.Focus(tb);
                    tb.LostKeyboardFocus += (s, e) => CommitActiveText();
                }
            }));
        }

        private void CommitActiveText()
        {
            if (_activeTextBox != null)
            {
                string text = _activeTextBox.Text.Trim();
                double x = Canvas.GetLeft(_activeTextBox);
                double y = Canvas.GetTop(_activeTextBox);
                double fontSize = _activeTextBox.FontSize;

                DrawingCanvas.Children.Remove(_activeTextBox);
                _activeTextBox = null;

                if (!string.IsNullOrEmpty(text))
                {
                    TextBlock textBlock = new TextBlock
                    {
                        Text = text,
                        Foreground = _selectedBrush,
                        Background = Brushes.Transparent,
                        FontSize = fontSize,
                        FontWeight = FontWeights.Bold,
                        Padding = new Thickness(2, 0, 2, 0)
                    };

                    Canvas.SetLeft(textBlock, x);
                    Canvas.SetTop(textBlock, y);

                    DrawingCanvas.Children.Add(textBlock);
                    PushDrawnElement(textBlock);
                }
            }
        }

        private void CancelActiveText()
        {
            if (_activeTextBox != null)
            {
                DrawingCanvas.Children.Remove(_activeTextBox);
                _activeTextBox = null;
            }
        }

        private void UndoButton_Click(object sender, RoutedEventArgs e)
        {
            CommitActiveText();

            if (_drawnElements.Count > 0)
            {
                UIElement element = _drawnElements.Pop();
                DrawingCanvas.Children.Remove(element);
                _redoElements.Push(element);
                UpdateUndoRedoButtons();
            }
        }

        private void RedoButton_Click(object sender, RoutedEventArgs e)
        {
            CommitActiveText();

            if (_redoElements.Count > 0)
            {
                UIElement element = _redoElements.Pop();
                DrawingCanvas.Children.Add(element);
                _drawnElements.Push(element);
                UpdateUndoRedoButtons();
            }
        }

        private void ClearAllButton_Click(object sender, RoutedEventArgs e)
        {
            CommitActiveText();

            while (_drawnElements.Count > 0)
            {
                UIElement el = _drawnElements.Pop();
                DrawingCanvas.Children.Remove(el);
            }
            _redoElements.Clear();
            UpdateUndoRedoButtons();
            ShowToast("Anotaciones borradas");
        }

        /// <summary>
        /// Renderiza DrawingCanvas a su resolucion nativa exacta (1:1), sin verse afectado por el zoom visual.
        /// </summary>
        private RenderTargetBitmap RenderCanvasAtNativeScale()
        {
            CommitActiveText();
            DrawingCanvas.UpdateLayout();

            int width = (int)DrawingCanvas.Width;
            int height = (int)DrawingCanvas.Height;

            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                VisualBrush vb = new VisualBrush(DrawingCanvas)
                {
                    Viewbox = new Rect(0, 0, width, height),
                    ViewboxUnits = BrushMappingMode.Absolute,
                    Stretch = Stretch.None,
                    AlignmentX = AlignmentX.Left,
                    AlignmentY = AlignmentY.Top
                };
                dc.DrawRectangle(vb, null, new Rect(0, 0, width, height));
            }

            RenderTargetBitmap renderBmp = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            renderBmp.Render(dv);
            return renderBmp;
        }

        private void CopyButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                RenderTargetBitmap bmp = RenderCanvasAtNativeScale();
                Clipboard.SetImage(bmp);
                ShowToast("Copiado al portapapeles");
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error al copiar: " + ex.Message);
            }
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                RenderTargetBitmap bmp = RenderCanvasAtNativeScale();

                BitmapEncoder encoder;
                string ext = Path.GetExtension(_item.FilePath);
                if (!string.IsNullOrEmpty(ext) &&
                    (ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase) || ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase)))
                {
                    encoder = new JpegBitmapEncoder { QualityLevel = _settingsService.Current.JpegQuality };
                }
                else
                {
                    encoder = new PngBitmapEncoder();
                }

                encoder.Frames.Add(BitmapFrame.Create(bmp));

                string tempFile = _item.FilePath + ".tmp";
                using (var fs = new FileStream(tempFile, FileMode.Create, FileAccess.Write))
                {
                    encoder.Save(fs);
                }

                if (File.Exists(_item.FilePath))
                {
                    File.Delete(_item.FilePath);
                }
                File.Move(tempFile, _item.FilePath);

                _item.LoadThumbnail();

                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error al guardar: " + ex.Message);
            }
        }

        private void ShowToast(string message)
        {
            ToastLabel.Text = message;
            ToastBadge.Visibility = Visibility.Visible;

            if (_toastTimer == null)
            {
                _toastTimer = new System.Windows.Threading.DispatcherTimer
                {
                    Interval = TimeSpan.FromSeconds(2.2)
                };
                _toastTimer.Tick += (s, e) =>
                {
                    ToastBadge.Visibility = Visibility.Collapsed;
                    _toastTimer.Stop();
                };
            }

            _toastTimer.Stop();
            _toastTimer.Start();
        }

        // Controles de Zoom
        private void SetZoom(double newZoom)
        {
            if (newZoom < 0.25) newZoom = 0.25;
            if (newZoom > 4.0) newZoom = 4.0;
            _currentZoom = Math.Round(newZoom, 2);

            CanvasZoomTransform.ScaleX = _currentZoom;
            CanvasZoomTransform.ScaleY = _currentZoom;
            ZoomResetButton.Content = string.Format("{0}%", (int)Math.Round(_currentZoom * 100));
        }

        private void ZoomIn_Click(object sender, RoutedEventArgs e)
        {
            SetZoom(_currentZoom + 0.15);
        }

        private void ZoomOut_Click(object sender, RoutedEventArgs e)
        {
            SetZoom(_currentZoom - 0.15);
        }

        private void ZoomReset_Click(object sender, RoutedEventArgs e)
        {
            SetZoom(1.0);
        }

        private void CanvasScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                SetZoom(_currentZoom + (e.Delta > 0 ? 0.15 : -0.15));
                e.Handled = true;
            }
        }

        // Controles de ventana y ajustes
        private void SettingsButton_Click(object sender, RoutedEventArgs e)
        {
            SettingsWindow win = new SettingsWindow(_settingsService, _storageService);
            win.Owner = this;
            win.ShowDialog();
        }

        private void MinimizeButton_Click(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState.Minimized;
        }

        private void MaximizeButton_Click(object sender, RoutedEventArgs e)
        {
            WindowState = (WindowState == WindowState.Maximized) ? WindowState.Normal : WindowState.Maximized;
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (_activeTextBox != null && _activeTextBox.IsKeyboardFocusWithin)
            {
                return;
            }

            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;

            if (ctrl && e.Key == Key.Z)
            {
                UndoButton_Click(null, null);
                e.Handled = true;
            }
            else if (ctrl && e.Key == Key.Y)
            {
                RedoButton_Click(null, null);
                e.Handled = true;
            }
            else if (ctrl && e.Key == Key.C)
            {
                CopyButton_Click(null, null);
                e.Handled = true;
            }
            else if (ctrl && e.Key == Key.S)
            {
                SaveButton_Click(null, null);
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                Close();
            }
            else if (!ctrl)
            {
                if (e.Key == Key.R) RectToolRadio.IsChecked = true;
                else if (e.Key == Key.B) FilledRectToolRadio.IsChecked = true;
                else if (e.Key == Key.P) PixelateToolRadio.IsChecked = true;
                else if (e.Key == Key.C) CircleToolRadio.IsChecked = true;
                else if (e.Key == Key.L) LineToolRadio.IsChecked = true;
                else if (e.Key == Key.D) FreehandToolRadio.IsChecked = true;
                else if (e.Key == Key.A) ArrowToolRadio.IsChecked = true;
                else if (e.Key == Key.T) TextToolRadio.IsChecked = true;
            }
        }
    }
}
