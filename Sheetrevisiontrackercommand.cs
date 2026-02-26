// Copyright 2026 Tangent Landscape Architecture
// Licensed under the Apache License, Version 2.0

using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace PdfExporter.Commands
{
    /// <summary>
    /// Sheet Revision Tracker — shows which sheets have changed since the last export.
    /// 
    /// How it works:
    ///   1. After each export, a snapshot of all sheet revisions/hashes is saved
    ///   2. When you open the tracker, it compares current state vs last snapshot
    ///   3. Changed sheets are highlighted so you know what to re-issue
    /// </summary>
    [Transaction(TransactionMode.ReadOnly)]
    public class SheetRevisionTrackerCommand : IExternalCommand
    {
        private const string SNAPSHOT_FOLDER = "TangentExporter";
        private const string SNAPSHOT_FILE = "sheet_snapshots.json";

        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                UIDocument uiDoc = commandData.Application.ActiveUIDocument;
                if (uiDoc?.Document == null)
                {
                    TaskDialog.Show("Revision Tracker", "Please open a project first.");
                    return Result.Cancelled;
                }

                Document doc = uiDoc.Document;

                // Get current sheet states
                var currentSheets = GetCurrentSheetStates(doc);

                // Load last snapshot
                string projectKey = GetProjectKey(doc);
                var lastSnapshot = LoadSnapshot(projectKey);

                // Compare
                var changes = CompareStates(currentSheets, lastSnapshot);

                // Show results dialog
                ShowTrackerDialog(doc, changes, projectKey);

                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                AppLogger.Error("Sheet Revision Tracker failed", ex);
                message = ex.Message;
                TaskDialog.Show("Error", $"Revision Tracker failed:\n\n{ex.Message}");
                return Result.Failed;
            }
        }

        #region Sheet State Collection

        private class SheetState
        {
            [JsonProperty("number")]
            public string Number { get; set; }

            [JsonProperty("name")]
            public string Name { get; set; }

            [JsonProperty("revision")]
            public string Revision { get; set; }

            [JsonProperty("revisionDate")]
            public string RevisionDate { get; set; }

            [JsonProperty("revisionDescription")]
            public string RevisionDescription { get; set; }

            [JsonProperty("drawnBy")]
            public string DrawnBy { get; set; }

            [JsonProperty("viewCount")]
            public int ViewCount { get; set; }

            /// <summary>
            /// Simple hash of sheet state to detect changes
            /// </summary>
            [JsonProperty("stateHash")]
            public string StateHash { get; set; }
        }

        private class SheetSnapshot
        {
            [JsonProperty("projectKey")]
            public string ProjectKey { get; set; }

            [JsonProperty("timestamp")]
            public DateTime Timestamp { get; set; }

            [JsonProperty("user")]
            public string User { get; set; }

            [JsonProperty("sheets")]
            public List<SheetState> Sheets { get; set; } = new List<SheetState>();
        }

        private enum ChangeType
        {
            Unchanged,
            Modified,
            NewSheet,
            Deleted
        }

        private class SheetChange
        {
            public string SheetNumber { get; set; }
            public string SheetName { get; set; }
            public ChangeType Change { get; set; }
            public string Details { get; set; }
            public string OldRevision { get; set; }
            public string NewRevision { get; set; }
        }

        private List<SheetState> GetCurrentSheetStates(Document doc)
        {
            var sheets = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewSheet))
                .Cast<ViewSheet>()
                .Where(s => s != null && !s.IsPlaceholder)
                .OrderBy(s => s.SheetNumber)
                .ToList();

            var states = new List<SheetState>();

            foreach (var sheet in sheets)
            {
                string revision = sheet.get_Parameter(BuiltInParameter.SHEET_CURRENT_REVISION)?.AsString() ?? "";
                string revDate = sheet.get_Parameter(BuiltInParameter.SHEET_CURRENT_REVISION_DATE)?.AsString() ?? "";
                string revDesc = sheet.get_Parameter(BuiltInParameter.SHEET_CURRENT_REVISION_DESCRIPTION)?.AsString() ?? "";
                string drawnBy = sheet.get_Parameter(BuiltInParameter.SHEET_DRAWN_BY)?.AsString() ?? "";

                // Count viewports on sheet
                int viewCount = 0;
                try
                {
                    viewCount = new FilteredElementCollector(doc, sheet.Id)
                        .OfClass(typeof(Viewport))
                        .GetElementCount();
                }
                catch { }

                var state = new SheetState
                {
                    Number = sheet.SheetNumber ?? "",
                    Name = sheet.Name ?? "",
                    Revision = revision,
                    RevisionDate = revDate,
                    RevisionDescription = revDesc,
                    DrawnBy = drawnBy,
                    ViewCount = viewCount
                };

                // Create a simple hash of the state
                state.StateHash = ComputeHash(state);

                states.Add(state);
            }

            return states;
        }

        private string ComputeHash(SheetState state)
        {
            string combined = $"{state.Number}|{state.Name}|{state.Revision}|{state.RevisionDate}|{state.RevisionDescription}|{state.DrawnBy}|{state.ViewCount}";
            // Simple hash — use GetHashCode for quick comparison
            return combined.GetHashCode().ToString("X8");
        }

        #endregion

        #region Snapshot Persistence

        private string GetSnapshotPath()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                SNAPSHOT_FOLDER, SNAPSHOT_FILE);
        }

        private string GetProjectKey(Document doc)
        {
            string path = doc.PathName ?? doc.Title ?? "Untitled";
            // Normalize path for consistent key
            return path.ToLowerInvariant().Replace("\\", "/").GetHashCode().ToString("X8");
        }

        private SheetSnapshot LoadSnapshot(string projectKey)
        {
            try
            {
                string path = GetSnapshotPath();
                if (!File.Exists(path)) return null;

                string json = File.ReadAllText(path);
                var allSnapshots = JsonConvert.DeserializeObject<Dictionary<string, SheetSnapshot>>(json);

                if (allSnapshots != null && allSnapshots.ContainsKey(projectKey))
                    return allSnapshots[projectKey];
            }
            catch (Exception ex)
            {
                AppLogger.Warn($"Could not load sheet snapshot: {ex.Message}");
            }

            return null;
        }

        /// <summary>
        /// Save current sheet state as snapshot (call after successful export)
        /// </summary>
        public static void SaveSnapshot(Document doc)
        {
            try
            {
                var tracker = new SheetRevisionTrackerCommand();
                var currentSheets = tracker.GetCurrentSheetStates(doc);
                string projectKey = tracker.GetProjectKey(doc);
                string path = tracker.GetSnapshotPath();

                // Load existing snapshots
                Dictionary<string, SheetSnapshot> allSnapshots;
                try
                {
                    if (File.Exists(path))
                    {
                        string json = File.ReadAllText(path);
                        allSnapshots = JsonConvert.DeserializeObject<Dictionary<string, SheetSnapshot>>(json)
                                       ?? new Dictionary<string, SheetSnapshot>();
                    }
                    else
                    {
                        allSnapshots = new Dictionary<string, SheetSnapshot>();
                    }
                }
                catch
                {
                    allSnapshots = new Dictionary<string, SheetSnapshot>();
                }

                // Save/update snapshot for this project
                allSnapshots[projectKey] = new SheetSnapshot
                {
                    ProjectKey = projectKey,
                    Timestamp = DateTime.Now,
                    User = Environment.UserName,
                    Sheets = currentSheets
                };

                string output = JsonConvert.SerializeObject(allSnapshots, Formatting.Indented);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, output);

                AppLogger.Info($"Sheet snapshot saved: {currentSheets.Count} sheets");
            }
            catch (Exception ex)
            {
                AppLogger.Error("Failed to save sheet snapshot", ex);
            }
        }

        #endregion

        #region Comparison

        private List<SheetChange> CompareStates(List<SheetState> current, SheetSnapshot lastSnapshot)
        {
            var changes = new List<SheetChange>();

            if (lastSnapshot == null || lastSnapshot.Sheets == null || lastSnapshot.Sheets.Count == 0)
            {
                // No previous snapshot — mark all as new
                foreach (var sheet in current)
                {
                    changes.Add(new SheetChange
                    {
                        SheetNumber = sheet.Number,
                        SheetName = sheet.Name,
                        Change = ChangeType.NewSheet,
                        Details = "No previous export snapshot found",
                        NewRevision = sheet.Revision
                    });
                }
                return changes;
            }

            var lastSheetMap = lastSnapshot.Sheets.ToDictionary(s => s.Number, s => s);

            // Check current sheets against last snapshot
            foreach (var sheet in current)
            {
                if (lastSheetMap.ContainsKey(sheet.Number))
                {
                    var lastState = lastSheetMap[sheet.Number];

                    if (sheet.StateHash != lastState.StateHash)
                    {
                        // Modified — figure out what changed
                        var details = new List<string>();
                        if (sheet.Revision != lastState.Revision)
                            details.Add($"Revision: {lastState.Revision} → {sheet.Revision}");
                        if (sheet.Name != lastState.Name)
                            details.Add($"Name changed");
                        if (sheet.RevisionDate != lastState.RevisionDate)
                            details.Add($"Rev date updated");
                        if (sheet.ViewCount != lastState.ViewCount)
                            details.Add($"Views: {lastState.ViewCount} → {sheet.ViewCount}");
                        if (sheet.DrawnBy != lastState.DrawnBy)
                            details.Add($"Drawn by changed");

                        if (details.Count == 0)
                            details.Add("Content modified");

                        changes.Add(new SheetChange
                        {
                            SheetNumber = sheet.Number,
                            SheetName = sheet.Name,
                            Change = ChangeType.Modified,
                            Details = string.Join(", ", details),
                            OldRevision = lastState.Revision,
                            NewRevision = sheet.Revision
                        });
                    }
                    else
                    {
                        changes.Add(new SheetChange
                        {
                            SheetNumber = sheet.Number,
                            SheetName = sheet.Name,
                            Change = ChangeType.Unchanged,
                            Details = "",
                            NewRevision = sheet.Revision
                        });
                    }

                    lastSheetMap.Remove(sheet.Number);
                }
                else
                {
                    // New sheet not in last snapshot
                    changes.Add(new SheetChange
                    {
                        SheetNumber = sheet.Number,
                        SheetName = sheet.Name,
                        Change = ChangeType.NewSheet,
                        Details = "New sheet added since last export",
                        NewRevision = sheet.Revision
                    });
                }
            }

            // Remaining in lastSheetMap = deleted sheets
            foreach (var deleted in lastSheetMap.Values)
            {
                changes.Add(new SheetChange
                {
                    SheetNumber = deleted.Number,
                    SheetName = deleted.Name,
                    Change = ChangeType.Deleted,
                    Details = "Sheet removed since last export",
                    OldRevision = deleted.Revision
                });
            }

            return changes;
        }

        #endregion

        #region Dialog

        private void ShowTrackerDialog(Document doc, List<SheetChange> changes, string projectKey)
        {
            int modified = changes.Count(c => c.Change == ChangeType.Modified);
            int newSheets = changes.Count(c => c.Change == ChangeType.NewSheet);
            int deleted = changes.Count(c => c.Change == ChangeType.Deleted);
            int unchanged = changes.Count(c => c.Change == ChangeType.Unchanged);

            var lastSnapshot = LoadSnapshot(projectKey);
            string lastExportInfo = lastSnapshot != null
                ? $"Last snapshot: {lastSnapshot.Timestamp:dd MMM yyyy HH:mm} by {lastSnapshot.User}"
                : "No previous export snapshot found.";

            // Build summary
            var summary = $"{lastExportInfo}\n\n";

            if (modified == 0 && newSheets == 0 && deleted == 0 && unchanged > 0)
            {
                summary += $"✅ All {unchanged} sheets are unchanged since last export.";
            }
            else
            {
                if (modified > 0) summary += $"🔴 {modified} sheet(s) MODIFIED\n";
                if (newSheets > 0) summary += $"🟡 {newSheets} sheet(s) NEW\n";
                if (deleted > 0) summary += $"⚫ {deleted} sheet(s) DELETED\n";
                if (unchanged > 0) summary += $"🟢 {unchanged} sheet(s) unchanged\n";
            }

            // Show changed sheets detail
            var changedSheets = changes.Where(c => c.Change != ChangeType.Unchanged).ToList();
            if (changedSheets.Count > 0)
            {
                summary += "\n── Changed Sheets ──\n";
                foreach (var c in changedSheets.OrderBy(c => c.SheetNumber))
                {
                    string icon = c.Change == ChangeType.Modified ? "🔴" :
                                  c.Change == ChangeType.NewSheet ? "🟡" : "⚫";
                    summary += $"\n{icon} {c.SheetNumber} — {c.SheetName}";
                    if (!string.IsNullOrEmpty(c.Details))
                        summary += $"\n    {c.Details}";
                }
            }

            var td = new TaskDialog("Sheet Revision Tracker")
            {
                MainInstruction = modified + newSheets > 0
                    ? $"{modified + newSheets} sheet(s) need re-issuing"
                    : "All sheets up to date!",
                MainContent = summary,
                MainIcon = modified + newSheets > 0 ? TaskDialogIcon.TaskDialogIconWarning : TaskDialogIcon.TaskDialogIconNone,
                CommonButtons = TaskDialogCommonButtons.Ok,
                FooterText = "Tip: Snapshot is saved automatically after each TLA export."
            };

            td.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, "Save snapshot now",
                "Mark current state as baseline for future comparisons");

            var result = td.Show();

            if (result == TaskDialogResult.CommandLink1)
            {
                SaveSnapshot(doc);
                TaskDialog.Show("Revision Tracker", "Snapshot saved! Future comparisons will use this as the baseline.");
            }
        }

        #endregion
    }
}