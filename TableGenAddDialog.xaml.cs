using Autodesk.Revit.DB;
using PdfExporter.TableGen;
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace PdfExporter.UI
{
    public partial class TableGenAddDialog : Window
    {
        private readonly Document _doc;
        private readonly ExcelProcessor _excelProcessor;
        private readonly TableGenItem _editItem;
        private List<string> _worksheets;
        private List<NamedRangeInfo> _namedRanges;
        private bool _isInitialized = false;

        public TableGenItem Result { get; private set; }

        public TableGenAddDialog(Document doc, ExcelProcessor excelProcessor, TableGenItem editItem = null)
        {
            try
            {
                InitializeComponent();

                _doc = doc;
                _excelProcessor = excelProcessor ?? new ExcelProcessor();
                _editItem = editItem;
                _worksheets = new List<string>();
                _namedRanges = new List<NamedRangeInfo>();

                // Set default selections before marking initialized
                if (CmbSource != null && CmbSource.Items.Count > 0)
                    CmbSource.SelectedIndex = 0;
                if (CmbType != null && CmbType.Items.Count > 0)
                    CmbType.SelectedIndex = 0;
                if (CmbViewType != null && CmbViewType.Items.Count > 0)
                    CmbViewType.SelectedIndex = 0; // Default to Schedule View

                // Mark initialization complete AFTER setting defaults
                _isInitialized = true;

                if (_editItem != null)
                {
                    LoadExistingItem();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error initializing dialog: {ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void LoadExistingItem()
        {
            try
            {
                if (_editItem == null) return;

                if (TxtFilePath != null)
                    TxtFilePath.Text = _editItem.FilePath ?? "";
                if (TxtCopies != null)
                    TxtCopies.Text = _editItem.NumberOfCopies.ToString();
                if (TxtScale != null)
                    TxtScale.Text = _editItem.ViewScale.ToString();

                // Set source based on SourceType
                if (CmbSource != null)
                    CmbSource.SelectedIndex = _editItem.SourceType == SourceTypes.LocalFile ? 0 : 1;

                // Set type based on RangeType
                if (CmbType != null)
                {
                    switch (_editItem.RangeType)
                    {
                        case RangeTypes.Table:
                            CmbType.SelectedIndex = 0;
                            break;
                        case RangeTypes.NamedRange:
                            CmbType.SelectedIndex = 1;
                            break;
                        case RangeTypes.WholeSheet:
                            CmbType.SelectedIndex = 2;
                            break;
                        default:
                            CmbType.SelectedIndex = 0;
                            break;
                    }
                }

                // Set view type (Index 0 = Schedule, Index 1 = Legend, Index 2 = Drafting)
                if (CmbViewType != null)
                {
                    switch (_editItem.ViewType)
                    {
                        case ViewTypes.ScheduleView:
                            CmbViewType.SelectedIndex = 0;
                            break;
                        case ViewTypes.LegendView:
                            CmbViewType.SelectedIndex = 1;
                            break;
                        case ViewTypes.DraftingView:
                            CmbViewType.SelectedIndex = 2;
                            break;
                        default:
                            CmbViewType.SelectedIndex = 0; // Default to Schedule
                            break;
                    }
                }

                // Load worksheets if file exists
                if (!string.IsNullOrEmpty(_editItem.FilePath) && File.Exists(_editItem.FilePath))
                {
                    LoadWorksheets(_editItem.FilePath);

                    // Select worksheet
                    if (CmbWorksheet != null && !string.IsNullOrEmpty(_editItem.WorksheetName))
                    {
                        for (int i = 0; i < CmbWorksheet.Items.Count; i++)
                        {
                            if (CmbWorksheet.Items[i]?.ToString() == _editItem.WorksheetName)
                            {
                                CmbWorksheet.SelectedIndex = i;
                                break;
                            }
                        }
                    }

                    // Select region
                    if (CmbRegion != null && !string.IsNullOrEmpty(_editItem.RegionName))
                    {
                        for (int i = 0; i < CmbRegion.Items.Count; i++)
                        {
                            if (CmbRegion.Items[i]?.ToString() == _editItem.RegionName)
                            {
                                CmbRegion.SelectedIndex = i;
                                break;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error loading existing item: {ex.Message}");
            }
        }

        #region Event Handlers

        private void CmbSource_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isInitialized) return;
            try
            {
                ValidateForm();
            }
            catch { }
        }

        private void CmbType_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isInitialized) return;
            try
            {
                LoadRegions();
                ValidateForm();
            }
            catch { }
        }

        private void BtnBrowse_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var dialog = new Microsoft.Win32.OpenFileDialog();

                string sourceType = "Excel";
                if (CmbSource?.SelectedItem is ComboBoxItem sourceItem)
                {
                    sourceType = sourceItem.Content?.ToString() ?? "Excel";
                }

                if (sourceType == "CSV")
                {
                    dialog.Filter = "CSV Files (*.csv)|*.csv|All Files (*.*)|*.*";
                    dialog.DefaultExt = "csv";
                }
                else
                {
                    dialog.Filter = "Excel Files (*.xlsx;*.xls)|*.xlsx;*.xls|All Files (*.*)|*.*";
                    dialog.DefaultExt = "xlsx";
                }

                dialog.Title = "Select Data File";

                if (dialog.ShowDialog() == true)
                {
                    if (TxtFilePath != null)
                        TxtFilePath.Text = dialog.FileName;
                    LoadWorksheets(dialog.FileName);
                    ValidateForm();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error selecting file: {ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void CmbWorksheet_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isInitialized) return;
            try
            {
                LoadRegions();
                ValidateForm();
            }
            catch { }
        }

        private void Tutorials_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "https://www.tangent.ae/tablegen-tutorial",
                    UseShellExecute = true
                });
            }
            catch { }
        }

        private void BtnDialogCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private void BtnOk_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // Determine RangeType from UI selection
                RangeTypes rangeType = RangeTypes.Table;
                if (CmbType?.SelectedItem is ComboBoxItem typeItem)
                {
                    var typeStr = typeItem.Content?.ToString() ?? "Table";
                    switch (typeStr)
                    {
                        case "Table":
                            rangeType = RangeTypes.Table;
                            break;
                        case "Named Range":
                            rangeType = RangeTypes.NamedRange;
                            break;
                        case "Whole Sheet":
                            rangeType = RangeTypes.WholeSheet;
                            break;
                    }
                }

                // Determine ViewType from UI selection
                // Index 0 = Schedule View, Index 1 = Legend View, Index 2 = Drafting View
                ViewTypes viewType = ViewTypes.ScheduleView;
                if (CmbViewType != null)
                {
                    switch (CmbViewType.SelectedIndex)
                    {
                        case 0:
                            viewType = ViewTypes.ScheduleView;
                            break;
                        case 1:
                            viewType = ViewTypes.LegendView;
                            break;
                        case 2:
                            viewType = ViewTypes.DraftingView;
                            break;
                    }
                }

                // Get file path
                string filePath = TxtFilePath?.Text ?? "";

                // Create result
                Result = new TableGenItem
                {
                    Id = _editItem?.Id ?? DateTime.Now.Ticks,
                    UniqueId = _editItem?.UniqueId ?? Guid.NewGuid().ToString(),
                    FilePath = filePath,
                    WorksheetName = CmbWorksheet?.SelectedItem?.ToString() ?? "",
                    RegionName = CmbRegion?.SelectedItem?.ToString() ?? "",
                    SourceType = SourceTypes.LocalFile,
                    RangeType = rangeType,
                    ViewType = viewType,
                    NumberOfCopies = int.TryParse(TxtCopies?.Text, out int copies) ? copies : 1,
                    ViewScale = double.TryParse(TxtScale?.Text, out double scale) ? scale : 1,
                    LastModified = !string.IsNullOrEmpty(filePath) && File.Exists(filePath) 
                        ? File.GetLastWriteTime(filePath) 
                        : DateTime.Now,

                    // Default visual settings
                    ShowBorders = true,
                    ShowHeaders = true,
                    ShowBackground = true,
                    BorderStyle = BorderLineStyles.Thin
                };

                // Generate view name based on view type
                string worksheetName = Result.WorksheetName;
                string regionName = Result.RegionName;
                
                if (viewType == ViewTypes.ScheduleView)
                {
                    // For Schedule Views, use "Sheet NNN" naming convention
                    // The actual unique name will be generated by TableGenScheduleHandler
                    // Here we just set a base name that will be used as a reference
                    if (!string.IsNullOrEmpty(regionName) && regionName != "<Entire Worksheet>")
                    {
                        Result.ViewName = regionName;
                    }
                    else if (!string.IsNullOrEmpty(worksheetName))
                    {
                        Result.ViewName = worksheetName;
                    }
                    else
                    {
                        // Let the handler generate "Sheet 001", "Sheet 002", etc.
                        Result.ViewName = null;
                    }
                }
                else
                {
                    // For Legend and Drafting views, use descriptive names
                    if (!string.IsNullOrEmpty(regionName) && regionName != "<Entire Worksheet>")
                    {
                        Result.ViewName = regionName;
                    }
                    else if (!string.IsNullOrEmpty(worksheetName))
                    {
                        Result.ViewName = worksheetName;
                    }
                    else
                    {
                        Result.ViewName = "TableGen_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
                    }
                }

                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error creating table entry:\n{ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        #endregion

        #region Helper Methods

        private void LoadWorksheets(string filePath)
        {
            if (CmbWorksheet == null) return;

            CmbWorksheet.Items.Clear();
            _worksheets?.Clear();
            _namedRanges?.Clear();

            if (_worksheets == null) _worksheets = new List<string>();
            if (_namedRanges == null) _namedRanges = new List<NamedRangeInfo>();

            try
            {
                if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
                {
                    return;
                }

                string ext = Path.GetExtension(filePath).ToLower();

                if (ext == ".csv")
                {
                    // CSV files have only one "sheet"
                    string fileName = Path.GetFileNameWithoutExtension(filePath);
                    CmbWorksheet.Items.Add(fileName);
                    CmbWorksheet.SelectedIndex = 0;
                    _worksheets.Add(fileName);
                }
                else if (_excelProcessor != null)
                {
                    // Excel files
                    _worksheets = _excelProcessor.GetWorksheetNames(filePath) ?? new List<string>();
                    foreach (var ws in _worksheets)
                    {
                        CmbWorksheet.Items.Add(ws);
                    }

                    if (CmbWorksheet.Items.Count > 0)
                    {
                        CmbWorksheet.SelectedIndex = 0;
                    }

                    // Also load named ranges for region dropdown
                    _namedRanges = _excelProcessor.GetNamedRanges(filePath) ?? new List<NamedRangeInfo>();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error reading file:\n{ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }

            // Load regions after worksheets
            LoadRegions();
        }

        private void LoadRegions()
        {
            if (CmbRegion == null) return;

            CmbRegion.Items.Clear();

            // Always add "Entire Worksheet" option first
            CmbRegion.Items.Add("<Entire Worksheet>");

            try
            {
                string importType = "Table";
                if (CmbType?.SelectedItem is ComboBoxItem typeItem)
                {
                    importType = typeItem.Content?.ToString() ?? "Table";
                }

                string selectedWorksheet = CmbWorksheet?.SelectedItem?.ToString();
                bool printAreaAdded = false;

                if (_namedRanges != null)
                {
                    foreach (var range in _namedRanges)
                    {
                        if (range == null) continue;

                        // Always add Print_Area as an option (it's the most common use case)
                        if (range.Name.Equals("Print_Area", StringComparison.OrdinalIgnoreCase))
                        {
                            if (!printAreaAdded)
                            {
                                CmbRegion.Items.Add("Print_Area");
                                printAreaAdded = true;
                                System.Diagnostics.Debug.WriteLine("Added Print_Area to regions");
                            }
                            continue;
                        }

                        // Filter by type
                        if (importType == "Table" && range.RangeType == RangeTypes.Table)
                        {
                            CmbRegion.Items.Add(range.Name);
                        }
                        else if (importType == "Named Range" && range.RangeType == RangeTypes.NamedRange)
                        {
                            // Filter by worksheet if applicable
                            if (string.IsNullOrEmpty(range.SheetName) || range.SheetName == selectedWorksheet)
                            {
                                CmbRegion.Items.Add(range.Name);
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error loading regions: {ex.Message}");
            }

            if (CmbRegion.Items.Count > 0)
            {
                CmbRegion.SelectedIndex = 0;
            }
        }

        private void ValidateForm()
        {
            try
            {
                bool isValid = !string.IsNullOrWhiteSpace(TxtFilePath?.Text) &&
                               File.Exists(TxtFilePath?.Text) &&
                               CmbWorksheet?.SelectedItem != null;

                if (BtnOk != null)
                    BtnOk.IsEnabled = isValid;
            }
            catch
            {
                if (BtnOk != null)
                    BtnOk.IsEnabled = false;
            }
        }

        #endregion
    }
}
