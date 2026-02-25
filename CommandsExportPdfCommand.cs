using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace PdfExporter.Commands
{
    [Transaction(TransactionMode.Manual)]
    [Regeneration(RegenerationOption.Manual)]
    public sealed class ExportPdfCommand : IExternalCommand
    {
        // Shared progress window for all export types
        private PdfExporter.UI.ProgressWindow _progressWindow;

        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                UIDocument uiDoc = commandData.Application.ActiveUIDocument;
                if (uiDoc?.Document == null)
                {
                    TaskDialog.Show("Exporter", "Please open a project first.");
                    return Result.Cancelled;
                }

                Document doc = uiDoc.Document;

                // Revit API requirement: export must not run inside an open transaction
                if (doc.IsModifiable)
                {
                    TaskDialog.Show("Error", "Please complete any active operations before exporting.");
                    return Result.Failed;
                }

                // Collect all sheets
                var sheets = new FilteredElementCollector(doc)
                    .OfClass(typeof(ViewSheet))
                    .Cast<ViewSheet>()
                    .Where(s => s != null && !s.IsPlaceholder)
                    .OrderBy(s => s.SheetNumber)
                    .ToList();

                if (sheets.Count == 0)
                {
                    TaskDialog.Show("Exporter", "No sheets found in the project.");
                    return Result.Cancelled;
                }

                // Show main UI window
                var window = new PdfExporter.UI.PdfExportWindow(doc, sheets);
                bool? dialogResult = window.ShowDialog();
                if (dialogResult != true || window.Result == null) return Result.Cancelled;

                object resultObj = window.Result;

                // Read settings from ExportResult
                string namingTemplate = Get<string>(resultObj, "NamingTemplate");
                string namingTemplate3D = Get<string>(resultObj, "NamingTemplate3D", namingTemplate);

                bool exportPdf = Get<bool>(resultObj, "ExportPdf");
                bool exportDwg = Get<bool>(resultObj, "ExportDwg");
                bool exportNwc = Get<bool>(resultObj, "ExportNwc");
                bool exportIfc = Get<bool>(resultObj, "ExportIfc");
                bool overwriteExisting = Get<bool>(resultObj, "OverwriteExisting");

                string outputFolder = Get<string>(resultObj, "OutputFolder");
                string outputFolderPdf = Get<string>(resultObj, "OutputFolderPdf");
                string outputFolderDwg = Get<string>(resultObj, "OutputFolderDwg");
                string outputFolderNwc = Get<string>(resultObj, "OutputFolderNwc");
                string outputFolderIfc = Get<string>(resultObj, "OutputFolderIfc");

                bool useSeriesFolders = Get<bool>(resultObj, "UseSeriesFolders");
                var seriesMappings = GetProp(resultObj, "SeriesMappings") as List<PdfExporter.UI.Models.SeriesFolderMappingData>;

                var pdfSettings = GetProp(resultObj, "PdfSettings") as PdfExporter.UI.PdfExportSettings;
                var dwgSettings = GetProp(resultObj, "DwgSettings") as PdfExporter.UI.DwgExportSettings;
                var nwcSettings = GetProp(resultObj, "NwcSettings") as PdfExporter.UI.NwcExportSettings;
                var ifcSettings = GetProp(resultObj, "IfcSettings") as PdfExporter.UI.IfcExportSettings;

                var selectedSheets = ToSheetList(GetProp(resultObj, "SelectedSheets"));
                var selectedViews = ToViewList(GetProp(resultObj, "SelectedViews"));

                View3D nwc3DView = GetProp(resultObj, "Nwc3DView") as View3D;
                View3D ifc3DView = GetProp(resultObj, "Ifc3DView") as View3D;

                string pdfFolder = !string.IsNullOrWhiteSpace(outputFolderPdf) ? outputFolderPdf : outputFolder;
                string dwgFolder = !string.IsNullOrWhiteSpace(outputFolderDwg) ? outputFolderDwg : outputFolder;
                string nwcFolder = !string.IsNullOrWhiteSpace(outputFolderNwc) ? outputFolderNwc : outputFolder;
                string ifcFolder = !string.IsNullOrWhiteSpace(outputFolderIfc) ? outputFolderIfc : outputFolder;

                // Basic validations
                if (string.IsNullOrWhiteSpace(namingTemplate))
                {
                    TaskDialog.Show("Error", "Please create a naming template using the Composer.");
                    return Result.Failed;
                }

                bool needsSheetsOrViews = exportPdf || exportDwg;
                bool hasSheetsOrViews = (selectedSheets != null && selectedSheets.Count > 0) || 
                                        (selectedViews != null && selectedViews.Count > 0);
                if (needsSheetsOrViews && !hasSheetsOrViews)
                {
                    TaskDialog.Show("Error", "Please select at least one sheet or view to export PDF/DWG.");
                    return Result.Failed;
                }

                if (exportNwc && nwc3DView == null)
                {
                    TaskDialog.Show("Error", "Please select a 3D view for NWC export.");
                    return Result.Failed;
                }

                if (exportIfc && ifc3DView == null)
                {
                    TaskDialog.Show("Error", "Please select a 3D view for IFC export.");
                    return Result.Failed;
                }

                if (!exportPdf && !exportDwg && !exportNwc && !exportIfc)
                {
                    TaskDialog.Show("Error", "Please select at least one export format.");
                    return Result.Failed;
                }

                // Ensure output folders exist
                try
                {
                    if (exportPdf) Directory.CreateDirectory(pdfFolder);
                    if (exportDwg) Directory.CreateDirectory(dwgFolder);
                    if (exportNwc) Directory.CreateDirectory(nwcFolder);
                    if (exportIfc) Directory.CreateDirectory(ifcFolder);
                }
                catch (Exception ex)
                {
                    TaskDialog.Show("Error", "Cannot create output folders: " + ex.Message);
                    return Result.Failed;
                }

                if (pdfSettings == null) pdfSettings = new PdfExporter.UI.PdfExportSettings();
                if (dwgSettings == null) dwgSettings = new PdfExporter.UI.DwgExportSettings();
                if (nwcSettings == null) nwcSettings = new PdfExporter.UI.NwcExportSettings();
                if (ifcSettings == null) ifcSettings = new PdfExporter.UI.IfcExportSettings();

                // Image handling for DWG: export images separately
                dwgSettings.BindImagesAsOle = false;

                // If using series folders for DWG, disable Xrefs (safer when moving DWGs)
                if (useSeriesFolders && dwgSettings.ExportViewsAndLinksAsXrefs)
                {
                    dwgSettings.ExportViewsAndLinksAsXrefs = false;
                }

                // Track export time
                DateTime exportStartTime = DateTime.Now;

                int pdfCount = 0, dwgCount = 0, nwcCount = 0, ifcCount = 0;
                var errors = new StringBuilder();

                // Calculate counts for progress window (include both sheets and views)
                int sheetCount = selectedSheets != null ? selectedSheets.Count : 0;
                int viewCount = selectedViews != null ? selectedViews.Count : 0;
                int pdfTotal = exportPdf ? (pdfSettings.CombineFiles ? 1 : (sheetCount + viewCount)) : 0;
                int dwgTotal = exportDwg ? (sheetCount + viewCount) : 0;
                int nwcTotal = exportNwc && nwc3DView != null ? 1 : 0;
                int ifcTotal = exportIfc && ifc3DView != null ? 1 : 0;

                // Create and show unified progress window
                _progressWindow = new PdfExporter.UI.ProgressWindow();
                _progressWindow.Initialize(pdfTotal, dwgTotal, nwcTotal, ifcTotal);
                _progressWindow.Show();

                try
                {
                    // 1) PDF export - Sheets
                    if (exportPdf && selectedSheets != null && selectedSheets.Count > 0)
                    {
                        pdfCount = RunPdfExport(doc, namingTemplate, selectedSheets, pdfSettings, pdfFolder,
                            overwriteExisting, useSeriesFolders, seriesMappings, out string pdfErrors);
                        if (!string.IsNullOrEmpty(pdfErrors))
                            errors.AppendLine("PDF Errors:\n" + pdfErrors);

                        // Check for abort
                        if (_progressWindow.IsAborted)
                        {
                            errors.AppendLine("\nExport aborted by user.");
                            goto ExportComplete;
                        }
                    }

                    // 1b) PDF export - Views (always export individually, regardless of CombineFiles setting)
                    if (exportPdf && selectedViews != null && selectedViews.Count > 0)
                    {
                        int viewPdfCount = RunPdfExportViews(doc, selectedViews, pdfSettings, pdfFolder,
                            overwriteExisting, sheetCount, out string viewPdfErrors);
                        pdfCount += viewPdfCount;
                        if (!string.IsNullOrEmpty(viewPdfErrors))
                            errors.AppendLine("\nPDF View Errors:\n" + viewPdfErrors);

                        if (_progressWindow.IsAborted)
                        {
                            errors.AppendLine("\nExport aborted by user.");
                            goto ExportComplete;
                        }
                    }

                    // 2) DWG export - Sheets (single batch)
                    if (exportDwg && selectedSheets != null && selectedSheets.Count > 0)
                    {
                        dwgCount = RunDwgExportBatch(doc, namingTemplate, selectedSheets, dwgSettings, dwgFolder,
                            overwriteExisting, useSeriesFolders, seriesMappings, out string dwgErrors);
                        if (!string.IsNullOrEmpty(dwgErrors))
                            errors.AppendLine("\nDWG Errors:\n" + dwgErrors);

                        if (_progressWindow.IsAborted)
                        {
                            errors.AppendLine("\nExport aborted by user.");
                            goto ExportComplete;
                        }
                    }

                    // 2b) DWG export - Views
                    if (exportDwg && selectedViews != null && selectedViews.Count > 0)
                    {
                        int viewDwgCount = RunDwgExportViews(doc, selectedViews, dwgSettings, dwgFolder,
                            overwriteExisting, out string viewDwgErrors);
                        dwgCount += viewDwgCount;
                        if (!string.IsNullOrEmpty(viewDwgErrors))
                            errors.AppendLine("\nDWG View Errors:\n" + viewDwgErrors);

                        if (_progressWindow.IsAborted)
                        {
                            errors.AppendLine("\nExport aborted by user.");
                            goto ExportComplete;
                        }
                    }

                    // 3) NWC export
                    if (exportNwc && nwc3DView != null)
                    {
                        if (doc.IsModifiable)
                        {
                            errors.AppendLine("\nNWC Error: Cannot export while document has active modifications.");
                        }
                        else
                        {
                            nwcCount = RunNwcExport(doc, namingTemplate3D, nwc3DView, nwcSettings, nwcFolder,
                                overwriteExisting, out string nwcErrors);
                            if (!string.IsNullOrEmpty(nwcErrors))
                                errors.AppendLine("\nNWC Errors:\n" + nwcErrors);
                        }

                        if (_progressWindow.IsAborted)
                        {
                            errors.AppendLine("\nExport aborted by user.");
                            goto ExportComplete;
                        }
                    }

                    // 4) IFC export
                    if (exportIfc && ifc3DView != null)
                    {
                        if (doc.IsModifiable)
                        {
                            errors.AppendLine("\nIFC Error: Cannot export while document has active modifications.");
                        }
                        else
                        {
                            ifcCount = RunIfcExport(doc, namingTemplate3D, ifc3DView, ifcSettings, ifcFolder,
                                overwriteExisting, out string ifcErrors);
                            if (!string.IsNullOrEmpty(ifcErrors))
                                errors.AppendLine("\nIFC Errors:\n" + ifcErrors);
                        }
                    }

                ExportComplete:
                    // Mark progress as complete
                    if (!_progressWindow.IsAborted)
                    {
                        _progressWindow.Complete("Export completed!");
                        System.Threading.Thread.Sleep(800);
                    }
                }
                finally
                {
                    // Close progress window
                    if (_progressWindow != null)
                    {
                        try { _progressWindow.Close(); } catch { }
                        _progressWindow = null;
                    }
                }

                // Calculate export duration
                DateTime exportEndTime = DateTime.Now;
                TimeSpan exportDuration = exportEndTime - exportStartTime;

                // Show XAML completion window
                var completeWindow = new PdfExporter.UI.ExportCompleteWindow();
                completeWindow.SetResults(
                    pdfCount,
                    dwgCount,
                    nwcCount,
                    ifcCount,
                    outputFolder,
                    exportPdf && pdfCount > 0 ? pdfFolder : null,
                    exportDwg && dwgCount > 0 ? dwgFolder : null,
                    exportNwc && nwcCount > 0 ? nwcFolder : null,
                    exportIfc && ifcCount > 0 ? ifcFolder : null,
                    errors.Length > 0 ? errors.ToString() : null,
                    exportDuration);

                completeWindow.ShowDialog();

                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                new TaskDialog("Export Error")
                {
                    MainInstruction = "An error occurred during export",
                    MainContent = ex.Message,
                    ExpandedContent = ex.StackTrace,
                    CommonButtons = TaskDialogCommonButtons.Ok
                }.Show();
                return Result.Failed;
            }
        }

        #region PDF Export

        private int RunPdfExport(
            Document doc,
            string namingTemplate,
            IList<ViewSheet> selectedSheets,
            PdfExporter.UI.PdfExportSettings pdfSettings,
            string targetFolder,
            bool overwriteExisting,
            bool useSeriesFolders,
            List<PdfExporter.UI.Models.SeriesFolderMappingData> seriesMappings,
            out string errors)
        {
            errors = "";
            int count = 0;
            var sb = new StringBuilder();

            try
            {
                if (pdfSettings.CombineFiles)
                {
                    _progressWindow.SetCurrentItem("Creating combined PDF...");

                    string baseName = PdfExporter.UI.TemplateEngine.Sanitize(
                        PdfExporter.UI.TemplateEngine.BuildName(namingTemplate, doc, null));
                    baseName = ValidateFilename(baseName, targetFolder, ".pdf");

                    string expectedPath = Path.Combine(targetFolder, baseName + ".pdf");
                    string fileNameNoExt = Path.GetFileNameWithoutExtension(expectedPath);

                    if (File.Exists(expectedPath))
                    {
                        if (overwriteExisting) TryDelete(expectedPath);
                        else
                        {
                            expectedPath = PdfExporter.UI.TemplateEngine.NextAvailablePath(expectedPath);
                            fileNameNoExt = Path.GetFileNameWithoutExtension(expectedPath);
                        }
                    }

                    var viewIds = selectedSheets.Select(s => s.Id).ToList();

                    bool success = PdfExporter.Utils.PdfApi.TryExport(
                        doc,
                        targetFolder,
                        viewIds,
                        true,
                        fileNameNoExt,
                        pdfSettings,
                        out string error);

                    if (success)
                    {
                        count = 1;
                        _progressWindow.UpdatePdfProgress(1, $"Combined PDF created: {fileNameNoExt}.pdf");
                    }
                    else
                    {
                        sb.AppendLine("Combined PDF: " + error);
                        _progressWindow.UpdatePdfProgress(1, "Combined PDF failed");
                    }
                }
                else
                {
                    int current = 0;
                    int total = selectedSheets.Count;

                    foreach (var sheet in selectedSheets)
                    {
                        // Check for abort
                        if (_progressWindow.IsAborted) break;

                        current++;
                        string statusText = $"{sheet.SheetNumber} - {sheet.Name}";
                        _progressWindow.UpdatePdfProgress(current, statusText);

                        string sheetFolder = targetFolder;
                        if (useSeriesFolders && seriesMappings != null)
                        {
                            sheetFolder = GetSeriesFolder(targetFolder, sheet.SheetNumber, seriesMappings);
                            Directory.CreateDirectory(sheetFolder);
                        }

                        string baseName = PdfExporter.UI.TemplateEngine.Sanitize(
                            PdfExporter.UI.TemplateEngine.BuildName(namingTemplate, doc, sheet));
                        baseName = ValidateFilename(baseName, sheetFolder, ".pdf");

                        string expectedPath = Path.Combine(sheetFolder, baseName + ".pdf");
                        string fileNameNoExt = baseName;

                        if (File.Exists(expectedPath))
                        {
                            if (overwriteExisting) TryDelete(expectedPath);
                            else
                            {
                                expectedPath = PdfExporter.UI.TemplateEngine.NextAvailablePath(expectedPath);
                                fileNameNoExt = Path.GetFileNameWithoutExtension(expectedPath);
                            }
                        }

                        bool success = PdfExporter.Utils.PdfApi.TryExport(
                            doc,
                            sheetFolder,
                            new List<ElementId> { sheet.Id },
                            true,
                            fileNameNoExt,
                            pdfSettings,
                            out string error);

                        if (success) count++;
                        else sb.AppendLine($"Sheet {sheet.SheetNumber}: {error}");
                    }
                }
            }
            catch (Exception ex)
            {
                sb.AppendLine("Exception: " + ex.Message);
            }

            errors = sb.ToString();
            return count;
        }

        /// <summary>
        /// Export views to PDF format
        /// </summary>
        private int RunPdfExportViews(
            Document doc,
            IList<View> selectedViews,
            PdfExporter.UI.PdfExportSettings pdfSettings,
            string targetFolder,
            bool overwriteExisting,
            int sheetExportCount,
            out string errors)
        {
            errors = "";
            int count = 0;
            var sb = new StringBuilder();

            try
            {
                int current = 0;
                int total = selectedViews.Count;

                foreach (var view in selectedViews)
                {
                    // Check for abort
                    if (_progressWindow.IsAborted) break;

                    current++;
                    string viewName = view.Name ?? $"View_{current}";
                    string statusText = $"View: {viewName}";
                    _progressWindow.UpdatePdfProgress(sheetExportCount + current, statusText);

                    try
                    {
                        // Build file name from view name
                        string baseName = SanitizeFilename(viewName);
                        baseName = ValidateFilename(baseName, targetFolder, ".pdf");

                        string expectedPath = Path.Combine(targetFolder, baseName + ".pdf");
                        string fileNameNoExt = baseName;

                        if (File.Exists(expectedPath))
                        {
                            if (overwriteExisting)
                                TryDelete(expectedPath);
                            else
                            {
                                expectedPath = PdfExporter.UI.TemplateEngine.NextAvailablePath(expectedPath);
                                fileNameNoExt = Path.GetFileNameWithoutExtension(expectedPath);
                            }
                        }

                        // Export view to PDF
                        bool success = PdfExporter.Utils.PdfApi.TryExport(
                            doc,
                            targetFolder,
                            new List<ElementId> { view.Id },
                            true,
                            fileNameNoExt,
                            pdfSettings,
                            out string error);

                        if (success)
                            count++;
                        else
                            sb.AppendLine($"View {viewName}: {error}");
                    }
                    catch (Exception ex)
                    {
                        sb.AppendLine($"View {viewName}: {ex.Message}");
                    }
                }
            }
            catch (Exception ex)
            {
                sb.AppendLine("Exception: " + ex.Message);
            }

            errors = sb.ToString();
            return count;
        }

        #endregion

        #region DWG Export (batch, images handled)

        private int RunDwgExportBatch(
            Document doc,
            string namingTemplate,
            IList<ViewSheet> selectedSheets,
            PdfExporter.UI.DwgExportSettings dwgSettings,
            string targetFolder,
            bool overwriteExisting,
            bool useSeriesFolders,
            List<PdfExporter.UI.Models.SeriesFolderMappingData> seriesMappings,
            out string errors)
        {
            errors = "";
            int count = 0;
            var sb = new StringBuilder();
            var allSupportFiles = new List<string>();

            try
            {
                int current = 0;
                int total = selectedSheets.Count;

                // Create the main "Link Images" folder at root level
                string linkImagesFolder = Path.Combine(targetFolder, "Link Images");
                Directory.CreateDirectory(linkImagesFolder);

                // Export each sheet individually
                foreach (var sheet in selectedSheets)
                {
                    // Check for abort
                    if (_progressWindow.IsAborted) break;

                    current++;
                    string sheetNumber = sheet.SheetNumber ?? $"Sheet_{current}";
                    string statusText = $"{sheetNumber} - {sheet.Name}";
                    _progressWindow.UpdateDwgProgress(current, statusText);

                    try
                    {
                        // Determine destination folder for this sheet (with series folders if enabled)
                        string sheetFolder = targetFolder;
                        if (useSeriesFolders && seriesMappings != null)
                        {
                            sheetFolder = GetSeriesFolder(targetFolder, sheet.SheetNumber, seriesMappings);
                        }
                        Directory.CreateDirectory(sheetFolder);

                        // Build final file name
                        string baseName = PdfExporter.UI.TemplateEngine.Sanitize(
                            PdfExporter.UI.TemplateEngine.BuildName(namingTemplate, doc, sheet));
                        baseName = ValidateFilename(baseName, sheetFolder, ".dwg");

                        // Export this single sheet and get support files
                        List<string> supportFiles;
                        bool exportSuccess = PdfExporter.Utils.DwgApi.ExportSheetToFolder(
                            doc,
                            sheet,
                            dwgSettings,
                            sheetFolder,
                            baseName,
                            overwriteExisting,
                            out supportFiles,
                            out string sheetError);

                        if (exportSuccess)
                        {
                            count++;
                            // Collect support files for later move
                            if (supportFiles != null)
                                allSupportFiles.AddRange(supportFiles);
                        }
                        else if (!string.IsNullOrWhiteSpace(sheetError))
                        {
                            sb.AppendLine($"Sheet {sheetNumber}: {sheetError}");
                        }
                    }
                    catch (Exception ex)
                    {
                        sb.AppendLine($"Sheet {sheetNumber}: {ex.Message}");
                    }
                }

                // After all sheets are exported, move all support files to the single Link Images folder
                _progressWindow.SetCurrentItem("Organizing support files...");

                foreach (var supportFile in allSupportFiles)
                {
                    try
                    {
                        if (File.Exists(supportFile))
                        {
                            string fileName = Path.GetFileName(supportFile);
                            string destPath = Path.Combine(linkImagesFolder, fileName);

                            // Handle duplicate filenames
                            if (File.Exists(destPath))
                            {
                                string nameWithoutExt = Path.GetFileNameWithoutExtension(fileName);
                                string ext = Path.GetExtension(fileName);
                                int counter = 1;

                                do
                                {
                                    destPath = Path.Combine(linkImagesFolder, $"{nameWithoutExt}_{counter}{ext}");
                                    counter++;
                                } while (File.Exists(destPath));
                            }

                            File.Move(supportFile, destPath);
                        }
                    }
                    catch
                    {
                        // Continue with other files if one fails
                    }
                }
            }
            catch (Exception ex)
            {
                sb.AppendLine("Exception: " + ex.Message);
            }

            errors = sb.ToString();
            return count;
        }

        /// <summary>
        /// Export views to DWG format
        /// </summary>
        private int RunDwgExportViews(
            Document doc,
            IList<View> selectedViews,
            PdfExporter.UI.DwgExportSettings dwgSettings,
            string targetFolder,
            bool overwriteExisting,
            out string errors)
        {
            errors = "";
            int count = 0;
            var sb = new StringBuilder();

            try
            {
                int current = 0;
                int total = selectedViews.Count;

                Directory.CreateDirectory(targetFolder);

                foreach (var view in selectedViews)
                {
                    // Check for abort
                    if (_progressWindow.IsAborted) break;

                    current++;
                    string viewName = view.Name ?? $"View_{current}";
                    string statusText = $"View: {viewName}";
                    _progressWindow.UpdateDwgProgress(current, statusText);

                    try
                    {
                        // Build file name from view name
                        string baseName = SanitizeFilename(viewName);
                        baseName = ValidateFilename(baseName, targetFolder, ".dwg");

                        string targetPath = Path.Combine(targetFolder, baseName + ".dwg");

                        if (File.Exists(targetPath))
                        {
                            if (overwriteExisting)
                                TryDelete(targetPath);
                            else
                            {
                                targetPath = PdfExporter.UI.TemplateEngine.NextAvailablePath(targetPath);
                                baseName = Path.GetFileNameWithoutExtension(targetPath);
                            }
                        }

                        // Export view to DWG
                        bool exportSuccess = ExportViewToDwg(doc, view, dwgSettings, targetFolder, baseName, out string viewError);

                        if (exportSuccess)
                        {
                            count++;
                        }
                        else if (!string.IsNullOrWhiteSpace(viewError))
                        {
                            sb.AppendLine($"View {viewName}: {viewError}");
                        }
                    }
                    catch (Exception ex)
                    {
                        sb.AppendLine($"View {viewName}: {ex.Message}");
                    }
                }
            }
            catch (Exception ex)
            {
                sb.AppendLine("Exception: " + ex.Message);
            }

            errors = sb.ToString();
            return count;
        }

        /// <summary>
        /// Export a single view to DWG
        /// </summary>
        private bool ExportViewToDwg(Document doc, View view, PdfExporter.UI.DwgExportSettings settings, 
            string folder, string baseName, out string error)
        {
            error = "";
            try
            {
                // Create DWG export options using the same approach as DwgApi
                var options = new DWGExportOptions();
                
                // Try to use named export setup if available
                string exportSetupName = settings?.ExportSetupName;
                if (!string.IsNullOrEmpty(exportSetupName) && exportSetupName != "<in-session export setup>")
                {
                    try
                    {
                        var exportSetup = new FilteredElementCollector(doc)
                            .OfClass(typeof(ExportDWGSettings))
                            .Cast<ExportDWGSettings>()
                            .FirstOrDefault(s => s.Name == exportSetupName);

                        if (exportSetup != null)
                        {
                            options = exportSetup.GetDWGExportOptions();
                        }
                    }
                    catch { }
                }

                // Set merged views to true for individual view export
                options.MergedViews = true;

                // Create view set
                var viewIds = new List<ElementId> { view.Id };

                // Export
                doc.Export(folder, baseName, viewIds, options);

                // Verify file was created
                string expectedPath = Path.Combine(folder, baseName + ".dwg");
                if (File.Exists(expectedPath))
                {
                    return true;
                }
                else
                {
                    error = "DWG file was not created";
                    return false;
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        /// <summary>
        /// Sanitize filename by removing invalid characters
        /// </summary>
        private string SanitizeFilename(string name)
        {
            if (string.IsNullOrEmpty(name)) return "Unnamed";
            
            foreach (char c in Path.GetInvalidFileNameChars())
            {
                name = name.Replace(c, '_');
            }
            return name.Trim();
        }

        #endregion

        #region NWC Export

        private int RunNwcExport(
            Document doc,
            string namingTemplate,
            View3D view3D,
            PdfExporter.UI.NwcExportSettings nwcSettings,
            string targetFolder,
            bool overwriteExisting,
            out string errors)
        {
            errors = "";
            int count = 0;
            var sb = new StringBuilder();

            try
            {
                _progressWindow.SetCurrentItem($"Preparing 3D view '{view3D.Name}'...");

                string baseName = PdfExporter.UI.TemplateEngine.Sanitize(
                    PdfExporter.UI.TemplateEngine.BuildName(namingTemplate, doc, null));
                baseName = ValidateFilename(baseName, targetFolder, ".nwc");

                string targetPath = Path.Combine(targetFolder, baseName + ".nwc");

                if (File.Exists(targetPath))
                {
                    if (overwriteExisting)
                        TryDelete(targetPath);
                    else
                    {
                        targetPath = PdfExporter.UI.TemplateEngine.NextAvailablePath(targetPath);
                        baseName = Path.GetFileNameWithoutExtension(targetPath);
                    }
                }

                _progressWindow.UpdateNwcProgress(0, $"Exporting {baseName}.nwc...");

                bool success = PdfExporter.Utils.NwcApi.TryExport(
                    doc,
                    targetFolder,
                    view3D.Id,
                    baseName,
                    nwcSettings,
                    out string producedPath,
                    out string error);

                if (success)
                {
                    count = 1;
                    _progressWindow.UpdateNwcProgress(1, $"NWC created: {baseName}.nwc");
                }
                else
                {
                    sb.AppendLine($"3D View {view3D.Name}: {error}");
                    _progressWindow.UpdateNwcProgress(1, "NWC export failed");
                }
            }
            catch (Exception ex)
            {
                sb.AppendLine("Exception: " + ex.Message);
            }

            errors = sb.ToString();
            return count;
        }

        #endregion

        #region IFC Export

        private int RunIfcExport(
            Document doc,
            string namingTemplate,
            View3D view3D,
            PdfExporter.UI.IfcExportSettings ifcSettings,
            string targetFolder,
            bool overwriteExisting,
            out string errors)
        {
            errors = "";
            int count = 0;
            var sb = new StringBuilder();

            try
            {
                _progressWindow.SetCurrentItem($"Preparing 3D view '{view3D.Name}'...");

                string baseName = PdfExporter.UI.TemplateEngine.Sanitize(
                    PdfExporter.UI.TemplateEngine.BuildName(namingTemplate, doc, null));
                baseName = ValidateFilename(baseName, targetFolder, ".ifc");

                string targetPath = Path.Combine(targetFolder, baseName + ".ifc");

                if (File.Exists(targetPath))
                {
                    if (overwriteExisting)
                        TryDelete(targetPath);
                    else
                    {
                        targetPath = PdfExporter.UI.TemplateEngine.NextAvailablePath(targetPath);
                        baseName = Path.GetFileNameWithoutExtension(targetPath);
                    }
                }

                _progressWindow.UpdateIfcProgress(0, $"Exporting {baseName}.ifc...");

                bool success = PdfExporter.Utils.IfcApi.TryExport(
                    doc,
                    targetFolder,
                    view3D.Id,
                    baseName,
                    ifcSettings,
                    out string producedPath,
                    out string error);

                if (success)
                {
                    count = 1;
                    _progressWindow.UpdateIfcProgress(1, $"IFC created: {baseName}.ifc");
                }
                else
                {
                    sb.AppendLine($"3D View {view3D.Name}: {error}");
                    _progressWindow.UpdateIfcProgress(1, "IFC export failed");
                }
            }
            catch (Exception ex)
            {
                sb.AppendLine("Exception: " + ex.Message);
            }

            errors = sb.ToString();
            return count;
        }

        #endregion

        #region Shared Helpers

        private string GetSeriesFolder(
            string baseFolder,
            string sheetNumber,
            List<PdfExporter.UI.Models.SeriesFolderMappingData> mappings)
        {
            if (mappings == null || mappings.Count == 0)
                return baseFolder;

            foreach (var mappingData in mappings)
            {
                var mapping = new PdfExporter.UI.Models.SeriesFolderMapping
                {
                    SeriesRange = mappingData.SeriesRange,
                    FolderName = mappingData.FolderName
                };

                if (mapping.IsValid &&
                    !string.IsNullOrWhiteSpace(mapping.FolderName) &&
                    mapping.MatchesSheet(sheetNumber))
                {
                    return Path.Combine(baseFolder, mapping.FolderName);
                }
            }

            return baseFolder;
        }

        private string ValidateFilename(string filename, string folder, string extension)
        {
            int maxTotalPath = 250;
            string fullPath = Path.Combine(folder, filename + extension);

            if (fullPath.Length > maxTotalPath)
            {
                int folderLength = folder.Length;
                int extensionLength = extension.Length;
                int separatorLength = 1;
                int maxFilenameLength = maxTotalPath - folderLength - extensionLength - separatorLength;

                if (maxFilenameLength < 20)
                {
                    filename = "Export_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
                }
                else if (filename.Length > maxFilenameLength)
                {
                    filename = filename.Substring(0, maxFilenameLength);
                    filename = filename.TrimEnd(' ', '_', '-', '.');

                    int lastBrace = filename.LastIndexOf('{');
                    if (lastBrace > 0 && !filename.Substring(lastBrace).Contains('}'))
                    {
                        filename = filename.Substring(0, lastBrace).TrimEnd(' ', '_', '-');
                    }
                }
            }

            filename = PdfExporter.UI.TemplateEngine.Sanitize(filename);

            if (string.IsNullOrWhiteSpace(filename))
            {
                filename = "Export_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
            }

            return filename;
        }

        private static object GetProp(object obj, string propertyName)
        {
            if (obj == null) return null;
            var pi = obj.GetType().GetProperty(propertyName);
            return pi != null ? pi.GetValue(obj) : null;
        }

        private static T Get<T>(object obj, string propertyName, T defaultValue = default(T))
        {
            try
            {
                var val = GetProp(obj, propertyName);
                if (val == null) return defaultValue;
                if (val is T tv) return tv;
                return (T)Convert.ChangeType(val, typeof(T));
            }
            catch { return defaultValue; }
        }

        private static IList<ViewSheet> ToSheetList(object obj)
        {
            var list = new List<ViewSheet>();
            if (obj == null) return list;

            if (obj is IList<ViewSheet> typed) return typed;

            if (obj is IEnumerable ie)
            {
                foreach (var item in ie)
                {
                    if (item is ViewSheet vs) list.Add(vs);
                    else if (item is Element e && e is ViewSheet v) list.Add(v);
                }
            }
            return list;
        }

        private static IList<View> ToViewList(object obj)
        {
            var list = new List<View>();
            if (obj == null) return list;

            if (obj is IList<View> typed) return typed;

            if (obj is IEnumerable ie)
            {
                foreach (var item in ie)
                {
                    if (item is View v && !(item is ViewSheet)) list.Add(v);
                }
            }
            return list;
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }

        private static void TryDeleteDirectory(string dir)
        {
            try
            {
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                    Directory.Delete(dir, true);
            }
            catch { }
        }

        private static void TryOpenFolder(string folderPath)
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = folderPath,
                    UseShellExecute = true,
                    Verb = "open"
                });
            }
            catch
            {
                // ignore failures to open explorer
            }
        }

        #endregion
    }
}
