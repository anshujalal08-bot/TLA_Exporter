// Copyright 2026 Tangent Landscape Architecture
// Licensed under the Apache License, Version 2.0

using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;
using System.IO;
using System.Linq;

namespace PdfExporter.Commands
{
    /// <summary>
    /// Quick Backup — one-click backup of the current .rvt file
    /// to a dated subfolder before major exports or changes.
    /// 
    /// Creates: [Project Folder]\_Backups\ProjectName_2026-02-25_114700.rvt
    /// 
    /// Features:
    ///   - Syncs to central first (if workshared)
    ///   - Creates timestamped backup
    ///   - Auto-cleans old backups (configurable retention)
    ///   - Shows file size and backup count
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class QuickBackupCommand : IExternalCommand
    {
        private const int MAX_BACKUPS = 20;
        private const string BACKUP_FOLDER_NAME = "_Backups";

        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                UIDocument uiDoc = commandData.Application.ActiveUIDocument;
                if (uiDoc?.Document == null)
                {
                    TaskDialog.Show("Quick Backup", "Please open a project first.");
                    return Result.Cancelled;
                }

                Document doc = uiDoc.Document;

                // Check if document has been saved
                if (string.IsNullOrEmpty(doc.PathName))
                {
                    TaskDialog.Show("Quick Backup",
                        "The project hasn't been saved yet.\nPlease save the project first, then try backup.");
                    return Result.Cancelled;
                }

                string projectPath = doc.PathName;
                string projectFolder = Path.GetDirectoryName(projectPath);
                string projectName = Path.GetFileNameWithoutExtension(projectPath);

                // Create backup folder
                string backupFolder = Path.Combine(projectFolder, BACKUP_FOLDER_NAME);
                Directory.CreateDirectory(backupFolder);

                // Generate backup filename with timestamp
                string timestamp = DateTime.Now.ToString("yyyy-MM-dd_HHmmss");
                string backupFileName = $"{projectName}_{timestamp}.rvt";
                string backupPath = Path.Combine(backupFolder, backupFileName);

                // Check if workshared — offer to sync first
                bool isWorkshared = doc.IsWorkshared;
                if (isWorkshared)
                {
                    var syncDialog = new TaskDialog("Quick Backup")
                    {
                        MainInstruction = "Sync before backup?",
                        MainContent = "This is a workshared project. Would you like to synchronize with central before creating the backup?",
                        CommonButtons = TaskDialogCommonButtons.None
                    };
                    syncDialog.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, "Sync and Backup",
                        "Synchronize to central, then create backup");
                    syncDialog.AddCommandLink(TaskDialogCommandLinkId.CommandLink2, "Backup Only",
                        "Create backup of current local state without syncing");
                    syncDialog.AddCommandLink(TaskDialogCommandLinkId.CommandLink3, "Cancel");

                    var syncResult = syncDialog.Show();

                    if (syncResult == TaskDialogResult.CommandLink3)
                        return Result.Cancelled;

                    if (syncResult == TaskDialogResult.CommandLink1)
                    {
                        // Sync to central first
                        try
                        {
                            var syncOptions = new SynchronizeWithCentralOptions();
                            var relinquish = new RelinquishOptions(true);
                            relinquish.StandardWorksets = true;
                            relinquish.ViewWorksets = true;
                            relinquish.FamilyWorksets = true;
                            relinquish.UserWorksets = true;
                            relinquish.CheckedOutElements = true;
                            syncOptions.SetRelinquishOptions(relinquish);
                            syncOptions.Comment = $"Auto-sync before TLA backup ({timestamp})";

                            doc.SynchronizeWithCentral(new TransactWithCentralOptions(), syncOptions);
                            AppLogger.Info("Synced to central before backup");
                        }
                        catch (Exception syncEx)
                        {
                            AppLogger.Warn($"Sync failed, continuing with backup: {syncEx.Message}");
                            // Don't abort — still create backup of local state
                        }
                    }
                }

                // Save current document first (to capture latest changes)
                try
                {
                    if (!isWorkshared)
                    {
                        doc.Save();
                    }
                }
                catch
                {
                    // If save fails, still try to copy the file
                }

                // Copy the file
                AppLogger.Info($"Creating backup: {backupPath}");
                File.Copy(projectPath, backupPath, overwrite: true);

                // Verify backup
                var backupInfo = new FileInfo(backupPath);
                if (!backupInfo.Exists || backupInfo.Length == 0)
                {
                    TaskDialog.Show("Quick Backup", "Backup failed — file was not created.");
                    return Result.Failed;
                }

                string fileSizeMB = (backupInfo.Length / (1024.0 * 1024.0)).ToString("F1");

                // Clean old backups
                int removedCount = CleanOldBackups(backupFolder, projectName, MAX_BACKUPS);

                // Count existing backups
                int backupCount = CountBackups(backupFolder, projectName);

                // Show success
                var resultDialog = new TaskDialog("Quick Backup")
                {
                    MainInstruction = "✅ Backup Created!",
                    MainContent =
                        $"File: {backupFileName}\n" +
                        $"Size: {fileSizeMB} MB\n" +
                        $"Location: {backupFolder}\n\n" +
                        $"Total backups: {backupCount}" +
                        (removedCount > 0 ? $"\n({removedCount} old backup(s) cleaned up)" : ""),
                    CommonButtons = TaskDialogCommonButtons.Ok
                };
                resultDialog.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, "Open backup folder");

                var finalResult = resultDialog.Show();

                if (finalResult == TaskDialogResult.CommandLink1)
                {
                    System.Diagnostics.Process.Start(backupFolder);
                }

                AppLogger.Info($"Backup complete: {backupFileName} ({fileSizeMB} MB), {backupCount} total backups");
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                AppLogger.Error("Quick Backup failed", ex);
                message = ex.Message;
                TaskDialog.Show("Quick Backup Error", $"Backup failed:\n\n{ex.Message}");
                return Result.Failed;
            }
        }

        #region Cleanup

        /// <summary>
        /// Remove oldest backups if count exceeds max.
        /// Only removes backups matching the project name pattern.
        /// </summary>
        private int CleanOldBackups(string backupFolder, string projectName, int maxBackups)
        {
            int removed = 0;

            try
            {
                var backupDir = new DirectoryInfo(backupFolder);
                if (!backupDir.Exists) return 0;

                // Find all backups for this project
                var backups = backupDir.GetFiles($"{projectName}_*.rvt")
                    .OrderByDescending(f => f.CreationTime)
                    .ToList();

                // Remove oldest if over limit
                if (backups.Count > maxBackups)
                {
                    foreach (var old in backups.Skip(maxBackups))
                    {
                        try
                        {
                            old.Delete();
                            removed++;
                            AppLogger.Debug($"Cleaned old backup: {old.Name}");
                        }
                        catch { }
                    }
                }
            }
            catch (Exception ex)
            {
                AppLogger.Warn($"Backup cleanup error: {ex.Message}");
            }

            return removed;
        }

        private int CountBackups(string backupFolder, string projectName)
        {
            try
            {
                var dir = new DirectoryInfo(backupFolder);
                return dir.Exists ? dir.GetFiles($"{projectName}_*.rvt").Length : 0;
            }
            catch
            {
                return 0;
            }
        }

        #endregion
    }
}
