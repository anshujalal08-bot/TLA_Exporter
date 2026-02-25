using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Packaging;
using System.Linq;

namespace PdfExporter.TableGen
{
    /// <summary>
    /// Creates Revit Multi-Category Schedules from Excel data using the Title Section.
    /// 
    /// MULTI-CATEGORY SCHEDULE APPROACH:
    /// ==================================
    /// 1. Create a Multi-Category Schedule
    /// 2. Name it sequentially: Sheet 001, Sheet 002, etc.
    /// 3. Add Assembly Code field with filters (NO VALUES FOUND / ALL VALUES FOUND)
    /// 4. Hide headers in Appearance settings
    /// 5. Use the Title Section to insert:
    ///    - Rows and columns matching Excel layout
    ///    - Cell content with exact formatting
    ///    - Images at correct positions
    ///    - Column widths and row heights matching Excel
    /// 
    /// This approach creates pixel-perfect replicas of Excel schedules in Revit.
    /// </summary>
    public class TableGenScheduleHandler
    {
        private readonly Document _doc;
        private readonly UIDocument _uiDoc;
        
        // Schedule naming convention
        private const string SCHEDULE_NAME_PREFIX = "Sheet ";
        private const int SCHEDULE_NAME_PAD = 3; // Sheet 001, Sheet 002, etc.
        
        // Assembly Code filter constant
        private const string ASSEMBLY_CODE_PARAM = "Assembly Code";
        
        private readonly string _imageFolder;

        // Conversion constants
        // Excel default: 96 DPI, Revit uses feet
        // 1 inch = 96 pixels, 1 foot = 12 inches
        private const double PIXELS_PER_INCH = 96.0;
        private const double INCHES_PER_FOOT = 12.0;
        private const double EXCEL_CHAR_WIDTH_PIXELS = 7.0; // Approximate pixels per character in Excel

        public TableGenScheduleHandler(Document doc, UIDocument uiDoc)
        {
            _doc = doc;
            _uiDoc = uiDoc;
            
            _imageFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "TLA_Exporter", "TableGen_Images");
            Directory.CreateDirectory(_imageFolder);
        }

        #region Main Public Methods

        /// <summary>
        /// Creates a Multi-Category Schedule from Excel data using Title Section approach
        /// </summary>
        public ScheduleCreationResult CreateScheduleFromExcel(NamedRangeInfo excelData, string requestedName = null)
        {
            var result = new ScheduleCreationResult();

            try
            {
                if (excelData?.Cells == null || excelData.Cells.Count == 0)
                {
                    result.ErrorMessage = "No data in Excel";
                    return result;
                }

                // Get valid rows and columns
                List<List<CellData>> validRows = excelData.Cells
                    .Where(r => r != null && r.Count > 0)
                    .ToList();

                int rowCount = validRows.Count;
                
                // Use exact column count from the range (EndColumn - StartColumn + 1)
                // This ensures we don't add extra columns beyond what's in the range
                int colCount;
                if (excelData.EndColumn > 0 && excelData.StartColumn > 0)
                {
                    colCount = excelData.EndColumn - excelData.StartColumn + 1;
                    System.Diagnostics.Debug.WriteLine($"Using exact column count from range: {colCount} (columns {excelData.StartColumn} to {excelData.EndColumn})");
                }
                else
                {
                    colCount = validRows.Max(r => r?.Count ?? 0);
                    System.Diagnostics.Debug.WriteLine($"Using calculated column count: {colCount}");
                }

                if (rowCount == 0 || colCount == 0)
                {
                    result.ErrorMessage = "No valid data found";
                    return result;
                }

                // Ensure all rows have exactly colCount columns (pad or trim as needed)
                foreach (var row in validRows)
                {
                    while (row.Count < colCount)
                    {
                        row.Add(new CellData { Value = "" });
                    }
                    // Trim extra columns if present
                    while (row.Count > colCount)
                    {
                        row.RemoveAt(row.Count - 1);
                    }
                }

                // Extract images from Excel - ONLY from the selected worksheet
                var extractedImages = new Dictionary<string, ImageInfo>();
                if (!string.IsNullOrEmpty(excelData.SourceFilePath))
                {
                    // Pass the worksheet name so we only get images from the selected sheet
                    extractedImages = ExtractImagesFromExcel(excelData.SourceFilePath, excelData.SheetName);
                    System.Diagnostics.Debug.WriteLine($"\n{'=',-60}");
                    System.Diagnostics.Debug.WriteLine($"IMAGE POSITION MAPPING");
                    System.Diagnostics.Debug.WriteLine($"{'=',-60}");
                    System.Diagnostics.Debug.WriteLine($"Extracted {extractedImages.Count} images from worksheet '{excelData.SheetName}'");
                    System.Diagnostics.Debug.WriteLine($"Schedule dimensions: {rowCount} rows x {colCount} columns");
                    
                    // Adjust image positions to be relative to the data range
                    int rowOffset = excelData.StartRow - 1; // Convert to 0-indexed offset
                    int colOffset = excelData.StartColumn - 1;
                    
                    System.Diagnostics.Debug.WriteLine($"Data range: Excel rows {excelData.StartRow}-{excelData.EndRow}, cols {excelData.StartColumn}-{excelData.EndColumn}");
                    System.Diagnostics.Debug.WriteLine($"Offset applied: row={rowOffset}, col={colOffset}");
                    
                    int validCount = 0;
                    int skippedCount = 0;
                    
                    // Create a new dictionary with adjusted positions
                    var adjustedImages = new Dictionary<string, ImageInfo>();
                    
                    foreach (var kvp in extractedImages)
                    {
                        var img = kvp.Value;
                        int originalRow = img.AnchorRow;
                        int originalCol = img.AnchorCol;
                        
                        // Convert from Excel's 0-indexed anchor to schedule's 0-indexed position
                        int scheduleRow = originalRow - rowOffset;
                        int scheduleCol = originalCol - colOffset;
                        
                        // Get Excel cell reference for logging
                        string excelColLetter = GetExcelColumnName(originalCol + 1);
                        int excelRowNum = originalRow + 1;
                        
                        // Check if image is within our data range
                        if (scheduleRow >= 0 && scheduleRow < rowCount &&
                            scheduleCol >= 0 && scheduleCol < colCount)
                        {
                            img.AnchorRow = scheduleRow;
                            img.AnchorCol = scheduleCol;
                            
                            // Create new key based on SCHEDULE position (not Excel position)
                            string newKey = $"R{scheduleRow:D3}_C{scheduleCol:D2}";
                            adjustedImages[newKey] = img;
                            
                            validCount++;
                            System.Diagnostics.Debug.WriteLine($"  ✓ Excel {excelColLetter}{excelRowNum} -> Schedule[{scheduleRow},{scheduleCol}] Key={newKey}");
                        }
                        else
                        {
                            skippedCount++;
                            System.Diagnostics.Debug.WriteLine($"  ✗ Excel {excelColLetter}{excelRowNum} -> OUTSIDE (bounds: 0-{rowCount-1}, 0-{colCount-1})");
                        }
                    }
                    
                    // Replace with adjusted images
                    extractedImages = adjustedImages;
                    
                    System.Diagnostics.Debug.WriteLine($"Mapping complete: {validCount} valid, {skippedCount} outside range");
                    System.Diagnostics.Debug.WriteLine($"{'=',-60}");
                }

                // Calculate column widths and row heights in feet
                double totalPrintAreaWidthFeet;
                var columnWidthsFeet = CalculateColumnWidths(excelData, colCount, out totalPrintAreaWidthFeet);
                var rowHeightsFeet = CalculateRowHeights(excelData, rowCount);
                
                System.Diagnostics.Debug.WriteLine($"\n{'=',-60}");
                System.Diagnostics.Debug.WriteLine($"PRINT AREA TOTAL WIDTH");
                System.Diagnostics.Debug.WriteLine($"{'=',-60}");
                System.Diagnostics.Debug.WriteLine($"  Columns: {colCount}");
                System.Diagnostics.Debug.WriteLine($"  Total Width: {totalPrintAreaWidthFeet:F5} ft = {totalPrintAreaWidthFeet * 12:F3}\" = {totalPrintAreaWidthFeet * 12 * 25.4:F2} mm");
                System.Diagnostics.Debug.WriteLine($"{'=',-60}");

                using (Transaction trans = new Transaction(_doc, "TLA TableGen - Multi-Category Schedule"))
                {
                    trans.Start();

                    // STEP 1: Generate unique schedule name
                    string scheduleName = GenerateScheduleName(requestedName);

                    // STEP 2: Create Multi-Category Schedule
                    ViewSchedule schedule = CreateMultiCategorySchedule(scheduleName);
                    if (schedule == null)
                    {
                        result.ErrorMessage = "Failed to create multi-category schedule";
                        trans.RollBack();
                        return result;
                    }

                    // STEP 3: Configure Assembly Code field and filters
                    // Pass total width so Assembly Code column matches Print Area width
                    ConfigureAssemblyCodeFilter(schedule, totalPrintAreaWidthFeet);

                    // STEP 4: Configure appearance (hide headers)
                    ConfigureAppearance(schedule);

                    _doc.Regenerate();

                    // STEP 5: Import images to project
                    var imageTypeIds = new Dictionary<string, ElementId>();
                    if (extractedImages.Count > 0)
                    {
                        imageTypeIds = ImportImagesToProject(extractedImages);
                        System.Diagnostics.Debug.WriteLine($"Imported {imageTypeIds.Count} images to Revit");
                    }

                    // STEP 6: Populate Title Section with Excel data
                    int cellsPopulated = PopulateTitleSection(
                        schedule, 
                        validRows, 
                        columnWidthsFeet, 
                        rowHeightsFeet,
                        extractedImages,
                        imageTypeIds);

                    _doc.Regenerate();

                    trans.Commit();

                    result.Success = true;
                    result.ScheduleId = schedule.Id;
                    result.ScheduleName = schedule.Name;
                    result.RowCount = rowCount;
                    result.ColumnCount = colCount;
                    result.ErrorMessage = $"Created Multi-Category Schedule '{scheduleName}' with {rowCount} rows, {colCount} columns" +
                        (imageTypeIds.Count > 0 ? $", {imageTypeIds.Count} images" : "");

                    // Activate the schedule view
                    try { _uiDoc.ActiveView = schedule; } catch { }
                }
            }
            catch (Exception ex)
            {
                result.ErrorMessage = $"Error: {ex.Message}\n{ex.StackTrace}";
                System.Diagnostics.Debug.WriteLine($"CreateScheduleFromExcel error: {ex}");
            }

            return result;
        }

