using Autodesk.Revit.DB;
using System;
using System.Linq;

namespace PdfExporter.Utils
{
    public static class SheetSizeHelper
    {
        public static string GetSizeString(Document doc, ViewSheet sheet)
        {
            try
            {
                if (doc == null || sheet == null)
                    return "";

                // Get titleblock from sheet
                var titleblock = new FilteredElementCollector(doc, sheet.Id)
                    .OfCategory(BuiltInCategory.OST_TitleBlocks)
                    .WhereElementIsNotElementType()
                    .Cast<FamilyInstance>()
                    .FirstOrDefault();

                if (titleblock == null)
                    return "";

                // Get dimensions
                Parameter widthParam = titleblock.get_Parameter(BuiltInParameter.SHEET_WIDTH);
                Parameter heightParam = titleblock.get_Parameter(BuiltInParameter.SHEET_HEIGHT);

                if (widthParam == null || heightParam == null)
                    return "";

                double widthFeet = widthParam.AsDouble();
                double heightFeet = heightParam.AsDouble();

                if (widthFeet <= 0 || heightFeet <= 0)
                    return "";

                // Convert to millimeters (1 foot = 304.8 mm)
                double widthMm = widthFeet * 304.8;
                double heightMm = heightFeet * 304.8;

                // Normalize to landscape
                double w = Math.Max(widthMm, heightMm);
                double h = Math.Min(widthMm, heightMm);

                // Try to match standard size
                string standardSize = GetStandardSizeName(w, h);
                if (!string.IsNullOrEmpty(standardSize))
                    return standardSize;

                // Return dimensions
                return $"{Math.Round(w)} x {Math.Round(h)} mm";
            }
            catch
            {
                return "";
            }
        }

        private static string GetStandardSizeName(double widthMm, double heightMm)
        {
            // ISO A-series
            var isoSizes = new[]
            {
                new { Name = "A0", W = 1189.0, H = 841.0 },
                new { Name = "A1", W = 841.0, H = 594.0 },
                new { Name = "A2", W = 594.0, H = 420.0 },
                new { Name = "A3", W = 420.0, H = 297.0 },
                new { Name = "A4", W = 297.0, H = 210.0 }
            };

            // Architectural sizes (converted to mm)
            const double inch = 25.4;
            var archSizes = new[]
            {
                new { Name = "Arch E", W = 48 * inch, H = 36 * inch },
                new { Name = "Arch E1", W = 42 * inch, H = 30 * inch },
                new { Name = "Arch D", W = 36 * inch, H = 24 * inch },
                new { Name = "Arch C", W = 24 * inch, H = 18 * inch },
                new { Name = "Arch B", W = 18 * inch, H = 12 * inch },
                new { Name = "Arch A", W = 12 * inch, H = 9 * inch }
            };

            const double tolerance = 6.0; // mm

            // Check ISO sizes
            foreach (var size in isoSizes)
            {
                if (Math.Abs(widthMm - size.W) <= tolerance &&
                    Math.Abs(heightMm - size.H) <= tolerance)
                {
                    return size.Name;
                }
            }

            // Check Arch sizes
            foreach (var size in archSizes)
            {
                if (Math.Abs(widthMm - size.W) <= tolerance &&
                    Math.Abs(heightMm - size.H) <= tolerance)
                {
                    return size.Name;
                }
            }

            return null;
        }
    }
}