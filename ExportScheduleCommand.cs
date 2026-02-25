using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using WpfGrid = System.Windows.Controls.Grid;
using WpfComboBox = System.Windows.Controls.ComboBox;
using WpfComboBoxItem = System.Windows.Controls.ComboBoxItem;

namespace PdfExporter.Commands
{
    [Transaction(TransactionMode.Manual)]
    [Regeneration(RegenerationOption.Manual)]
    public class ExportScheduleCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                UIApplication uiApp = commandData.Application;
                UIDocument uiDoc = uiApp.ActiveUIDocument;

                if (uiDoc == null)
                {
                    TaskDialog.Show("Error", "No active document. Please open a Revit project first.");
                    return Result.Cancelled;
                }

                Document doc = uiDoc.Document;

                // Get all schedules
                var schedules = new FilteredElementCollector(doc)
                    .OfClass(typeof(ViewSchedule))
                    .Cast<ViewSchedule>()
                    .Where(s => s != null && !s.IsTemplate && !s.IsTitleblockRevisionSchedule)
                    .OrderBy(s => s.Name)
                    .ToList();

                if (schedules.Count == 0)
                {
                    TaskDialog.Show("Schedule to Excel", "No schedules found in the current project.");
                    return Result.Cancelled;
                }

                // Show schedule selection dialog
                var selectedSchedule = ShowScheduleSelectionDialog(schedules);
                if (selectedSchedule == null)
                    return Result.Cancelled;

                // Create save dialog - default to Excel format
                var saveDialog = new Microsoft.Win32.SaveFileDialog
                {
                    Filter = "Excel Files (*.xlsx)|*.xlsx|XML Spreadsheet (*.xml)|*.xml|CSV Files (*.csv)|*.csv",
                    DefaultExt = "xlsx",
                    FileName = SanitizeFileName(selectedSchedule.Name) + "_" + DateTime.Now.ToString("yyyyMMdd"),
                    Title = "Export Schedule to Excel"
                };

                if (saveDialog.ShowDialog() != true)
                    return Result.Cancelled;

                string extension = Path.GetExtension(saveDialog.FileName).ToLower();

                // Export based on selected format
                if (extension == ".csv")
                {
                    ExportScheduleToCsv(doc, selectedSchedule, saveDialog.FileName);
                }
                else
                {
                    // Both .xlsx and .xml use the XML Spreadsheet format
                    // which Excel can open with full formatting
                    ExportScheduleToExcel(doc, selectedSchedule, saveDialog.FileName);
                }

                // Success dialog
                var result = TaskDialog.Show("Export Complete",
                    $"Successfully exported schedule '{selectedSchedule.Name}' to:\n\n{saveDialog.FileName}\n\nWould you like to open the file?",
                    TaskDialogCommonButtons.Yes | TaskDialogCommonButtons.No);

