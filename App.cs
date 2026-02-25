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
                // =============================================
                // ID MONITOR INTEGRATION - Initialize
                // =============================================
                IDMonitorIntegration.Initialize(app);

                // Check if splash screen should be shown
                var settings = AppSettings.Load();
                if (!settings.SkipSplashScreen)
                {
                    ShowSplashScreen();
                }

                // Create ribbon UI
                CreateRibbonUI(app);

                // =============================================
                // AUTO-UPDATE CHECK (runs in background)
                // =============================================
                Task.Run(() =>
                {
                    try
                    {
                        // Wait a few seconds for Revit to fully load
                        System.Threading.Thread.Sleep(5000);

                        // Check for updates (shows dialog if update available)
                        TLAUpdater.CheckAndPromptUpdate();
                    }
                    catch
                    {
                        // Silent fail - don't interrupt user if update check fails
                    }
                });
            }
            catch (Exception ex)
            {
                TaskDialog.Show("Error", ex.Message);
                return Result.Failed;
            }
            return Result.Succeeded;
        }

        private void ShowSplashScreen()
        {
            try
            {
                // Get the path to your MP4 file
                string assemblyPath = Assembly.GetExecutingAssembly().Location;
                string assemblyFolder = Path.GetDirectoryName(assemblyPath);
                string videoPath = Path.Combine(assemblyFolder, "TLA_Splash_Screen.mp4");

                // Only show splash if video file exists
                if (File.Exists(videoPath))
                {
                    try
                    {
                        var splash = new SplashScreen(videoPath);
                        splash.ShowDialog();
                    }
                    catch
                    {
                        // Ignore any splash screen errors
                    }
                }
            }
            catch
            {
                // If splash fails for any reason, just continue loading silently
            }
        }

        private void CreateRibbonUI(UIControlledApplication app)
        {
            string tabName = "TLA Tools";
            try
            {
                app.CreateRibbonTab(tabName);
            }
            catch
            {
                // Tab already exists
            }

            string assemblyPath = Assembly.GetExecutingAssembly().Location;
            string assemblyFolder = Path.GetDirectoryName(assemblyPath);

            // ========================================
            // PANEL 1: Export Tools
            // ========================================
            RibbonPanel exportPanel = null;
            try
            {
                exportPanel = app.CreateRibbonPanel(tabName, "Export Tools");
            }
            catch
            {
                // Panel exists, get it
                var panels = app.GetRibbonPanels(tabName);
                foreach (var p in panels)
                {
                    if (p.Name == "Export Tools")
                    {
                        exportPanel = p;
                        break;
                    }
                }
            }

            if (exportPanel != null)
            {
                // Main PDF Exporter button
                var pbData = new PushButtonData(
                    "PdfExporterBtn",
                    "PDF\nExporter",
                    assemblyPath,
                    "PdfExporter.Commands.ExportPdfCommand")
                {
                    ToolTip = "Export sheets and 3D views to PDF, DWG, NWC, and IFC with smart naming and folder organization.",
                    LongDescription =
                        "TLA Exporter automates multi-format exports from Revit:\n" +
                        "• PDF, DWG, NWC, and IFC in a single pass\n" +
                        "• Custom, rule-based file naming (sheet and project parameters)\n" +
                        "• Automatic file and folder segregation by format and sheet series\n" +
                        "• Profiles and selection sets to reuse export setups across projects."
                };

                // Icon files for PDF Exporter
                string smallIconPath = Path.Combine(assemblyFolder, "TLAExport_16.png");
                string largeIconPath = Path.Combine(assemblyFolder, "TLAExport_32.png");

                ImageSource smallImage = LoadPng(smallIconPath);
                ImageSource largeImage = LoadPng(largeIconPath);

                if (smallImage != null)
                    pbData.Image = smallImage;

                if (largeImage != null)
                    pbData.LargeImage = largeImage;

                exportPanel.AddItem(pbData);

                // Add separator
                exportPanel.AddSeparator();

                // Excel Export button
                var excelBtnData = new PushButtonData(
                    "ExcelExportBtn",
                    "Schedule\nto Excel",
                    assemblyPath,
                    "PdfExporter.Commands.ExportScheduleCommand")
                {
                    ToolTip = "Export any schedule to Excel/CSV file",
                    LongDescription =
                        "Export any Revit schedule to a CSV file that can be opened in Excel.\n\n" +
                        "The schedule is exported exactly as it appears in Revit, preserving all data and formatting."
                };

                // Schedule to Excel icons
                string scheduleIconSmallPath = Path.Combine(assemblyFolder, "TLA_Schedule_to_Excel_16.png");
                string scheduleIconLargePath = Path.Combine(assemblyFolder, "TLA_Schedule_to_Excel_32.png");

                ImageSource scheduleSmallIcon = LoadPng(scheduleIconSmallPath);
                ImageSource scheduleLargeIcon = LoadPng(scheduleIconLargePath);

                if (scheduleSmallIcon != null)
                    excelBtnData.Image = scheduleSmallIcon;
                else if (smallImage != null)
                    excelBtnData.Image = smallImage;

                if (scheduleLargeIcon != null)
                    excelBtnData.LargeImage = scheduleLargeIcon;
                else if (largeImage != null)
                    excelBtnData.LargeImage = largeImage;

                exportPanel.AddItem(excelBtnData);
            }

            // ========================================
            // PANEL 2: Utilities
            // ========================================
            RibbonPanel utilitiesPanel = null;
            try
            {
                utilitiesPanel = app.CreateRibbonPanel(tabName, "Utilities");
            }
            catch
            {
                // Panel exists, get it
                var panels = app.GetRibbonPanels(tabName);
                foreach (var p in panels)
                {
                    if (p.Name == "Utilities")
                    {
                        utilitiesPanel = p;
                        break;
                    }
                }
            }

            if (utilitiesPanel != null)
            {
                // TableGen button
                var tableGenBtnData = new PushButtonData(
                    "TableGenBtn",
                    "Table\nGen",
                    assemblyPath,
                    "PdfExporter.Commands.TableGenCommand")
                {
                    ToolTip = "Import Excel data into Revit views as native elements",
                    LongDescription =
                        "TableGen creates visual tables in Revit from Excel data:\n\n" +
                        "• Import Excel tables, named ranges, or entire worksheets\n" +
                        "• Generate native Revit elements (TextNotes, DetailLines)\n" +
                        "• Place in Legend or Drafting views\n" +
                        "• Preserve Excel formatting and styling"
                };

                // TableGen icons
                string tableGenIconSmallPath = Path.Combine(assemblyFolder, "TLA_TableGen_16.png");
                string tableGenIconLargePath = Path.Combine(assemblyFolder, "TLA_TableGen_32.png");

                ImageSource tableGenSmallIcon = LoadPng(tableGenIconSmallPath);
                ImageSource tableGenLargeIcon = LoadPng(tableGenIconLargePath);

                // Default fallback icons
                string defaultSmallPath = Path.Combine(assemblyFolder, "TLAExport_16.png");
                string defaultLargePath = Path.Combine(assemblyFolder, "TLAExport_32.png");
                ImageSource defaultSmallIcon = LoadPng(defaultSmallPath);
                ImageSource defaultLargeIcon = LoadPng(defaultLargePath);

                if (tableGenSmallIcon != null)
                    tableGenBtnData.Image = tableGenSmallIcon;
                else if (defaultSmallIcon != null)
                    tableGenBtnData.Image = defaultSmallIcon;

                if (tableGenLargeIcon != null)
                    tableGenBtnData.LargeImage = tableGenLargeIcon;
                else if (defaultLargeIcon != null)
                    tableGenBtnData.LargeImage = defaultLargeIcon;

                utilitiesPanel.AddItem(tableGenBtnData);

                // Add separator before Assign Viewport
                utilitiesPanel.AddSeparator();

                // Assign Viewport button
                var assignViewportBtnData = new PushButtonData(
                    "AssignViewportBtn",
                    "Assign\nViewport",
                    assemblyPath,
                    "PdfExporter.AssignViewportCommand")
                {
                    ToolTip = "Assign views to sheets and set viewport positions",
                    LongDescription =
                        "Assign Viewport allows you to:\n\n" +
                        "• Assign multiple views to sheets in batch\n" +
                        "• Bulk view assignment with multi-selection\n" +
                        "• Set precise X/Y coordinates for viewport placement\n" +
                        "• Move existing viewports to new positions\n" +
                        "• Check current positions of placed elements\n" +
                        "• Visual mapping between views and sheets"
                };

                // Assign Viewport icons
                string assignVpIconSmallPath = Path.Combine(assemblyFolder, "TLA_AssignViewport_16.png");
                string assignVpIconLargePath = Path.Combine(assemblyFolder, "TLA_AssignViewport_32.png");

                ImageSource assignVpSmallIcon = LoadPng(assignVpIconSmallPath);
                ImageSource assignVpLargeIcon = LoadPng(assignVpIconLargePath);

                if (assignVpSmallIcon != null)
                    assignViewportBtnData.Image = assignVpSmallIcon;
                else if (defaultSmallIcon != null)
                    assignViewportBtnData.Image = defaultSmallIcon;

                if (assignVpLargeIcon != null)
                    assignViewportBtnData.LargeImage = assignVpLargeIcon;
                else if (defaultLargeIcon != null)
                    assignViewportBtnData.LargeImage = defaultLargeIcon;

                utilitiesPanel.AddItem(assignViewportBtnData);
            }

            // ========================================
            // PANEL 3: About / Help (with Update Check)
            // ========================================
            RibbonPanel aboutPanel = null;
            try
            {
                aboutPanel = app.CreateRibbonPanel(tabName, "About");
            }
            catch
            {
                var panels = app.GetRibbonPanels(tabName);
                foreach (var p in panels)
                {
                    if (p.Name == "About")
                    {
                        aboutPanel = p;
                        break;
                    }
                }
            }

            if (aboutPanel != null)
            {
                // Check for Updates button
                var updateBtnData = new PushButtonData(
                    "CheckUpdatesBtn",
                    "Check for\nUpdates",
                    assemblyPath,
                    "PdfExporter.Commands.CheckUpdatesCommand")
                {
                    ToolTip = $"Check for TLA Exporter updates (Current: v{TLAUpdater.CurrentVersion})",
                    LongDescription =
                        "Check if a newer version of TLA Exporter is available.\n\n" +
                        "If an update is found, you can download and install it automatically."
                };

                // Update button icons
                string updateSmallPath = Path.Combine(assemblyFolder, "TLA_Update_16.png");
                string updateLargePath = Path.Combine(assemblyFolder, "TLA_Update_32.png");
                ImageSource updateSmallIcon = LoadPng(updateSmallPath);
                ImageSource updateLargeIcon = LoadPng(updateLargePath);

                // Fallback to default icons if update icons not found
                if (updateSmallIcon != null)
                    updateBtnData.Image = updateSmallIcon;
                else
                {
                    var fallbackSmall = LoadPng(Path.Combine(assemblyFolder, "TLAExport_16.png"));
                    if (fallbackSmall != null) updateBtnData.Image = fallbackSmall;
                }

                if (updateLargeIcon != null)
                    updateBtnData.LargeImage = updateLargeIcon;
                else
                {
                    var fallbackLarge = LoadPng(Path.Combine(assemblyFolder, "TLAExport_32.png"));
                    if (fallbackLarge != null) updateBtnData.LargeImage = fallbackLarge;
                }

                aboutPanel.AddItem(updateBtnData);
            }
        }

        /// <summary>
        /// Load a PNG from disk as an ImageSource for Revit ribbon icons.
        /// </summary>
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
                image.Freeze(); // make it cross-thread safe

                return image;
            }
            catch
            {
                // If loading fails, just skip the icon
                return null;
            }
        }

        public Result OnShutdown(UIControlledApplication app)
        {
            // =============================================
            // ID MONITOR INTEGRATION - Shutdown
            // =============================================
            IDMonitorIntegration.Shutdown(app);

            return Result.Succeeded;
        }
    }
}