using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SnapLine.Models;
using SnapLine.Services;

namespace SnapLine.Windows
{
    public partial class SettingsWindow : Window
    {
        private readonly SettingsService _settingsService;
        private readonly StorageService _storageService;
        private AppSettings _draft;
        private bool _isLoading = true;

        private readonly string[] _paletteHexes = new[]
        {
            "#EF4444", "#F97316", "#F59E0B", "#10B981", "#3B82F6", "#A855F7", "#FFFFFF", "#111827"
        };

        public SettingsWindow(SettingsService settingsService, StorageService storageService)
        {
            InitializeComponent();
            _settingsService = settingsService;
            _storageService = storageService;

            _draft = _settingsService.Current.Clone();
            BuildColorPalette();
            LoadDraftIntoUi();
        }

        private void BuildColorPalette()
        {
            DefaultColorPalette.Children.Clear();
            foreach (string hex in _paletteHexes)
            {
                var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
                brush.Freeze();

                Border swatch = new Border
                {
                    Width = 22,
                    Height = 22,
                    CornerRadius = new CornerRadius(11),
                    Background = brush,
                    BorderBrush = new SolidColorBrush(Color.FromRgb(0x47, 0x55, 0x69)),
                    BorderThickness = new Thickness(1.5),
                    Margin = new Thickness(3, 0, 3, 0),
                    Cursor = Cursors.Hand,
                    Tag = hex,
                    ToolTip = hex
                };

                swatch.MouseLeftButtonDown += (s, e) =>
                {
                    _draft.DefaultColorHex = (string)((Border)s).Tag;
                    UpdateColorPaletteSelection();
                };

                DefaultColorPalette.Children.Add(swatch);
            }
        }

        private void UpdateColorPaletteSelection()
        {
            foreach (UIElement child in DefaultColorPalette.Children)
            {
                Border b = child as Border;
                if (b != null)
                {
                    string hex = b.Tag as string;
                    bool isSelected = hex != null && hex.Equals(_draft.DefaultColorHex, StringComparison.OrdinalIgnoreCase);
                    b.BorderBrush = isSelected ? Brushes.White : new SolidColorBrush(Color.FromRgb(0x47, 0x55, 0x69));
                    b.BorderThickness = isSelected ? new Thickness(2.5) : new Thickness(1.5);
                }
            }
        }

        private void LoadDraftIntoUi()
        {
            _isLoading = true;

            CapturesFolderTextBox.Text = _draft.CapturesDirectory;
            FilePrefixTextBox.Text = _draft.FileNamePrefix;

            foreach (ComboBoxItem item in ImageFormatCombo.Items)
            {
                if (item.Tag != null && item.Tag.ToString().Equals(_draft.ImageFormat, StringComparison.OrdinalIgnoreCase))
                {
                    ImageFormatCombo.SelectedItem = item;
                    break;
                }
            }

            JpegQualitySlider.Value = _draft.JpegQuality;
            MaxHistorySlider.Value = _draft.MaxHistoryCount;

            EnableTopEdgeHoverCheck.IsChecked = _draft.EnableTopEdgeHover;
            HoverDelaySlider.Value = _draft.TopEdgeHoverDelayMs;
            RemoveOnDragDropCheck.IsChecked = _draft.RemoveOnDragDrop;
            AutoHideInitialSlider.Value = _draft.AutoHideInitialSeconds;
            AutoHideLeaveSlider.Value = _draft.AutoHideLeaveSeconds;
            RopeSagSlider.Value = _draft.RopeSag;
            MaxTiltSlider.Value = _draft.MaxTiltAngle;

            InterceptPrintScreenCheck.IsChecked = _draft.InterceptPrintScreen;
            EnableCtrlShiftSCheck.IsChecked = _draft.EnableCtrlShiftS;
            ShowClotheslineOnCaptureCheck.IsChecked = _draft.ShowClotheslineOnCapture;
            AutoCopyOnCaptureCheck.IsChecked = _draft.AutoCopyOnCapture;

            DefaultThicknessSlider.Value = _draft.DefaultStrokeThickness;
            DefaultFontSizeSlider.Value = _draft.DefaultFontSize;
            DefaultPixelateSlider.Value = _draft.DefaultPixelateBlockSize;
            StartWithWindowsCheck.IsChecked = _draft.StartWithWindows;

            UpdateColorPaletteSelection();
            UpdateLabels();
            UpdateJpegRowVisibility();

            _isLoading = false;
        }

