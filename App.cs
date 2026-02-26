// Copyright 2026 Tangent Landscape Architecture
// Licensed under the Apache License, Version 2.0

using Autodesk.Revit.UI;
using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TLAExporter;

namespace PdfExporter.App
{
    public class ExternalApp : IExternalApplication
    {
        public Result OnStartup(UIControlledApplication app)
        {
            try
            {
                // Initialize logging first
                AppLogger.Info($"TLA Exporter v{TLAUpdater.CurrentVersion} starting up...");

                // ID Monitor Integration
                IDMonitorIntegration.Initialize(app);

                // Splash screen
                var settings = AppSettings.Load();
                if (!settings.SkipSplashScreen)
                {
                    ShowSplashScreen();
                }

                // Create ribbon UI with all commands
                CreateRibbonUI(app);

                // Auto-update check (background)
                if (AppConfig.EnableAutoUpdate)
                {
                    Task.Run(() =>
                    {
                        try
                        {
                            System.Threading.Thread.Sleep(5000);
                            TLAUpdater.CheckAndPromptUpdate();
                        }
                        catch (Exception ex)
                        {
                            AppLogger.Error("Auto-update check failed", ex);
                        }
                    });
                }

                AppLogger.Info("TLA Exporter loaded successfully");
            }
            catch (Exception ex)
            {
                AppLogger.Error("TLA Exporter startup failed", ex);
                TaskDialog.Show("Error", ex.Message);
                return Result.Failed;
            }
            return Result.Succeeded;
        }

        private void ShowSplashScreen()
        {
            try
            {
                string assemblyPath = Assembly.GetExecutingAssembly().Location;
                string assemblyFolder = Path.GetDirectoryName(assemblyPath);
                string videoPath = Path.Combine(assemblyFolder, "TLA_Splash_Screen.mp4");

                if (File.Exists(videoPath))
                {
                    try
                    {
                        var splash = new SplashScreen(videoPath);
                        splash.ShowDialog();
                    }
                    catch { }
                }
            }
            catch { }
        }