        /// <summary>
        /// Creates multiple schedules from an Excel workbook (one per sheet)
        /// </summary>
        public List<ScheduleCreationResult> CreateSchedulesFromWorkbook(string excelPath)
        {
            var results = new List<ScheduleCreationResult>();
            var excelProcessor = new ExcelProcessor();

            try
            {
                var worksheets = excelProcessor.GetWorksheetNames(excelPath);
                
                foreach (var sheetName in worksheets)
                {
                    var rangeInfo = excelProcessor.ReadWorksheet(excelPath, sheetName);
                    rangeInfo.SourceFilePath = excelPath;
                    
                    var result = CreateScheduleFromExcel(rangeInfo, sheetName);
                    results.Add(result);
                }
            }
            catch (Exception ex)
            {
                results.Add(new ScheduleCreationResult
                {
                    Success = false,
                    ErrorMessage = $"Workbook error: {ex.Message}"
                });
            }

            return results;
        }

        #endregion

        #region Schedule Creation

        /// <summary>
        /// Generates a unique schedule name following the Sheet 001, Sheet 002 pattern
        /// </summary>
        private string GenerateScheduleName(string requestedName)
        {
            // If a specific name is requested, use it (with uniqueness check)
            if (!string.IsNullOrEmpty(requestedName))
            {
                string baseName = requestedName;
                string finalName = baseName;
                int suffix = 1;

                while (ScheduleNameExists(finalName))
                {
                    suffix++;
                    finalName = $"{baseName} ({suffix})";
                }

                return finalName;
            }

            // Generate Sheet NNN name
            int sheetNumber = 1;
            string scheduleName;

            do
            {
                scheduleName = SCHEDULE_NAME_PREFIX + sheetNumber.ToString().PadLeft(SCHEDULE_NAME_PAD, '0');
                sheetNumber++;
            }
            while (ScheduleNameExists(scheduleName));

            return scheduleName;
        }

