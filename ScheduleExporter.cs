using Autodesk.Revit.DB;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace PdfExporter.Utils
{
    /// <summary>
    /// Exports Revit schedules to Excel with formatting preservation
    /// Uses XML Spreadsheet format which Excel opens natively with full formatting
    /// </summary>
    public static class ScheduleExporter
    {
        /// <summary>
        /// Export a schedule to Excel format (.xlsx or .xml) with Revit formatting preserved
        /// </summary>
        public static bool ExportScheduleToExcel(
            Document doc,
            ViewSchedule schedule,
            string outputPath,
            out string error)
        {
            error = null;

            try
            {
                if (doc == null || schedule == null)
                {
                    error = "Invalid document or schedule.";
                    return false;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(outputPath));

                var tableData = schedule.GetTableData();
                var bodySection = tableData.GetSectionData(SectionType.Body);
                var headerSection = tableData.GetSectionData(SectionType.Header);

                int bodyRowCount = bodySection?.NumberOfRows ?? 0;
                int bodyColCount = bodySection?.NumberOfColumns ?? 0;
                int headerRowCount = headerSection?.NumberOfRows ?? 0;
                int headerColCount = headerSection?.NumberOfColumns ?? 0;
                int totalColCount = Math.Max(bodyColCount, headerColCount);

                // Get column widths from Revit
                var colWidths = new double[totalColCount];
                for (int col = 0; col < totalColCount; col++)
                {
                    try
                    {
                        double widthFeet = bodySection.GetColumnWidth(col);
                        double widthPoints = widthFeet * 12.0 * 72.0;
                        colWidths[col] = Math.Max(50, Math.Min(400, widthPoints));
                    }
                    catch
                    {
                        colWidths[col] = 100;
                    }
                }

                // Get row height
                double rowHeight = 15;
                try
                {
                    double heightFeet = bodySection.GetRowHeight(0);
                    rowHeight = Math.Max(12, heightFeet * 12.0 * 72.0);
                }
                catch { }

                var sb = new StringBuilder();

                // XML header
                sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
                sb.AppendLine("<?mso-application progid=\"Excel.Sheet\"?>");
                sb.AppendLine("<Workbook xmlns=\"urn:schemas-microsoft-com:office:spreadsheet\"");
                sb.AppendLine(" xmlns:ss=\"urn:schemas-microsoft-com:office:spreadsheet\">");

                // Styles
                sb.AppendLine("<Styles>");
                sb.AppendLine("<Style ss:ID=\"Default\"><Font ss:FontName=\"Arial\" ss:Size=\"10\"/></Style>");
                sb.AppendLine("<Style ss:ID=\"Title\"><Alignment ss:Horizontal=\"Center\" ss:Vertical=\"Center\"/><Font ss:FontName=\"Arial\" ss:Size=\"10\" ss:Color=\"#CC0000\" ss:Bold=\"1\"/></Style>");
                sb.AppendLine("<Style ss:ID=\"ColLetter\"><Alignment ss:Horizontal=\"Center\" ss:Vertical=\"Center\"/><Font ss:FontName=\"Arial\" ss:Size=\"9\" ss:Color=\"#666666\"/></Style>");
                sb.AppendLine("<Style ss:ID=\"Header\"><Alignment ss:Vertical=\"Center\"/><Font ss:FontName=\"Arial\" ss:Size=\"10\" ss:Color=\"#CC0000\" ss:Italic=\"1\"/></Style>");
                sb.AppendLine("<Style ss:ID=\"Body\"><Alignment ss:Vertical=\"Center\"/><Font ss:FontName=\"Arial\" ss:Size=\"10\"/></Style>");
                sb.AppendLine("<Style ss:ID=\"Number\"><Alignment ss:Horizontal=\"Right\" ss:Vertical=\"Center\"/><Font ss:FontName=\"Arial\" ss:Size=\"10\"/></Style>");
                sb.AppendLine("</Styles>");

                // Worksheet
                string wsName = TruncateSheetName(schedule.Name);
                sb.AppendLine($"<Worksheet ss:Name=\"{EscapeXml(wsName)}\">");
                sb.AppendLine("<Table>");

                // Columns
                for (int col = 0; col < totalColCount; col++)
                {
                    sb.AppendLine($"<Column ss:Width=\"{colWidths[col]:F1}\"/>");
                }

                // Title row
                sb.AppendLine("<Row ss:Height=\"18\">");
                if (totalColCount > 1)
                    sb.AppendLine($"<Cell ss:MergeAcross=\"{totalColCount - 1}\" ss:StyleID=\"Title\">");
                else
                    sb.AppendLine("<Cell ss:StyleID=\"Title\">");
                sb.AppendLine($"<Data ss:Type=\"String\">&lt;{EscapeXml(schedule.Name)}&gt;</Data></Cell></Row>");

                // Column letters
                sb.AppendLine("<Row ss:Height=\"15\">");
                for (int col = 0; col < totalColCount; col++)
                {
                    sb.AppendLine($"<Cell ss:StyleID=\"ColLetter\"><Data ss:Type=\"String\">{GetColumnLetter(col)}</Data></Cell>");
                }
                sb.AppendLine("</Row>");

                // Headers
                if (headerSection != null && headerRowCount > 0)
                {
                    int headerRowIndex = headerRowCount - 1;
                    sb.AppendLine("<Row ss:Height=\"18\">");
                    for (int col = 0; col < headerColCount; col++)
                    {
                        string text = "";
                        try { text = schedule.GetCellText(SectionType.Header, headerRowIndex, col) ?? ""; } catch { }
                        sb.AppendLine($"<Cell ss:StyleID=\"Header\"><Data ss:Type=\"String\">{EscapeXml(text)}</Data></Cell>");
                    }
                    sb.AppendLine("</Row>");
                }

                // Body rows
                for (int row = 0; row < bodyRowCount; row++)
                {
                    sb.AppendLine($"<Row ss:Height=\"{rowHeight:F1}\">");
                    for (int col = 0; col < bodyColCount; col++)
                    {
                        string text = "";
                        try { text = schedule.GetCellText(SectionType.Body, row, col) ?? ""; } catch { }

                        string style = "Body";
                        string dtype = "String";
                        if (double.TryParse(text, out _)) { dtype = "Number"; style = "Number"; }

                        sb.AppendLine($"<Cell ss:StyleID=\"{style}\"><Data ss:Type=\"{dtype}\">{EscapeXml(text)}</Data></Cell>");
                    }
                    sb.AppendLine("</Row>");
                }

                sb.AppendLine("</Table></Worksheet></Workbook>");

                File.WriteAllText(outputPath, sb.ToString(), Encoding.UTF8);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        /// <summary>
        /// Export a single schedule to CSV
        /// </summary>
        public static bool ExportScheduleToCsv(
            Document doc,
            ViewSchedule schedule,
            string outputPath,
            out string error)
        {
            error = null;

            try
            {
                if (doc == null || schedule == null)
                {
                    error = "Invalid document or schedule.";
                    return false;
                }

                var tableData = schedule.GetTableData();
                var sectionData = tableData.GetSectionData(SectionType.Body);

                int rowCount = sectionData.NumberOfRows;
                int colCount = sectionData.NumberOfColumns;

                var sb = new StringBuilder();

                var headerSection = tableData.GetSectionData(SectionType.Header);
                if (headerSection != null && headerSection.NumberOfRows > 0)
                {
                    var headerRow = new List<string>();
                    for (int col = 0; col < headerSection.NumberOfColumns; col++)
                    {
                        string cellText = schedule.GetCellText(SectionType.Header, 0, col);
                        headerRow.Add(EscapeCsvField(cellText));
                    }
                    sb.AppendLine(string.Join(",", headerRow));
                }

                for (int row = 0; row < rowCount; row++)
                {
                    var rowData = new List<string>();
                    for (int col = 0; col < colCount; col++)
                    {
                        string cellText = schedule.GetCellText(SectionType.Body, row, col);
                        rowData.Add(EscapeCsvField(cellText));
                    }
                    sb.AppendLine(string.Join(",", rowData));
                }

                Directory.CreateDirectory(Path.GetDirectoryName(outputPath));
                File.WriteAllText(outputPath, sb.ToString(), Encoding.UTF8);

                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        /// <summary>
        /// Get all schedules from the document
        /// </summary>
        public static List<ViewSchedule> GetAllSchedules(Document doc)
        {
            return new FilteredElementCollector(doc)
                .OfClass(typeof(ViewSchedule))
                .Cast<ViewSchedule>()
                .Where(s => s != null && !s.IsTitleblockRevisionSchedule && !s.IsInternalKeynoteSchedule)
                .OrderBy(s => s.Name)
                .ToList();
        }

        private static string GetColumnLetter(int colIndex)
        {
            string result = "";
            int index = colIndex;
            while (index >= 0)
            {
                result = (char)('A' + index % 26) + result;
                index = index / 26 - 1;
            }
            return result;
        }

        private static string TruncateSheetName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "Schedule";
            char[] invalid = { '\\', '/', '?', '*', '[', ']', ':', '<', '>' };
            foreach (var c in invalid) name = name.Replace(c, '_');
            return name.Length > 31 ? name.Substring(0, 31) : name;
        }

        private static string EscapeXml(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            return value.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
        }

        private static string EscapeCsvField(string field)
        {
            if (string.IsNullOrEmpty(field)) return "";
            if (field.Contains(",") || field.Contains("\"") || field.Contains("\n"))
                return "\"" + field.Replace("\"", "\"\"") + "\"";
            return field;
        }
    }
}
