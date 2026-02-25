using System;
using System.Windows.Threading;

namespace PdfExporter.Utils
{
    internal class DebounceDispatcher
    {
        private DispatcherTimer _timer;

        public void Debounce(int milliseconds, Action action)
        {
            if (_timer == null)
            {
                _timer = new DispatcherTimer();
                _timer.Tick += (s, e) =>
                {
                    _timer.Stop();
                    action();
                };
            }
            _timer.Interval = TimeSpan.FromMilliseconds(milliseconds);
            _timer.Stop();
            _timer.Start();
        }
    }
}