        private void CreateRibbonUI(UIControlledApplication app)
        {
            string tabName = "TLA Tools";
            try { app.CreateRibbonTab(tabName); }
            catch { /* Tab already exists */ }

            string assemblyPath = Assembly.GetExecutingAssembly().Location;
            string assemblyFolder = Path.GetDirectoryName(assemblyPath);

            // ========================================
            // PANEL 1: Export Tools
            // ========================================
            RibbonPanel exportPanel = GetOrCreatePanel(app, tabName, "Export Tools");
            if (exportPanel != null)
            {
                // PDF Exporter button
                AddButton(exportPanel, "PdfExporterBtn", "PDF\nExporter",
                    assemblyPath, "PdfExporter.Commands.ExportPdfCommand",
                    "Export sheets and 3D views to PDF, DWG, NWC, and IFC with smart naming and folder organization.",
                    assemblyFolder, "TLAExport");

                exportPanel.AddSeparator();

                // Schedule to Excel button
                AddButton(exportPanel, "ExcelExportBtn", "Schedule\nto Excel",
                    assemblyPath, "PdfExporter.Commands.ExportScheduleCommand",
                    "Export any Revit schedule to Excel/CSV file.",
                    assemblyFolder, "TLA_Schedule_to_Excel");

                exportPanel.AddSeparator();

                // NEW: Sheet Index Generator
                AddButton(exportPanel, "SheetIndexBtn", "Drawing\nRegister",
                    assemblyPath, "PdfExporter.Commands.SheetIndexCommand",
                    "Generate a complete drawing register/index with sheet numbers, names, revisions, and dates. Exports to Excel or CSV.",
                    assemblyFolder, "TLAExport");
            }

            // ========================================
            // PANEL 2: Utilities
            // ========================================
            RibbonPanel utilitiesPanel = GetOrCreatePanel(app, tabName, "Utilities");
            if (utilitiesPanel != null)
            {
                // TableGen button
                AddButton(utilitiesPanel, "TableGenBtn", "Table\nGen",
                    assemblyPath, "PdfExporter.Commands.TableGenCommand",
                    "Import Excel data into Revit views as native elements.",
                    assemblyFolder, "TLA_TableGen");

                utilitiesPanel.AddSeparator();

                // Assign Viewport button
                AddButton(utilitiesPanel, "AssignViewportBtn", "Assign\nViewport",
                    assemblyPath, "PdfExporter.AssignViewportCommand",
                    "Assign multiple views to sheets in batch with precise positioning.",
                    assemblyFolder, "TLA_AssignViewport");

                utilitiesPanel.AddSeparator();

                // NEW: Parameter Stamper
                AddButton(utilitiesPanel, "ParamStamperBtn", "Parameter\nStamper",
                    assemblyPath, "PdfExporter.Commands.ParameterStamperCommand",
                    "Batch-write a value (revision, date, status) to a parameter across all selected sheets in one click.",
                    assemblyFolder, "TLAExport");
            }

            // ========================================
            // PANEL 3: Track & Manage
            // ========================================
            RibbonPanel trackPanel = GetOrCreatePanel(app, tabName, "Track");
            if (trackPanel != null)
            {
                // NEW: Sheet Revision Tracker
                AddButton(trackPanel, "RevisionTrackerBtn", "Revision\nTracker",
                    assemblyPath, "PdfExporter.Commands.SheetRevisionTrackerCommand",
                    "Dashboard showing which sheets changed since last export. Highlights modified sheets so you know what to re-issue.",
                    assemblyFolder, "TLAExport");

                trackPanel.AddSeparator();

                // NEW: Quick Backup
                AddButton(trackPanel, "QuickBackupBtn", "Quick\nBackup",
                    assemblyPath, "PdfExporter.Commands.QuickBackupCommand",
                    "One-click backup of the current .rvt file to a dated folder before major exports.",
                    assemblyFolder, "TLAExport");
            }

            // ========================================
            // PANEL 4: About
            // ========================================
            RibbonPanel aboutPanel = GetOrCreatePanel(app, tabName, "About");
            if (aboutPanel != null)
            {
                // Check for Updates button
                var updateBtnData = new PushButtonData(
                    "CheckUpdatesBtn", "Check for\nUpdates",
                    assemblyPath, "PdfExporter.Commands.CheckUpdatesCommand")
                {
                    ToolTip = $"Check for TLA Exporter updates (Current: v{TLAUpdater.CurrentVersion})"
                };

                SetIcons(updateBtnData, assemblyFolder, "TLA_Update");
                aboutPanel.AddItem(updateBtnData);
            }
        }

        #region Helpers

        private RibbonPanel GetOrCreatePanel(UIControlledApplication app, string tabName, string panelName)
        {
            try
            {
                return app.CreateRibbonPanel(tabName, panelName);
            }
            catch
            {
                var panels = app.GetRibbonPanels(tabName);
                foreach (var p in panels)
                {
                    if (p.Name == panelName) return p;
                }
            }
            return null;
        }

        private void AddButton(RibbonPanel panel, string internalName, string displayName,
            string assemblyPath, string className, string tooltip, string iconFolder, string iconPrefix)
        {
            var btnData = new PushButtonData(internalName, displayName, assemblyPath, className)
            {
                ToolTip = tooltip
            };
            SetIcons(btnData, iconFolder, iconPrefix);
            panel.AddItem(btnData);
        }

        private void SetIcons(PushButtonData btnData, string folder, string prefix)
        {
            var small = LoadPng(Path.Combine(folder, $"{prefix}_16.png"));
            var large = LoadPng(Path.Combine(folder, $"{prefix}_32.png"));

            // Fallback to default icons
            if (small == null) small = LoadPng(Path.Combine(folder, "TLAExport_16.png"));
            if (large == null) large = LoadPng(Path.Combine(folder, "TLAExport_32.png"));

            if (small != null) btnData.Image = small;
            if (large != null) btnData.LargeImage = large;
        }

        private static ImageSource LoadPng(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path))
                    return null;

                var image = new BitmapImage();
                image.BeginInit();
                image.UriSource = new Uri(path, UriKind.Absolute);
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.EndInit();
                image.Freeze();
                return image;
            }
            catch { return null; }
        }

        #endregion

        public Result OnShutdown(UIControlledApplication app)
        {
            AppLogger.Info("TLA Exporter shutting down");
            IDMonitorIntegration.Shutdown(app);
            return Result.Succeeded;
        }
    }
}
