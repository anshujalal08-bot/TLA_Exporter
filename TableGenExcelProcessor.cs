using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Xml;

namespace PdfExporter.TableGen
{
    /// <summary>
    /// Excel processor that reads xlsx files without external dependencies
    /// Uses System.IO.Packaging to read the xlsx (which is a ZIP file with XML)
    /// </summary>
    public class ExcelProcessor
    {
        private Dictionary<int, string> _sharedStrings;
        private Dictionary<string, CellStyleInfo> _cellStyles;
        private Dictionary<int, double> _columnWidths;
        private Dictionary<int, double> _rowHeights;
        private double _defaultColWidthPixels = 64;  // Default ~8.43 chars converted to pixels
        private double _defaultRowHeight = 15;       // Default row height in points

        public ExcelProcessor()
        {
            _sharedStrings = new Dictionary<int, string>();
            _cellStyles = new Dictionary<string, CellStyleInfo>();
            _columnWidths = new Dictionary<int, double>();
            _rowHeights = new Dictionary<int, double>();
        }

        /// <summary>
        /// Get list of worksheets in the Excel file
        /// </summary>
        public List<string> GetWorksheetNames(string filePath)
        {
            var worksheets = new List<string>();

            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
            {
                return worksheets;
            }

            try
            {
                // Copy to temp file to avoid file lock issues
                string tempFile = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString() + ".xlsx");
                File.Copy(filePath, tempFile, true);

                try
                {
                    using (var package = Package.Open(tempFile, FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        var workbookUri = new Uri("/xl/workbook.xml", UriKind.Relative);
                        if (!package.PartExists(workbookUri))
                        {
                            System.Diagnostics.Debug.WriteLine("workbook.xml not found in package");
                            return worksheets;
                        }

                        var workbookPart = package.GetPart(workbookUri);
                        using (var stream = workbookPart.GetStream())
                        {
                            var doc = new XmlDocument();
                            doc.Load(stream);

                            var nsmgr = new XmlNamespaceManager(doc.NameTable);
                            nsmgr.AddNamespace("x", "http://schemas.openxmlformats.org/spreadsheetml/2006/main");

                            var sheetNodes = doc.SelectNodes("//x:sheet", nsmgr);
                            if (sheetNodes != null && sheetNodes.Count > 0)
                            {
                                foreach (XmlNode node in sheetNodes)
                                {
                                    var nameAttr = node.Attributes?["name"];
                                    if (nameAttr != null && !string.IsNullOrEmpty(nameAttr.Value))
                                    {
                                        worksheets.Add(nameAttr.Value);
                                        System.Diagnostics.Debug.WriteLine($"Found worksheet: {nameAttr.Value}");
                                    }
                                }
                            }
                            else
                            {
                                System.Diagnostics.Debug.WriteLine("No sheet nodes found");
                            }
                        }
                    }
                }
                finally
                {
                    // Clean up temp file
                    try { File.Delete(tempFile); } catch { }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error reading worksheets: {ex.Message}");
                System.Windows.MessageBox.Show($"Error reading Excel file:\n{ex.Message}", "Excel Read Error",
                    System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
            }

            return worksheets;
        }

        /// <summary>
        /// Get named ranges and tables from the Excel file
        /// </summary>
        public List<NamedRangeInfo> GetNamedRanges(string filePath)
        {
            var ranges = new List<NamedRangeInfo>();

            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
            {
                return ranges;
            }

            try
            {
                // Copy to temp file to avoid file lock issues
                string tempFile = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString() + ".xlsx");
                File.Copy(filePath, tempFile, true);

                try
                {
                    using (var package = Package.Open(tempFile, FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        var workbookUri = new Uri("/xl/workbook.xml", UriKind.Relative);
                        if (!package.PartExists(workbookUri))
                            return ranges;

                        var workbookPart = package.GetPart(workbookUri);
                        using (var stream = workbookPart.GetStream())
                        {
                            var doc = new XmlDocument();
                            doc.Load(stream);

                            var nsmgr = new XmlNamespaceManager(doc.NameTable);
                            nsmgr.AddNamespace("x", "http://schemas.openxmlformats.org/spreadsheetml/2006/main");

                            // Get defined names (including Print_Area which starts with _xlnm.)
                            var nameNodes = doc.SelectNodes("//x:definedName", nsmgr);
                            if (nameNodes != null)
                            {
                                foreach (XmlNode node in nameNodes)
                                {
                                    var nameAttr = node.Attributes?["name"];
                                    if (nameAttr != null)
                                    {
                                        string rangeName = nameAttr.Value;
                                        string displayName = rangeName;
                                        RangeTypes rangeType = RangeTypes.NamedRange;
                                        
                                        // Handle Print_Area (stored as _xlnm.Print_Area in Excel)
                                        if (rangeName.Equals("_xlnm.Print_Area", StringComparison.OrdinalIgnoreCase) ||
                                            rangeName.Equals("Print_Area", StringComparison.OrdinalIgnoreCase))
                                        {
                                            displayName = "Print_Area";
                                            rangeType = RangeTypes.NamedRange;
                                            System.Diagnostics.Debug.WriteLine($"Found Print_Area: {node.InnerText}");
                                        }
                                        // Skip other internal Excel names that start with _xlnm.
                                        else if (rangeName.StartsWith("_xlnm.") || rangeName.StartsWith("_"))
                                        {
                                            continue;
                                        }
                                        
                                        var range = new NamedRangeInfo
                                        {
                                            Name = displayName,
                                            Address = node.InnerText,
                                            RangeType = rangeType
                                        };

                                        // Parse address to get sheet name and cell range
                                        if (range.Address.Contains("!"))
                                        {
                                            var parts = range.Address.Split('!');
                                            range.SheetName = parts[0].Trim('\'');
                                            
                                            // Parse cell range (e.g., $A$1:$L$30)
                                            if (parts.Length > 1)
                                            {
                                                string cellRange = parts[1].Replace("$", "");
                                                if (cellRange.Contains(":"))
                                                {
                                                    var rangeParts = cellRange.Split(':');
                                                    var (startCol, startRow) = ParseCellReference(rangeParts[0]);
                                                    var (endCol, endRow) = ParseCellReference(rangeParts[1]);
                                                    range.StartRow = startRow;
                                                    range.EndRow = endRow;
                                                    range.StartColumn = startCol;
                                                    range.EndColumn = endCol;
                                                    
                                                    // Store print area info
                                                    if (displayName == "Print_Area")
                                                    {
                                                        range.HasPrintArea = true;
                                                        range.PrintAreaStartRow = startRow;
                                                        range.PrintAreaEndRow = endRow;
                                                        range.PrintAreaStartCol = startCol;
                                                        range.PrintAreaEndCol = endCol;
                                                        System.Diagnostics.Debug.WriteLine($"Print_Area parsed: [{startRow},{startCol}] to [{endRow},{endCol}]");
                                                    }
                                                }
                                            }
                                        }

                                        ranges.Add(range);
                                        System.Diagnostics.Debug.WriteLine($"Found named range: {displayName} = {range.Address}");
                                    }
                                }
                            }
                        }

                        // Also check for tables in table parts
                        try
                        {
                            var tableParts = package.GetParts()
                                .Where(p => p.Uri.OriginalString.Contains("/tables/"));

                            foreach (var tablePart in tableParts)
                            {
                                using (var stream = tablePart.GetStream())
                                {
                                    var doc = new XmlDocument();
                                    doc.Load(stream);

                                    var nsmgr = new XmlNamespaceManager(doc.NameTable);
                                    nsmgr.AddNamespace("x", "http://schemas.openxmlformats.org/spreadsheetml/2006/main");

                                    var tableNode = doc.SelectSingleNode("//x:table", nsmgr);
                                    if (tableNode != null)
                                    {
                                        var nameAttr = tableNode.Attributes?["displayName"] ?? tableNode.Attributes?["name"];
                                        var refAttr = tableNode.Attributes?["ref"];

                                        if (nameAttr != null)
                                        {
                                            ranges.Add(new NamedRangeInfo
                                            {
                                                Name = nameAttr.Value,
                                                Address = refAttr?.Value ?? "",
                                                RangeType = RangeTypes.Table
                                            });
                                        }
                                    }
                                }
                            }
                        }
                        catch { }
                    }
                }
                finally
                {
                    // Clean up temp file
                    try { File.Delete(tempFile); } catch { }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error reading named ranges: {ex.Message}");
            }

            return ranges;
        }

        /// <summary>
        /// Read worksheet data, optionally limited to a specific named range
        /// </summary>
        public NamedRangeInfo ReadWorksheet(string filePath, string worksheetName, string rangeName = null)
        {
            var result = new NamedRangeInfo
            {
                Name = rangeName ?? worksheetName,
                SheetName = worksheetName,
                Cells = new List<List<CellData>>()
            };

            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
            {
                return result;
            }

            // If a specific range is requested, get its boundaries first
            int rangeStartRow = -1, rangeEndRow = -1, rangeStartCol = -1, rangeEndCol = -1;
            
            // Get all named ranges to check for Print_Area
            var namedRanges = GetNamedRanges(filePath);
            
            // First, check if Print_Area exists for this worksheet (use it as default boundary if available)
            var printArea = namedRanges.FirstOrDefault(r => 
                r.Name.Equals("Print_Area", StringComparison.OrdinalIgnoreCase) &&
                (string.IsNullOrEmpty(r.SheetName) || r.SheetName.Equals(worksheetName, StringComparison.OrdinalIgnoreCase)));
            
            if (printArea != null && printArea.StartRow > 0)
            {
                // Always use Print_Area as the default boundary if it exists
                rangeStartRow = printArea.StartRow;
                rangeEndRow = printArea.EndRow;
                rangeStartCol = printArea.StartColumn;
                rangeEndCol = printArea.EndColumn;
                
                result.HasPrintArea = true;
                result.PrintAreaStartRow = printArea.StartRow;
                result.PrintAreaEndRow = printArea.EndRow;
                result.PrintAreaStartCol = printArea.StartColumn;
                result.PrintAreaEndCol = printArea.EndColumn;
                
                System.Diagnostics.Debug.WriteLine($"Using Print_Area boundaries: [{rangeStartRow},{rangeStartCol}] to [{rangeEndRow},{rangeEndCol}]");
            }
            
            // If a specific named range is requested (and it's not "Entire Worksheet" or "Print_Area"), use those boundaries instead
            if (!string.IsNullOrEmpty(rangeName) && 
                rangeName != "<Entire Worksheet>" && 
                !rangeName.Equals("Print_Area", StringComparison.OrdinalIgnoreCase))
            {
                var targetRange = namedRanges.FirstOrDefault(r => 
                    r.Name.Equals(rangeName, StringComparison.OrdinalIgnoreCase));
                
                if (targetRange != null && targetRange.StartRow > 0)
                {
                    rangeStartRow = targetRange.StartRow;
                    rangeEndRow = targetRange.EndRow;
                    rangeStartCol = targetRange.StartColumn;
                    rangeEndCol = targetRange.EndColumn;
                    
                    System.Diagnostics.Debug.WriteLine($"Using named range '{rangeName}' boundaries: [{rangeStartRow},{rangeStartCol}] to [{rangeEndRow},{rangeEndCol}]");
                }
            }
            else if (!string.IsNullOrEmpty(rangeName) && rangeName.Equals("Print_Area", StringComparison.OrdinalIgnoreCase))
            {
                // Explicitly requested Print_Area - boundaries already set above
                System.Diagnostics.Debug.WriteLine($"Explicitly using Print_Area boundaries");
            }

            // Copy to temp file to avoid file lock issues
            string tempFile = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString() + ".xlsx");
            File.Copy(filePath, tempFile, true);

            try
            {
                using (var package = Package.Open(tempFile, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    // Load shared strings
                    LoadSharedStrings(package);

                    // Load styles
                    LoadStyles(package);

                    // Find the worksheet
                    int sheetIndex = GetWorksheetIndex(package, worksheetName);
                    if (sheetIndex < 0)
                    {
                        throw new Exception($"Worksheet '{worksheetName}' not found");
                    }

                    // Read worksheet data
                    var sheetUri = new Uri($"/xl/worksheets/sheet{sheetIndex}.xml", UriKind.Relative);
                    if (!package.PartExists(sheetUri))
                    {
                        // Try alternate path
                        sheetUri = new Uri($"/xl/worksheets/sheet{sheetIndex + 1}.xml", UriKind.Relative);
                    }

                    if (package.PartExists(sheetUri))
                    {
                        var sheetPart = package.GetPart(sheetUri);
                        using (var stream = sheetPart.GetStream())
                        {
                            var doc = new XmlDocument();
                            doc.Load(stream);

                            var nsmgr = new XmlNamespaceManager(doc.NameTable);
                            nsmgr.AddNamespace("x", "http://schemas.openxmlformats.org/spreadsheetml/2006/main");

                            // Get column widths
                            LoadColumnWidths(doc, nsmgr);

                            // Get row data
                            var rowNodes = doc.SelectNodes("//x:sheetData/x:row", nsmgr);
                            if (rowNodes != null)
                            {
                                int minRow = int.MaxValue, maxRow = 0;
                                int minCol = int.MaxValue, maxCol = 0;
                                var cellDict = new Dictionary<string, CellData>();

                                foreach (XmlNode rowNode in rowNodes)
                                {
                                    var rowAttr = rowNode.Attributes?["r"];
                                    if (rowAttr == null) continue;

                                    int rowNum = int.Parse(rowAttr.Value);
                                    
                                    // Skip rows outside the specified range
                                    if (rangeStartRow > 0 && (rowNum < rangeStartRow || rowNum > rangeEndRow))
                                    {
                                        continue;
                                    }
                                    
                                    minRow = Math.Min(minRow, rowNum);
                                    maxRow = Math.Max(maxRow, rowNum);

                                    // Get row height
                                    // Excel row height is in points (1 point = 1/72 inch)
                                    // Default row height is 15 points (20 pixels at 96 DPI)
                                    var htAttr = rowNode.Attributes?["ht"];
                                    var customHeightAttr = rowNode.Attributes?["customHeight"];
                                    
                                    double rowHeightPoints;
                                    if (htAttr != null)
                                    {
                                        rowHeightPoints = double.Parse(htAttr.Value);
                                    }
                                    else
                                    {
                                        // Default row height in points
                                        rowHeightPoints = 15.0;
                                    }
                                    
                                    // Convert points to pixels
                                    // Points to pixels: points * (96 DPI / 72 points per inch)
                                    double rowHeightPixels = rowHeightPoints * (96.0 / 72.0);
                                    double rowHeightInches = rowHeightPoints / 72.0;
                                    double rowHeightMm = rowHeightInches * 25.4;
                                    _rowHeights[rowNum] = rowHeightPixels;
                                    
                                    // Log significant row heights (custom heights or first few rows)
                                    if (customHeightAttr != null || rowNum <= 5)
                                    {
                                        System.Diagnostics.Debug.WriteLine($"  Row {rowNum}: {rowHeightPoints:F1} pt = {rowHeightPixels:F1} px = {rowHeightInches:F3}\" = {rowHeightMm:F2} mm");
                                    }

                                    var cellNodes = rowNode.SelectNodes("x:c", nsmgr);
                                    if (cellNodes != null)
                                    {
                                        foreach (XmlNode cellNode in cellNodes)
                                        {
                                            var cellRef = cellNode.Attributes?["r"]?.Value;
                                            if (cellRef == null) continue;

                                            var (col, row) = ParseCellReference(cellRef);
                                            
                                            // Skip columns outside the specified range
                                            if (rangeStartCol > 0 && (col < rangeStartCol || col > rangeEndCol))
                                            {
                                                continue;
                                            }
                                            
                                            minCol = Math.Min(minCol, col);
                                            maxCol = Math.Max(maxCol, col);

                                            var cellData = ReadCell(cellNode, nsmgr, row, col);
                                            cellData.RowHeight = rowHeightPixels;
                                            cellData.ColumnWidth = _columnWidths.ContainsKey(col) ? _columnWidths[col] : 64;

                                            cellDict[cellRef] = cellData;
                                        }
                                    }
                                }

                                // If a specific range was requested, use those boundaries
                                // This ensures we get EXACTLY the columns/rows in the range
                                if (rangeStartRow > 0)
                                {
                                    result.StartRow = rangeStartRow;
                                    result.EndRow = rangeEndRow;
                                    result.StartColumn = rangeStartCol;
                                    result.EndColumn = rangeEndCol;
                                    System.Diagnostics.Debug.WriteLine($"Using exact range boundaries: [{rangeStartRow},{rangeStartCol}] to [{rangeEndRow},{rangeEndCol}]");
                                }
                                else
                                {
                                    result.StartRow = minRow;
                                    result.EndRow = maxRow;
                                    result.StartColumn = minCol;
                                    result.EndColumn = maxCol;
                                }
                                
                                // Parse merged cells
                                // Important: merge references are absolute Excel coordinates
                                // We need to translate them to be relative to our data range
                                var mergeCells = new Dictionary<string, MergeCellInfo>();
                                var mergeNodes = doc.SelectNodes("//x:mergeCells/x:mergeCell", nsmgr);
                                
                                // Get the range boundaries for offset calculation
                                int dataMinRow = result.StartRow;
                                int dataMinCol = result.StartColumn;
                                int dataMaxRow = result.EndRow;
                                int dataMaxCol = result.EndColumn;
                                
                                System.Diagnostics.Debug.WriteLine($"Parsing merges relative to range [{dataMinRow},{dataMinCol}] to [{dataMaxRow},{dataMaxCol}]");
                                
                                if (mergeNodes != null)
                                {
                                    foreach (XmlNode mergeNode in mergeNodes)
                                    {
                                        var refAttr = mergeNode.Attributes?["ref"];
                                        if (refAttr != null)
                                        {
                                            // Parse merge range like "A30:L30"
                                            string[] parts = refAttr.Value.Split(':');
                                            if (parts.Length == 2)
                                            {
                                                var (startCol, startRow) = ParseCellReference(parts[0]);
                                                var (endCol, endRow) = ParseCellReference(parts[1]);
                                                
                                                // Check if this merge is within our data range
                                                if (startRow < dataMinRow || startRow > dataMaxRow ||
                                                    startCol < dataMinCol || startCol > dataMaxCol)
                                                {
                                                    System.Diagnostics.Debug.WriteLine($"Skipping merge {refAttr.Value} - outside data range");
                                                    continue;
                                                }
                                                
                                                // Clamp end coordinates to data range
                                                endRow = Math.Min(endRow, dataMaxRow);
                                                endCol = Math.Min(endCol, dataMaxCol);
                                                
                                                int colSpan = endCol - startCol + 1;
                                                int rowSpan = endRow - startRow + 1;
                                                
                                                // Store merge info for the origin cell using absolute coordinates
                                                // (we'll translate when building the array)
                                                string originRef = parts[0];
                                                mergeCells[originRef] = new MergeCellInfo
                                                {
                                                    StartRow = startRow,
                                                    StartCol = startCol,
                                                    RowSpan = rowSpan,
                                                    ColSpan = colSpan
                                                };
                                                
                                                // Mark all other cells in the merge range
                                                for (int mr = startRow; mr <= endRow; mr++)
                                                {
                                                    for (int mc = startCol; mc <= endCol; mc++)
                                                    {
                                                        if (mr == startRow && mc == startCol) continue; // Skip origin
                                                        
                                                        string cellRef = GetCellReference(mc, mr);
                                                        mergeCells[cellRef] = new MergeCellInfo
                                                        {
                                                            StartRow = startRow,
                                                            StartCol = startCol,
                                                            RowSpan = 0, // 0 indicates this is not the origin
                                                            ColSpan = 0
                                                        };
                                                    }
                                                }
                                                
                                                System.Diagnostics.Debug.WriteLine($"Found merge: {refAttr.Value} -> origin={originRef}, colSpan={colSpan}, rowSpan={rowSpan}");
                                            }
                                        }
                                    }
                                }
                                
                                // Apply merge info to cell data
                                // First, ensure origin cells exist in cellDict even if empty
                                foreach (var kvp in mergeCells)
                                {
                                    if (kvp.Value.ColSpan > 0 || kvp.Value.RowSpan > 0)
                                    {
                                        // This is an origin cell - make sure it exists
                                        if (!cellDict.ContainsKey(kvp.Key))
                                        {
                                            var (col, row) = ParseCellReference(kvp.Key);
                                            cellDict[kvp.Key] = new CellData
                                            {
                                                Value = "",
                                                Row = row,
                                                Column = col,
                                                ColumnWidth = _columnWidths.ContainsKey(col) ? _columnWidths[col] : _defaultColWidthPixels,
                                                RowHeight = _rowHeights.ContainsKey(row) ? _rowHeights[row] : (_defaultRowHeight * 96.0 / 72.0)
                                            };
                                        }
                                        cellDict[kvp.Key].IsMerged = true;
                                        cellDict[kvp.Key].MergeColSpan = kvp.Value.ColSpan;
                                        cellDict[kvp.Key].MergeRowSpan = kvp.Value.RowSpan;
                                        System.Diagnostics.Debug.WriteLine($"Applied merge to {kvp.Key}: {kvp.Value.ColSpan}x{kvp.Value.RowSpan}");
                                    }
                                    else if (cellDict.ContainsKey(kvp.Key))
                                    {
                                        // This is a non-origin cell in a merge range
                                        cellDict[kvp.Key].IsMerged = true;
                                        cellDict[kvp.Key].MergeColSpan = 0;
                                        cellDict[kvp.Key].MergeRowSpan = 0;
                                    }
                                }
                                
                                // Use the result's boundaries (which may be from a specific range)
                                int finalMinRow = result.StartRow;
                                int finalMaxRow = result.EndRow;
                                int finalMinCol = result.StartColumn;
                                int finalMaxCol = result.EndColumn;
                                
                                System.Diagnostics.Debug.WriteLine($"Building cells for range: rows {finalMinRow}-{finalMaxRow}, cols {finalMinCol}-{finalMaxCol}");
                                
                                // Clear and repopulate column widths list with RAW PIXELS (no scaling)
                                // The ScheduleHandler will convert to feet
                                result.ColumnWidths.Clear();
                                for (int c = finalMinCol; c <= finalMaxCol; c++)
                                {
                                    double widthPixels = _columnWidths.ContainsKey(c) ? _columnWidths[c] : _defaultColWidthPixels;
                                    result.ColumnWidths.Add(widthPixels); // Store raw pixels
                                    System.Diagnostics.Debug.WriteLine($"  Column {c}: {widthPixels:F1}px");
                                }
                                
                                // Clear and repopulate row heights list with RAW PIXELS (no scaling)
                                result.RowHeights.Clear();
                                for (int r = finalMinRow; r <= finalMaxRow; r++)
                                {
                                    double heightPixels = _rowHeights.ContainsKey(r) ? _rowHeights[r] : (_defaultRowHeight * 96.0 / 72.0);
                                    result.RowHeights.Add(heightPixels); // Store raw pixels
                                }

                                // Build 2D array using exact range boundaries
                                System.Diagnostics.Debug.WriteLine("Building 2D cell array:");
                                int rowIndex = 0;
                                for (int r = finalMinRow; r <= finalMaxRow; r++)
                                {
                                    var rowList = new List<CellData>();
                                    int colIndex = 0;
                                    for (int c = finalMinCol; c <= finalMaxCol; c++)
                                    {
                                        string cellRef = GetCellReference(c, r);
                                        CellData cell;
                                        
                                        if (cellDict.ContainsKey(cellRef))
                                        {
                                            cell = cellDict[cellRef];
                                            
                                            // Log merge info
                                            if (cell.IsMerged && (cell.MergeColSpan > 1 || cell.MergeRowSpan > 1))
                                            {
                                                System.Diagnostics.Debug.WriteLine($"  [{rowIndex},{colIndex}] ({cellRef}): value='{cell.Value?.Substring(0, Math.Min(10, cell.Value?.Length ?? 0))}', merge={cell.MergeColSpan}x{cell.MergeRowSpan}");
                                            }
                                        }
                                        else
                                        {
                                            // Use default widths/heights for empty cells
                                            double colWidth = _columnWidths.ContainsKey(c) ? _columnWidths[c] : _defaultColWidthPixels;
                                            double rowHeight = _rowHeights.ContainsKey(r) ? _rowHeights[r] : (_defaultRowHeight * 96.0 / 72.0);
                                            
                                            cell = new CellData
                                            {
                                                Value = "",
                                                Row = r,
                                                Column = c,
                                                ColumnWidth = colWidth,
                                                RowHeight = rowHeight
                                            };
                                        }
                                        
                                        rowList.Add(cell);
                                        colIndex++;
                                    }
                                    result.Cells.Add(rowList);
                                    rowIndex++;
                                }
                                
                                System.Diagnostics.Debug.WriteLine($"Built {result.Cells.Count} rows x {(result.Cells.Count > 0 ? result.Cells[0].Count : 0)} cols");
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error reading worksheet: {ex.Message}");
                throw;
            }
            finally
            {
                // Clean up temp file
                try { File.Delete(tempFile); } catch { }
            }

            // Set source file path for image extraction
            result.SourceFilePath = filePath;
            
            return result;
        }

        private void LoadSharedStrings(Package package)
        {
            _sharedStrings.Clear();
            var ssUri = new Uri("/xl/sharedStrings.xml", UriKind.Relative);

            if (!package.PartExists(ssUri)) return;

            var ssPart = package.GetPart(ssUri);
            using (var stream = ssPart.GetStream())
            {
                var doc = new XmlDocument();
                doc.Load(stream);

                var nsmgr = new XmlNamespaceManager(doc.NameTable);
                nsmgr.AddNamespace("x", "http://schemas.openxmlformats.org/spreadsheetml/2006/main");

                var siNodes = doc.SelectNodes("//x:si", nsmgr);
                if (siNodes != null)
                {
                    int index = 0;
                    foreach (XmlNode siNode in siNodes)
                    {
                        // Handle both simple text and rich text
                        var tNode = siNode.SelectSingleNode("x:t", nsmgr);
                        if (tNode != null)
                        {
                            _sharedStrings[index] = tNode.InnerText;
                        }
                        else
                        {
                            // Rich text - concatenate all t elements
                            var rNodes = siNode.SelectNodes(".//x:t", nsmgr);
                            if (rNodes != null)
                            {
                                var sb = new StringBuilder();
                                foreach (XmlNode rNode in rNodes)
                                {
                                    sb.Append(rNode.InnerText);
                                }
                                _sharedStrings[index] = sb.ToString();
                            }
                        }
                        index++;
                    }
                }
            }
        }

        private void LoadStyles(Package package)
        {
            _cellStyles.Clear();
            var stylesUri = new Uri("/xl/styles.xml", UriKind.Relative);

            if (!package.PartExists(stylesUri)) return;

            try
            {
                var stylesPart = package.GetPart(stylesUri);
                using (var stream = stylesPart.GetStream())
                {
                    var doc = new XmlDocument();
                    doc.Load(stream);

                    var nsmgr = new XmlNamespaceManager(doc.NameTable);
                    nsmgr.AddNamespace("x", "http://schemas.openxmlformats.org/spreadsheetml/2006/main");

                    // Load fonts
                    var fonts = new List<FontInfo>();
                    var fontNodes = doc.SelectNodes("//x:fonts/x:font", nsmgr);
                    System.Diagnostics.Debug.WriteLine($"\n=== LOADING {fontNodes?.Count ?? 0} FONTS FROM EXCEL ===");
                    if (fontNodes != null)
                    {
                        foreach (XmlNode fontNode in fontNodes)
                        {
                            var font = new FontInfo();
                            font.IsBold = fontNode.SelectSingleNode("x:b", nsmgr) != null;
                            font.IsItalic = fontNode.SelectSingleNode("x:i", nsmgr) != null;
                            font.IsUnderline = fontNode.SelectSingleNode("x:u", nsmgr) != null;

                            // Parse font size from <sz val="XX"/> element
                            var szNode = fontNode.SelectSingleNode("x:sz", nsmgr);
                            if (szNode?.Attributes?["val"] != null)
                            {
                                string sizeStr = szNode.Attributes["val"].Value;
                                // Use InvariantCulture to handle decimal separator correctly
                                if (double.TryParse(sizeStr, 
                                    System.Globalization.NumberStyles.Any, 
                                    System.Globalization.CultureInfo.InvariantCulture, 
                                    out double parsedSize))
                                {
                                    // Validate the parsed size is reasonable (6-200 points)
                                    if (parsedSize >= 6.0 && parsedSize <= 200.0)
                                    {
                                        font.Size = parsedSize;
                                    }
                                    else if (parsedSize > 0 && parsedSize < 6.0)
                                    {
                                        font.Size = 6.0; // Minimum
                                        System.Diagnostics.Debug.WriteLine($"  WARNING: Font size '{sizeStr}' parsed as {parsedSize}pt, too small, using 6pt");
                                    }
                                    else
                                    {
                                        font.Size = 10.0; // Default
                                        System.Diagnostics.Debug.WriteLine($"  WARNING: Font size '{sizeStr}' parsed as {parsedSize}pt, invalid, using 10pt");
                                    }
                                }
                                else
                                {
                                    font.Size = 10.0; // Default if parse fails
                                    System.Diagnostics.Debug.WriteLine($"  WARNING: Could not parse font size '{sizeStr}', using 10pt");
                                }
                            }
                            else
                            {
                                font.Size = 10.0; // Default if no size specified
                            }

                            // Parse font name from <name val="XXX"/> element
                            var nameNode = fontNode.SelectSingleNode("x:name", nsmgr);
                            if (nameNode?.Attributes?["val"] != null)
                            {
                                font.Name = nameNode.Attributes["val"].Value;
                            }
                            else
                            {
                                font.Name = "Arial"; // Default
                            }

                            var colorNode = fontNode.SelectSingleNode("x:color", nsmgr);
                            if (colorNode?.Attributes?["rgb"] != null)
                            {
                                font.Color = ParseColor(colorNode.Attributes["rgb"].Value);
                            }

                            fonts.Add(font);
                            
                            // Log each font with clear indication
                            string marker = font.Name.Contains("Century") ? " <<<" : "";
                            System.Diagnostics.Debug.WriteLine($"  Font[{fonts.Count - 1}]: '{font.Name}', Size={font.Size}pt, Bold={font.IsBold}{marker}");
                        }
                    }
                    System.Diagnostics.Debug.WriteLine($"=== LOADED {fonts.Count} FONTS ===\n");

                    // Load fills
                    var fills = new List<FillInfo>();
                    var fillNodes = doc.SelectNodes("//x:fills/x:fill", nsmgr);
                    if (fillNodes != null)
                    {
                        foreach (XmlNode fillNode in fillNodes)
                        {
                            var fill = new FillInfo();
                            var patternFill = fillNode.SelectSingleNode("x:patternFill", nsmgr);
                            if (patternFill != null)
                            {
                                var patternType = patternFill.Attributes?["patternType"]?.Value;
                                fill.HasFill = patternType != null && patternType != "none";

                                var fgColor = patternFill.SelectSingleNode("x:fgColor", nsmgr);
                                if (fgColor?.Attributes?["rgb"] != null)
                                {
                                    fill.Color = ParseColor(fgColor.Attributes["rgb"].Value);
                                    fill.HasFill = true;
                                }
                                else if (fgColor?.Attributes?["theme"] != null)
                                {
                                    // Theme color - use a default
                                    fill.Color = Colors.LightGray;
                                    fill.HasFill = true;
                                }
                            }
                            fills.Add(fill);
                        }
                    }

                    // Load cell formats
                    var xfNodes = doc.SelectNodes("//x:cellXfs/x:xf", nsmgr);
                    if (xfNodes != null)
                    {
                        System.Diagnostics.Debug.WriteLine($"Loading {xfNodes.Count} cell formats (cellXfs)...");
                        int styleIndex = 0;
                        foreach (XmlNode xfNode in xfNodes)
                        {
                            var style = new CellStyleInfo();

                            var fontIdAttr = xfNode.Attributes?["fontId"];
                            if (fontIdAttr != null)
                            {
                                int fontId = int.Parse(fontIdAttr.Value);
                                if (fontId < fonts.Count)
                                {
                                    style.Font = fonts[fontId];
                                    if (styleIndex < 10)
                                    {
                                        System.Diagnostics.Debug.WriteLine($"  Style {styleIndex}: fontId={fontId} -> '{style.Font.Name}', {style.Font.Size}pt");
                                    }
                                }
                                else
                                {
                                    System.Diagnostics.Debug.WriteLine($"  Style {styleIndex}: fontId={fontId} OUT OF RANGE (fonts count={fonts.Count})");
                                }
                            }
                            else
                            {
                                if (styleIndex < 10)
                                {
                                    System.Diagnostics.Debug.WriteLine($"  Style {styleIndex}: No fontId attribute");
                                }
                            }

                            var fillIdAttr = xfNode.Attributes?["fillId"];
                            if (fillIdAttr != null)
                            {
                                int fillId = int.Parse(fillIdAttr.Value);
                                if (fillId < fills.Count && fills[fillId].HasFill)
                                {
                                    style.BackgroundColor = fills[fillId].Color;
                                    style.HasBackground = true;
                                }
                            }

                            // Parse alignment
                            var alignmentNode = xfNode.SelectSingleNode("x:alignment", nsmgr);
                            if (alignmentNode != null)
                            {
                                // Horizontal alignment
                                var hAlignAttr = alignmentNode.Attributes?["horizontal"];
                                if (hAlignAttr != null)
                                {
                                    switch (hAlignAttr.Value.ToLower())
                                    {
                                        case "left":
                                            style.HAlign = HorizontalAlignment.Left;
                                            break;
                                        case "center":
                                            style.HAlign = HorizontalAlignment.Center;
                                            break;
                                        case "right":
                                            style.HAlign = HorizontalAlignment.Right;
                                            break;
                                        case "general":
                                        default:
                                            style.HAlign = HorizontalAlignment.General;
                                            break;
                                    }
                                }
                                
                                // Vertical alignment
                                var vAlignAttr = alignmentNode.Attributes?["vertical"];
                                if (vAlignAttr != null)
                                {
                                    switch (vAlignAttr.Value.ToLower())
                                    {
                                        case "top":
                                            style.VAlign = VerticalAlignment.Top;
                                            break;
                                        case "center":
                                            style.VAlign = VerticalAlignment.Middle;
                                            break;
                                        case "bottom":
                                            style.VAlign = VerticalAlignment.Bottom;
                                            break;
                                        default:
                                            style.VAlign = VerticalAlignment.Middle;
                                            break;
                                    }
                                }
                            }

                            _cellStyles[styleIndex.ToString()] = style;
                            styleIndex++;
                        }
                        
                        System.Diagnostics.Debug.WriteLine($"Loaded {_cellStyles.Count} cell styles");
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error loading styles: {ex.Message}");
            }
        }

        private void LoadColumnWidths(XmlDocument doc, XmlNamespaceManager nsmgr)
        {
            _columnWidths.Clear();

            System.Diagnostics.Debug.WriteLine("\n=== LOADING EXCEL COLUMN WIDTHS ===");

            // First, try to get default column width from sheetFormatPr
            double defaultColWidthChars = 8.43; // Excel default
            var sheetFormatPr = doc.SelectSingleNode("//x:sheetFormatPr", nsmgr);
            if (sheetFormatPr != null)
            {
                var defColWidthAttr = sheetFormatPr.Attributes?["defaultColWidth"];
                if (defColWidthAttr != null && double.TryParse(defColWidthAttr.Value, out double defWidth))
                {
                    defaultColWidthChars = defWidth;
                    System.Diagnostics.Debug.WriteLine($"Default column width from sheetFormatPr: {defaultColWidthChars} chars");
                }
                
                // Also get default row height
                var defRowHeightAttr = sheetFormatPr.Attributes?["defaultRowHeight"];
                if (defRowHeightAttr != null && double.TryParse(defRowHeightAttr.Value, out double defRowHeight))
                {
                    _defaultRowHeight = defRowHeight;
                    System.Diagnostics.Debug.WriteLine($"Default row height from sheetFormatPr: {_defaultRowHeight} points");
                }
            }

            var colNodes = doc.SelectNodes("//x:cols/x:col", nsmgr);
            if (colNodes != null)
            {
                foreach (XmlNode colNode in colNodes)
                {
                    var minAttr = colNode.Attributes?["min"];
                    var maxAttr = colNode.Attributes?["max"];
                    var widthAttr = colNode.Attributes?["width"];
                    var customWidthAttr = colNode.Attributes?["customWidth"];

                    if (minAttr != null && widthAttr != null)
                    {
                        int minCol = int.Parse(minAttr.Value);
                        int maxCol = maxAttr != null ? int.Parse(maxAttr.Value) : minCol;
                        double widthInChars = double.Parse(widthAttr.Value);
                        
                        // Excel column width is in "characters" (ch)
                        // Convert to pixels for consistent handling
                        // Formula: width_pixels = truncate((width_chars * 7 + 5) / 7 * 256) / 256 * 7
                        // Simplified: width_pixels ≈ width_chars * 7.5 + 5
                        
                        double widthPixels = ConvertExcelCharsToPixels(widthInChars);
                        double widthInches = widthPixels / 96.0;
                        double widthMm = widthInches * 25.4;

                        for (int c = minCol; c <= maxCol; c++)
                        {
                            _columnWidths[c] = widthPixels;
                        }
                        
                        // Show Excel letter for column
                        string colLetter = GetColumnLetter(minCol);
                        string colRange = minCol == maxCol ? colLetter : $"{colLetter}-{GetColumnLetter(maxCol)}";
                        System.Diagnostics.Debug.WriteLine($"  Col {colRange}: {widthInChars:F2} ch = {widthPixels:F1} px = {widthInches:F3}\" = {widthMm:F2} mm");
                    }
                }
            }
            
            // Store default column width in pixels for columns not explicitly defined
            _defaultColWidthPixels = ConvertExcelCharsToPixels(defaultColWidthChars);
            System.Diagnostics.Debug.WriteLine($"Default column width: {defaultColWidthChars:F2} chars = {_defaultColWidthPixels:F1} pixels");
        }
        
        /// <summary>
        /// Converts 1-based column number to Excel column letter (A, B, ... Z, AA, AB, etc.)
        /// </summary>
        private string GetColumnLetter(int columnNumber)
        {
            string result = "";
            while (columnNumber > 0)
            {
                int remainder = (columnNumber - 1) % 26;
                result = (char)('A' + remainder) + result;
                columnNumber = (columnNumber - 1) / 26;
            }
            return result;
        }

        /// <summary>
        /// Converts Excel character width (ch) to pixels
        /// Excel uses MaxDigitWidth of default font (typically 7px for Calibri 11pt)
        /// plus 5px padding
        /// </summary>
        private double ConvertExcelCharsToPixels(double widthInChars)
        {
            const double MaxDigitWidth = 7.0;  // Calibri 11pt
            const double Padding = 5.0;
            
            if (widthInChars <= 0)
            {
                return 0; // Hidden column
            }
            else if (widthInChars < 1)
            {
                // Very narrow columns
                return Math.Round(widthInChars * MaxDigitWidth) + Padding;
            }
            else
            {
                // Standard Excel formula
                double pixels = Math.Truncate((widthInChars * MaxDigitWidth + Padding) / MaxDigitWidth * 256.0) / 256.0 * MaxDigitWidth;
                return Math.Max(pixels, 8); // Minimum visible width
            }
        }

        private int GetWorksheetIndex(Package package, string worksheetName)
        {
            var workbookPart = package.GetPart(new Uri("/xl/workbook.xml", UriKind.Relative));
            using (var stream = workbookPart.GetStream())
            {
                var doc = new XmlDocument();
                doc.Load(stream);

                var nsmgr = new XmlNamespaceManager(doc.NameTable);
                nsmgr.AddNamespace("x", "http://schemas.openxmlformats.org/spreadsheetml/2006/main");
                nsmgr.AddNamespace("r", "http://schemas.openxmlformats.org/officeDocument/2006/relationships");

                var sheetNodes = doc.SelectNodes("//x:sheet", nsmgr);
                if (sheetNodes != null)
                {
                    int index = 1;
                    foreach (XmlNode node in sheetNodes)
                    {
                        var nameAttr = node.Attributes?["name"];
                        if (nameAttr?.Value == worksheetName)
                        {
                            return index;
                        }
                        index++;
                    }
                }
            }
            return -1;
        }

        private CellData ReadCell(XmlNode cellNode, XmlNamespaceManager nsmgr, int row, int col)
        {
            var cell = new CellData();

            // Get cell type
            var typeAttr = cellNode.Attributes?["t"];
            var styleAttr = cellNode.Attributes?["s"];

            // Get value
            var valueNode = cellNode.SelectSingleNode("x:v", nsmgr);
            if (valueNode != null)
            {
                string rawValue = valueNode.InnerText;

                if (typeAttr?.Value == "s") // Shared string
                {
                    int ssIndex;
                    if (int.TryParse(rawValue, out ssIndex) && _sharedStrings.ContainsKey(ssIndex))
                    {
                        cell.Value = _sharedStrings[ssIndex];
                        cell.DisplayText = cell.Value;
                    }
                }
                else
                {
                    cell.Value = rawValue;
                    cell.DisplayText = rawValue;
                }
            }

            // Get inline string
            var inlineStr = cellNode.SelectSingleNode("x:is/x:t", nsmgr);
            if (inlineStr != null)
            {
                cell.Value = inlineStr.InnerText;
                cell.DisplayText = cell.Value;
            }

            // Get formula
            var formulaNode = cellNode.SelectSingleNode("x:f", nsmgr);
            if (formulaNode != null)
            {
                cell.Formula = formulaNode.InnerText;
            }

            // Apply style
            if (styleAttr != null && _cellStyles.ContainsKey(styleAttr.Value))
            {
                var style = _cellStyles[styleAttr.Value];
                if (style.Font != null)
                {
                    cell.IsBold = style.Font.IsBold;
                    cell.IsItalic = style.Font.IsItalic;
                    cell.IsUnderline = style.Font.IsUnderline;
                    
                    // FONT SIZE: Get directly from style.Font.Size
                    // Excel stores font sizes in POINTS (e.g., 10, 12, 24, etc.)
                    double rawSize = style.Font.Size;
                    
                    // Log every font size for debugging
                    System.Diagnostics.Debug.WriteLine($"    EXCEL FONT: style[{styleAttr.Value}] Font.Size = {rawSize}pt, Font.Name = '{style.Font.Name}'");
                    
                    // Validate: Excel font sizes are typically 6-200 points
                    if (rawSize >= 6.0 && rawSize <= 200.0)
                    {
                        cell.FontSize = rawSize;
                    }
                    else if (rawSize > 0 && rawSize < 6.0)
                    {
                        // Too small - likely corrupted, use default
                        cell.FontSize = 10.0;
                        System.Diagnostics.Debug.WriteLine($"    WARNING: Font size {rawSize}pt too small, using 10pt");
                    }
                    else
                    {
                        // Invalid or zero - use default
                        cell.FontSize = 10.0;
                        System.Diagnostics.Debug.WriteLine($"    WARNING: Invalid font size {rawSize}pt, using 10pt");
                    }
                    
                    System.Diagnostics.Debug.WriteLine($"    RESULT: cell.FontSize = {cell.FontSize}pt");
                    
                    cell.FontName = !string.IsNullOrEmpty(style.Font.Name) ? style.Font.Name : "Arial";
                    cell.TextColor = style.Font.Color;
                    
                    // Debug logging
                    System.Diagnostics.Debug.WriteLine($"    Cell style {styleAttr.Value}: Font='{cell.FontName}', RawSize={rawSize}pt, UsedSize={cell.FontSize}pt, Bold={cell.IsBold}");
                }
                else
                {
                    // No font info in style - use defaults
                    cell.FontSize = 10.0;
                    cell.FontName = "Arial";
                    System.Diagnostics.Debug.WriteLine($"    Cell style {styleAttr.Value}: No font info, using defaults (Arial 10pt)");
                }
                cell.HasBackground = style.HasBackground;
                cell.BackgroundColor = style.BackgroundColor;
                
                // Apply alignment
                cell.HAlign = style.HAlign;
                cell.VAlign = style.VAlign;
            }
            else
            {
                // No style - use defaults
                cell.FontSize = 10.0;
                cell.FontName = "Arial";
                if (styleAttr != null)
                {
                    System.Diagnostics.Debug.WriteLine($"    Cell style {styleAttr.Value}: NOT FOUND in styles dictionary, using defaults");
                }
            }

            return cell;
        }

        private (int col, int row) ParseCellReference(string cellRef)
        {
            var match = Regex.Match(cellRef, @"([A-Z]+)(\d+)");
            if (match.Success)
            {
                string colStr = match.Groups[1].Value;
                int row = int.Parse(match.Groups[2].Value);
                int col = ColumnLetterToNumber(colStr);
                return (col, row);
            }
            return (1, 1);
        }

        private int ColumnLetterToNumber(string letters)
        {
            int col = 0;
            foreach (char c in letters)
            {
                col = col * 26 + (c - 'A' + 1);
            }
            return col;
        }

        private string GetCellReference(int col, int row)
        {
            return $"{NumberToColumnLetter(col)}{row}";
        }

        private string NumberToColumnLetter(int col)
        {
            string result = "";
            while (col > 0)
            {
                col--;
                result = (char)('A' + col % 26) + result;
                col /= 26;
            }
            return result;
        }

        private Color ParseColor(string argb)
        {
            try
            {
                if (argb.Length >= 8)
                {
                    byte a = Convert.ToByte(argb.Substring(0, 2), 16);
                    byte r = Convert.ToByte(argb.Substring(2, 2), 16);
                    byte g = Convert.ToByte(argb.Substring(4, 2), 16);
                    byte b = Convert.ToByte(argb.Substring(6, 2), 16);
                    return Color.FromArgb(a, r, g, b);
                }
                else if (argb.Length >= 6)
                {
                    byte r = Convert.ToByte(argb.Substring(0, 2), 16);
                    byte g = Convert.ToByte(argb.Substring(2, 2), 16);
                    byte b = Convert.ToByte(argb.Substring(4, 2), 16);
                    return Color.FromRgb(r, g, b);
                }
            }
            catch { }
            return Colors.Black;
        }

        #region Helper Classes

        private class FontInfo
        {
            public bool IsBold { get; set; }
            public bool IsItalic { get; set; }
            public bool IsUnderline { get; set; }
            public double Size { get; set; } = 10;
            public string Name { get; set; } = "Arial";
            public Color Color { get; set; } = Colors.Black;
        }

        private class FillInfo
        {
            public bool HasFill { get; set; }
            public Color Color { get; set; } = Colors.Transparent;
        }

        private class CellStyleInfo
        {
            public FontInfo Font { get; set; }
            public Color BackgroundColor { get; set; } = Colors.Transparent;
            public bool HasBackground { get; set; }
            
            // Alignment
            public HorizontalAlignment HAlign { get; set; } = HorizontalAlignment.General;
            public VerticalAlignment VAlign { get; set; } = VerticalAlignment.Middle;
        }

        private class MergeCellInfo
        {
            public int StartRow { get; set; }
            public int StartCol { get; set; }
            public int RowSpan { get; set; }
            public int ColSpan { get; set; }
        }

        #endregion
    }
}
