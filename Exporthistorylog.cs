// Copyright 2026 Tangent Landscape Architecture
// Licensed under the Apache License, Version 2.0

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using Newtonsoft.Json;

namespace PdfExporter
{
    /// <summary>
    /// Export History Log — tracks every export operation.
    /// Stores a JSON log file next to the export output folder so the
    /// team can see who exported what, when, and which formats.
    /// 
    /// Usage:
    ///   ExportHistoryLog.Record(doc, outputFolder, exportedSheets, formats, duration);
    ///   var history = ExportHistoryLog.Load(outputFolder);
    /// </summary>
    public static class ExportHistoryLog
    {
        private const string LOG_FILENAME = "_TLA_Export_History.json";

        /// <summary>
        /// Record an export operation to the history log
        /// </summary>
        public static void Record(
            Document doc,
            string outputFolder,
            IList<ViewSheet> exportedSheets,
            ExportFormats formats,
            TimeSpan duration,
            int pdfCount = 0,
            int dwgCount = 0,
            int nwcCount = 0,
            int ifcCount = 0,
            string errors = null)
        {
            try
            {
                var entry = new ExportLogEntry
                {
                    Timestamp = DateTime.Now,
                    TimestampUtc = DateTime.UtcNow,
                    User = Environment.UserName,
                    UserDisplayName = GetDisplayName(),
                    MachineName = Environment.MachineName,
                    ProjectName = GetProjectName(doc),
                    ProjectPath = doc?.PathName ?? "",
                    RevitVersion = doc?.Application?.VersionName ?? "",
                    ExporterVersion = TLAUpdater.CurrentVersion,
                    OutputFolder = outputFolder,
                    DurationSeconds = Math.Round(duration.TotalSeconds, 1),
                    Formats = new ExportFormatCounts
                    {
                        Pdf = formats.HasFlag(ExportFormats.PDF) ? pdfCount : 0,
                        Dwg = formats.HasFlag(ExportFormats.DWG) ? dwgCount : 0,
                        Nwc = formats.HasFlag(ExportFormats.NWC) ? nwcCount : 0,
                        Ifc = formats.HasFlag(ExportFormats.IFC) ? ifcCount : 0
                    },
                    TotalFiles = pdfCount + dwgCount + nwcCount + ifcCount,
                    Sheets = exportedSheets?.Select(s => new ExportedSheetInfo
                    {
                        Number = s.SheetNumber,
                        Name = s.Name,
                        Revision = s.get_Parameter(BuiltInParameter.SHEET_CURRENT_REVISION)?.AsString() ?? ""
                    }).ToList() ?? new List<ExportedSheetInfo>(),
                    HasErrors = !string.IsNullOrWhiteSpace(errors),
                    ErrorSummary = TruncateErrors(errors)
                };

                // Load existing log
                string logPath = GetLogPath(outputFolder);
                var log = LoadLog(logPath);
                log.Add(entry);

                // Save updated log
                string json = JsonConvert.SerializeObject(log, Formatting.Indented, new JsonSerializerSettings
                {
                    DateFormatString = "yyyy-MM-dd HH:mm:ss"
                });

                Directory.CreateDirectory(Path.GetDirectoryName(logPath));
                File.WriteAllText(logPath, json);

                AppLogger.Info($"Export history recorded: {entry.TotalFiles} files to {outputFolder}");
            }
            catch (Exception ex)
            {
                AppLogger.Error("Failed to record export history", ex);
                // Never fail the export because of logging
            }
        }

        /// <summary>
        /// Load export history for a given output folder
        /// </summary>
        public static List<ExportLogEntry> Load(string outputFolder)
        {
            string logPath = GetLogPath(outputFolder);
            return LoadLog(logPath);
        }

        /// <summary>
        /// Get a summary of the last export for a folder
        /// </summary>
        public static string GetLastExportSummary(string outputFolder)
        {
            var log = Load(outputFolder);
            if (log.Count == 0) return "No previous exports found.";

            var last = log.Last();
            return $"Last export: {last.Timestamp:dd MMM yyyy HH:mm} by {last.UserDisplayName}\n" +
                   $"Files: {last.TotalFiles} ({last.Formats})\n" +
                   $"Duration: {last.DurationSeconds}s";
        }

        /// <summary>
        /// Get all unique users who have exported to this folder
        /// </summary>
        public static List<string> GetExportUsers(string outputFolder)
        {
            return Load(outputFolder)
                .Select(e => e.UserDisplayName)
                .Distinct()
                .OrderBy(n => n)
                .ToList();
        }

