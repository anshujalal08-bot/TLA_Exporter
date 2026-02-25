using System;
using System.Windows;
using System.IO;
using System.Windows.Threading;

namespace PdfExporter.App
{
    public partial class SplashScreen : Window
    {
        private DispatcherTimer _closeTimer;

        public SplashScreen(string videoPath)
        {
            InitializeComponent();

            // Set up a fallback timer to close window if video doesn't play
            _closeTimer = new DispatcherTimer();
            _closeTimer.Interval = TimeSpan.FromSeconds(5);
            _closeTimer.Tick += (s, e) => SafeClose();

            this.Loaded += (s, e) =>
            {
                try
                {
                    if (!string.IsNullOrEmpty(videoPath) && File.Exists(videoPath))
                    {
                        videoPlayer.Source = new Uri(videoPath, UriKind.Absolute);
                        videoPlayer.Play();
                        _closeTimer.Start();
                    }
                    else
                    {
                        // Video not found, close after a brief moment
                        SafeClose();
                    }
                }
                catch
                {
                    SafeClose();
                }
            };
        }

        private void VideoPlayer_MediaEnded(object sender, RoutedEventArgs e)
        {
            _closeTimer?.Stop();
            SafeClose();
        }

        private void VideoPlayer_MediaFailed(object sender, ExceptionRoutedEventArgs e)
        {
            _closeTimer?.Stop();
            SafeClose();
        }

        private void SafeClose()
        {
            try
            {
                _closeTimer?.Stop();
                if (this.IsLoaded && this.IsVisible)
                {
                    this.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        try { this.Close(); } catch { }
                    }));
                }
            }
            catch { }
        }
    }
}