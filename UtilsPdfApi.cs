using Autodesk.Revit.DB;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace PdfExporter.Utils
{
    public static class PdfApi
    {
        public static bool TryExport(
            Document doc,
            string folder,
            IList<ElementId> ids,
            bool combine,
            string fileNameNoExt,
            PdfExporter.UI.PdfExportSettings pdfSettings,
            out string error)
        {
            error = null;

            try
            {
                if (doc == null || ids == null || ids.Count == 0)
                {
                    error = "Invalid document or views";
                    return false;
                }

                Directory.CreateDirectory(folder);

                var options = new PDFExportOptions
                {
                    Combine = combine,
                    FileName = fileNameNoExt,
                    PaperPlacement = pdfSettings.PaperPlacement == PdfExporter.UI.PdfExportSettings.PaperPlacementType.Center
                        ? PaperPlacementType.Center
                        : PaperPlacementType.LowerLeft,
                    RasterQuality =
                        pdfSettings.RasterQuality == PdfExporter.UI.PdfExportSettings.RasterQualityType.Low ? RasterQualityType.Low :
                        pdfSettings.RasterQuality == PdfExporter.UI.PdfExportSettings.RasterQualityType.Medium ? RasterQualityType.Medium :
                        RasterQualityType.High,
                    ColorDepth =
                        pdfSettings.Colors == PdfExporter.UI.PdfExportSettings.ColorType.Grayscale ? ColorDepthType.GrayScale :
                        pdfSettings.Colors == PdfExporter.UI.PdfExportSettings.ColorType.BlackAndWhite ? ColorDepthType.BlackLine :
                        ColorDepthType.Color,
                    ZoomType = pdfSettings.ZoomMode == PdfExporter.UI.PdfExportSettings.ZoomType.Zoom ? ZoomType.Zoom : ZoomType.FitToPage,
                    HideReferencePlane = pdfSettings.HideReferencePlanes,
                    HideUnreferencedViewTags = pdfSettings.HideUnreferencedViewTags,
                    HideScopeBoxes = pdfSettings.HideScopeBoxes,
                    HideCropBoundaries = pdfSettings.HideCropBoundaries,
                    ReplaceHalftoneWithThinLines = pdfSettings.ReplaceHalftoneWithThinLines,
                    MaskCoincidentLines = pdfSettings.MaskCoincidentLines
                };

                // Optional properties (version-dependent)
                TrySet(options, "OriginOffsetX", pdfSettings.OffsetX / 25.4); // Convert mm to inches
                TrySet(options, "OriginOffsetY", pdfSettings.OffsetY / 25.4);
                TrySet(options, "ViewLinksInBlue", pdfSettings.ViewLinksInBlue);

                if (options.ZoomType == ZoomType.Zoom)
                {
                    TrySet(options, "Zoom", Math.Max(1, Math.Min(1000, pdfSettings.ZoomPercentage)));
                }

                doc.Export(folder, ids, options);

                var expectedPath = Path.Combine(folder, fileNameNoExt + ".pdf");
                if (!WaitForFile(expectedPath, TimeSpan.FromSeconds(60)))
                {
                    error = "PDF file was not created at expected location: " + expectedPath;
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static void TrySet(object obj, string property, object value)
        {
            try
            {
                var pi = obj.GetType().GetProperty(property);
                if (pi != null && pi.CanWrite)
                {
                    if (pi.PropertyType.IsEnum && value is string s)
                        pi.SetValue(obj, Enum.Parse(pi.PropertyType, s));
                    else
                        pi.SetValue(obj, value);
                }
            }
            catch { }
        }

        private static bool WaitForFile(string path, TimeSpan timeout)
        {
            var start = DateTime.UtcNow;
            while ((DateTime.UtcNow - start) < timeout)
            {
                try
                {
                    if (File.Exists(path))
                    {
                        using (var fs = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                        {
                            if (fs.Length > 0) return true;
                        }
                    }
                }
                catch { }
                Thread.Sleep(250);
            }
            return false;
        }
    }
}