        #region Private

        private static string GetLogPath(string outputFolder)
        {
            return Path.Combine(outputFolder, LOG_FILENAME);
        }

        private static List<ExportLogEntry> LoadLog(string logPath)
        {
            try
            {
                if (File.Exists(logPath))
                {
                    string json = File.ReadAllText(logPath);
                    var log = JsonConvert.DeserializeObject<List<ExportLogEntry>>(json);
                    return log ?? new List<ExportLogEntry>();
                }
            }
            catch (Exception ex)
            {
                AppLogger.Warn($"Could not read export history: {ex.Message}");
            }

            return new List<ExportLogEntry>();
        }

        private static string GetProjectName(Document doc)
        {
            if (doc == null) return "";
            var title = doc.Title ?? "";
            if (title.EndsWith(".rvt", StringComparison.OrdinalIgnoreCase))
                title = title.Substring(0, title.Length - 4);
            if (title.EndsWith("_detached", StringComparison.OrdinalIgnoreCase))
                title = title.Substring(0, title.Length - 9);
            return title;
        }

        private static string GetDisplayName()
        {
            var userName = Environment.UserName;
            if (userName.Contains("."))
            {
                var parts = userName.Split('.');
                return string.Join(" ", parts.Select(p =>
                    char.ToUpper(p[0]) + (p.Length > 1 ? p.Substring(1).ToLower() : "")));
            }
            return userName;
        }

        private static string TruncateErrors(string errors)
        {
            if (string.IsNullOrWhiteSpace(errors)) return null;
            return errors.Length > 500 ? errors.Substring(0, 500) + "..." : errors;
        }

        #endregion

        #region Data Models

        public class ExportLogEntry
        {
            [JsonProperty("timestamp")]
            public DateTime Timestamp { get; set; }

            [JsonProperty("timestampUtc")]
            public DateTime TimestampUtc { get; set; }

            [JsonProperty("user")]
            public string User { get; set; }

            [JsonProperty("userDisplayName")]
            public string UserDisplayName { get; set; }

            [JsonProperty("machineName")]
            public string MachineName { get; set; }

            [JsonProperty("projectName")]
            public string ProjectName { get; set; }

            [JsonProperty("projectPath")]
            public string ProjectPath { get; set; }

            [JsonProperty("revitVersion")]
            public string RevitVersion { get; set; }

            [JsonProperty("exporterVersion")]
            public string ExporterVersion { get; set; }

            [JsonProperty("outputFolder")]
            public string OutputFolder { get; set; }

            [JsonProperty("durationSeconds")]
            public double DurationSeconds { get; set; }

            [JsonProperty("formats")]
            public ExportFormatCounts Formats { get; set; }

            [JsonProperty("totalFiles")]
            public int TotalFiles { get; set; }

            [JsonProperty("sheets")]
            public List<ExportedSheetInfo> Sheets { get; set; }

            [JsonProperty("hasErrors")]
            public bool HasErrors { get; set; }

            [JsonProperty("errorSummary")]
            public string ErrorSummary { get; set; }
        }

        public class ExportFormatCounts
        {
            [JsonProperty("pdf")]
            public int Pdf { get; set; }

            [JsonProperty("dwg")]
            public int Dwg { get; set; }

            [JsonProperty("nwc")]
            public int Nwc { get; set; }

            [JsonProperty("ifc")]
            public int Ifc { get; set; }

            public override string ToString()
            {
                var parts = new List<string>();
                if (Pdf > 0) parts.Add($"{Pdf} PDF");
                if (Dwg > 0) parts.Add($"{Dwg} DWG");
                if (Nwc > 0) parts.Add($"{Nwc} NWC");
                if (Ifc > 0) parts.Add($"{Ifc} IFC");
                return string.Join(", ", parts);
            }
        }

        public class ExportedSheetInfo
        {
            [JsonProperty("number")]
            public string Number { get; set; }

            [JsonProperty("name")]
            public string Name { get; set; }

            [JsonProperty("revision")]
            public string Revision { get; set; }
        }

        #endregion
    }

    /// <summary>
    /// Flags for export formats
    /// </summary>
    [Flags]
    public enum ExportFormats
    {
        None = 0,
        PDF = 1,
        DWG = 2,
        NWC = 4,
        IFC = 8
    }
}
