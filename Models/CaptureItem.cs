using System;
using System.ComponentModel;
using System.IO;
using System.Windows.Media.Imaging;

namespace SnapLine.Models
{
    public class CaptureItem : INotifyPropertyChanged
    {
        private static readonly Random _random = new Random();

        public string Id { get; set; }
        public string FilePath { get; set; }
        public DateTime Timestamp { get; set; }

        // Factor aleatorio entre -1.0 y +1.0 para que el angulo sea escalable con los ajustes
        public double TiltFactor { get; private set; }

        // Desfase vertical organico sutil (0 a 5 px) para variar la altura de colgado
        public double HangOffset { get; private set; }

        private double _tiltAngle;
        public double TiltAngle
        {
            get { return _tiltAngle; }
            set
            {
                if (Math.Abs(_tiltAngle - value) > 0.001)
                {
                    _tiltAngle = value;
                    OnPropertyChanged("TiltAngle");
                }
            }
        }

        private BitmapSource _thumbnail;
        public BitmapSource Thumbnail
        {
            get { return _thumbnail; }
            set
            {
                if (_thumbnail != value)
                {
                    _thumbnail = value;
                    OnPropertyChanged("Thumbnail");
                }
            }
        }

        private bool _isVisibleOnLine = true;
        public bool IsVisibleOnLine
        {
            get { return _isVisibleOnLine; }
            set
            {
                if (_isVisibleOnLine != value)
                {
                    _isVisibleOnLine = value;
                    OnPropertyChanged("IsVisibleOnLine");
                }
            }
        }

        public CaptureItem() : this(3.2)
        {
        }

        public CaptureItem(double maxTiltAngle)
        {
            Id = Guid.NewGuid().ToString("N");
            Timestamp = DateTime.Now;
            TiltFactor = (_random.NextDouble() * 2.0) - 1.0;
            HangOffset = _random.NextDouble() * 4.5;
            TiltAngle = TiltFactor * maxTiltAngle;
        }

        public CaptureItem(string filePath, double maxTiltAngle = 3.2) : this(maxTiltAngle)
        {
            FilePath = filePath;
            if (File.Exists(filePath))
            {
                try
                {
                    Timestamp = File.GetLastWriteTime(filePath);
                }
                catch
                {
                }
            }
            LoadThumbnail();
        }

        public void ApplyMaxTilt(double maxTiltAngle)
        {
            TiltAngle = TiltFactor * maxTiltAngle;
        }

        public void LoadThumbnail()
        {
            if (File.Exists(FilePath))
            {
                try
                {
                    byte[] bytes = File.ReadAllBytes(FilePath);
                    using (var ms = new MemoryStream(bytes))
                    {
                        var bmp = new BitmapImage();
                        bmp.BeginInit();
                        bmp.CacheOption = BitmapCacheOption.OnLoad;
                        bmp.StreamSource = ms;
                        bmp.EndInit();
                        bmp.Freeze();
                        Thumbnail = bmp;
                    }
                }
                catch
                {
                    // Ignorar error si el archivo esta en proceso de escritura
                }
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
        protected virtual void OnPropertyChanged(string propertyName)
        {
            var handler = PropertyChanged;
            if (handler != null)
            {
                handler(this, new PropertyChangedEventArgs(propertyName));
            }
        }
    }
}
