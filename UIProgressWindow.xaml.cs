using System;
using System.Diagnostics;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace PdfExporter.UI
{
    public partial class ProgressWindow : Window
    {
        // Progress tracking for each type
        private int _totalPdf = 0, _currentPdf = 0;
        private int _totalDwg = 0, _currentDwg = 0;
        private int _totalNwc = 0, _currentNwc = 0;
        private int _totalIfc = 0, _currentIfc = 0;
        
        // Timing
        private DispatcherTimer _elapsedTimer;
        private Stopwatch _stopwatch;
        
        // Abort handling
        private CancellationTokenSource _cancellationTokenSource;
        private bool _isAborted = false;
        private bool _isCompleted = false;
        
        // Progress bar max widths
        private double _overallMaxWidth = 490;
        private double _sectionMaxWidth = 380;
        
        /// <summary>
        /// Gets whether the export was aborted
        /// </summary>
        public bool IsAborted => _isAborted;
        
        /// <summary>
        /// Gets the cancellation token for abort support
        /// </summary>
        public CancellationToken CancellationToken => _cancellationTokenSource?.Token ?? CancellationToken.None;
        
        /// <summary>
        /// Event raised when abort is requested
        /// </summary>
        public event EventHandler AbortRequested;

        public ProgressWindow()
        {
            InitializeComponent();
            
            _stopwatch = new Stopwatch();
            _cancellationTokenSource = new CancellationTokenSource();
            
            _elapsedTimer = new DispatcherTimer();
            _elapsedTimer.Interval = TimeSpan.FromSeconds(1);
            _elapsedTimer.Tick += (s, e) => UpdateElapsedTime();
            
            this.MouseLeftButtonDown += (s, e) => { try { this.DragMove(); } catch { } };
            
            this.Loaded += (s, e) =>
            {
                // Get actual widths
                if (ProgressFill.Parent is FrameworkElement parent)
                    _overallMaxWidth = parent.ActualWidth;
                if (PdfProgressFill.Parent is FrameworkElement pdfParent)
                    _sectionMaxWidth = pdfParent.ActualWidth;
                
                _stopwatch.Start();
                _elapsedTimer.Start();
                
                try { ThemeManager.ApplyTheme(this); } catch { }
            };
            
            this.Closed += (s, e) =>
            {
                _elapsedTimer?.Stop();
                _stopwatch?.Stop();
            };
        }

        private void UpdateElapsedTime()
        {
            var elapsed = _stopwatch.Elapsed;
            TxtElapsed.Text = $"{elapsed.Minutes:D2}:{elapsed.Seconds:D2}";
            UpdateTimeRemaining();
        }

        #region Initialize Methods

        /// <summary>
        /// Initialize with counts for all export types
        /// </summary>
        public void Initialize(int pdfCount = 0, int dwgCount = 0, int nwcCount = 0, int ifcCount = 0)
        {
            _totalPdf = pdfCount; _currentPdf = 0;
            _totalDwg = dwgCount; _currentDwg = 0;
            _totalNwc = nwcCount; _currentNwc = 0;
            _totalIfc = ifcCount; _currentIfc = 0;
            
            Dispatcher.Invoke(() =>
            {
                int total = pdfCount + dwgCount + nwcCount + ifcCount;
                TxtCount.Text = $"0 / {total} files";
                TxtTitle.Text = $"Exporting {total} files...";
                
                // Show/hide sections based on counts
                PdfSection.Visibility = pdfCount > 0 ? Visibility.Visible : Visibility.Collapsed;
                DwgSection.Visibility = dwgCount > 0 ? Visibility.Visible : Visibility.Collapsed;
                NwcSection.Visibility = nwcCount > 0 ? Visibility.Visible : Visibility.Collapsed;
                IfcSection.Visibility = ifcCount > 0 ? Visibility.Visible : Visibility.Collapsed;
                
                // Initialize section texts
                if (pdfCount > 0) { TxtPdfPercent.Text = "0"; TxtPdfCount.Text = $"0 / {pdfCount}"; }
                if (dwgCount > 0) { TxtDwgPercent.Text = "0"; TxtDwgCount.Text = $"0 / {dwgCount}"; }
                if (nwcCount > 0) { TxtNwcPercent.Text = "0"; TxtNwcCount.Text = $"0 / {nwcCount}"; }
                if (ifcCount > 0) { TxtIfcPercent.Text = "0"; TxtIfcCount.Text = $"0 / {ifcCount}"; }
            });
        }

        /// <summary>
        /// Legacy initialize for backward compatibility
        /// </summary>
        public void Initialize(int total, string exportType)
        {
            switch (exportType?.ToUpper())
            {
                case "PDF": Initialize(total, 0, 0, 0); break;
                case "DWG": Initialize(0, total, 0, 0); break;
                case "NWC": Initialize(0, 0, total, 0); break;
                case "IFC": Initialize(0, 0, 0, total); break;
                default: Initialize(total, 0, 0, 0); break;
            }
        }

        #endregion

        #region Update Progress Methods

        /// <summary>
        /// Update PDF export progress
        /// </summary>
        public void UpdatePdfProgress(int completed, string currentFileName = null)
        {
            if (_isAborted) return;
            _currentPdf = completed;
            
            Dispatcher.Invoke(() =>
            {
                if (_totalPdf > 0)
                {
                    double percent = (double)completed / _totalPdf * 100;
                    TxtPdfPercent.Text = $"{percent:F0}";
                    TxtPdfCount.Text = $"{completed} / {_totalPdf}";
                    AnimateProgress(PdfProgressFill, _sectionMaxWidth * (percent / 100.0));
                }
                if (!string.IsNullOrEmpty(currentFileName))
                    TxtStatus.Text = currentFileName;
                UpdateOverallProgress();
            }, DispatcherPriority.Render);
            DoEvents();
        }

        /// <summary>
        /// Update DWG export progress
        /// </summary>
        public void UpdateDwgProgress(int completed, string currentFileName = null)
        {
            if (_isAborted) return;
            _currentDwg = completed;
            
            Dispatcher.Invoke(() =>
            {
                if (_totalDwg > 0)
                {
                    double percent = (double)completed / _totalDwg * 100;
                    TxtDwgPercent.Text = $"{percent:F0}";
                    TxtDwgCount.Text = $"{completed} / {_totalDwg}";
                    AnimateProgress(DwgProgressFill, _sectionMaxWidth * (percent / 100.0));
                }
                if (!string.IsNullOrEmpty(currentFileName))
                    TxtStatus.Text = currentFileName;
                UpdateOverallProgress();
            }, DispatcherPriority.Render);
            DoEvents();
        }

        /// <summary>
        /// Update NWC export progress
        /// </summary>
        public void UpdateNwcProgress(int completed, string currentFileName = null)
        {
            if (_isAborted) return;
            _currentNwc = completed;
            
            Dispatcher.Invoke(() =>
            {
                if (_totalNwc > 0)
                {
                    double percent = (double)completed / _totalNwc * 100;
                    TxtNwcPercent.Text = $"{percent:F0}";
                    TxtNwcCount.Text = $"{completed} / {_totalNwc}";
                    AnimateProgress(NwcProgressFill, _sectionMaxWidth * (percent / 100.0));
                }
                if (!string.IsNullOrEmpty(currentFileName))
                    TxtStatus.Text = currentFileName;
                UpdateOverallProgress();
            }, DispatcherPriority.Render);
            DoEvents();
        }

        /// <summary>
        /// Update IFC export progress
        /// </summary>
        public void UpdateIfcProgress(int completed, string currentFileName = null)
        {
            if (_isAborted) return;
            _currentIfc = completed;
            
            Dispatcher.Invoke(() =>
            {
                if (_totalIfc > 0)
                {
                    double percent = (double)completed / _totalIfc * 100;
                    TxtIfcPercent.Text = $"{percent:F0}";
                    TxtIfcCount.Text = $"{completed} / {_totalIfc}";
                    AnimateProgress(IfcProgressFill, _sectionMaxWidth * (percent / 100.0));
                }
                if (!string.IsNullOrEmpty(currentFileName))
                    TxtStatus.Text = currentFileName;
                UpdateOverallProgress();
            }, DispatcherPriority.Render);
            DoEvents();
        }

        /// <summary>
        /// Legacy update method for backward compatibility
        /// </summary>
        public void UpdateProgress(int current, int total, string message)
        {
            // Determine active type
            if (_totalPdf > 0 && _totalDwg == 0 && _totalNwc == 0 && _totalIfc == 0)
            {
                _totalPdf = total;
                UpdatePdfProgress(current, message);
            }
            else if (_totalDwg > 0 && _totalPdf == 0 && _totalNwc == 0 && _totalIfc == 0)
            {
                _totalDwg = total;
                UpdateDwgProgress(current, message);
            }
            else if (_totalNwc > 0 && _totalPdf == 0 && _totalDwg == 0 && _totalIfc == 0)
            {
                _totalNwc = total;
                UpdateNwcProgress(current, message);
            }
            else if (_totalIfc > 0 && _totalPdf == 0 && _totalDwg == 0 && _totalNwc == 0)
            {
                _totalIfc = total;
                UpdateIfcProgress(current, message);
            }
            else
            {
                // Multiple types - update overall only
                Dispatcher.Invoke(() =>
                {
                    double percent = total > 0 ? (double)current / total * 100 : 0;
                    TxtPercent.Text = $"{percent:F0}";
                    TxtCount.Text = $"{current} / {total} files";
                    TxtStatus.Text = message ?? "";
                    AnimateProgress(ProgressFill, _overallMaxWidth * (percent / 100.0));
                }, DispatcherPriority.Render);
                DoEvents();
            }
        }

        private void UpdateOverallProgress()
        {
            int total = _totalPdf + _totalDwg + _totalNwc + _totalIfc;
            int completed = _currentPdf + _currentDwg + _currentNwc + _currentIfc;
            
            if (total > 0)
            {
                double percent = (double)completed / total * 100;
                TxtPercent.Text = $"{percent:F0}";
                TxtCount.Text = $"{completed} / {total} files";
                AnimateProgress(ProgressFill, _overallMaxWidth * (percent / 100.0));
            }
        }

        private void AnimateProgress(FrameworkElement element, double targetWidth)
        {
            if (targetWidth < 0) targetWidth = 0;
            var animation = new DoubleAnimation
            {
                To = targetWidth,
                Duration = TimeSpan.FromMilliseconds(200),
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            element.BeginAnimation(WidthProperty, animation);
        }

        private void UpdateTimeRemaining()
        {
            try
            {
                int total = _totalPdf + _totalDwg + _totalNwc + _totalIfc;
                int completed = _currentPdf + _currentDwg + _currentNwc + _currentIfc;
                
                if (completed > 0 && completed < total)
                {
                    var elapsed = _stopwatch.Elapsed;
                    var avgTime = elapsed.TotalSeconds / completed;
                    var remaining = TimeSpan.FromSeconds(avgTime * (total - completed));
                    TxtTimeRemaining.Text = remaining.TotalMinutes >= 1 
                        ? $"{remaining.Minutes:D2}:{remaining.Seconds:D2}" 
                        : $"00:{remaining.Seconds:D2}";
                }
                else if (completed >= total && total > 0)
                {
                    TxtTimeRemaining.Text = "00:00";
                }
            }
            catch { TxtTimeRemaining.Text = "--:--"; }
        }

        #endregion

        #region Public Methods

        public void SetTitle(string title)
        {
            Dispatcher.Invoke(() => TxtTitle.Text = title ?? "Exporting...");
        }

        public void SetCurrentItem(string itemName)
        {
            Dispatcher.Invoke(() => TxtStatus.Text = itemName ?? "");
        }

        public void Complete(string message = "Export completed!")
        {
            _isCompleted = true;
            _elapsedTimer?.Stop();
            _stopwatch?.Stop();
            
            Dispatcher.Invoke(() =>
            {
                TxtTitle.Text = message;
                TxtStatus.Text = "All files exported successfully";
                TxtPercent.Text = "100";
                TxtTimeRemaining.Text = "00:00";
                
                // Fill all visible progress bars
                ProgressFill.Width = _overallMaxWidth;
                if (_totalPdf > 0) { PdfProgressFill.Width = _sectionMaxWidth; TxtPdfPercent.Text = "100"; }
                if (_totalDwg > 0) { DwgProgressFill.Width = _sectionMaxWidth; TxtDwgPercent.Text = "100"; }
                if (_totalNwc > 0) { NwcProgressFill.Width = _sectionMaxWidth; TxtNwcPercent.Text = "100"; }
                if (_totalIfc > 0) { IfcProgressFill.Width = _sectionMaxWidth; TxtIfcPercent.Text = "100"; }
                
                BtnAbort.Content = "✓  Close";
                BtnAbort.Background = new SolidColorBrush(Color.FromRgb(40, 167, 69));
            }, DispatcherPriority.Render);
        }

        #endregion

        #region Event Handlers

        private void BtnAbort_Click(object sender, RoutedEventArgs e)
        {
            if (_isCompleted) { this.Close(); return; }
            
            var result = MessageBox.Show(
                "Are you sure you want to abort the export?\n\nFiles already exported will be kept.",
                "Abort Export", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            
            if (result == MessageBoxResult.Yes)
            {
                _isAborted = true;
                _cancellationTokenSource?.Cancel();
                
                Dispatcher.Invoke(() =>
                {
                    TxtTitle.Text = "Aborting export...";
                    TxtStatus.Text = "Cancelling...";
                    BtnAbort.IsEnabled = false;
                    BtnAbort.Content = "Aborting...";
                });
                
                AbortRequested?.Invoke(this, EventArgs.Empty);
            }
        }

        #endregion

        private void DoEvents()
        {
            try { Dispatcher.Invoke(() => { }, DispatcherPriority.Background); } catch { }
        }
    }
}
