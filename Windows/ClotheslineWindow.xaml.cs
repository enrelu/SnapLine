using System;
using System.Collections.Specialized;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using SnapLine.Models;
using SnapLine.Services;

namespace SnapLine.Windows
{
    public partial class ClotheslineWindow : Window
    {
        private const double RopeEndMargin = 16.0;
        private const double RopeAnchorY = 12.0;

        private readonly StorageService _storageService;
        private readonly SettingsService _settingsService;
        private Point _dragStartPoint;
        private bool _isDragging = false;
        private DispatcherTimer _autoHideTimer;
        private bool _isHiding = false;

        public ClotheslineWindow(StorageService storageService, SettingsService settingsService)
        {
            InitializeComponent();

            _storageService = storageService;
            _settingsService = settingsService;
            DataContext = _storageService;

            SetupWindowPlacement();
            SetupAutoHideTimer();
            UpdateOrganicRopeGeometry();

            _storageService.ActiveCaptures.CollectionChanged += ActiveCaptures_CollectionChanged;
            _settingsService.SettingsChanged += OnSettingsChanged;
        }

        private void OnSettingsChanged()
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                UpdateOrganicRopeGeometry();
                UpdateAllCardsRopeCurve();
            }));
        }

        private void SetupWindowPlacement()
        {
            double screenWidth = SystemParameters.PrimaryScreenWidth;
            Width = Math.Min(1560, screenWidth * 0.94);
            Left = (screenWidth - Width) / 2;
            Top = 0;
        }

        private void SetupAutoHideTimer()
        {
            _autoHideTimer = new DispatcherTimer();
            _autoHideTimer.Tick += (s, e) =>
            {
                _autoHideTimer.Stop();
                SlideOutAndHide();
            };
        }

        private void Window_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateOrganicRopeGeometry();
            UpdateAllCardsRopeCurve();
        }

        /// <summary>
        /// Dibuja la cuerda como una catenaria/curva Bezier cuadratica organica con trenzado natural.
        /// </summary>
        private void UpdateOrganicRopeGeometry()
        {
            double w = ActualWidth > 0 ? ActualWidth : Width;
            if (w <= 40) return;

            double sag = _settingsService.Current.RopeSag;
            double startX = RopeEndMargin;
            double endX = w - RopeEndMargin;
            double midX = w / 2.0;
            // Para una Bezier cuadratica con puntos extremos en RopeAnchorY,
            // el punto de control en RopeAnchorY + 2 * sag hace que el punto medio pase por RopeAnchorY + sag.
            double controlY = RopeAnchorY + (sag * 2.0);

            PathGeometry ropeGeom = new PathGeometry();
            PathFigure fig = new PathFigure { StartPoint = new Point(startX, RopeAnchorY), IsClosed = false };
            fig.Segments.Add(new QuadraticBezierSegment(new Point(midX, controlY), new Point(endX, RopeAnchorY), true));
            ropeGeom.Figures.Add(fig);
            ropeGeom.Freeze();

            PathGeometry shadowGeom = new PathGeometry();
            PathFigure shadowFig = new PathFigure { StartPoint = new Point(startX, RopeAnchorY + 3.5), IsClosed = false };
            shadowFig.Segments.Add(new QuadraticBezierSegment(new Point(midX, controlY + 3.5), new Point(endX, RopeAnchorY + 3.5), true));
            shadowGeom.Figures.Add(shadowFig);
            shadowGeom.Freeze();

            RopeBasePath.Data = ropeGeom;
            RopeTwistPath.Data = ropeGeom;
            RopeTwistDarkPath.Data = ropeGeom;
            RopeShadowPath.Data = shadowGeom;

            Canvas.SetLeft(LeftAnchor, startX - 7);
            Canvas.SetTop(LeftAnchor, RopeAnchorY - 7);

            Canvas.SetLeft(RightAnchor, endX - 7);
            Canvas.SetTop(RightAnchor, RopeAnchorY - 7);
        }

        /// <summary>
        /// Calcula la altura Y exacta de la cuerda en una coordenada X de la ventana.
        /// </summary>
        private double GetRopeYAtX(double x)
        {
            double w = ActualWidth > 0 ? ActualWidth : Width;
            double span = w - (RopeEndMargin * 2.0);
            if (span <= 1) return RopeAnchorY;

            double t = (x - RopeEndMargin) / span;
            if (t < 0.0) t = 0.0;
            if (t > 1.0) t = 1.0;

            double sag = _settingsService.Current.RopeSag;
            // Evaluacion exacta de curva Bezier cuadratica simetrica: y(t) = y0 + 4 * sag * t * (1 - t)
            return RopeAnchorY + (4.0 * sag * t * (1.0 - t));
        }

        private void UpdateAllCardsRopeCurve()
        {
            if (CapturesItemsControl == null) return;

            for (int i = 0; i < CapturesItemsControl.Items.Count; i++)
            {
                ContentPresenter container = CapturesItemsControl.ItemContainerGenerator.ContainerFromIndex(i) as ContentPresenter;
                if (container == null) continue;

                Grid cardRoot = FindVisualChild<Grid>(container, "CardRoot");
                if (cardRoot != null)
                {
                    UpdateCardRopePosition(cardRoot);
                }
            }
        }

        private void UpdateCardRopePosition(Grid cardRoot)
        {
            if (cardRoot == null || !IsVisible) return;

            try
            {
                Point cardTopCenter = cardRoot.TranslatePoint(new Point(cardRoot.ActualWidth / 2.0, 0), RootContainer);
                double ropeY = GetRopeYAtX(cardTopCenter.X);

                CaptureItem item = cardRoot.DataContext as CaptureItem;
                double organicOffset = item != null ? item.HangOffset : 0.0;

                // El muelle de la pinza esta a ~12 px del borde superior de la tarjeta
                double targetOffsetY = Math.Max(0, ropeY - 12.0) + organicOffset;

                TransformGroup tg = cardRoot.RenderTransform as TransformGroup;
                if (tg != null && tg.Children.Count >= 3)
                {
                    TranslateTransform ropeFollow = tg.Children[2] as TranslateTransform;
                    if (ropeFollow != null)
                    {
                        ropeFollow.Y = targetOffsetY;
                    }
                }
            }
            catch
            {
                // Ignorar si el arbol visual aun no esta completamente medido
            }
        }

        private void Card_Loaded(object sender, RoutedEventArgs e)
        {
            Grid cardRoot = sender as Grid;
            if (cardRoot != null)
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
                {
                    UpdateCardRopePosition(cardRoot);
                }));
            }
        }

        private void CapturesScrollViewer_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            UpdateAllCardsRopeCurve();
        }

        private void ActiveCaptures_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.Action == NotifyCollectionChangedAction.Add)
            {
                CapturesScrollViewer.ScrollToLeftEnd();
            }

            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                UpdateAllCardsRopeCurve();
            }));
        }

        /// <summary>
        /// Muestra la cuerda con una caida suave y organica.
        /// </summary>
        public void ShowAndSlideIn()
        {
            _isHiding = false;
            _autoHideTimer.Stop();

            Visibility = Visibility.Visible;
            Topmost = true;

            UpdateOrganicRopeGeometry();

            DoubleAnimation slideDown = new DoubleAnimation
            {
                From = -240,
                To = 0,
                Duration = TimeSpan.FromMilliseconds(360),
                EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.22 }
            };

            SlideTransform.BeginAnimation(TranslateTransform.YProperty, slideDown);
            CapturesScrollViewer.ScrollToLeftEnd();

            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                UpdateAllCardsRopeCurve();
            }));

            int initialSec = _settingsService.Current.AutoHideInitialSeconds;
            if (initialSec > 0)
            {
                _autoHideTimer.Interval = TimeSpan.FromSeconds(initialSec);
                _autoHideTimer.Start();
            }
        }

        /// <summary>
        /// Oculta la cuerda deslizandola suavemente hacia arriba.
        /// </summary>
        public void SlideOutAndHide()
        {
            if (_isHiding || Visibility != Visibility.Visible) return;

            _isHiding = true;
            _autoHideTimer.Stop();

            DoubleAnimation slideUp = new DoubleAnimation
            {
                To = -240,
                Duration = TimeSpan.FromMilliseconds(260),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
            };

            slideUp.Completed += (s, e) =>
            {
                if (_isHiding)
                {
                    Visibility = Visibility.Hidden;
                    _isHiding = false;
                }
            };

            SlideTransform.BeginAnimation(TranslateTransform.YProperty, slideUp);
        }

        private void Window_MouseEnter(object sender, MouseEventArgs e)
        {
            _autoHideTimer.Stop();
        }

        private void Window_MouseLeave(object sender, MouseEventArgs e)
        {
            if (Visibility == Visibility.Visible && !_isHiding)
            {
                int leaveSec = _settingsService.Current.AutoHideLeaveSeconds;
                if (leaveSec > 0)
                {
                    _autoHideTimer.Interval = TimeSpan.FromSeconds(leaveSec);
                    _autoHideTimer.Start();
                }
            }
        }

        private void Window_Deactivated(object sender, EventArgs e)
        {
            SlideOutAndHide();
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                SlideOutAndHide();
            }
        }

        private void CapturesScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (e.Delta != 0)
            {
                CapturesScrollViewer.ScrollToHorizontalOffset(CapturesScrollViewer.HorizontalOffset - e.Delta);
                e.Handled = true;
            }
        }

        private void Card_MouseEnter(object sender, MouseEventArgs e)
        {
            _autoHideTimer.Stop();

            Grid cardGrid = sender as Grid;
            if (cardGrid != null)
            {
                Panel.SetZIndex(cardGrid, 50);

                FrameworkElement buttonsPanel = cardGrid.FindName("ActionButtonsPanel") as FrameworkElement;
                if (buttonsPanel != null) buttonsPanel.Visibility = Visibility.Visible;

                TransformGroup transformGroup = cardGrid.RenderTransform as TransformGroup;
                if (transformGroup != null && transformGroup.Children.Count >= 2)
                {
                    ScaleTransform scale = transformGroup.Children[0] as ScaleTransform;
                    RotateTransform rot = transformGroup.Children[1] as RotateTransform;

                    if (rot != null)
                    {
                        rot.BeginAnimation(RotateTransform.AngleProperty,
                            new DoubleAnimation(0, TimeSpan.FromMilliseconds(180))
                            {
                                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                            });
                    }

                    if (scale != null)
                    {
                        var anim = new DoubleAnimation(1.06, TimeSpan.FromMilliseconds(180))
                        {
                            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                        };
                        scale.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
                        scale.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
                    }
                }
            }
        }

        private void Card_MouseLeave(object sender, MouseEventArgs e)
        {
            Grid cardGrid = sender as Grid;
            if (cardGrid != null)
            {
                Panel.SetZIndex(cardGrid, 0);

                FrameworkElement buttonsPanel = cardGrid.FindName("ActionButtonsPanel") as FrameworkElement;
                if (buttonsPanel != null) buttonsPanel.Visibility = Visibility.Collapsed;

                CaptureItem item = cardGrid.DataContext as CaptureItem;
                double originalAngle = item != null ? item.TiltAngle : 0;

                TransformGroup transformGroup = cardGrid.RenderTransform as TransformGroup;
                if (transformGroup != null && transformGroup.Children.Count >= 2)
                {
                    ScaleTransform scale = transformGroup.Children[0] as ScaleTransform;
                    RotateTransform rot = transformGroup.Children[1] as RotateTransform;

                    if (rot != null)
                    {
                        rot.BeginAnimation(RotateTransform.AngleProperty,
                            new DoubleAnimation(originalAngle, TimeSpan.FromMilliseconds(280))
                            {
                                EasingFunction = new ElasticEase { EasingMode = EasingMode.EaseOut, Oscillations = 1, Springiness = 5 }
                            });
                    }

                    if (scale != null)
                    {
                        var anim = new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(180))
                        {
                            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                        };
                        scale.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
                        scale.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
                    }
                }
            }
        }

        private void Card_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            DependencyObject dep = e.OriginalSource as DependencyObject;
            if (dep != null && FindParent<Button>(dep) != null)
            {
                return;
            }

            _dragStartPoint = e.GetPosition(null);
            _isDragging = false;
        }

        private void Card_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (_isDragging) return;

            DependencyObject dep = e.OriginalSource as DependencyObject;
            if (dep != null && FindParent<Button>(dep) != null)
            {
                return;
            }

            Grid cardGrid = sender as Grid;
            if (cardGrid != null)
            {
                CaptureItem item = cardGrid.DataContext as CaptureItem;
                if (item != null)
                {
                    OpenEditor(item);
                }
            }
        }

        private void Card_MouseMove(object sender, MouseEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed && !_isDragging)
            {
                Point currentPos = e.GetPosition(null);
                Vector diff = _dragStartPoint - currentPos;

                if (Math.Abs(diff.X) > SystemParameters.MinimumHorizontalDragDistance ||
                    Math.Abs(diff.Y) > SystemParameters.MinimumVerticalDragDistance)
                {
                    Grid cardGrid = sender as Grid;
                    if (cardGrid != null)
                    {
                        CaptureItem item = cardGrid.DataContext as CaptureItem;
                        if (item != null && File.Exists(item.FilePath))
                        {
                            _isDragging = true;

                            DataObject data = new DataObject(DataFormats.FileDrop, new string[] { item.FilePath });
                            DragDropEffects result = DragDrop.DoDragDrop(cardGrid, data, DragDropEffects.Copy);

                            if (result != DragDropEffects.None && _settingsService.Current.RemoveOnDragDrop)
                            {
                                AnimateAndRemoveCard(cardGrid, item);
                            }

                            _isDragging = false;
                        }
                    }
                }
            }
        }

        private void EditButton_Click(object sender, RoutedEventArgs e)
        {
            Button btn = sender as Button;
            if (btn != null)
            {
                CaptureItem item = btn.Tag as CaptureItem;
                if (item != null)
                {
                    OpenEditor(item);
                }
            }
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Button btn = sender as Button;
            if (btn != null)
            {
                CaptureItem item = btn.Tag as CaptureItem;
                if (item != null)
                {
                    Grid cardGrid = FindParent<Grid>(btn);
                    // Subir hasta CardRoot si estamos dentro del grid interior
                    while (cardGrid != null && cardGrid.Name != "CardRoot")
                    {
                        cardGrid = FindParent<Grid>(cardGrid);
                    }
                    AnimateAndRemoveCard(cardGrid, item);
                }
            }
        }

        private void OpenEditor(CaptureItem item)
        {
            if (item == null || !File.Exists(item.FilePath)) return;

            _autoHideTimer.Stop();

            AnnotationEditorWindow editor = new AnnotationEditorWindow(item, _storageService, _settingsService);
            editor.Owner = this;
            editor.ShowDialog();

            int leaveSec = _settingsService.Current.AutoHideLeaveSeconds;
            if (leaveSec > 0)
            {
                _autoHideTimer.Interval = TimeSpan.FromSeconds(Math.Max(leaveSec, 4));
                _autoHideTimer.Start();
            }
        }

        private void AnimateAndRemoveCard(Grid cardGrid, CaptureItem item)
        {
            if (cardGrid != null)
            {
                TransformGroup transformGroup = cardGrid.RenderTransform as TransformGroup;
                TranslateTransform dropTransform = null;
                if (transformGroup != null && transformGroup.Children.Count >= 4)
                {
                    dropTransform = transformGroup.Children[3] as TranslateTransform;
                }

                DoubleAnimation dropAnim = new DoubleAnimation
                {
                    To = 130,
                    Duration = TimeSpan.FromMilliseconds(260),
                    EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn }
                };

                DoubleAnimation fadeAnim = new DoubleAnimation
                {
                    To = 0,
                    Duration = TimeSpan.FromMilliseconds(260)
                };

                fadeAnim.Completed += (s, ev) =>
                {
                    _storageService.RemoveFromClothesline(item);
                    if (_storageService.ActiveCaptures.Count == 0)
                    {
                        SlideOutAndHide();
                    }
                };

                if (dropTransform != null)
                {
                    dropTransform.BeginAnimation(TranslateTransform.YProperty, dropAnim);
                }
                cardGrid.BeginAnimation(UIElement.OpacityProperty, fadeAnim);
            }
            else
            {
                _storageService.RemoveFromClothesline(item);
            }
        }

        private static T FindParent<T>(DependencyObject child) where T : DependencyObject
        {
            DependencyObject parent = VisualTreeHelper.GetParent(child);
            while (parent != null && !(parent is T))
            {
                parent = VisualTreeHelper.GetParent(parent);
            }
            return parent as T;
        }

        private static T FindVisualChild<T>(DependencyObject parent, string name) where T : FrameworkElement
        {
            if (parent == null) return null;
            int count = VisualTreeHelper.GetChildrenCount(parent);
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(parent, i);
                T typed = child as T;
                if (typed != null && typed.Name == name)
                {
                    return typed;
                }
                T result = FindVisualChild<T>(child, name);
                if (result != null) return result;
            }
            return null;
        }
    }
}
