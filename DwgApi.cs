using Autodesk.Revit.DB;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PdfExporter.Utils
{
    public static class DwgApi
    {
        /// <summary>
        /// Export a single sheet directly to the destination folder
        /// Support files are collected but NOT moved yet - they'll be moved to central Link Images folder
        /// </summary>
        public static bool ExportSheetToFolder(
            Document doc,
            ViewSheet sheet,
            object dwgSettings,
            string destinationFolder,
            string baseFileName,
            bool overwriteExisting,
            out List<string> supportFiles,
            out string error)
        {
            supportFiles = new List<string>();
            error = null;

            if (doc == null || sheet == null)
            {
                error = "Invalid document or sheet.";
                return false;
            }

            try
            {
                // Create temporary export folder
                string tempFolder = Path.Combine(
                    Path.GetTempPath(),
                    "PdfExporter_DWG_Temp",
                    Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(tempFolder);

                try
                {
                    // Get export settings
                    string exportSetupName = GetString(dwgSettings, "ExportSetupName");
                    bool allowExternal = GetBool(dwgSettings, "ExportViewsAndLinksAsXrefs");
                    bool bindImagesAsOle = GetBool(dwgSettings, "BindImagesAsOle");
                    bool cleanPcpFiles = GetBool(dwgSettings, "CleanPcpFiles");

                    var options = CreateDwgExportOptions(doc, exportSetupName, allowExternal, bindImagesAsOle, cleanPcpFiles);

                    // Export to temp folder
                    string exportName = SanitizeFileNameToken(sheet.SheetNumber ?? baseFileName);
                    if (string.IsNullOrWhiteSpace(exportName))
                        exportName = baseFileName;

                    var viewIds = new List<ElementId> { sheet.Id };
                    doc.Export(tempFolder, exportName, viewIds, options);

                    // Find the export subfolder (Revit creates a subfolder with the export name)
                    string exportSubfolder = Path.Combine(tempFolder, exportName);
                    if (!Directory.Exists(exportSubfolder))
                        exportSubfolder = tempFolder;

                    // Find all exported DWG files
                    var dwgFiles = Directory.GetFiles(exportSubfolder, "*.dwg", SearchOption.AllDirectories)
                        .Select(f => new FileInfo(f))
                        .OrderByDescending(fi => fi.Length)
                        .ToList();

                    if (dwgFiles.Count == 0)
                    {
                        error = "No DWG files were produced.";
                        return false;
                    }

                    // Move DWG files to destination immediately so they appear in real-time
                    var mainDwg = dwgFiles.First();
                    string destDwgPath = Path.Combine(destinationFolder, baseFileName + ".dwg");

                    // Handle existing file
                    if (File.Exists(destDwgPath))
                    {
                        if (overwriteExisting)
                        {
                            try { File.Delete(destDwgPath); } catch { }
                        }
                        else
                        {
                            destDwgPath = NextAvailablePath(destDwgPath);
                        }
                    }

                    // Move main DWG to destination immediately
                    File.Move(mainDwg.FullName, destDwgPath);

                    // Move any additional DWG files (xrefs, etc.)
                    foreach (var dwgFile in dwgFiles.Skip(1))
                    {
                        string destPath = Path.Combine(destinationFolder, dwgFile.Name);
                        if (File.Exists(destPath))
                        {
                            if (overwriteExisting)
                                try { File.Delete(destPath); } catch { }
                            else
                                destPath = NextAvailablePath(destPath);
                        }
                        File.Move(dwgFile.FullName, destPath);
                    }

                    // Collect support files (images, PCP, etc.) but DON'T move them yet
                    // They will be moved to a central Link Images folder later
                    supportFiles = CollectSupportFiles(exportSubfolder);

                    return true;
                }
                finally
                {
                    // Clean up temp folder EXCEPT support files that we collected
                    CleanupTempFolder(tempFolder, supportFiles);
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        /// <summary>
        /// Alternative overload without support files output for backward compatibility
        /// </summary>
        public static bool ExportSheetToFolder(
            Document doc,
            ViewSheet sheet,
            object dwgSettings,
            string destinationFolder,
            string baseFileName,
            bool overwriteExisting,
            out string error)
        {
            List<string> supportFiles;
            return ExportSheetToFolder(doc, sheet, dwgSettings, destinationFolder,
                baseFileName, overwriteExisting, out supportFiles, out error);
        }

        /// <summary>
        /// Collect all support files from the export folder
        /// </summary>
        private static List<string> CollectSupportFiles(string sourceFolder)
        {
            var supportFiles = new List<string>();

            if (!Directory.Exists(sourceFolder))
                return supportFiles;

            try
            {
                // File patterns for support files (images, PCP, etc.)
                var supportFilePatterns = new[]
                {
                    "*.jpg", "*.jpeg", "*.png", "*.bmp", "*.tif", "*.tiff",
                    "*.gif", "*.pcp", "*.pc3", "*.ctb", "*.stb", "*.pdf",
                    "*.dwf", "*.plt", "*.log", "*.dxf", "*.sat"
                };

                // Find all support files
                foreach (var pattern in supportFilePatterns)
                {
                    supportFiles.AddRange(
                        Directory.GetFiles(sourceFolder, pattern, SearchOption.AllDirectories));
                }
            }
            catch
            {
                // Continue even if we can't collect all files
            }

            return supportFiles;
        }

        /// <summary>
        /// Clean up temp folder but preserve files we want to keep
        /// </summary>
        private static void CleanupTempFolder(string tempFolder, List<string> filesToKeep)
        {
            try
            {
                if (!Directory.Exists(tempFolder))
                    return;

                // First, move files we want to keep to a safe temporary location
                string safeFolder = null;
                if (filesToKeep != null && filesToKeep.Count > 0)
                {
                    safeFolder = Path.Combine(Path.GetTempPath(), $"DWG_Support_{Guid.NewGuid():N}");
                    Directory.CreateDirectory(safeFolder);

                    for (int i = 0; i < filesToKeep.Count; i++)
                    {
                        try
                        {
                            string source = filesToKeep[i];
                            if (File.Exists(source))
                            {
                                string fileName = Path.GetFileName(source);
                                string dest = Path.Combine(safeFolder, $"{i}_{fileName}");
                                File.Move(source, dest);
                                filesToKeep[i] = dest; // Update path to new location
                            }
                        }
                        catch { }
                    }
                }

                // Now delete the entire temp folder
                Directory.Delete(tempFolder, true);
            }
            catch
            {
                // Cleanup is best-effort
            }
        }

        /// <summary>
        /// Move support files to a central Link Images folder
        /// </summary>
        public static void MoveSupportFilesToCentralFolder(
            List<string> supportFiles,
            string centralLinkImagesFolder)
        {
            if (supportFiles == null || supportFiles.Count == 0)
                return;

            try
            {
                Directory.CreateDirectory(centralLinkImagesFolder);

                foreach (var sourceFile in supportFiles)
                {
                    try
                    {
                        if (!File.Exists(sourceFile))
                            continue;

                        string fileName = Path.GetFileName(sourceFile);
                        string destFile = Path.Combine(centralLinkImagesFolder, fileName);

                        // Handle duplicate filenames
                        if (File.Exists(destFile))
                        {
                            string nameWithoutExt = Path.GetFileNameWithoutExtension(fileName);
                            string ext = Path.GetExtension(fileName);
                            int counter = 1;

                            do
                            {
                                destFile = Path.Combine(centralLinkImagesFolder,
                                    $"{nameWithoutExt}_{counter}{ext}");
                                counter++;
                            } while (File.Exists(destFile));
                        }

                        File.Move(sourceFile, destFile);
                    }
                    catch
                    {
                        // Continue with other files if one fails
                    }
                }

                // Clean up the temporary safe folder if it exists
                var tempDirs = supportFiles
                    .Select(f => Path.GetDirectoryName(f))
                    .Where(d => !string.IsNullOrEmpty(d) && d.Contains("DWG_Support_"))
                    .Distinct()
                    .ToList();

                foreach (var dir in tempDirs)
                {
                    try
                    {
                        if (Directory.Exists(dir))
                            Directory.Delete(dir, true);
                    }
                    catch { }
                }
            }
            catch
            {
                // Support file organization is non-critical
            }
        }

        /// <summary>
        /// Get next available file path if file exists
        /// </summary>
        private static string NextAvailablePath(string path)
        {
            if (!File.Exists(path))
                return path;

            string dir = Path.GetDirectoryName(path);
            string nameWithoutExt = Path.GetFileNameWithoutExtension(path);
            string ext = Path.GetExtension(path);

            int counter = 1;
            string newPath;
            do
            {
                newPath = Path.Combine(dir, $"{nameWithoutExt}_{counter}{ext}");
                counter++;
            } while (File.Exists(newPath));

            return newPath;
        }

        // Result class for compatibility
        public class DwgExportResult
        {
            public ElementId SheetId { get; set; }
            public string SheetNumber { get; set; }
            public string TempFolder { get; set; }
            public string ProducedFolder { get; set; }
            public string MainDwgPath { get; set; }
            public List<string> SupportFiles { get; set; }
            public bool Success { get; set; }
            public string Error { get; set; }

            public DwgExportResult()
            {
                SupportFiles = new List<string>();
            }

            public void Cleanup()
            {
                try
                {
                    if (!string.IsNullOrEmpty(TempFolder) && Directory.Exists(TempFolder))
                        Directory.Delete(TempFolder, true);
                }
                catch { }
            }
        }

        // Keep backward compatibility method
        public static bool TryExportAllSheets(
            Document doc,
            IList<ViewSheet> sheets,
            object dwgSettings,
            out string stagingRoot,
            out string producedRoot,
            out Dictionary<ElementId, string> sheetMainRelativePaths,
            out string error)
        {
            stagingRoot = Path.Combine(Path.GetTempPath(), "PdfExporter_DWG", Guid.NewGuid().ToString("N"));
            producedRoot = stagingRoot;
            sheetMainRelativePaths = new Dictionary<ElementId, string>();
            error = null;

            Directory.CreateDirectory(stagingRoot);
            var allSupportFiles = new List<string>();

            foreach (var sheet in sheets)
            {
                string fileName = SanitizeFileNameToken(sheet.SheetNumber ?? "Sheet");
                List<string> supportFiles;
                bool success = ExportSheetToFolder(
                    doc, sheet, dwgSettings,
                    stagingRoot, fileName, true,
                    out supportFiles, out string sheetError);

                if (success)
                {
                    sheetMainRelativePaths[sheet.Id] = fileName + ".dwg";
                    allSupportFiles.AddRange(supportFiles);
                }
                else if (!string.IsNullOrWhiteSpace(sheetError))
                {
                    error = (error ?? "") + Environment.NewLine + sheetError;
                }
            }

            // Move all support files to central Link Images folder
            if (allSupportFiles.Count > 0)
            {
                string linkImagesFolder = Path.Combine(stagingRoot, "Link Images");
                MoveSupportFilesToCentralFolder(allSupportFiles, linkImagesFolder);
            }

            return sheetMainRelativePaths.Count > 0;
        }

        // Helper methods remain the same
        private static DWGExportOptions CreateDwgExportOptions(
            Document doc,
            string exportSetupName,
            bool allowExternal,
            bool bindImagesAsOle,
            bool cleanPcpFiles)
        {
            DWGExportOptions options = null;

            // Try to get options from named export setup
            if (!string.IsNullOrEmpty(exportSetupName) && 
                exportSetupName != "<in-session export setup>")
            {
                try
                {
                    // Find the export setup by name
                    var exportSetup = new FilteredElementCollector(doc)
                        .OfClass(typeof(ExportDWGSettings))
                        .Cast<ExportDWGSettings>()
                        .FirstOrDefault(s => s.Name == exportSetupName);

                    if (exportSetup != null)
                    {
                        // Get options from the named setup
                        options = exportSetup.GetDWGExportOptions();
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Error getting DWG export setup: {ex.Message}");
                }
            }

            // If no setup found or using in-session, create default options
            if (options == null)
            {
                options = new DWGExportOptions();
                
                TrySetEnum(options, "ExportOfSolids", "Polymesh");
                TrySetEnum(options, "FileVersion", "R2013");
                TrySetBool(options, "SharedCoords", true);
            }

            // Apply user overrides
            TrySetBool(options, "ExportViewsOnSheets", true);
            TrySetBool(options, "ExportViewsOnSheetsAsExternalReferences", allowExternal);
            TrySetBool(options, "ExportLinkedFilesAsExternalReferences", allowExternal);
            TrySetBool(options, "ExportViewsAsExternalReferences", allowExternal);
            TrySetBool(options, "ExportLinksAsExternalReferences", allowExternal);
            TrySetBool(options, "MergedViews", !allowExternal);

            TrySetBool(options, "BindImagesAsOLE", bindImagesAsOle);
            TrySetBool(options, "CleanPCPFilesAfterExport", cleanPcpFiles);
            TrySetBool(options, "RemovePCPFiles", cleanPcpFiles);

            return options;
        }

        private static string GetString(object settings, string propName)
        {
            try
            {
                var type = settings?.GetType();
                if (type == null) return null;

                var pi = type.GetProperty(propName);
                if (pi == null) return null;

                var val = pi.GetValue(settings);
                return val?.ToString();
            }
            catch { }

            return null;
        }

        private static bool GetBool(object settings, string propName)
        {
            try
            {
                var type = settings?.GetType();
                if (type == null) return false;

                var pi = type.GetProperty(propName);
                if (pi == null) return false;

                var val = pi.GetValue(settings);
                if (val is bool b) return b;
                if (val != null) return Convert.ToBoolean(val);
            }
            catch { }

            return false;
        }

        private static void TrySetBool(object obj, string propertyName, bool value)
        {
            if (obj == null) return;

            try
            {
                var type = obj.GetType();
                var pi = type.GetProperty(propertyName);
                if (pi != null && pi.CanWrite && pi.PropertyType == typeof(bool))
                    pi.SetValue(obj, value, null);
            }
            catch { }
        }

        private static void TrySetEnum(object obj, string propertyName, string enumName)
        {
            if (obj == null) return;

            try
            {
                var type = obj.GetType();
                var pi = type.GetProperty(propertyName);
                if (pi != null && pi.CanWrite && pi.PropertyType.IsEnum)
                {
                    var val = Enum.Parse(pi.PropertyType, enumName);
                    pi.SetValue(obj, val, null);
                }
            }
            catch { }
        }

        private static string SanitizeFileNameToken(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return string.Empty;

            foreach (char c in Path.GetInvalidFileNameChars())
                name = name.Replace(c, '_');

            return name.Trim();
        }

        private static string GetRelativePath(string basePath, string path)
        {
            if (string.IsNullOrEmpty(basePath))
                return path;

            if (string.IsNullOrEmpty(path))
                return string.Empty;

            Uri baseUri = new Uri(AppendDirectorySeparatorChar(basePath));
            Uri pathUri = new Uri(path);

            if (!string.Equals(baseUri.Scheme, pathUri.Scheme, StringComparison.OrdinalIgnoreCase))
                return path;

            Uri relativeUri = baseUri.MakeRelativeUri(pathUri);
            string relativePath = Uri.UnescapeDataString(relativeUri.ToString());

            if (string.Equals(pathUri.Scheme, Uri.UriSchemeFile, StringComparison.OrdinalIgnoreCase))
                relativePath = relativePath.Replace('/', Path.DirectorySeparatorChar);

            return relativePath;
        }

        private static string AppendDirectorySeparatorChar(string path)
        {
            if (string.IsNullOrEmpty(path))
                return path;

            char lastChar = path[path.Length - 1];
            if (lastChar == Path.DirectorySeparatorChar || lastChar == Path.AltDirectorySeparatorChar)
                return path;

            return path + Path.DirectorySeparatorChar;
        }

        private static bool FileNameStartsWithToken(FileInfo fi, string token)
        {
            if (fi == null || string.IsNullOrEmpty(token))
                return false;

            string fname = Path.GetFileNameWithoutExtension(fi.Name);
            return fname.StartsWith(token, StringComparison.OrdinalIgnoreCase);
        }
    }
}