                if (result == TaskDialogResult.Yes)
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = saveDialog.FileName,
                        UseShellExecute = true
                    });
                }

                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                TaskDialog.Show("Error", $"Failed to export schedule:\n\n{ex.Message}");
                return Result.Failed;
            }
        }

        private ViewSchedule ShowScheduleSelectionDialog(List<ViewSchedule> schedules)
        {
            var window = new Window
            {
                Title = "Select Schedule to Export",
                Width = 480,
                Height = 500,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Background = new System.Windows.Media.SolidColorBrush(
                    (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#F8F9FA"))
            };

            var grid = new WpfGrid { Margin = new Thickness(20) };
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Title
            var title = new TextBlock
            {
                Text = "📊 Select a Schedule to Export",
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 15)
            };
            WpfGrid.SetRow(title, 0);
            grid.Children.Add(title);

            // List box for schedules
            var listBox = new ListBox
            {
                Margin = new Thickness(0, 0, 0, 15),
                BorderBrush = new System.Windows.Media.SolidColorBrush(
                    (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#DADCE0")),
                BorderThickness = new Thickness(1)
            };

            foreach (var schedule in schedules)
            {
                listBox.Items.Add(new ListBoxItem { Content = schedule.Name, Tag = schedule });
            }
            listBox.SelectedIndex = 0;

            WpfGrid.SetRow(listBox, 1);
            grid.Children.Add(listBox);

            // Buttons
            var buttonPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };

            ViewSchedule result = null;

            var cancelBtn = new Button
            {
                Content = "Cancel",
                Width = 80,
                Height = 30,
                Margin = new Thickness(0, 0, 10, 0)
            };
            cancelBtn.Click += (s, e) => window.Close();

            var exportBtn = new Button
            {
                Content = "Export",
                Width = 100,
                Height = 30,
                Background = new System.Windows.Media.SolidColorBrush(
                    (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#1A73E8")),
                Foreground = System.Windows.Media.Brushes.White,
                BorderThickness = new Thickness(0)
            };
            exportBtn.Click += (s, e) =>
            {
                if (listBox.SelectedItem is ListBoxItem item && item.Tag is ViewSchedule vs)
                {
                    result = vs;
                    window.Close();
                }
            };

            // Double-click to select
            listBox.MouseDoubleClick += (s, e) =>
            {
                if (listBox.SelectedItem is ListBoxItem item && item.Tag is ViewSchedule vs)
                {
                    result = vs;
                    window.Close();
                }
            };

            buttonPanel.Children.Add(cancelBtn);
            buttonPanel.Children.Add(exportBtn);

            WpfGrid.SetRow(buttonPanel, 2);
            grid.Children.Add(buttonPanel);

            window.Content = grid;
            window.ShowDialog();

            return result;
        }

        /// <summary>
        /// Export schedule to Excel XML format with exact Revit formatting
        /// </summary>
        private void ExportScheduleToExcel(Document doc, ViewSchedule schedule, string filePath)
        {
            var tableData = schedule.GetTableData();
            var bodySection = tableData.GetSectionData(SectionType.Body);
            var headerSection = tableData.GetSectionData(SectionType.Header);

            int bodyRowCount = bodySection?.NumberOfRows ?? 0;
            int bodyColCount = bodySection?.NumberOfColumns ?? 0;
            int headerRowCount = headerSection?.NumberOfRows ?? 0;
            int headerColCount = headerSection?.NumberOfColumns ?? 0;
            int totalColCount = Math.Max(bodyColCount, headerColCount);

            // Get column widths from Revit schedule (convert feet to points)
            var colWidths = new double[totalColCount];
            for (int col = 0; col < totalColCount; col++)
            {
                try
                {
                    double widthFeet = bodySection.GetColumnWidth(col);
                    // Convert feet to points (1 foot = 12 inches, 1 inch = 72 points)
                    double widthPoints = widthFeet * 12.0 * 72.0;
                    colWidths[col] = Math.Max(50, Math.Min(400, widthPoints));
                }
                catch
                {
                    colWidths[col] = 100; // Default width
                }
            }

            // Get row height from schedule (default ~15 points)
            double rowHeight = 15;
            try
            {
                double heightFeet = bodySection.GetRowHeight(0);
                rowHeight = Math.Max(12, heightFeet * 12.0 * 72.0);
            }
            catch { }

            var sb = new StringBuilder();

            // XML Spreadsheet header
            sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
            sb.AppendLine("<?mso-application progid=\"Excel.Sheet\"?>");
            sb.AppendLine("<Workbook xmlns=\"urn:schemas-microsoft-com:office:spreadsheet\"");
            sb.AppendLine(" xmlns:o=\"urn:schemas-microsoft-com:office:office\"");
            sb.AppendLine(" xmlns:x=\"urn:schemas-microsoft-com:office:excel\"");
            sb.AppendLine(" xmlns:ss=\"urn:schemas-microsoft-com:office:spreadsheet\"");
            sb.AppendLine(" xmlns:html=\"http://www.w3.org/TR/REC-html40\">");

            // Document properties
            sb.AppendLine("<DocumentProperties xmlns=\"urn:schemas-microsoft-com:office:office\">");
            sb.AppendLine($"<Title>{EscapeXml(schedule.Name)}</Title>");
            sb.AppendLine($"<Author>TLA Exporter</Author>");
            sb.AppendLine($"<Created>{DateTime.Now:yyyy-MM-ddTHH:mm:ss}Z</Created>");
            sb.AppendLine("</DocumentProperties>");

            // Styles - Match Revit schedule appearance exactly
            sb.AppendLine("<Styles>");

            // Default style
            sb.AppendLine("<Style ss:ID=\"Default\" ss:Name=\"Normal\">");
            sb.AppendLine("<Alignment ss:Vertical=\"Center\"/>");
            sb.AppendLine("<Font ss:FontName=\"Arial\" ss:Size=\"10\" ss:Color=\"#000000\"/>");
            sb.AppendLine("</Style>");

            // Title style (red, bold, centered) - matches "<Working_Sheet List>"
            sb.AppendLine("<Style ss:ID=\"Title\">");
            sb.AppendLine("<Alignment ss:Horizontal=\"Center\" ss:Vertical=\"Center\"/>");
            sb.AppendLine("<Font ss:FontName=\"Arial\" ss:Size=\"10\" ss:Color=\"#CC0000\" ss:Bold=\"1\"/>");
            sb.AppendLine("</Style>");

            // Column letter style (A, B, C, D - gray, centered)
            sb.AppendLine("<Style ss:ID=\"ColLetter\">");
            sb.AppendLine("<Alignment ss:Horizontal=\"Center\" ss:Vertical=\"Center\"/>");
            sb.AppendLine("<Font ss:FontName=\"Arial\" ss:Size=\"9\" ss:Color=\"#666666\"/>");
            sb.AppendLine("</Style>");

            // Header style (red, italic) - matches "Sheet Number", "Sheet Name", etc.
            sb.AppendLine("<Style ss:ID=\"Header\">");
            sb.AppendLine("<Alignment ss:Vertical=\"Center\"/>");
            sb.AppendLine("<Font ss:FontName=\"Arial\" ss:Size=\"10\" ss:Color=\"#CC0000\" ss:Italic=\"1\"/>");
            sb.AppendLine("</Style>");

            // Body style (normal black text)
            sb.AppendLine("<Style ss:ID=\"Body\">");
            sb.AppendLine("<Alignment ss:Vertical=\"Center\"/>");
            sb.AppendLine("<Font ss:FontName=\"Arial\" ss:Size=\"10\" ss:Color=\"#000000\"/>");
            sb.AppendLine("</Style>");

            // Number style (right aligned)
            sb.AppendLine("<Style ss:ID=\"Number\">");
            sb.AppendLine("<Alignment ss:Horizontal=\"Right\" ss:Vertical=\"Center\"/>");
            sb.AppendLine("<Font ss:FontName=\"Arial\" ss:Size=\"10\" ss:Color=\"#000000\"/>");
            sb.AppendLine("</Style>");

            sb.AppendLine("</Styles>");

            // Worksheet
            string wsName = TruncateSheetName(schedule.Name);
            sb.AppendLine($"<Worksheet ss:Name=\"{EscapeXml(wsName)}\">");
            sb.AppendLine("<Table>");

            // Column definitions with exact widths from Revit
            for (int col = 0; col < totalColCount; col++)
            {
                sb.AppendLine($"<Column ss:AutoFitWidth=\"0\" ss:Width=\"{colWidths[col]:F1}\"/>");
            }

            // Row 1: Schedule Title (red, centered, merged)
            sb.AppendLine("<Row ss:Height=\"18\">");
            if (totalColCount > 1)
            {
                sb.AppendLine($"<Cell ss:MergeAcross=\"{totalColCount - 1}\" ss:StyleID=\"Title\">");
            }
            else
            {
                sb.AppendLine("<Cell ss:StyleID=\"Title\">");
            }
            sb.AppendLine($"<Data ss:Type=\"String\">&lt;{EscapeXml(schedule.Name)}&gt;</Data>");
            sb.AppendLine("</Cell>");
            sb.AppendLine("</Row>");

            // Row 2: Column letters (A, B, C, D...)
            sb.AppendLine("<Row ss:Height=\"15\">");
            for (int col = 0; col < totalColCount; col++)
            {
                string colLetter = GetColumnLetter(col);
                sb.AppendLine($"<Cell ss:StyleID=\"ColLetter\"><Data ss:Type=\"String\">{colLetter}</Data></Cell>");
            }
            sb.AppendLine("</Row>");

            // Row 3: Column Headers (red, italic)
            if (headerSection != null && headerRowCount > 0)
            {
                // Use last header row as column names
                int headerRowIndex = headerRowCount - 1;

                sb.AppendLine("<Row ss:Height=\"18\">");
                for (int col = 0; col < headerColCount; col++)
                {
                    string headerText = "";
                    try
                    {
                        headerText = schedule.GetCellText(SectionType.Header, headerRowIndex, col) ?? "";
                    }
                    catch { }
                    sb.AppendLine($"<Cell ss:StyleID=\"Header\"><Data ss:Type=\"String\">{EscapeXml(headerText)}</Data></Cell>");
                }
                sb.AppendLine("</Row>");
            }

            // Data rows (normal black text)
            for (int row = 0; row < bodyRowCount; row++)
            {
                sb.AppendLine($"<Row ss:Height=\"{rowHeight:F1}\">");
                for (int col = 0; col < bodyColCount; col++)
                {
                    string cellValue = "";
                    try
                    {
                        cellValue = schedule.GetCellText(SectionType.Body, row, col) ?? "";
                    }
                    catch { }

                    // Determine if numeric
                    string styleId = "Body";
                    string dataType = "String";

                    if (double.TryParse(cellValue, out _))
                    {
                        dataType = "Number";
                        styleId = "Number";
                    }

                    sb.AppendLine($"<Cell ss:StyleID=\"{styleId}\"><Data ss:Type=\"{dataType}\">{EscapeXml(cellValue)}</Data></Cell>");
                }
                sb.AppendLine("</Row>");
            }

            sb.AppendLine("</Table>");

            // Freeze panes (header rows)
            sb.AppendLine("<WorksheetOptions xmlns=\"urn:schemas-microsoft-com:office:excel\">");
            sb.AppendLine("<FreezePanes/>");
            sb.AppendLine("<FrozenNoSplit/>");
            sb.AppendLine("<SplitHorizontal>3</SplitHorizontal>");
            sb.AppendLine("<TopRowBottomPane>3</TopRowBottomPane>");
            sb.AppendLine("<ActivePane>2</ActivePane>");
            sb.AppendLine("</WorksheetOptions>");

            sb.AppendLine("</Worksheet>");
            sb.AppendLine("</Workbook>");

            // Write file
            File.WriteAllText(filePath, sb.ToString(), Encoding.UTF8);
        }

        /// <summary>
        /// Export schedule to CSV format
        /// </summary>
        private void ExportScheduleToCsv(Document doc, ViewSchedule schedule, string filePath)
        {
            var tableData = schedule.GetTableData();
            var bodySection = tableData.GetSectionData(SectionType.Body);
            var headerSection = tableData.GetSectionData(SectionType.Header);

            int bodyRowCount = bodySection?.NumberOfRows ?? 0;
            int bodyColCount = bodySection?.NumberOfColumns ?? 0;
            int headerColCount = headerSection?.NumberOfColumns ?? 0;

            var sb = new StringBuilder();

            // Header row
            if (headerSection != null && headerSection.NumberOfRows > 0)
            {
                int headerRowIndex = headerSection.NumberOfRows - 1;
                var headerCells = new List<string>();
                for (int col = 0; col < headerColCount; col++)
                {
                    string headerText = "";
                    try
                    {
                        headerText = schedule.GetCellText(SectionType.Header, headerRowIndex, col) ?? "";
                    }
                    catch { }
                    headerCells.Add(EscapeCsv(headerText));
                }
                sb.AppendLine(string.Join(",", headerCells));
            }

            // Data rows
            for (int row = 0; row < bodyRowCount; row++)
            {
                var rowCells = new List<string>();
                for (int col = 0; col < bodyColCount; col++)
                {
                    string cellValue = "";
                    try
                    {
                        cellValue = schedule.GetCellText(SectionType.Body, row, col) ?? "";
                    }
                    catch { }
                    rowCells.Add(EscapeCsv(cellValue));
                }
                sb.AppendLine(string.Join(",", rowCells));
            }

            File.WriteAllText(filePath, sb.ToString(), Encoding.UTF8);
        }

        private string GetColumnLetter(int colIndex)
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

        private string TruncateSheetName(string name)
        {
            if (string.IsNullOrEmpty(name))
                return "Schedule";

            char[] invalid = new[] { '\\', '/', '?', '*', '[', ']', ':', '<', '>' };
            foreach (var c in invalid)
            {
                name = name.Replace(c, '_');
            }

            if (name.Length > 31)
                name = name.Substring(0, 31);

            return name.Trim();
        }

        private string EscapeCsv(string value)
        {
            if (string.IsNullOrEmpty(value))
                return "";

            if (value.Contains(",") || value.Contains("\"") || value.Contains("\n") || value.Contains("\r"))
            {
                return "\"" + value.Replace("\"", "\"\"") + "\"";
            }
            return value;
        }

        private string EscapeXml(string value)
        {
            if (string.IsNullOrEmpty(value))
                return "";

            return value
                .Replace("&", "&amp;")
                .Replace("<", "&lt;")
                .Replace(">", "&gt;")
                .Replace("\"", "&quot;")
                .Replace("'", "&apos;");
        }

        private string SanitizeFileName(string name)
        {
            var invalid = Path.GetInvalidFileNameChars();
            return string.Join("_", name.Split(invalid, StringSplitOptions.RemoveEmptyEntries));
        }
    }
}