        /// <summary>
        /// Checks if a schedule with the given name already exists
        /// </summary>
        private bool ScheduleNameExists(string name)
        {
            return new FilteredElementCollector(_doc)
                .OfClass(typeof(ViewSchedule))
                .Cast<ViewSchedule>()
                .Any(v => v.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Creates a Multi-Category Schedule
        /// Multi-Category schedules are created by passing ElementId.InvalidElementId as the category
        /// </summary>
        private ViewSchedule CreateMultiCategorySchedule(string name)
        {
            try
            {
                // Delete existing schedule with same name
                var existing = new FilteredElementCollector(_doc)
                    .OfClass(typeof(ViewSchedule))
                    .Cast<ViewSchedule>()
                    .FirstOrDefault(v => v.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

                if (existing != null)
                {
                    _doc.Delete(existing.Id);
                    System.Diagnostics.Debug.WriteLine($"Deleted existing schedule: {name}");
                }

                ViewSchedule schedule = null;

                // Create Multi-Category Schedule
                // Multi-Category schedules are created by passing ElementId.InvalidElementId
                // This tells Revit to create a schedule that can include multiple categories
                try
                {
                    schedule = ViewSchedule.CreateSchedule(_doc, ElementId.InvalidElementId);
                    
                    if (schedule != null)
                    {
                        schedule.Name = name;
                        System.Diagnostics.Debug.WriteLine($"Created Multi-Category schedule: {name}");
                        return schedule;
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Multi-Category creation with InvalidElementId failed: {ex.Message}");
                }

                // Fallback: Try with InvalidElementId which works in all Revit versions (2022-2026)
                try
                {
                    ElementId invalidId = ElementId.InvalidElementId;
                    schedule = ViewSchedule.CreateSchedule(_doc, invalidId);
                    
                    if (schedule != null)
                    {
                        schedule.Name = name;
                        System.Diagnostics.Debug.WriteLine($"Created Multi-Category schedule with ElementId(-1): {name}");
                        return schedule;
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Multi-Category creation with ElementId(-1) failed: {ex.Message}");
                }

                System.Diagnostics.Debug.WriteLine("Failed to create Multi-Category schedule");
                return null;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"CreateMultiCategorySchedule error: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Configures Assembly Code field with both NO VALUES FOUND and ALL VALUES FOUND filters
        /// This configuration ensures the schedule body is empty, allowing us to use Title section
        /// Also sets the Assembly Code column width to match the total Print Area width
        /// </summary>
        private void ConfigureAssemblyCodeFilter(ViewSchedule schedule, double totalWidthFeet = 0)
        {
            try
            {
                ScheduleDefinition def = schedule.Definition;

                // Get available fields
                var availableFields = def.GetSchedulableFields();

                // Find Assembly Code field
                SchedulableField assemblyCodeField = null;
                foreach (var field in availableFields)
                {
                    string fieldName = field.GetName(_doc);
                    if (fieldName.Equals(ASSEMBLY_CODE_PARAM, StringComparison.OrdinalIgnoreCase) ||
                        fieldName.Equals("Assembly Code", StringComparison.OrdinalIgnoreCase))
                    {
                        assemblyCodeField = field;
                        break;
                    }
                }

                if (assemblyCodeField != null)
                {
                    // Add Assembly Code field to schedule
                    ScheduleField addedField = def.AddField(assemblyCodeField);
                    
                    if (addedField != null)
                    {
                        // IMPORTANT: Do NOT hide the field - as per requirement
                        // "Formatting Tab > Hidden field checkbox must be unchecked"
                        addedField.IsHidden = false;
                        
                        // Set the column width to match the total Print Area width
                        if (totalWidthFeet > 0)
                        {
                            try
                            {
                                addedField.GridColumnWidth = totalWidthFeet;
                                double totalWidthMm = totalWidthFeet * 12 * 25.4;
                                System.Diagnostics.Debug.WriteLine($"Set Assembly Code column width: {totalWidthFeet:F5}ft = {totalWidthMm:F2}mm");
                            }
                            catch (Exception widthEx)
                            {
                                System.Diagnostics.Debug.WriteLine($"Could not set Assembly Code width: {widthEx.Message}");
                            }
                        }
                        
                        System.Diagnostics.Debug.WriteLine("Added Assembly Code field (visible)");

                        // Add Filter 1: Assembly Code equals "NO VALUES FOUND"
                        // In Revit API, filtering for "NO VALUES FOUND" means filtering for empty/null values
                        // Use ScheduleFilterType.HasNoValue if available, otherwise use Equal with empty string
                        try
                        {
                            // Try HasNoValue filter type first (available in newer Revit versions)
                            ScheduleFilter filter1 = new ScheduleFilter(
                                addedField.FieldId,
                                ScheduleFilterType.HasNoValue);
                            def.AddFilter(filter1);
                            System.Diagnostics.Debug.WriteLine("Added filter: Assembly Code HasNoValue (NO VALUES FOUND)");
                        }
                        catch
                        {
                            // Fallback: Use Equal with empty string
                            try
                            {
                                ScheduleFilter filter1 = new ScheduleFilter(
                                    addedField.FieldId,
                                    ScheduleFilterType.Equal,
                                    "");
                                def.AddFilter(filter1);
                                System.Diagnostics.Debug.WriteLine("Added filter: Assembly Code equals empty (NO VALUES FOUND fallback)");
                            }
                            catch (Exception f1Ex)
                            {
                                System.Diagnostics.Debug.WriteLine($"Filter 1 creation error: {f1Ex.Message}");
                            }
                        }

                        // Add Filter 2: Assembly Code equals "ALL VALUES FOUND"
                        // In Revit API, "ALL VALUES FOUND" typically means HasValue
                        // Use ScheduleFilterType.HasValue if available
                        try
                        {
                            // Try HasValue filter type (available in newer Revit versions)
                            ScheduleFilter filter2 = new ScheduleFilter(
                                addedField.FieldId,
                                ScheduleFilterType.HasValue);
                            def.AddFilter(filter2);
                            System.Diagnostics.Debug.WriteLine("Added filter: Assembly Code HasValue (ALL VALUES FOUND)");
                        }
                        catch
                        {
                            // Fallback: Use NotEqual with empty string
                            try
                            {
                                ScheduleFilter filter2 = new ScheduleFilter(
                                    addedField.FieldId,
                                    ScheduleFilterType.NotEqual,
                                    "");
                                def.AddFilter(filter2);
                                System.Diagnostics.Debug.WriteLine("Added filter: Assembly Code not equal empty (ALL VALUES FOUND fallback)");
                            }
                            catch (Exception f2Ex)
                            {
                                System.Diagnostics.Debug.WriteLine($"Filter 2 creation error: {f2Ex.Message}");
                            }
                        }
                    }
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine("Assembly Code field not found in schedulable fields");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"ConfigureAssemblyCodeFilter error: {ex.Message}");
            }
        }

        /// <summary>
        /// Configures schedule appearance and sorting/grouping settings
        /// 
        /// Sorting/Grouping Tab:
        /// - Itemize every instance: UNCHECKED
        /// 
        /// Appearance Tab:
        /// - Graphics > Blank row before data: UNCHECKED  
        /// - Text > Show Headers: UNCHECKED
        /// </summary>
        private void ConfigureAppearance(ViewSchedule schedule)
        {
            try
            {
                ScheduleDefinition def = schedule.Definition;

                // ===== SORTING/GROUPING TAB =====
                // Itemize every instance = UNCHECKED (false)
                // When false, identical rows are collapsed into one
                def.IsItemized = false;
                System.Diagnostics.Debug.WriteLine("Set IsItemized = false (Itemize every instance unchecked)");

                // ===== APPEARANCE TAB =====
                // Show Headers = UNCHECKED (false)
                def.ShowHeaders = false;
                System.Diagnostics.Debug.WriteLine("Set ShowHeaders = false");

                // Show Title - we want this ON so we can use the title section
                def.ShowTitle = true;
                System.Diagnostics.Debug.WriteLine("Set ShowTitle = true");

                // Show grid lines
                def.ShowGridLines = true;
                System.Diagnostics.Debug.WriteLine("Set ShowGridLines = true");

                // ===== Blank row before data = UNCHECKED =====
                // This property is available in Revit 2019+ as ShowBlankRowBeforeData
                // We need to use dynamic access since we support multiple Revit versions
                bool blankRowSet = false;
                
                try
                {
                    // Try direct property access via reflection (Revit 2019+)
                    var defType = def.GetType();
                    var blankRowProp = defType.GetProperty("ShowBlankRowBeforeData");
                    
                    if (blankRowProp != null && blankRowProp.CanWrite)
                    {
                        blankRowProp.SetValue(def, false);
                        blankRowSet = true;
                        System.Diagnostics.Debug.WriteLine("Set ShowBlankRowBeforeData = false (via reflection)");
                    }
                }
                catch (Exception reflectEx)
                {
                    System.Diagnostics.Debug.WriteLine($"Reflection approach failed: {reflectEx.Message}");
                }

                // Fallback: Search through schedule parameters by name
                if (!blankRowSet)
                {
                    try
                    {
                        foreach (Parameter param in schedule.Parameters)
                        {
                            string paramName = param.Definition?.Name ?? "";
                            if ((paramName.ToLower().Contains("blank") && paramName.ToLower().Contains("row")) ||
                                paramName.Equals("Show Blank Row Before Data", StringComparison.OrdinalIgnoreCase))
                            {
                                if (!param.IsReadOnly && param.StorageType == StorageType.Integer)
                                {
                                    param.Set(0); // 0 = unchecked/false
                                    blankRowSet = true;
                                    System.Diagnostics.Debug.WriteLine($"Set '{paramName}' = 0 (via parameter search)");
                                    break;
                                }
                            }
                        }
                    }
                    catch (Exception paramEx)
                    {
                        System.Diagnostics.Debug.WriteLine($"Parameter search failed: {paramEx.Message}");
                    }
                }

                // Another fallback: Try ScheduleDefinition parameters
                if (!blankRowSet)
                {
                    try
                    {
                        // Try to access via schedule definition's own parameters
                        var schedParams = schedule.ParametersMap;
                        if (schedParams != null && schedParams.Contains("Blank row before data"))
                        {
                            var param = schedParams.get_Item("Blank row before data");
                            if (param != null && !param.IsReadOnly)
                            {
                                param.Set(0);
                                blankRowSet = true;
                                System.Diagnostics.Debug.WriteLine("Set 'Blank row before data' via ParametersMap");
                            }
                        }
                    }
                    catch (Exception mapEx)
                    {
                        System.Diagnostics.Debug.WriteLine($"ParametersMap approach failed: {mapEx.Message}");
                    }
                }

                if (!blankRowSet)
                {
                    System.Diagnostics.Debug.WriteLine("WARNING: Could not set 'Blank row before data' - may need manual adjustment");
                }

                System.Diagnostics.Debug.WriteLine("Configured all appearance settings");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"ConfigureAppearance error: {ex.Message}");
            }
        }

        #endregion

        #region Title Section Population

        /// <summary>
        /// Populates the Title Section with Excel data, including proper column widths, row heights,
        /// and cell merging to match Excel layout exactly.
        /// 
        /// The bottom row of the schedule auto-adjusts based on Excel Print Area.
        /// Rows are automatically merged to match the Excel layout.
        /// </summary>
        private int PopulateTitleSection(
            ViewSchedule schedule,
            List<List<CellData>> rows,
            List<double> columnWidthsFeet,
            List<double> rowHeightsFeet,
            Dictionary<string, ImageInfo> images,
            Dictionary<string, ElementId> imageTypeIds)
        {
            int cellsPopulated = 0;

            try
            {
                TableData tableData = schedule.GetTableData();
                
                // Get the Header section (Title section in Revit UI)
                TableSectionData headerSection = tableData.GetSectionData(SectionType.Header);
                
                if (headerSection == null)
                {
                    System.Diagnostics.Debug.WriteLine("Header section is null, trying to enable it");
                    
                    // Try to enable the header section
                    try
                    {
                        ScheduleDefinition def = schedule.Definition;
                        def.ShowTitle = true;
                        _doc.Regenerate();
                        
                        tableData = schedule.GetTableData();
                        headerSection = tableData.GetSectionData(SectionType.Header);
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"Failed to enable header section: {ex.Message}");
                    }
                    
                    if (headerSection == null)
                    {
                        System.Diagnostics.Debug.WriteLine("Header section still null after enabling");
                        return 0;
                    }
                }

                int colCount = columnWidthsFeet.Count;
                int rowCount = rows.Count;

                System.Diagnostics.Debug.WriteLine($"Populating Title section: {rowCount} rows x {colCount} columns");
                System.Diagnostics.Debug.WriteLine($"Initial header section: {headerSection.NumberOfRows} rows x {headerSection.NumberOfColumns} cols");

                // Build a set of cells that have images (only valid ones within range)
                var imageCells = new HashSet<string>();
                foreach (var kvp in images)
                {
                    var img = kvp.Value;
                    // Only add images that are within the valid range
                    if (img.AnchorRow >= 0 && img.AnchorCol >= 0)
                    {
                        string cellKey = $"{img.AnchorRow},{img.AnchorCol}";
                        imageCells.Add(cellKey);
                        System.Diagnostics.Debug.WriteLine($"Image cell registered: [{img.AnchorRow},{img.AnchorCol}] = {img.FileName}");
                    }
                }

                // STEP 1: Clear existing content and adjust structure
                // First, ensure we have at least one row and column to work with
                while (headerSection.NumberOfRows > 1)
                {
                    try
                    {
                        headerSection.RemoveRow(headerSection.LastRowNumber);
                    }
                    catch { break; }
                }
                
                while (headerSection.NumberOfColumns > 1)
                {
                    try
                    {
                        headerSection.RemoveColumn(headerSection.LastColumnNumber);
                    }
                    catch { break; }
                }

                _doc.Regenerate();
                tableData = schedule.GetTableData();
                headerSection = tableData.GetSectionData(SectionType.Header);

                // STEP 2: Insert required number of columns
                int currentColCount = headerSection.NumberOfColumns;
                for (int i = currentColCount; i < colCount; i++)
                {
                    try
                    {
                        headerSection.InsertColumn(headerSection.LastColumnNumber + 1);
                    }
                    catch (Exception colEx)
                    {
                        System.Diagnostics.Debug.WriteLine($"Insert column {i} error: {colEx.Message}");
                        break;
                    }
                }

                _doc.Regenerate();
                tableData = schedule.GetTableData();
                headerSection = tableData.GetSectionData(SectionType.Header);

                // STEP 3: Insert required number of rows
                int currentRowCount = headerSection.NumberOfRows;
                for (int i = currentRowCount; i < rowCount; i++)
                {
                    try
                    {
                        headerSection.InsertRow(headerSection.LastRowNumber + 1);
                    }
                    catch (Exception rowEx)
                    {
                        System.Diagnostics.Debug.WriteLine($"Insert row {i} error: {rowEx.Message}");
                        break;
                    }
                }

                _doc.Regenerate();
                tableData = schedule.GetTableData();
                headerSection = tableData.GetSectionData(SectionType.Header);

                System.Diagnostics.Debug.WriteLine($"After expansion: {headerSection.NumberOfRows} rows x {headerSection.NumberOfColumns} cols");

                // STEP 4: Set column widths to match Excel EXACTLY
                System.Diagnostics.Debug.WriteLine("Setting column widths:");
                for (int col = 0; col < colCount && col < headerSection.NumberOfColumns; col++)
                {
                    try
                    {
                        double width = columnWidthsFeet[col];
                        // Store original for logging
                        double originalWidth = width;
                        
                        // Ensure minimum width (about 0.25 inch = 0.0208 feet)
                        // This prevents columns from being invisible
                        width = Math.Max(width, 0.0208);
                        
                        // Cap maximum width (about 36 inches = 3 feet)
                        width = Math.Min(width, 3.0);
                        
                        headerSection.SetColumnWidth(col, width);
                        System.Diagnostics.Debug.WriteLine($"  Column {col}: {originalWidth:F4}ft -> {width:F4}ft ({width * 12:F2}\")");
                    }
                    catch (Exception widthEx)
                    {
                        System.Diagnostics.Debug.WriteLine($"  Column {col} width error: {widthEx.Message}");
                    }
                }

                // STEP 5: Set row heights to match Excel EXACTLY
                System.Diagnostics.Debug.WriteLine("Setting row heights:");
                for (int row = 0; row < rowCount && row < headerSection.NumberOfRows; row++)
                {
                    try
                    {
                        double height = rowHeightsFeet[row];
                        // Store original for logging
                        double originalHeight = height;
                        
                        // Ensure minimum height (about 0.15 inch = 0.0125 feet)
                        height = Math.Max(height, 0.0125);
                        
                        // Cap maximum height (about 12 inches = 1 foot)
                        height = Math.Min(height, 1.0);
                        
                        headerSection.SetRowHeight(row, height);
                        System.Diagnostics.Debug.WriteLine($"  Row {row}: {originalHeight:F4}ft -> {height:F4}ft ({height * 12:F2}\")");
                    }
                    catch (Exception heightEx)
                    {
                        System.Diagnostics.Debug.WriteLine($"  Row {row} height error: {heightEx.Message}");
                    }
                }

                // Calculate and log total table width
                double totalWidthFeet = columnWidthsFeet.Sum();
                System.Diagnostics.Debug.WriteLine($"Total schedule width: {totalWidthFeet:F4}ft = {totalWidthFeet * 12:F2}\"");

                _doc.Regenerate();

                // STEP 6: Handle merged cells first (before setting content)
                ProcessMergedCells(headerSection, rows);
                
                // STEP 6b: Check for any rows that should span all columns but weren't detected as merges
                // This handles cases where the last row in a print area should span the full width
                CheckAndMergeFullWidthRows(headerSection, rows, colCount);

                _doc.Regenerate();
                tableData = schedule.GetTableData();
                headerSection = tableData.GetSectionData(SectionType.Header);

                // STEP 7: Set cell content (skip cells that have images)
                for (int row = 0; row < rowCount && row < headerSection.NumberOfRows; row++)
                {
                    var rowData = rows[row];
                    
                    for (int col = 0; col < rowData.Count && col < headerSection.NumberOfColumns; col++)
                    {
                        try
                        {
                            CellData cellData = rowData[col];
                            
                            // Skip cells that are part of a merge but not the origin
                            if (cellData != null && cellData.IsMerged && 
                                cellData.MergeColSpan == 0 && cellData.MergeRowSpan == 0)
                            {
                                continue; // This cell is merged into another
                            }
                            
                            // Skip cells that have images - we'll handle them separately
                            string cellKey = $"{row},{col}";
                            if (imageCells.Contains(cellKey))
                            {
                                System.Diagnostics.Debug.WriteLine($"Skipping cell [{row},{col}] - has image");
                                continue;
                            }
                            
                            string cellText = cellData?.DisplayText ?? cellData?.Value ?? "";
                            
                            // Skip cells with image placeholder text patterns
                            if (cellText.StartsWith("[IMG:") || 
                                cellText.Contains("TG_Img_") ||
                                (cellData?.HasImage == true) ||
                                !string.IsNullOrEmpty(cellData?.ImagePath))
                            {
                                System.Diagnostics.Debug.WriteLine($"Skipping cell [{row},{col}] - image placeholder detected: {cellText}");
                                headerSection.SetCellText(row, col, ""); // Clear any placeholder
                                continue;
                            }

                            // Set cell text
                            if (!string.IsNullOrEmpty(cellText))
                            {
                                headerSection.SetCellText(row, col, cellText);
                                cellsPopulated++;
                            }

                            // Apply cell formatting
                            ApplyCellFormatting(headerSection, row, col, cellData);
                        }
                        catch (Exception cellEx)
                        {
                            System.Diagnostics.Debug.WriteLine($"Set cell [{row},{col}] error: {cellEx.Message}");
                        }
                    }
                }

                _doc.Regenerate();
                tableData = schedule.GetTableData();
                headerSection = tableData.GetSectionData(SectionType.Header);

                // STEP 8: Insert images
                if (imageTypeIds.Count > 0)
                {
                    InsertImagesIntoSchedule(schedule, headerSection, images, imageTypeIds);
                }

                System.Diagnostics.Debug.WriteLine($"Populated {cellsPopulated} cells in Title section");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"PopulateTitleSection error: {ex.Message}\n{ex.StackTrace}");
            }

            return cellsPopulated;
        }

        /// <summary>
        /// Processes merged cells from Excel and applies merging in Revit schedule
        /// </summary>
        private void ProcessMergedCells(TableSectionData headerSection, List<List<CellData>> rows)
        {
            try
            {
                int mergeCount = 0;
                int totalCols = headerSection.NumberOfColumns;
                
                System.Diagnostics.Debug.WriteLine($"Processing merged cells: {rows.Count} rows x {totalCols} columns");
                
                for (int row = 0; row < rows.Count && row < headerSection.NumberOfRows; row++)
                {
                    var rowData = rows[row];
                    
                    for (int col = 0; col < rowData.Count && col < headerSection.NumberOfColumns; col++)
                    {
                        CellData cellData = rowData[col];
                        
                        if (cellData != null && cellData.IsMerged)
                        {
                            int mergeColSpan = cellData.MergeColSpan;
                            int mergeRowSpan = cellData.MergeRowSpan;
                            
                            // Only process origin cells (span > 0)
                            if (mergeColSpan > 1 || mergeRowSpan > 1)
                            {
                                try
                                {
                                    int mergeRows = Math.Max(1, mergeRowSpan);
                                    int mergeCols = Math.Max(1, mergeColSpan);
                                    
                                    // Calculate end row and column for merge
                                    int endRow = Math.Min(row + mergeRows - 1, headerSection.NumberOfRows - 1);
                                    int endCol = Math.Min(col + mergeCols - 1, headerSection.NumberOfColumns - 1);
                                    
                                    System.Diagnostics.Debug.WriteLine($"Merging cell [{row},{col}] to [{endRow},{endCol}] (span: {mergeCols}x{mergeRows})");
                                    
                                    // Only merge if we have more than one cell
                                    if (endRow > row || endCol > col)
                                    {
                                        TableMergedCell mergeRange = new TableMergedCell(row, col, endRow, endCol);
                                        headerSection.MergeCells(mergeRange);
                                        mergeCount++;
                                        System.Diagnostics.Debug.WriteLine($"  -> Merge successful");
                                    }
                                }
                                catch (Exception mergeEx)
                                {
                                    System.Diagnostics.Debug.WriteLine($"Merge cells [{row},{col}] error: {mergeEx.Message}");
                                }
                            }
                        }
                    }
                }
                
                System.Diagnostics.Debug.WriteLine($"Completed {mergeCount} merges");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"ProcessMergedCells error: {ex.Message}");
            }
        }

        /// <summary>
        /// Checks for rows that have content only in first column and should span all columns
        /// This is a fallback for cases where Excel merge info wasn't properly detected
        /// </summary>
        private void CheckAndMergeFullWidthRows(TableSectionData headerSection, List<List<CellData>> rows, int colCount)
        {
            try
            {
                System.Diagnostics.Debug.WriteLine("\n=== Checking for full-width rows ===");
                
                for (int row = 0; row < rows.Count && row < headerSection.NumberOfRows; row++)
                {
                    var rowData = rows[row];
                    if (rowData == null || rowData.Count == 0) continue;
                    
                    // Check if first cell has content
                    CellData firstCell = rowData[0];
                    if (firstCell == null) continue;
                    
                    // Skip if already marked as merged in Excel data
                    if (firstCell.IsMerged && firstCell.MergeColSpan >= colCount - 1)
                    {
                        System.Diagnostics.Debug.WriteLine($"  Row {row}: Already merged in Excel (span={firstCell.MergeColSpan})");
                        continue;
                    }
                    
                    // Check if this row has content only in first column
                    bool hasContentInFirstCol = !string.IsNullOrWhiteSpace(firstCell.Value);
                    bool allOtherColsEmpty = true;
                    
                    for (int col = 1; col < rowData.Count; col++)
                    {
                        CellData cell = rowData[col];
                        if (cell != null && !string.IsNullOrWhiteSpace(cell.Value))
                        {
                            // Check if it's a merged cell (part of first column merge)
                            if (cell.IsMerged && cell.MergeColSpan == 0 && cell.MergeRowSpan == 0)
                            {
                                // This is a slave cell of a merge, continue checking
                                continue;
                            }
                            allOtherColsEmpty = false;
                            break;
                        }
                    }
                    
                    // If first column has content and all other columns are empty, merge the row
                    if (hasContentInFirstCol && allOtherColsEmpty && colCount > 1)
                    {
                        try
                        {
                            // Check if already merged in Revit
                            var existingMerge = headerSection.GetMergedCell(row, 0);
                            int currentMergeWidth = existingMerge.Right - existingMerge.Left + 1;
                            
                            if (currentMergeWidth < colCount)
                            {
                                // Need to merge
                                int endCol = Math.Min(colCount - 1, headerSection.NumberOfColumns - 1);
                                TableMergedCell mergeRange = new TableMergedCell(row, 0, row, endCol);
                                headerSection.MergeCells(mergeRange);
                                System.Diagnostics.Debug.WriteLine($"  Row {row}: Merged columns 0-{endCol} ('{firstCell.Value?.Substring(0, Math.Min(20, firstCell.Value?.Length ?? 0))}...')");
                            }
                            else
                            {
                                System.Diagnostics.Debug.WriteLine($"  Row {row}: Already merged ({currentMergeWidth} columns)");
                            }
                        }
                        catch (Exception mergeEx)
                        {
                            System.Diagnostics.Debug.WriteLine($"  Row {row}: Merge error - {mergeEx.Message}");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"CheckAndMergeFullWidthRows error: {ex.Message}");
            }
        }

        /// <summary>
        /// Applies formatting to a cell (font, color, alignment, background, etc.)
        /// Must match Excel formatting exactly
        /// </summary>
        private void ApplyCellFormatting(TableSectionData section, int row, int col, CellData cellData)
        {
            if (cellData == null) return;

            try
            {
                // Get current cell style
                TableCellStyle cellStyle = section.GetTableCellStyle(row, col);
                
                if (cellStyle == null)
                {
                    System.Diagnostics.Debug.WriteLine($"Cell style is null at [{row},{col}]");
                    return;
                }

                // ===== STEP 1: Configure Override Options FIRST =====
                // This tells Revit which properties we want to override
                TableCellStyleOverrideOptions overrides = new TableCellStyleOverrideOptions();
                
                // Enable all the overrides we need
                overrides.Font = true;              // For FontName
                overrides.FontSize = true;          // For TextSize  
                overrides.Bold = true;              // For Bold
                overrides.Italics = true;           // For Italic
                overrides.Underline = true;         // For Underline
                overrides.FontColor = true;         // For TextColor
                overrides.HorizontalAlignment = true;
                overrides.BackgroundColor = true;
                
                // Apply override options BEFORE setting values
                cellStyle.SetCellStyleOverrideOptions(overrides);

                // ===== STEP 2: FONT SIZE =====
                // FORMULA: Revit_mm = Excel_Font × 0.2875
                // Then multiply by 1000 to fix Revit's unit interpretation
                
                double excelFontPt = cellData.FontSize;
                
                // Validate (typical range: 6-200 points)
                if (excelFontPt < 1.0 || excelFontPt > 200.0)
                {
                    excelFontPt = 10.0;
                }
                
                // Convert Excel points to millimeters
                double fontSizeMm = excelFontPt * 0.2875;
                
                // Convert to Revit internal units (feet) with ×1000 fix
                double fontSizeFeet = (fontSizeMm / 304.8) * 1000;
                
                // Set TextSize
                cellStyle.TextSize = fontSizeFeet;

                // ===== STEP 3: FONT NAME =====
                string fontName = !string.IsNullOrWhiteSpace(cellData.FontName) 
                    ? cellData.FontName.Trim() 
                    : "Arial";
                
                try
                {
                    cellStyle.FontName = fontName;
                }
                catch
                {
                    try { cellStyle.FontName = "Arial"; } catch { }
                }

                // ===== STEP 4: FONT STYLE (Bold, Italic, Underline) =====
                // Revit 2022 uses IsFontBold, IsFontItalic, IsFontUnderline
                try
                {
                    cellStyle.IsFontBold = cellData.IsBold;
                    cellStyle.IsFontItalic = cellData.IsItalic;
                    cellStyle.IsFontUnderline = cellData.IsUnderline;
                }
                catch (Exception styleEx)
                {
                    System.Diagnostics.Debug.WriteLine($"Font style error: {styleEx.Message}");
                }

                // ===== STEP 5: TEXT COLOR =====
                if (cellData.TextColor != null && cellData.TextColor != System.Windows.Media.Colors.Transparent)
                {
                    try
                    {
                        Autodesk.Revit.DB.Color textColor = new Autodesk.Revit.DB.Color(
                            cellData.TextColor.R,
                            cellData.TextColor.G,
                            cellData.TextColor.B);
                        cellStyle.TextColor = textColor;
                    }
                    catch { }
                }

                // ===== STEP 6: BACKGROUND COLOR =====
                if (cellData.HasBackground && cellData.BackgroundColor != System.Windows.Media.Colors.Transparent)
                {
                    try
                    {
                        Autodesk.Revit.DB.Color bgColor = new Autodesk.Revit.DB.Color(
                            cellData.BackgroundColor.R,
                            cellData.BackgroundColor.G,
                            cellData.BackgroundColor.B);
                        cellStyle.BackgroundColor = bgColor;
                    }
                    catch { }
                }

                // ===== STEP 7: HORIZONTAL ALIGNMENT =====
                try
                {
                    switch (cellData.HAlign)
                    {
                        case HorizontalAlignment.Left:
                            cellStyle.FontHorizontalAlignment = HorizontalAlignmentStyle.Left;
                            break;
                        case HorizontalAlignment.Right:
                            cellStyle.FontHorizontalAlignment = HorizontalAlignmentStyle.Right;
                            break;
                        case HorizontalAlignment.Center:
                            cellStyle.FontHorizontalAlignment = HorizontalAlignmentStyle.Center;
                            break;
                        default:
                            cellStyle.FontHorizontalAlignment = HorizontalAlignmentStyle.Left;
                            break;
                    }
                }
                catch { }

                // ===== STEP 8: VERTICAL ALIGNMENT =====
                try
                {
                    switch (cellData.VAlign)
                    {
                        case VerticalAlignment.Top:
                            cellStyle.FontVerticalAlignment = VerticalAlignmentStyle.Top;
                            break;
                        case VerticalAlignment.Bottom:
                            cellStyle.FontVerticalAlignment = VerticalAlignmentStyle.Bottom;
                            break;
                        default:
                            cellStyle.FontVerticalAlignment = VerticalAlignmentStyle.Middle;
                            break;
                    }
                }
                catch { }

                // ===== STEP 9: APPLY STYLE BACK TO CELL =====
                section.SetCellStyle(row, col, cellStyle);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"ApplyCellFormatting error [{row},{col}]: {ex.Message}");
            }
        }

        /// <summary>
        /// Inserts images into schedule cells using TableSectionData.InsertImage
        /// Images are mapped to exact cell positions from Excel using R{row}_C{col} keys
        /// </summary>
        private void InsertImagesIntoSchedule(
            ViewSchedule schedule,
            TableSectionData headerSection,
            Dictionary<string, ImageInfo> images,
            Dictionary<string, ElementId> imageTypeIds)
        {
            if (images == null || images.Count == 0)
            {
                System.Diagnostics.Debug.WriteLine("No images to insert");
                return;
            }

            System.Diagnostics.Debug.WriteLine($"\n{'=',-60}");
            System.Diagnostics.Debug.WriteLine($"INSERTING IMAGES INTO SCHEDULE");
            System.Diagnostics.Debug.WriteLine($"{'=',-60}");
            System.Diagnostics.Debug.WriteLine($"Total images to insert: {images.Count}");
            System.Diagnostics.Debug.WriteLine($"ImageTypes available: {imageTypeIds.Count}");
            System.Diagnostics.Debug.WriteLine($"Schedule section: {headerSection.NumberOfRows} rows x {headerSection.NumberOfColumns} cols");

            int successCount = 0;
            int failCount = 0;
            int skippedCount = 0;
            var failedImages = new List<string>();

            var tableData = schedule.GetTableData();

            // Process images sorted by row then column for consistent ordering
            var sortedImages = images.OrderBy(kvp => kvp.Value.AnchorRow).ThenBy(kvp => kvp.Value.AnchorCol).ToList();

            foreach (var kvp in sortedImages)
            {
                string imageKey = kvp.Key;
                var imageInfo = kvp.Value;
                
                int targetRow = imageInfo.AnchorRow;
                int targetCol = imageInfo.AnchorCol;
                
                System.Diagnostics.Debug.WriteLine($"\n  Processing: Key={imageKey}");
                System.Diagnostics.Debug.WriteLine($"    Target: Schedule[{targetRow},{targetCol}]");
                System.Diagnostics.Debug.WriteLine($"    File: {imageInfo.FileName}");

                // Skip images with invalid positions
                if (targetRow < 0 || targetCol < 0)
                {
                    System.Diagnostics.Debug.WriteLine($"    SKIP: Invalid position");
                    skippedCount++;
                    continue;
                }

                // Validate bounds
                if (targetRow >= headerSection.NumberOfRows || targetCol >= headerSection.NumberOfColumns)
                {
                    System.Diagnostics.Debug.WriteLine($"    SKIP: Out of bounds (max: [{headerSection.NumberOfRows-1},{headerSection.NumberOfColumns-1}])");
                    skippedCount++;
                    continue;
                }

                // Get the ImageType element ID
                if (!imageTypeIds.TryGetValue(imageKey, out ElementId imageTypeId))
                {
                    System.Diagnostics.Debug.WriteLine($"    SKIP: No ImageType for key '{imageKey}'");
                    System.Diagnostics.Debug.WriteLine($"    Available keys: {string.Join(", ", imageTypeIds.Keys.Take(5))}...");
                    skippedCount++;
                    continue;
                }

                // Attempt insertion
                bool inserted = false;

                try
                {
                    // Clear any existing text in the cell
                    headerSection.SetCellText(targetRow, targetCol, "");
                    
                    // Insert the image
                    headerSection.InsertImage(targetRow, targetCol, imageTypeId);
                    
                    inserted = true;
                    successCount++;
                    System.Diagnostics.Debug.WriteLine($"    ✓ SUCCESS: Image inserted");
                }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException invEx)
                {
                    System.Diagnostics.Debug.WriteLine($"    ✗ InvalidOperation: {invEx.Message}");
                }
                catch (Autodesk.Revit.Exceptions.ArgumentException argEx)
                {
                    System.Diagnostics.Debug.WriteLine($"    ✗ ArgumentException: {argEx.Message}");
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"    ✗ {ex.GetType().Name}: {ex.Message}");
                }

                if (!inserted)
                {
                    failCount++;
                    string colLetter = GetExcelColumnName(targetCol + 1);
                    failedImages.Add($"Row {targetRow + 1}, Col {colLetter}");
                }
            }

            System.Diagnostics.Debug.WriteLine($"\n{'=',-60}");
            System.Diagnostics.Debug.WriteLine($"IMAGE INSERTION COMPLETE");
            System.Diagnostics.Debug.WriteLine($"{'=',-60}");
            System.Diagnostics.Debug.WriteLine($"  Success: {successCount}");
            System.Diagnostics.Debug.WriteLine($"  Failed: {failCount}");
            System.Diagnostics.Debug.WriteLine($"  Skipped: {skippedCount}");
            
            if (failedImages.Count > 0 && failedImages.Count <= 10)
            {
                System.Diagnostics.Debug.WriteLine($"  Failed locations: {string.Join(", ", failedImages)}");
            }

            // Store results for user feedback
            _imageInsertionResults = new ImageInsertionResults
            {
                TotalImages = images.Count,
                SuccessCount = successCount,
                FailedCount = failCount,
                FailedLocations = failedImages
            };
        }

        /// <summary>
        /// Results from image insertion attempt
        /// </summary>
        private class ImageInsertionResults
        {
            public int TotalImages { get; set; }
            public int SuccessCount { get; set; }
            public int FailedCount { get; set; }
            public List<string> FailedLocations { get; set; } = new List<string>();
        }

        private ImageInsertionResults _imageInsertionResults;

        /// <summary>
        /// Gets the image insertion results for user feedback
        /// </summary>
        public string GetImageInsertionSummary()
        {
            if (_imageInsertionResults == null)
                return "";

            var sb = new System.Text.StringBuilder();
            
            if (_imageInsertionResults.TotalImages == 0)
            {
                sb.AppendLine("No images found in Excel.");
            }
            else if (_imageInsertionResults.FailedCount == 0)
            {
                sb.AppendLine($"All {_imageInsertionResults.SuccessCount} images inserted successfully.");
            }
            else if (_imageInsertionResults.SuccessCount == 0)
            {
                sb.AppendLine($"⚠ {_imageInsertionResults.FailedCount} images could not be inserted.");
                sb.AppendLine("This is a Revit API limitation with schedule sections.");
                sb.AppendLine("Images have been imported to the project and can be placed manually.");
            }
            else
            {
                sb.AppendLine($"{_imageInsertionResults.SuccessCount}/{_imageInsertionResults.TotalImages} images inserted.");
                sb.AppendLine($"⚠ {_imageInsertionResults.FailedCount} images failed.");
            }

            return sb.ToString();
        }

        /// <summary>
        /// Converts column number to Excel column name (1=A, 2=B, etc.)
        /// </summary>
        private string GetExcelColumnName(int columnNumber)
        {
            string columnName = "";
            while (columnNumber > 0)
            {
                int modulo = (columnNumber - 1) % 26;
                columnName = Convert.ToChar('A' + modulo) + columnName;
                columnNumber = (columnNumber - modulo) / 26;
            }
            return columnName;
        }

        #endregion

        #region Dimension Calculations

        /// <summary>
        /// Calculates column widths in feet from Excel data
        /// Excel column widths are stored in pixels (converted from characters in ExcelProcessor)
        /// 
        /// Conversion: pixels -> inches -> feet
        /// At 96 DPI: 1 inch = 96 pixels, 1 foot = 12 inches
        /// </summary>
        private List<double> CalculateColumnWidths(NamedRangeInfo excelData, int colCount, out double totalWidthFeet)
        {
            var widthsFeet = new List<double>();
            
            System.Diagnostics.Debug.WriteLine("\n=== COLUMN WIDTH CONVERSIONS ===");
            System.Diagnostics.Debug.WriteLine("Excel uses CHARACTERS (ch), converting to: pixels -> inches -> feet");
            System.Diagnostics.Debug.WriteLine("Revit internal unit is FEET");

            for (int col = 0; col < colCount; col++)
            {
                double widthPixels = 64; // Default Excel column width (~8.43 characters)

                // Try to get from ColumnWidths list (these are in pixels from ExcelProcessor)
                if (excelData.ColumnWidths != null && col < excelData.ColumnWidths.Count)
                {
                    widthPixels = excelData.ColumnWidths[col];
                }
                // Try to get from first row cell data
                else if (excelData.Cells.Count > 0 && col < excelData.Cells[0].Count)
                {
                    var cell = excelData.Cells[0][col];
                    if (cell != null && cell.ColumnWidth > 0)
                    {
                        widthPixels = cell.ColumnWidth;
                    }
                }

                // Convert pixels to feet
                // Standard: 96 DPI means 96 pixels = 1 inch, 12 inches = 1 foot
                // So: pixels / 96 / 12 = feet
                double widthInches = widthPixels / 96.0;
                double widthFeet = widthInches / 12.0;
                double widthMm = widthInches * 25.4; // For reference
                
                // Apply minimum width (about 0.25 inch = 0.0208 feet)
                widthFeet = Math.Max(widthFeet, 0.0208);
                
                // Apply maximum width (about 36 inches = 3 feet)
                widthFeet = Math.Min(widthFeet, 3.0);

                widthsFeet.Add(widthFeet);
                
                // Detailed logging showing all units
                System.Diagnostics.Debug.WriteLine($"  Col {col}: {widthPixels:F1}px = {widthInches:F3}\" = {widthMm:F2}mm = {widthFeet:F5}ft");
            }
            
            totalWidthFeet = widthsFeet.Sum();
            double totalWidthInches = totalWidthFeet * 12;
            double totalWidthMm = totalWidthInches * 25.4;
            System.Diagnostics.Debug.WriteLine($"  TOTAL WIDTH: {totalWidthInches:F2}\" = {totalWidthMm:F1}mm = {totalWidthFeet:F4}ft");

            return widthsFeet;
        }
        
        // Overload for backward compatibility
        private List<double> CalculateColumnWidths(NamedRangeInfo excelData, int colCount)
        {
            double totalWidth;
            return CalculateColumnWidths(excelData, colCount, out totalWidth);
        }

        /// <summary>
        /// Calculates row heights in feet from Excel data
        /// Excel row heights are stored in pixels (converted from points in ExcelProcessor)
        /// 
        /// Row heights in Excel are in POINTS (1 point = 1/72 inch)
        /// ExcelProcessor converts points to pixels: points * (96/72)
        /// 
        /// Conversion: pixels -> inches -> feet
        /// At 96 DPI: 1 inch = 96 pixels, 1 foot = 12 inches
        /// </summary>
        private List<double> CalculateRowHeights(NamedRangeInfo excelData, int rowCount)
        {
            var heightsFeet = new List<double>();
            
            System.Diagnostics.Debug.WriteLine("\n=== ROW HEIGHT CONVERSIONS ===");
            System.Diagnostics.Debug.WriteLine("Excel uses POINTS (pt), converting to: pixels -> inches -> feet");
            System.Diagnostics.Debug.WriteLine("1 point = 1/72 inch, at 96 DPI: 1 inch = 96 pixels");
            System.Diagnostics.Debug.WriteLine("Revit internal unit is FEET");

            for (int row = 0; row < rowCount; row++)
            {
                double heightPixels = 20; // Default Excel row height (~15 points at 96 DPI)

                // Try to get from RowHeights list (these are in pixels from ExcelProcessor)
                if (excelData.RowHeights != null && row < excelData.RowHeights.Count)
                {
                    heightPixels = excelData.RowHeights[row];
                }
                // Try to get from row cell data
                else if (row < excelData.Cells.Count && excelData.Cells[row].Count > 0)
                {
                    var cell = excelData.Cells[row][0];
                    if (cell != null && cell.RowHeight > 0)
                    {
                        heightPixels = cell.RowHeight;
                    }
                }

                // Convert pixels to feet
                // Standard: 96 DPI means 96 pixels = 1 inch, 12 inches = 1 foot
                // So: pixels / 96 / 12 = feet
                double heightInches = heightPixels / 96.0;
                double heightFeet = heightInches / 12.0;
                double heightMm = heightInches * 25.4; // For reference
                double heightPoints = heightPixels * (72.0 / 96.0); // Back to points for verification
                
                // Apply minimum height (about 0.1 inch = 0.00833 feet)
                heightFeet = Math.Max(heightFeet, 0.00833);
                
                // Apply maximum height (about 12 inches = 1 foot)
                heightFeet = Math.Min(heightFeet, 1.0);

                heightsFeet.Add(heightFeet);
                
                // Detailed logging showing all units
                System.Diagnostics.Debug.WriteLine($"  Row {row}: {heightPoints:F1}pt = {heightPixels:F1}px = {heightInches:F3}\" = {heightMm:F2}mm = {heightFeet:F5}ft");
            }
            
            double totalHeightFeet = heightsFeet.Sum();
            double totalHeightInches = totalHeightFeet * 12;
            double totalHeightMm = totalHeightInches * 25.4;
            System.Diagnostics.Debug.WriteLine($"  TOTAL HEIGHT: {totalHeightInches:F2}\" = {totalHeightMm:F1}mm = {totalHeightFeet:F4}ft");

            return heightsFeet;
        }

        #endregion

        #region Image Handling

        /// <summary>
        /// Extracts images from Excel/LibreOffice Calc file with EXACT position information
        /// Only extracts images from the SPECIFIED worksheet
        /// Each image is keyed by its ROW position for direct mapping to schedule rows
        /// </summary>
        private Dictionary<string, ImageInfo> ExtractImagesFromExcel(string excelPath, string worksheetName = null)
        {
            var images = new Dictionary<string, ImageInfo>();

            try
            {
                string tempFile = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".xlsx");
                File.Copy(excelPath, tempFile, true);

                System.Diagnostics.Debug.WriteLine($"\n{'=',-60}");
                System.Diagnostics.Debug.WriteLine($"EXTRACTING IMAGES FROM: {Path.GetFileName(excelPath)}");
                System.Diagnostics.Debug.WriteLine($"Target worksheet: {worksheetName ?? "(all)"}");
                System.Diagnostics.Debug.WriteLine($"{'=',-60}");

                using (var package = Package.Open(tempFile, FileMode.Open, FileAccess.Read))
                {
                    // Step 1: Load ALL media files into memory first
                    var mediaImages = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
                    var mediaParts = package.GetParts()
                        .Where(p => p.Uri.OriginalString.ToLower().Contains("/media/"))
                        .ToList();

                    System.Diagnostics.Debug.WriteLine($"Found {mediaParts.Count} media files in package");

                    foreach (var part in mediaParts)
                    {
                        try
                        {
                            string uri = part.Uri.OriginalString;
                            string fileName = Path.GetFileName(uri);
                            
                            using (var stream = part.GetStream())
                            using (var ms = new MemoryStream())
                            {
                                stream.CopyTo(ms);
                                byte[] data = ms.ToArray();
                                
                                // Store by multiple keys for flexible lookup
                                mediaImages[uri] = data;
                                mediaImages[fileName] = data;
                                mediaImages[fileName.ToLower()] = data;
                                
                                System.Diagnostics.Debug.WriteLine($"  Media: {fileName} ({data.Length:N0} bytes)");
                            }
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"  Error loading media {part.Uri}: {ex.Message}");
                        }
                    }

                    // Step 2: Find the drawing part for the SPECIFIC worksheet
                    string targetDrawingUri = null;
                    
                    if (!string.IsNullOrEmpty(worksheetName))
                    {
                        // Find which sheet file corresponds to the worksheet name
                        // Parse workbook.xml to get sheet name -> sheetId mapping
                        var workbookPart = package.GetParts()
                            .FirstOrDefault(p => p.Uri.OriginalString.Equals("/xl/workbook.xml", StringComparison.OrdinalIgnoreCase));
                        
                        if (workbookPart != null)
                        {
                            var sheetToRidMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            
                            using (var stream = workbookPart.GetStream())
                            {
                                var wbDoc = new System.Xml.XmlDocument();
                                wbDoc.Load(stream);
                                
                                var nsmgr = new System.Xml.XmlNamespaceManager(wbDoc.NameTable);
                                nsmgr.AddNamespace("x", "http://schemas.openxmlformats.org/spreadsheetml/2006/main");
                                nsmgr.AddNamespace("r", "http://schemas.openxmlformats.org/officeDocument/2006/relationships");
                                
                                var sheetNodes = wbDoc.SelectNodes("//x:sheet", nsmgr);
                                if (sheetNodes != null)
                                {
                                    foreach (System.Xml.XmlNode sheetNode in sheetNodes)
                                    {
                                        string name = sheetNode.Attributes?["name"]?.Value;
                                        string rId = sheetNode.Attributes?["r:id"]?.Value;
                                        if (!string.IsNullOrEmpty(name) && !string.IsNullOrEmpty(rId))
                                        {
                                            sheetToRidMap[name] = rId;
                                            System.Diagnostics.Debug.WriteLine($"  Sheet '{name}' -> {rId}");
                                        }
                                    }
                                }
                            }
                            
                            // Get the rId for our target worksheet
                            if (sheetToRidMap.TryGetValue(worksheetName, out string targetRid))
                            {
                                System.Diagnostics.Debug.WriteLine($"Target worksheet '{worksheetName}' has rId: {targetRid}");
                                
                                // Get the sheet file path from workbook relationships
                                string sheetFilePath = null;
                                foreach (var rel in workbookPart.GetRelationships())
                                {
                                    if (rel.Id == targetRid)
                                    {
                                        sheetFilePath = "/xl/" + rel.TargetUri.OriginalString.TrimStart('.', '/');
                                        break;
                                    }
                                }
                                
                                if (!string.IsNullOrEmpty(sheetFilePath))
                                {
                                    System.Diagnostics.Debug.WriteLine($"Sheet file path: {sheetFilePath}");
                                    
                                    // Find the sheet part
                                    var sheetPart = package.GetParts()
                                        .FirstOrDefault(p => p.Uri.OriginalString.Equals(sheetFilePath, StringComparison.OrdinalIgnoreCase));
                                    
                                    if (sheetPart != null)
                                    {
                                        // Get the drawing relationship from this specific sheet
                                        foreach (var rel in sheetPart.GetRelationships())
                                        {
                                            if (rel.RelationshipType.Contains("drawing"))
                                            {
                                                string drawingPath = rel.TargetUri.OriginalString;
                                                if (drawingPath.StartsWith(".."))
                                                {
                                                    drawingPath = "/xl" + drawingPath.Substring(2);
                                                }
                                                else if (!drawingPath.StartsWith("/"))
                                                {
                                                    string sheetDir = Path.GetDirectoryName(sheetFilePath).Replace("\\", "/");
                                                    drawingPath = sheetDir + "/" + drawingPath;
                                                }
                                                targetDrawingUri = drawingPath;
                                                System.Diagnostics.Debug.WriteLine($"Target drawing for '{worksheetName}': {targetDrawingUri}");
                                                break;
                                            }
                                        }
                                    }
                                }
                            }
                            else
                            {
                                System.Diagnostics.Debug.WriteLine($"WARNING: Worksheet '{worksheetName}' not found in workbook!");
                            }
                        }
                    }

                    // Step 3: Find drawing parts (filter to target if specified)
                    var drawingParts = package.GetParts()
                        .Where(p => p.Uri.OriginalString.ToLower().Contains("/drawings/drawing"))
                        .ToList();

                    System.Diagnostics.Debug.WriteLine($"Found {drawingParts.Count} total drawing parts");

                    // If we have a target, filter to just that one
                    if (!string.IsNullOrEmpty(targetDrawingUri))
                    {
                        drawingParts = drawingParts
                            .Where(p => p.Uri.OriginalString.Equals(targetDrawingUri, StringComparison.OrdinalIgnoreCase))
                            .ToList();
                        System.Diagnostics.Debug.WriteLine($"Filtered to {drawingParts.Count} drawing(s) for worksheet '{worksheetName}'");
                    }

                    if (drawingParts.Count == 0 && !string.IsNullOrEmpty(worksheetName))
                    {
                        System.Diagnostics.Debug.WriteLine($"No drawing found for worksheet '{worksheetName}' - this worksheet may have no images");
                    }

                    int imageIndex = 0;

                    foreach (var drawingPart in drawingParts)
                    {
                        try
                        {
                            System.Diagnostics.Debug.WriteLine($"\nProcessing drawing: {drawingPart.Uri}");
                            
                            // Build relationship map for this drawing
                            var relMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            foreach (var rel in drawingPart.GetRelationships())
                            {
                                string targetUri = rel.TargetUri.OriginalString;
                                
                                // Normalize path
                                if (targetUri.StartsWith(".."))
                                {
                                    targetUri = "/xl" + targetUri.Substring(2);
                                }
                                else if (!targetUri.StartsWith("/"))
                                {
                                    string drawingDir = Path.GetDirectoryName(drawingPart.Uri.OriginalString).Replace("\\", "/");
                                    targetUri = drawingDir + "/" + targetUri;
                                }
                                
                                relMap[rel.Id] = targetUri;
                            }

                            System.Diagnostics.Debug.WriteLine($"  Relationships: {relMap.Count}");

                            // Parse drawing XML
                            using (var stream = drawingPart.GetStream())
                            {
                                var doc = new System.Xml.XmlDocument();
                                doc.Load(stream);

                                var nsmgr = new System.Xml.XmlNamespaceManager(doc.NameTable);
                                nsmgr.AddNamespace("xdr", "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing");
                                nsmgr.AddNamespace("a", "http://schemas.openxmlformats.org/drawingml/2006/main");
                                nsmgr.AddNamespace("r", "http://schemas.openxmlformats.org/officeDocument/2006/relationships");

                                // Find ALL anchor types
                                var anchorNodes = doc.SelectNodes("//xdr:twoCellAnchor | //xdr:oneCellAnchor | //xdr:absoluteAnchor", nsmgr);

                                System.Diagnostics.Debug.WriteLine($"  Found {anchorNodes?.Count ?? 0} image anchors");

                                if (anchorNodes != null)
                                {
                                    foreach (System.Xml.XmlNode anchor in anchorNodes)
                                    {
                                        try
                                        {
                                            // Get position from <xdr:from>
                                            int anchorRow = 0, anchorCol = 0;
                                            long colOff = 0, rowOff = 0;

                                            var fromNode = anchor.SelectSingleNode("xdr:from", nsmgr);
                                            if (fromNode != null)
                                            {
                                                var colNode = fromNode.SelectSingleNode("xdr:col", nsmgr);
                                                var rowNode = fromNode.SelectSingleNode("xdr:row", nsmgr);
                                                
                                                if (colNode != null) int.TryParse(colNode.InnerText, out anchorCol);
                                                if (rowNode != null) int.TryParse(rowNode.InnerText, out anchorRow);
                                                
                                                var colOffNode = fromNode.SelectSingleNode("xdr:colOff", nsmgr);
                                                var rowOffNode = fromNode.SelectSingleNode("xdr:rowOff", nsmgr);
                                                if (colOffNode != null) long.TryParse(colOffNode.InnerText, out colOff);
                                                if (rowOffNode != null) long.TryParse(rowOffNode.InnerText, out rowOff);
                                            }

                                            // Get image dimensions (EMU: 914400 = 1 inch)
                                            const double EMU_PER_INCH = 914400.0;
                                            double widthInches = 0, heightInches = 0;

                                            // Try xdr:ext first
                                            var extNode = anchor.SelectSingleNode("xdr:ext", nsmgr);
                                            if (extNode != null)
                                            {
                                                var cxAttr = extNode.Attributes?["cx"];
                                                var cyAttr = extNode.Attributes?["cy"];
                                                if (cxAttr != null && long.TryParse(cxAttr.Value, out long cx)) widthInches = cx / EMU_PER_INCH;
                                                if (cyAttr != null && long.TryParse(cyAttr.Value, out long cy)) heightInches = cy / EMU_PER_INCH;
                                            }

                                            // Try a:xfrm/a:ext
                                            var xfrmNode = anchor.SelectSingleNode(".//a:xfrm/a:ext", nsmgr);
                                            if (xfrmNode != null && widthInches == 0)
                                            {
                                                var cxAttr = xfrmNode.Attributes?["cx"];
                                                var cyAttr = xfrmNode.Attributes?["cy"];
                                                if (cxAttr != null && long.TryParse(cxAttr.Value, out long cx)) widthInches = cx / EMU_PER_INCH;
                                                if (cyAttr != null && long.TryParse(cyAttr.Value, out long cy)) heightInches = cy / EMU_PER_INCH;
                                            }

                                            // Check for picture element
                                            var picNode = anchor.SelectSingleNode("xdr:pic", nsmgr);
                                            if (picNode == null)
                                            {
                                                continue; // Not a picture
                                            }

                                            // Get blip reference
                                            var blipNode = picNode.SelectSingleNode(".//a:blip", nsmgr);
                                            if (blipNode == null)
                                            {
                                                continue;
                                            }

                                            // Get relationship ID
                                            string embedId = blipNode.Attributes?["r:embed"]?.Value ?? 
                                                            blipNode.Attributes?["r:link"]?.Value;
                                            
                                            if (string.IsNullOrEmpty(embedId))
                                            {
                                                continue;
                                            }

                                            // Look up media path
                                            if (!relMap.TryGetValue(embedId, out string mediaPath))
                                            {
                                                continue;
                                            }

                                            // Find the image data
                                            byte[] imageData = null;
                                            string mediaFileName = Path.GetFileName(mediaPath);
                                            
                                            // Try multiple lookup strategies
                                            if (mediaImages.ContainsKey(mediaPath))
                                                imageData = mediaImages[mediaPath];
                                            else if (mediaImages.ContainsKey(mediaFileName))
                                                imageData = mediaImages[mediaFileName];
                                            else if (mediaImages.ContainsKey(mediaFileName.ToLower()))
                                                imageData = mediaImages[mediaFileName.ToLower()];
                                            else
                                            {
                                                // Fuzzy search
                                                foreach (var kvp in mediaImages)
                                                {
                                                    if (kvp.Key.EndsWith(mediaFileName, StringComparison.OrdinalIgnoreCase))
                                                    {
                                                        imageData = kvp.Value;
                                                        break;
                                                    }
                                                }
                                            }

                                            if (imageData == null || imageData.Length == 0)
                                            {
                                                System.Diagnostics.Debug.WriteLine($"    No data for row {anchorRow}");
                                                continue;
                                            }

                                            // Save image to temp folder
                                            string ext = Path.GetExtension(mediaPath).ToLower();
                                            if (string.IsNullOrEmpty(ext) || ext == ".") ext = ".png";
                                            
                                            // KEY FORMAT: Use row_col for unique identification
                                            // This ensures each cell position has its own image entry
                                            string imageKey = $"R{anchorRow:D3}_C{anchorCol:D2}";
                                            string imageName = $"TG_Img_{imageKey}_{Path.GetFileNameWithoutExtension(mediaFileName)}{ext}";
                                            string imagePath = Path.Combine(_imageFolder, imageName);

                                            File.WriteAllBytes(imagePath, imageData);

                                            if (File.Exists(imagePath) && new FileInfo(imagePath).Length > 0)
                                            {
                                                double widthFeet = widthInches / 12.0;
                                                double heightFeet = heightInches / 12.0;

                                                // Store with position-based key
                                                images[imageKey] = new ImageInfo
                                                {
                                                    FilePath = imagePath,
                                                    FileName = imageName,
                                                    Index = imageIndex,
                                                    AnchorRow = anchorRow,  // 0-indexed Excel row
                                                    AnchorCol = anchorCol,  // 0-indexed Excel column
                                                    ColOffset = colOff,
                                                    RowOffset = rowOff,
                                                    Width = widthFeet,
                                                    Height = heightFeet
                                                };

                                                string colLetter = GetExcelColumnName(anchorCol + 1);
                                                System.Diagnostics.Debug.WriteLine($"    ✓ [{imageIndex}] Excel {colLetter}{anchorRow + 1} -> Key={imageKey}, Size={widthInches:F2}\"x{heightInches:F2}\"");
                                                imageIndex++;
                                            }
                                        }
                                        catch (Exception anchorEx)
                                        {
                                            System.Diagnostics.Debug.WriteLine($"    Anchor error: {anchorEx.Message}");
                                        }
                                    }
                                }
                            }
                        }
                        catch (Exception drawEx)
                        {
                            System.Diagnostics.Debug.WriteLine($"  Drawing error: {drawEx.Message}");
                        }
                    }
                }

                try { File.Delete(tempFile); } catch { }

                System.Diagnostics.Debug.WriteLine($"\n{'=',-60}");
                System.Diagnostics.Debug.WriteLine($"EXTRACTION COMPLETE: {images.Count} images from '{worksheetName ?? "all worksheets"}'");
                System.Diagnostics.Debug.WriteLine($"{'=',-60}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"ExtractImagesFromExcel error: {ex.Message}\n{ex.StackTrace}");
            }

            return images;
        }

        /// <summary>
        /// Imports extracted images into the Revit project
        /// Keys are in format "R{row}_C{col}" for direct mapping to schedule cells
        /// </summary>
        private Dictionary<string, ElementId> ImportImagesToProject(Dictionary<string, ImageInfo> extractedImages)
        {
            var imageIds = new Dictionary<string, ElementId>();

            System.Diagnostics.Debug.WriteLine($"\n{'=',-60}");
            System.Diagnostics.Debug.WriteLine($"IMPORTING IMAGES TO REVIT PROJECT");
            System.Diagnostics.Debug.WriteLine($"{'=',-60}");
            System.Diagnostics.Debug.WriteLine($"Images to import: {extractedImages.Count}");

            foreach (var kvp in extractedImages)
            {
                try
                {
                    if (!File.Exists(kvp.Value.FilePath))
                    {
                        System.Diagnostics.Debug.WriteLine($"  {kvp.Key}: File not found - {kvp.Value.FilePath}");
                        continue;
                    }

                    string imageName = Path.GetFileNameWithoutExtension(kvp.Value.FilePath);

                    // Check if already imported
                    var existing = new FilteredElementCollector(_doc)
                        .OfClass(typeof(ImageType))
                        .Cast<ImageType>()
                        .FirstOrDefault(it => it.Name == imageName);

                    if (existing != null)
                    {
                        imageIds[kvp.Key] = existing.Id;
                        System.Diagnostics.Debug.WriteLine($"  ✓ {kvp.Key}: Reusing existing ImageType '{imageName}'");
                        continue;
                    }

                    // Import image
                    ImageTypeOptions options = new ImageTypeOptions(kvp.Value.FilePath, false, ImageTypeSource.Import);
                    ImageType imageType = ImageType.Create(_doc, options);

                    if (imageType != null)
                    {
                        imageIds[kvp.Key] = imageType.Id;
                        System.Diagnostics.Debug.WriteLine($"  ✓ {kvp.Key}: Imported as '{imageName}'");
                    }
                    else
                    {
                        System.Diagnostics.Debug.WriteLine($"  ✗ {kvp.Key}: Failed to create ImageType");
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"  ✗ {kvp.Key}: Error - {ex.Message}");
                }
            }

            System.Diagnostics.Debug.WriteLine($"Import complete: {imageIds.Count} ImageTypes created");
            System.Diagnostics.Debug.WriteLine($"{'=',-60}");

            return imageIds;
        }

        #endregion

        #region Cleanup

        /// <summary>
        /// Deletes all TableGen-created schedules and elements
        /// </summary>
        public int DeleteAllTableGenElements()
        {
            int count = 0;
            try
            {
                // Delete schedules with "Sheet NNN" naming pattern or "TableGen" in name
                var schedulesToDelete = new FilteredElementCollector(_doc)
                    .OfClass(typeof(ViewSchedule))
                    .Cast<ViewSchedule>()
                    .Where(v => 
                        System.Text.RegularExpressions.Regex.IsMatch(v.Name, @"^Sheet \d{3}") ||
                        v.Name.Contains("TableGen") || 
                        v.Name.StartsWith("TG_"))
                    .Select(v => v.Id)
                    .ToList();

                // Delete images
                var imagesToDelete = new FilteredElementCollector(_doc)
                    .OfClass(typeof(ImageType))
                    .Cast<ImageType>()
                    .Where(it => it.Name.Contains("TG_Img"))
                    .Select(it => it.Id)
                    .ToList();

                if (schedulesToDelete.Count > 0 || imagesToDelete.Count > 0)
                {
                    using (var t = new Transaction(_doc, "Delete TableGen Elements"))
                    {
                        t.Start();
                        
                        foreach (var id in schedulesToDelete)
                        {
                            try { _doc.Delete(id); count++; } catch { }
                        }
                        foreach (var id in imagesToDelete)
                        {
                            try { _doc.Delete(id); } catch { }
                        }
                        
                        t.Commit();
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"DeleteAllTableGenElements error: {ex.Message}");
            }
            
            return count;
        }

        /// <summary>
        /// Cleans up temporary image files
        /// </summary>
        public void CleanupTempImages()
        {
            try
            {
                if (Directory.Exists(_imageFolder))
                {
                    foreach (var file in Directory.GetFiles(_imageFolder, "TG_Img_*"))
                    {
                        try { File.Delete(file); } catch { }
                    }
                }
            }
            catch { }
        }

        #endregion
    }

    #region Helper Classes

    /// <summary>
    /// Contains information about an extracted image
    /// </summary>
    public class ImageInfo
    {
        public string FilePath { get; set; }
        public string FileName { get; set; }
        public int Index { get; set; }
        public int AnchorRow { get; set; }      // 0-indexed row in Excel
        public int AnchorCol { get; set; }      // 0-indexed column in Excel
        public double Width { get; set; }
        public double Height { get; set; }
        public double OffsetX { get; set; }
        public double OffsetY { get; set; }
        public long ColOffset { get; set; }     // EMU offset within cell (914400 EMU = 1 inch)
        public long RowOffset { get; set; }     // EMU offset within cell
    }

    /// <summary>
    /// Result of schedule creation operation
    /// </summary>
    public class ScheduleCreationResult
    {
        public bool Success { get; set; }
        public string ErrorMessage { get; set; }
        public ElementId ScheduleId { get; set; }
        public string ScheduleName { get; set; }
        public int RowCount { get; set; }
        public int ColumnCount { get; set; }
        public List<int> CreatedElementIds { get; set; } = new List<int>();
    }

    #endregion
}
