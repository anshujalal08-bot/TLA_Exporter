// Copyright 2026 Tangent Landscape Architecture
// Licensed under the Apache License, Version 2.0

using System;
using System.IO;

namespace PdfExporter
{
    /// <summary>
    /// Simple file-based logger for TLA Exporter.
    /// Writes to %AppData%\TangentExporter\logs\
    /// </summary>
    public static class AppLogger
    {
        private static readonly object _lock = new object();
        private static readonly string LogFolder;
        private static readonly string LogFile;

        static AppLogger()
        {
            LogFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "TangentExporter", "logs");

            LogFile = Path.Combine(LogFolder, $"tla_exporter_{DateTime.Now:yyyy-MM-dd}.log");
        }

        public static void Info(string message)
        {
            Write("INFO", message);
        }

        public static void Warn(string message)
        {
            Write("WARN", message);
        }

        public static void Error(string message, Exception ex = null)
        {
            if (ex != null)
                Write("ERROR", $"{message} | {ex.GetType().Name}: {ex.Message}\n  StackTrace: {ex.StackTrace}");
            else
                Write("ERROR", message);
        }

        public static void Debug(string message)
        {
#if DEBUG
            Write("DEBUG", message);
#endif
        }

        private static void Write(string level, string message)
        {
            try
            {
                lock (_lock)
                {
                    Directory.CreateDirectory(LogFolder);

                    // Clean old logs (keep last 7 days)
                    CleanOldLogs();

                    string line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{level}] {message}";
                    File.AppendAllText(LogFile, line + Environment.NewLine);
                }
            }
            catch
            {
                // Never crash because of logging
            }
        }

        private static DateTime _lastCleanup = DateTime.MinValue;

        private static void CleanOldLogs()
        {
            // Only clean once per day
            if ((DateTime.Now - _lastCleanup).TotalHours < 24) return;
            _lastCleanup = DateTime.Now;

            try
            {
                var logDir = new DirectoryInfo(LogFolder);
                if (!logDir.Exists) return;

                foreach (var file in logDir.GetFiles("tla_exporter_*.log"))
                {
                    if (file.CreationTime < DateTime.Now.AddDays(-7))
                    {
                        try { file.Delete(); } catch { }
                    }
                }
            }
            catch { }
        }

        /// <summary>
        /// Get path to log folder (for showing user)
        /// </summary>
        public static string GetLogFolder() => LogFolder;
    }
}