        private void UpdateLabels()
        {
            if (JpegQualityLabel == null || MaxHistoryLabel == null || HoverDelayLabel == null ||
                AutoHideInitialLabel == null || AutoHideLeaveLabel == null || RopeSagLabel == null ||
                MaxTiltLabel == null || DefaultThicknessLabel == null || DefaultFontSizeLabel == null ||
                DefaultPixelateLabel == null)
            {
                return;
            }

            JpegQualityLabel.Text = string.Format("{0}%", (int)Math.Round(JpegQualitySlider.Value));
            MaxHistoryLabel.Text = string.Format("{0}", (int)Math.Round(MaxHistorySlider.Value));
            HoverDelayLabel.Text = string.Format("{0} ms", (int)Math.Round(HoverDelaySlider.Value));

            int initialSec = (int)Math.Round(AutoHideInitialSlider.Value);
            AutoHideInitialLabel.Text = initialSec == 0 ? "Manual" : string.Format("{0} s", initialSec);

            AutoHideLeaveLabel.Text = string.Format("{0} s", (int)Math.Round(AutoHideLeaveSlider.Value));
            RopeSagLabel.Text = string.Format("{0} px", (int)Math.Round(RopeSagSlider.Value));
            MaxTiltLabel.Text = string.Format("{0:0.0}°", MaxTiltSlider.Value);

            DefaultThicknessLabel.Text = string.Format("{0} px", (int)Math.Round(DefaultThicknessSlider.Value));
            DefaultFontSizeLabel.Text = string.Format("{0} px", (int)Math.Round(DefaultFontSizeSlider.Value));
            DefaultPixelateLabel.Text = string.Format("{0} px", (int)Math.Round(DefaultPixelateSlider.Value));
        }

        private void UpdateJpegRowVisibility()
        {
            if (JpegQualityRow == null) return;
            ComboBoxItem selected = ImageFormatCombo.SelectedItem as ComboBoxItem;
            bool isJpeg = selected != null && selected.Tag != null && selected.Tag.ToString().Equals("JPEG", StringComparison.OrdinalIgnoreCase);
            JpegQualityRow.Visibility = isJpeg ? Visibility.Visible : Visibility.Collapsed;
        }

        private void Nav_Checked(object sender, RoutedEventArgs e)
        {
            if (PanelStorage == null) return;

            PanelStorage.Visibility = NavStorage.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            PanelClothesline.Visibility = NavClothesline.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            PanelCapture.Visibility = NavCapture.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            PanelEditor.Visibility = NavEditor.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        }

        private void Slider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!_isLoading)
            {
                UpdateLabels();
            }
        }

        private void ImageFormatCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateJpegRowVisibility();
        }

        private void BrowseFolderButton_Click(object sender, RoutedEventArgs e)
        {
            using (var dialog = new System.Windows.Forms.FolderBrowserDialog())
            {
                dialog.Description = "Selecciona la carpeta donde se guardarán las capturas de SnapLine";
                if (Directory.Exists(CapturesFolderTextBox.Text))
                {
                    dialog.SelectedPath = CapturesFolderTextBox.Text;
                }

                if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK && !string.IsNullOrWhiteSpace(dialog.SelectedPath))
                {
                    CapturesFolderTextBox.Text = dialog.SelectedPath;
                }
            }
        }

        private void OpenFolderButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string path = CapturesFolderTextBox.Text;
                if (!string.IsNullOrWhiteSpace(path))
                {
                    if (!Directory.Exists(path))
                    {
                        Directory.CreateDirectory(path);
                    }
                    Process.Start("explorer.exe", path);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("No se pudo abrir la carpeta: " + ex.Message, "SnapLine", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void ResetDefaultsButton_Click(object sender, RoutedEventArgs e)
        {
            _draft.ResetToDefaults();
            LoadDraftIntoUi();
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            _draft.CapturesDirectory = CapturesFolderTextBox.Text.Trim();
            _draft.FileNamePrefix = FilePrefixTextBox.Text.Trim();

            ComboBoxItem fmt = ImageFormatCombo.SelectedItem as ComboBoxItem;
            _draft.ImageFormat = (fmt != null && fmt.Tag != null) ? fmt.Tag.ToString() : "PNG";
            _draft.JpegQuality = (int)Math.Round(JpegQualitySlider.Value);
            _draft.MaxHistoryCount = (int)Math.Round(MaxHistorySlider.Value);

            _draft.EnableTopEdgeHover = EnableTopEdgeHoverCheck.IsChecked == true;
            _draft.TopEdgeHoverDelayMs = (int)Math.Round(HoverDelaySlider.Value);
            _draft.RemoveOnDragDrop = RemoveOnDragDropCheck.IsChecked == true;
            _draft.AutoHideInitialSeconds = (int)Math.Round(AutoHideInitialSlider.Value);
            _draft.AutoHideLeaveSeconds = (int)Math.Round(AutoHideLeaveSlider.Value);
            _draft.RopeSag = Math.Round(RopeSagSlider.Value, 1);
            _draft.MaxTiltAngle = Math.Round(MaxTiltSlider.Value, 1);

            _draft.InterceptPrintScreen = InterceptPrintScreenCheck.IsChecked == true;
            _draft.EnableCtrlShiftS = EnableCtrlShiftSCheck.IsChecked == true;
            _draft.ShowClotheslineOnCapture = ShowClotheslineOnCaptureCheck.IsChecked == true;
            _draft.AutoCopyOnCapture = AutoCopyOnCaptureCheck.IsChecked == true;

            _draft.DefaultStrokeThickness = Math.Round(DefaultThicknessSlider.Value, 1);
            _draft.DefaultFontSize = Math.Round(DefaultFontSizeSlider.Value, 1);
            _draft.DefaultPixelateBlockSize = (int)Math.Round(DefaultPixelateSlider.Value);
            _draft.StartWithWindows = StartWithWindowsCheck.IsChecked == true;

            _settingsService.Update(_draft);
            Close();
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                Close();
            }
        }
    }
}
