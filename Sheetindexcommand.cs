// Copyright 2026 Tangent Landscape Architecture
// Licensed under the Apache License, Version 2.0

using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace PdfExporter.Commands
{
    /// <summary>
    /// Drawing Register Generator — exports a formatted drawing register
    /// matching TLA's standard Excel format with project header, section
    /// groupings, revision columns, and professional styling.
    /// </summary>
    [Transaction(TransactionMode.ReadOnly)]
    public class SheetIndexCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                UIDocument uiDoc = commandData.Application.ActiveUIDocument;
                if (uiDoc == null || uiDoc.Document == null)
                {
                    TaskDialog.Show("Drawing Register", "Please open a project first.");
                    return Result.Cancelled;
                }

                Document doc = uiDoc.Document;

                var sheets = new FilteredElementCollector(doc)
                    .OfClass(typeof(ViewSheet))
                    .Cast<ViewSheet>()
                    .Where(s => s != null)
                    .OrderBy(s => s.SheetNumber)
                    .ToList();

                if (sheets.Count == 0)
                {
                    TaskDialog.Show("Drawing Register", "No sheets found in the project.");
                    return Result.Cancelled;
                }

                string projectName = "";
                string projectNumber = "";
                string discipline = "LANDSCAPE";
                try
                {
                    var projInfo = doc.ProjectInformation;
                    if (projInfo != null)
                    {
                        projectName = projInfo.Name ?? "";
                        projectNumber = projInfo.Number ?? "";
                    }
                }
                catch { }

                var allRevisions = GetRevisionColumns(sheets);
                var groups = GroupSheets(sheets);

                var saveDialog = new Microsoft.Win32.SaveFileDialog
                {
                    Title = "Save Drawing Register",
                    Filter = "Excel XML (*.xml)|*.xml|CSV (*.csv)|*.csv",
                    FileName = "DRAWING_REGISTER",
                    DefaultExt = ".xml"
                };

                if (saveDialog.ShowDialog() != true)
                    return Result.Cancelled;

                string filePath = saveDialog.FileName;

                if (filePath.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
                    ExportCsv(filePath, groups, allRevisions);
                else
                    ExportExcelXml(filePath, groups, allRevisions, projectName, projectNumber, discipline);

                TaskDialog.Show("Drawing Register",
                    "Drawing register exported successfully!\n\n" +
                    "Sheets: " + sheets.Count + "\n" +
                    "Sections: " + groups.Count + "\n" +
                    "File: " + filePath);

                try { System.Diagnostics.Process.Start(filePath); } catch { }
                try { AppLogger.Info("Drawing Register exported: " + sheets.Count + " sheets to " + filePath); } catch { }
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                try { AppLogger.Error("Drawing Register failed", ex); } catch { }
                message = ex.Message;
                TaskDialog.Show("Error", "Drawing Register failed:\n\n" + ex.Message);
                return Result.Failed;
            }
        }

        #region Data Collection

        private class SheetData
        {
            public string Number { get; set; }
            public string Name { get; set; }
            public string SheetSize { get; set; }
            public string Scale { get; set; }
            public Dictionary<string, string> Revisions { get; set; } = new Dictionary<string, string>();
        }

        private class SheetGroup
        {
            public string Title { get; set; }
            public List<SheetData> Sheets { get; set; } = new List<SheetData>();
        }

        private List<string> GetRevisionColumns(List<ViewSheet> sheets)
        {
            var revSet = new HashSet<string>();
            foreach (var sheet in sheets)
            {
                try
                {
                    string rev = GetParamValue(sheet, BuiltInParameter.SHEET_CURRENT_REVISION);
                    if (!string.IsNullOrWhiteSpace(rev)) revSet.Add(rev);

                    var revIds = sheet.GetAllRevisionIds();
                    if (revIds != null)
                    {
                        foreach (var revId in revIds)
                        {
                            try
                            {
                                var revision = sheet.Document.GetElement(revId) as Revision;
                                if (revision != null)
                                {
                                    string revNum = revision.RevisionNumber;
                                    if (!string.IsNullOrWhiteSpace(revNum)) revSet.Add(revNum);
                                }
                            }
                            catch { }
                        }
                    }
                }
                catch { }
            }
            return revSet.OrderBy(r => r).ToList();
        }

        private SheetData CollectSheetData(ViewSheet sheet)
        {
            var data = new SheetData();
            data.Number = sheet.SheetNumber ?? "";
            data.Name = (sheet.Name ?? "").ToUpper();
            data.SheetSize = "A1";
            data.Scale = "N.T.S";

            // Sheet size from title block
            try
            {
                var titleBlock = new FilteredElementCollector(sheet.Document, sheet.Id)
                    .OfCategory(BuiltInCategory.OST_TitleBlocks)
                    .FirstElement();
                if (titleBlock != null)
                {
                    foreach (var pName in new[] { "Sheet Size", "Size", "Paper Size", "Format" })
                    {
                        try
                        {
                            var p = titleBlock.LookupParameter(pName);
                            if (p != null && p.HasValue && p.StorageType == StorageType.String)
                            {
                                string val = p.AsString();
                                if (!string.IsNullOrWhiteSpace(val)) { data.SheetSize = val; break; }
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }

            // Scale from viewports
            try
            {
                var viewportIds = sheet.GetAllViewports();
                if (viewportIds != null && viewportIds.Count > 0)
                {
                    var scales = new HashSet<int>();
                    foreach (var vpId in viewportIds)
                    {
                        try
                        {
                            var vp = sheet.Document.GetElement(vpId) as Viewport;
                            if (vp != null)
                            {
                                var view = sheet.Document.GetElement(vp.ViewId) as View;
                                if (view != null)
                                {
                                    var sp = view.get_Parameter(BuiltInParameter.VIEW_SCALE);
                                    if (sp != null && sp.HasValue) scales.Add(sp.AsInteger());
                                }
                            }
                        }
                        catch { }
                    }

                    if (scales.Count == 1)
                        data.Scale = "1:" + scales.First();
                    else if (scales.Count > 1)
                        data.Scale = "AS SHOWN";
                }
            }
            catch { }

            // Revisions
            try
            {
                string currentRev = GetParamValue(sheet, BuiltInParameter.SHEET_CURRENT_REVISION);
                if (!string.IsNullOrWhiteSpace(currentRev))
                    data.Revisions[currentRev] = currentRev;

                var revIds = sheet.GetAllRevisionIds();
                if (revIds != null)
                {
                    foreach (var revId in revIds)
                    {
                        try
                        {
                            var revision = sheet.Document.GetElement(revId) as Revision;
                            if (revision != null)
                            {
                                string revNum = revision.RevisionNumber;
                                if (!string.IsNullOrWhiteSpace(revNum))
                                    data.Revisions[revNum] = revNum;
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }

            return data;
        }

        private List<SheetGroup> GroupSheets(List<ViewSheet> sheets)
        {
            var groups = new Dictionary<string, SheetGroup>(StringComparer.OrdinalIgnoreCase);
            var groupOrder = new List<string>();

            foreach (var sheet in sheets)
            {
                var data = CollectSheetData(sheet);
                string category = DeriveCategory(data.Number, data.Name);

                if (!groups.ContainsKey(category))
                {
                    groups[category] = new SheetGroup { Title = category };
                    groupOrder.Add(category);
                }
                groups[category].Sheets.Add(data);
            }

            return groupOrder.Select(k => groups[k]).ToList();
        }

        private string DeriveCategory(string sheetNumber, string sheetName)
        {
            string n = (sheetName ?? "").ToUpper();

            if (n.Contains("COVER") || n.Contains("LIST OF DRAWING") || n.Contains("MATERIAL SCHEDULE") ||
                n.Contains("GENERAL LANDSCAPE NOTE") || n.Contains("GENERAL NOTE") || n.Contains("LEGEND"))
                return "MASTER PLAN";
            if (n.Contains("MASTER PLAN")) return "MASTER PLAN";
            if (n.Contains("GENERAL ARRANGEMENT") || n.Contains("GENERAL ARRANGMENT")) return "GENERAL ARRANGEMENT LAYOUT";
            if (n.Contains("HARDLANDSCAPE") || n.Contains("HARD LANDSCAPE")) return "HARDLANDSCAPE LAYOUT";
            if (n.Contains("SOIL DEPTH")) return "PLANTING LAYOUT";
            if (n.Contains("PLANTING") && !n.Contains("DETAIL")) return "PLANTING LAYOUT";
            if (n.Contains("LANDSCAPE LEVEL")) return "LANDSCAPE LEVELS LAYOUT";
            if (n.Contains("IRRIGATION") && !n.Contains("DETAIL")) return "IRRIGATION LAYOUT";
            if (n.Contains("MEP") || n.Contains("PUMP ROOM") || n.Contains("HEAT COOL") || n.Contains("SCHEMATIC LINE"))
                return "MEP LAYOUT";
            if (n.Contains("SECTION")) return "LANDSCAPE SECTIONS";
            if (n.Contains("DETAIL") || n.Contains("PAVING") || n.Contains("STEP") || n.Contains("RAMP") ||
                n.Contains("PLANTER WALL") || n.Contains("SEAT") || n.Contains("SHOWER") || n.Contains("BARBECUE") ||
                n.Contains("PADEL") || n.Contains("POT") || n.Contains("FENCE") || n.Contains("GATE") ||
                n.Contains("FHC") || n.Contains("STRUCTURE") || n.Contains("POOL DETAIL") || n.Contains("FURNITURE") ||
                n.Contains("PLAY") || n.Contains("GYM") || n.Contains("SPLASH") || n.Contains("PING PONG") ||
                n.Contains("IRRIGATION DETAIL") || n.Contains("PLANTING DETAIL"))
                return "LANDSCAPE DETAILS";

            // Fallback: try from drawing number series
            if (!string.IsNullOrEmpty(sheetNumber))
            {
                string[] parts = sheetNumber.Split('-');
                if (parts.Length >= 8)
                {
                    string last = parts[parts.Length - 1];
                    if (last.Length >= 4)
                    {
                        string p2 = last.Substring(0, 2);
                        switch (p2)
                        {
                            case "00": return "MASTER PLAN";
                            case "10": return "GENERAL ARRANGEMENT LAYOUT";
                            case "11": return "HARDLANDSCAPE LAYOUT";
                            case "12": return "PLANTING LAYOUT";
                            case "13": return "LANDSCAPE LEVELS LAYOUT";
                            case "30":
                            case "31":
                            case "32":
                            case "33":
                            case "34":
                            case "38":
                            case "39":
                                return "IRRIGATION LAYOUT";
                            case "40": return "MEP LAYOUT";
                            case "50": return "LANDSCAPE SECTIONS";
                            case "61":
                            case "62":
                            case "63":
                            case "64":
                            case "65":
                            case "66":
                            case "67":
                            case "68":
                            case "69":
                            case "81":
                            case "85":
                                return "LANDSCAPE DETAILS";
                        }
                    }
                }
            }

            return "OTHER";
        }

        private string GetParamValue(Element elem, BuiltInParameter bip)
        {
            try
            {
                var p = elem.get_Parameter(bip);
                if (p != null && p.HasValue)
                {
                    if (p.StorageType == StorageType.String) return p.AsString() ?? "";
                    return p.AsValueString() ?? "";
                }
            }
            catch { }
            return "";
        }

        #endregion

        #region Excel XML Export

        private void ExportExcelXml(string filePath, List<SheetGroup> groups, List<string> revColumns,
            string projectName, string projectNumber, string discipline)
        {
            var sb = new StringBuilder();
            int revColCount = Math.Max(3, revColumns.Count);
            int totalCols = 5 + revColCount;

            sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
            sb.AppendLine("<?mso-application progid=\"Excel.Sheet\"?>");
            sb.AppendLine("<Workbook xmlns=\"urn:schemas-microsoft-com:office:spreadsheet\"");
            sb.AppendLine(" xmlns:o=\"urn:schemas-microsoft-com:office:office\"");
            sb.AppendLine(" xmlns:x=\"urn:schemas-microsoft-com:office:excel\"");
            sb.AppendLine(" xmlns:ss=\"urn:schemas-microsoft-com:office:spreadsheet\">");

            // ---- Styles ----
            sb.AppendLine("<Styles>");
            sb.AppendLine("<Style ss:ID=\"Default\" ss:Name=\"Normal\"><Font ss:FontName=\"Calibri\" ss:Size=\"10\"/></Style>");
            sb.AppendLine("<Style ss:ID=\"sProjectTitle\"><Font ss:FontName=\"Calibri\" ss:Size=\"18\" ss:Bold=\"1\"/></Style>");
            sb.AppendLine("<Style ss:ID=\"sProjectInfo\"><Font ss:FontName=\"Calibri\" ss:Size=\"11\" ss:Bold=\"1\"/></Style>");
            sb.AppendLine("<Style ss:ID=\"sSubmission\"><Font ss:FontName=\"Calibri\" ss:Size=\"14\" ss:Bold=\"1\"/></Style>");
            sb.AppendLine("<Style ss:ID=\"sDateLabel\"><Font ss:FontName=\"Calibri\" ss:Size=\"11\" ss:Bold=\"1\"/></Style>");
            sb.AppendLine("<Style ss:ID=\"sDateValue\"><Font ss:FontName=\"Calibri\" ss:Size=\"8\" ss:Bold=\"1\"/></Style>");
            sb.AppendLine("<Style ss:ID=\"sRegisterTitle\"><Font ss:FontName=\"Calibri\" ss:Size=\"14\" ss:Bold=\"1\"/></Style>");

            // Column header
            sb.AppendLine("<Style ss:ID=\"sHeader\">");
            sb.AppendLine("  <Font ss:FontName=\"Calibri\" ss:Size=\"9\" ss:Bold=\"1\"/>");
            sb.AppendLine("  <Alignment ss:Horizontal=\"Center\" ss:Vertical=\"Center\" ss:WrapText=\"1\"/>");
            sb.AppendLine("  <Borders><Border ss:Position=\"Left\" ss:LineStyle=\"Continuous\" ss:Weight=\"1\"/><Border ss:Position=\"Right\" ss:LineStyle=\"Continuous\" ss:Weight=\"1\"/><Border ss:Position=\"Top\" ss:LineStyle=\"Continuous\" ss:Weight=\"1\"/><Border ss:Position=\"Bottom\" ss:LineStyle=\"Continuous\" ss:Weight=\"1\"/></Borders>");
            sb.AppendLine("</Style>");

            // Section header
            sb.AppendLine("<Style ss:ID=\"sSection\">");
            sb.AppendLine("  <Font ss:FontName=\"Calibri\" ss:Size=\"11\" ss:Bold=\"1\"/>");
            sb.AppendLine("  <Interior ss:Color=\"#D6DCE5\" ss:Pattern=\"Solid\"/>");
            sb.AppendLine("  <Borders><Border ss:Position=\"Left\" ss:LineStyle=\"Continuous\" ss:Weight=\"1\"/><Border ss:Position=\"Right\" ss:LineStyle=\"Continuous\" ss:Weight=\"1\"/><Border ss:Position=\"Top\" ss:LineStyle=\"Continuous\" ss:Weight=\"1\"/><Border ss:Position=\"Bottom\" ss:LineStyle=\"Continuous\" ss:Weight=\"1\"/></Borders>");
            sb.AppendLine("</Style>");

            // Data cell left-aligned
            sb.AppendLine("<Style ss:ID=\"sData\">");
            sb.AppendLine("  <Font ss:FontName=\"Calibri\" ss:Size=\"10\"/>");
            sb.AppendLine("  <Borders><Border ss:Position=\"Left\" ss:LineStyle=\"Continuous\" ss:Weight=\"1\"/><Border ss:Position=\"Right\" ss:LineStyle=\"Continuous\" ss:Weight=\"1\"/><Border ss:Position=\"Top\" ss:LineStyle=\"Continuous\" ss:Weight=\"1\"/><Border ss:Position=\"Bottom\" ss:LineStyle=\"Continuous\" ss:Weight=\"1\"/></Borders>");
            sb.AppendLine("</Style>");

            // Data cell centered
            sb.AppendLine("<Style ss:ID=\"sDataC\">");
            sb.AppendLine("  <Font ss:FontName=\"Calibri\" ss:Size=\"10\"/>");
            sb.AppendLine("  <Alignment ss:Horizontal=\"Center\"/>");
            sb.AppendLine("  <Borders><Border ss:Position=\"Left\" ss:LineStyle=\"Continuous\" ss:Weight=\"1\"/><Border ss:Position=\"Right\" ss:LineStyle=\"Continuous\" ss:Weight=\"1\"/><Border ss:Position=\"Top\" ss:LineStyle=\"Continuous\" ss:Weight=\"1\"/><Border ss:Position=\"Bottom\" ss:LineStyle=\"Continuous\" ss:Weight=\"1\"/></Borders>");
            sb.AppendLine("</Style>");

            sb.AppendLine("</Styles>");

            // ---- Worksheet ----
            sb.AppendLine("<Worksheet ss:Name=\"Sheet1\">");
            sb.AppendLine("<Table>");

            // Column widths
            sb.AppendLine("<Column ss:Index=\"1\" ss:Width=\"33\"/>");
            sb.AppendLine("<Column ss:Index=\"2\" ss:Width=\"240\"/>");
            sb.AppendLine("<Column ss:Index=\"3\" ss:Width=\"410\"/>");
            sb.AppendLine("<Column ss:Index=\"4\" ss:Width=\"42\"/>");
            sb.AppendLine("<Column ss:Index=\"5\" ss:Width=\"80\"/>");
            for (int i = 0; i < revColCount; i++)
                sb.AppendLine("<Column ss:Index=\"" + (6 + i) + "\" ss:Width=\"35\"/>");

            // Rows 1-2 blank
            sb.AppendLine("<Row/><Row/>");

            // Row 3: Project title
            sb.AppendLine("<Row ss:Height=\"23\">");
            sb.AppendLine("  <Cell ss:StyleID=\"sProjectTitle\" ss:MergeAcross=\"" + (totalCols - 1) + "\"><Data ss:Type=\"String\">          PROJECT :" + Esc(projectName) + "</Data></Cell>");
            sb.AppendLine("</Row>");

            // Row 4: Project number + submission
            sb.AppendLine("<Row>");
            sb.AppendLine("  <Cell ss:StyleID=\"sProjectInfo\" ss:MergeAcross=\"1\"><Data ss:Type=\"String\">PROJECT NUMBER:" + Esc(projectNumber) + "</Data></Cell>");
            sb.AppendLine("  <Cell ss:StyleID=\"sSubmission\" ss:MergeAcross=\"" + (totalCols - 3) + "\"><Data ss:Type=\"String\">DRAWING REGISTER</Data></Cell>");
            sb.AppendLine("</Row>");

            // Row 5: Discipline
            sb.AppendLine("<Row>");
            sb.AppendLine("  <Cell ss:StyleID=\"sProjectInfo\" ss:MergeAcross=\"1\"><Data ss:Type=\"String\">DISCIPLINE: " + Esc(discipline) + "</Data></Cell>");
            sb.AppendLine("</Row>");

            // Row 6: Date of issue
            sb.AppendLine("<Row><Cell ss:Index=\"5\" ss:StyleID=\"sDateLabel\" ss:MergeAcross=\"" + revColCount + "\"><Data ss:Type=\"String\">DATE OF ISSUE:</Data></Cell></Row>");

            // Rows 7-9: Day/Month/Year
            sb.AppendLine("<Row><Cell ss:Index=\"5\" ss:StyleID=\"sDateValue\"><Data ss:Type=\"String\">DAY</Data></Cell><Cell ss:StyleID=\"sDateValue\"><Data ss:Type=\"String\">" + DateTime.Now.ToString("dd") + "</Data></Cell></Row>");
            sb.AppendLine("<Row><Cell ss:Index=\"5\" ss:StyleID=\"sDateValue\"><Data ss:Type=\"String\">MONTH</Data></Cell><Cell ss:StyleID=\"sDateValue\"><Data ss:Type=\"String\">" + DateTime.Now.ToString("MMM").ToUpper() + "</Data></Cell></Row>");
            sb.AppendLine("<Row><Cell ss:Index=\"5\" ss:StyleID=\"sDateValue\"><Data ss:Type=\"String\">YEAR</Data></Cell><Cell ss:StyleID=\"sDateValue\"><Data ss:Type=\"String\">" + DateTime.Now.ToString("yyyy") + "</Data></Cell></Row>");

            // Row 10: DRAWING REGISTER title
            sb.AppendLine("<Row ss:Height=\"19\"><Cell ss:StyleID=\"sRegisterTitle\" ss:MergeAcross=\"" + (totalCols - 1) + "\"><Data ss:Type=\"String\">DRAWING REGISTER </Data></Cell></Row>");

            // Row 11: Column headers
            sb.AppendLine("<Row ss:Height=\"24\">");
            sb.AppendLine("  <Cell ss:StyleID=\"sHeader\"><Data ss:Type=\"String\">Nos</Data></Cell>");
            sb.AppendLine("  <Cell ss:StyleID=\"sHeader\"><Data ss:Type=\"String\">Drawing number</Data></Cell>");
            sb.AppendLine("  <Cell ss:StyleID=\"sHeader\"><Data ss:Type=\"String\">Drawing title</Data></Cell>");
            sb.AppendLine("  <Cell ss:StyleID=\"sHeader\"><Data ss:Type=\"String\">Sheet size</Data></Cell>");
            sb.AppendLine("  <Cell ss:StyleID=\"sHeader\"><Data ss:Type=\"String\">Scale</Data></Cell>");
            sb.AppendLine("  <Cell ss:StyleID=\"sHeader\" ss:MergeAcross=\"" + (revColCount - 1) + "\"><Data ss:Type=\"String\">Rev. no.</Data></Cell>");
            sb.AppendLine("</Row>");

            // Data rows
            int counter = 0;
            foreach (var group in groups)
            {
                // Section header
                sb.AppendLine("<Row><Cell ss:StyleID=\"sSection\" ss:MergeAcross=\"" + (totalCols - 1) + "\"><Data ss:Type=\"String\">" + Esc(group.Title) + "</Data></Cell></Row>");

                foreach (var sheet in group.Sheets)
                {
                    counter++;
                    sb.AppendLine("<Row>");
                    sb.AppendLine("  <Cell ss:StyleID=\"sDataC\"><Data ss:Type=\"String\">" + counter.ToString("D2") + "</Data></Cell>");
                    sb.AppendLine("  <Cell ss:StyleID=\"sData\"><Data ss:Type=\"String\">" + Esc(sheet.Number) + "</Data></Cell>");
                    sb.AppendLine("  <Cell ss:StyleID=\"sData\"><Data ss:Type=\"String\">" + Esc(sheet.Name) + "</Data></Cell>");
                    sb.AppendLine("  <Cell ss:StyleID=\"sDataC\"><Data ss:Type=\"String\">" + Esc(sheet.SheetSize) + "</Data></Cell>");
                    sb.AppendLine("  <Cell ss:StyleID=\"sDataC\"><Data ss:Type=\"String\">" + Esc(sheet.Scale) + "</Data></Cell>");

                    for (int r = 0; r < revColCount; r++)
                    {
                        string revVal = "";
                        if (r < revColumns.Count && sheet.Revisions.ContainsKey(revColumns[r]))
                            revVal = revColumns[r];
                        sb.AppendLine("  <Cell ss:StyleID=\"sDataC\"><Data ss:Type=\"String\">" + Esc(revVal) + "</Data></Cell>");
                    }
                    sb.AppendLine("</Row>");
                }

                // Blank separator
                sb.AppendLine("<Row/>");
            }

            sb.AppendLine("</Table>");
            sb.AppendLine("</Worksheet>");
            sb.AppendLine("</Workbook>");

            File.WriteAllText(filePath, sb.ToString(), Encoding.UTF8);
        }

        #endregion

        #region CSV Export

        private void ExportCsv(string filePath, List<SheetGroup> groups, List<string> revColumns)
        {
            var sb = new StringBuilder();
            int revColCount = Math.Max(1, revColumns.Count);

            sb.Append("Nos,Drawing number,Drawing title,Sheet size,Scale");
            for (int i = 0; i < revColCount; i++) sb.Append(",Rev " + (i + 1));
            sb.AppendLine();

            int counter = 0;
            foreach (var group in groups)
            {
                sb.AppendLine("\"" + group.Title + "\"");
                foreach (var sheet in group.Sheets)
                {
                    counter++;
                    sb.Append(counter.ToString("D2"));
                    sb.Append(",\"" + CsvEsc(sheet.Number) + "\"");
                    sb.Append(",\"" + CsvEsc(sheet.Name) + "\"");
                    sb.Append(",\"" + CsvEsc(sheet.SheetSize) + "\"");
                    sb.Append(",\"" + CsvEsc(sheet.Scale) + "\"");
                    for (int r = 0; r < revColCount; r++)
                    {
                        string v = (r < revColumns.Count && sheet.Revisions.ContainsKey(revColumns[r])) ? revColumns[r] : "";
                        sb.Append(",\"" + CsvEsc(v) + "\"");
                    }
                    sb.AppendLine();
                }
                sb.AppendLine();
            }

            File.WriteAllText(filePath, sb.ToString(), Encoding.UTF8);
        }

        #endregion

        #region Helpers

        private string Esc(string t) => string.IsNullOrEmpty(t) ? "" :
            t.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;").Replace("'", "&apos;");

        private string CsvEsc(string t) => string.IsNullOrEmpty(t) ? "" : t.Replace("\"", "\"\"");

        #endregion
    }
}