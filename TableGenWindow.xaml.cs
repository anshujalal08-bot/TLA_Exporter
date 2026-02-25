using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using PdfExporter.TableGen;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace PdfExporter.UI
{
    public partial class TableGenWindow : Window
    {
        private readonly Document _doc;
        private readonly UIDocument _uiDoc;
        private readonly TableGenViewHandler _viewHandler;
        private readonly TableGenScheduleHandler _scheduleHandler;
        private readonly ExcelProcessor _excelProcessor;
        private readonly DrawingCommandGenerator _commandGenerator;
        private readonly TableGenStorage _storage;
        private ObservableCollection<TableGenItem> _items;
        private Dictionary<string, DateTime> _fileLoadTimes; // Track when files were loaded
        private bool _isInitialized = false;

        public TableGenWindow(Document doc, UIDocument uiDoc)
        {
            InitializeComponent();

            _doc = doc;
            _uiDoc = uiDoc;
            _viewHandler = new TableGenViewHandler(doc, uiDoc);
            _scheduleHandler = new TableGenScheduleHandler(doc, uiDoc);
            _excelProcessor = new ExcelProcessor();
            _commandGenerator = new DrawingCommandGenerator();
            _storage = new TableGenStorage(doc);
            _items = new ObservableCollection<TableGenItem>();
            _fileLoadTimes = new Dictionary<string, DateTime>();

            // Set up data binding
            GridTables.ItemsSource = _items;
            
            // Handle window closing to save items
            this.Closing += TableGenWindow_Closing;
            this.Closed += TableGenWindow_Closed;
            
            // Use Loaded event to ensure UI is ready before loading data
            this.Loaded += TableGenWindow_Loaded;
            
            System.Diagnostics.Debug.WriteLine($"[TableGenWindow] Constructor completed");
            System.Diagnostics.Debug.WriteLine($"[TableGenWindow] Storage path: {_storage.StorageFilePath}");
            System.Diagnostics.Debug.WriteLine($"[TableGenWindow] Document key: {_storage.DocumentKey}");
        }
        
        /// <summary>
        /// Called when window is fully loaded - load saved items here
        /// </summary>
        private void TableGenWindow_Loaded(object sender, RoutedEventArgs e)
        {
            if (_isInitialized) return;
            _isInitialized = true;
            
            System.Diagnostics.Debug.WriteLine($"[TableGenWindow] Window loaded, initializing data...");
            
            // Load previously saved items
            LoadSavedItems();
            
            // Update UI
            UpdateStatusBar();
        }
        
        /// <summary>
        /// Backup save when window is closed (in case Closing didn't fire)
        /// </summary>
        private void TableGenWindow_Closed(object sender, EventArgs e)
        {
            System.Diagnostics.Debug.WriteLine($"[TableGenWindow] Window closed, saving {_items.Count} items...");
            SaveItemsToStorage();
        }

        /// <summary>
        /// Load previously saved items from storage
        /// </summary>
        private void LoadSavedItems()
        {
            try
            {
                System.Diagnostics.Debug.WriteLine($"[TableGenWindow] LoadSavedItems - Starting...");
                System.Diagnostics.Debug.WriteLine($"[TableGenWindow] Storage file exists: {_storage.StorageFileExists}");
                System.Diagnostics.Debug.WriteLine($"[TableGenWindow] Has cached items: {_storage.HasCachedItems}");
                
                // Clear existing items first
                _items.Clear();
                _fileLoadTimes.Clear();
                
                var savedItems = _storage.LoadItems();
                
                System.Diagnostics.Debug.WriteLine($"[TableGenWindow] Storage returned {savedItems.Count} items");
                
                int modifiedCount = 0;
                int errorCount = 0;
                
                foreach (var item in savedItems)
                {
                    _items.Add(item);
                    
                    // Track load time
                    if (!string.IsNullOrEmpty(item.FilePath))
                    {
                        _fileLoadTimes[item.FilePath] = DateTime.Now;
                    }
                    
                    if (item.NeedsUpdate) modifiedCount++;
                    if (item.HasError) errorCount++;
                    
                    System.Diagnostics.Debug.WriteLine($"[TableGenWindow] Added item: {item.FileName} / {item.WorksheetName}");
                }
                
                // Ensure the ItemsSource is set (in case it was cleared)
                if (GridTables.ItemsSource != _items)
                {
                    System.Diagnostics.Debug.WriteLine($"[TableGenWindow] Re-binding ItemsSource to grid");
                    GridTables.ItemsSource = _items;
                }
                
                if (savedItems.Count > 0)
                {
                    string msg = $"Loaded {savedItems.Count} saved item(s)";
                    if (modifiedCount > 0) msg += $", {modifiedCount} modified";
                    if (errorCount > 0) msg += $", {errorCount} with errors";
                    TxtProgress.Text = msg;
                    
                    // Update modified count display
                    if (modifiedCount > 0)
                    {
                        TxtModifiedCount.Text = $"⚠ {modifiedCount} file(s) modified";
                    }
                    else
                    {
                        TxtModifiedCount.Text = "";
                    }
                    
                    System.Diagnostics.Debug.WriteLine($"[TableGenWindow] {msg}");
                }
                else
                {
                    TxtProgress.Text = "Ready - Add Excel files to begin";
                    TxtModifiedCount.Text = "";
                    System.Diagnostics.Debug.WriteLine($"[TableGenWindow] No saved items found");
                }
                
                // Force refresh the grid to ensure items are displayed
                GridTables.Items.Refresh();
                
                System.Diagnostics.Debug.WriteLine($"[TableGenWindow] LoadSavedItems complete.");
                System.Diagnostics.Debug.WriteLine($"[TableGenWindow] _items.Count = {_items.Count}");
                System.Diagnostics.Debug.WriteLine($"[TableGenWindow] GridTables.Items.Count = {GridTables.Items.Count}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[TableGenWindow] ERROR in LoadSavedItems: {ex.Message}");
                System.Diagnostics.Debug.WriteLine($"[TableGenWindow] Stack trace: {ex.StackTrace}");
                TxtProgress.Text = "Error loading saved items";
            }
        }

        /// <summary>
        /// Save items when window is closing
        /// </summary>
        private void TableGenWindow_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            System.Diagnostics.Debug.WriteLine($"[TableGenWindow] Window closing, saving {_items.Count} items...");
            SaveItemsToStorage();
        }

        #region Toolbar Events

        private void BtnAddTables_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                System.Diagnostics.Debug.WriteLine($"[TableGenWindow] BtnAddTables_Click - Opening add dialog...");
                
                var dialog = new TableGenAddDialog(_doc, _excelProcessor);
                dialog.Owner = this;

                if (dialog.ShowDialog() == true && dialog.Result != null)
                {
                    var item = dialog.Result;
                    
                    // Generate unique ID if not set
                    if (string.IsNullOrEmpty(item.UniqueId))
                    {
                        item.UniqueId = Guid.NewGuid().ToString();
                    }
                    
                    _items.Add(item);
                    
                    System.Diagnostics.Debug.WriteLine($"[TableGenWindow] Added item to collection: {item.FileName} / {item.WorksheetName}");
                    System.Diagnostics.Debug.WriteLine($"[TableGenWindow] Collection now has {_items.Count} items");
                    
                    // Track when this file was loaded
                    if (!string.IsNullOrEmpty(item.FilePath))
                    {
                        _fileLoadTimes[item.FilePath] = DateTime.Now;
                        if (System.IO.File.Exists(item.FilePath))
                        {
                            item.LastModified = System.IO.File.GetLastWriteTime(item.FilePath);
                        }
                        item.NeedsUpdate = false;
                    }
                    
                    // Refresh the grid
                    GridTables.Items.Refresh();
                    
                    UpdateStatusBar();
                    TxtProgress.Text = $"Added: {item.FileName}";
                    
                    // Auto-save after adding (CRITICAL for persistence)
                    SaveItemsToStorage();
                    
                    System.Diagnostics.Debug.WriteLine($"[TableGenWindow] Item added and saved successfully");
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine($"[TableGenWindow] Add dialog cancelled or no result");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[TableGenWindow] ERROR in BtnAddTables_Click: {ex.Message}");
                MessageBox.Show($"Error adding table: {ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BtnReload_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var selectedItems = _items.Where(i => i.IsSelected).ToList();
                
                if (selectedItems.Count == 0)
                {
                    MessageBox.Show("Please select at least one file to reload.", "No Selection",
                        MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                int reloadedCount = 0;
                
                foreach (var item in selectedItems)
                {
                    try
                    {
                        if (!System.IO.File.Exists(item.FilePath))
                        {
                            item.HasError = true;
                            item.ErrorMessage = "File not found";
                            continue;
                        }

                        // Update the load time
                        _fileLoadTimes[item.FilePath] = DateTime.Now;
                        item.LastModified = System.IO.File.GetLastWriteTime(item.FilePath);
                        item.NeedsUpdate = false;
                        item.HasError = false;
                        item.ErrorMessage = null;
                        reloadedCount++;
                        
                        System.Diagnostics.Debug.WriteLine($"TableGen: Reloaded Excel file '{item.FileName}'");
                    }
                    catch (Exception ex)
                    {
                        item.HasError = true;
                        item.ErrorMessage = ex.Message;
                    }
                }

                GridTables.Items.Refresh();
                UpdateStatusBar();
                TxtProgress.Text = $"Reloaded {reloadedCount} file(s)";
                
                // Auto-save after reload
                SaveItemsToStorage();
                
                System.Diagnostics.Debug.WriteLine($"TableGen: Reload complete - {reloadedCount} file(s) reloaded");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error reloading files: {ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// Remove selected rows from the table
        /// </summary>
        private void BtnRemoveSelected_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // Get items that are either checked (IsSelected) or highlighted (SelectedItems in DataGrid)
                var checkedItems = _items.Where(i => i.IsSelected).ToList();
                var highlightedItems = GridTables.SelectedItems.Cast<TableGenItem>().ToList();
                
                // Combine both - prefer checked items if any, otherwise use highlighted
                var itemsToRemove = checkedItems.Count > 0 ? checkedItems : highlightedItems;
                
                if (itemsToRemove.Count == 0)
                {
                    MessageBox.Show("Please select at least one row to remove.\n\nYou can either:\n• Check the checkbox ✓ in the first column\n• Click on a row to highlight it", 
                        "No Selection", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                var result = MessageBox.Show(
                    $"Are you sure you want to remove {itemsToRemove.Count} item(s) from the list?\n\nThis will not delete the Excel files.",
                    "Confirm Removal",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (result == MessageBoxResult.Yes)
                {
                    foreach (var item in itemsToRemove.ToList())
                    {
                        _items.Remove(item);
                        if (!string.IsNullOrEmpty(item.FilePath) && _fileLoadTimes.ContainsKey(item.FilePath))
                        {
                            _fileLoadTimes.Remove(item.FilePath);
                        }
                    }
                    
                    GridTables.Items.Refresh();
                    UpdateStatusBar();
                    TxtProgress.Text = $"Removed {itemsToRemove.Count} item(s)";
                    
                    // Auto-save after removal
                    SaveItemsToStorage();
                    
                    System.Diagnostics.Debug.WriteLine($"TableGen: Removed {itemsToRemove.Count} item(s)");
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error removing items: {ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// Handle row selection change - update UI feedback
        /// </summary>
        private void GridTables_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // Update status to show selection count
            int selectedCount = GridTables.SelectedItems.Count;
            int checkedCount = _items.Count(i => i.IsSelected);
            
            if (selectedCount > 0 || checkedCount > 0)
            {
                string status = "";
                if (checkedCount > 0)
                    status = $"{checkedCount} checked";
                if (selectedCount > 0)
                    status += (status.Length > 0 ? ", " : "") + $"{selectedCount} highlighted";
                TxtProgress.Text = status;
            }
            else
            {
                TxtProgress.Text = "Ready";
            }
        }

        private void BtnCheckChanges_Click(object sender, RoutedEventArgs e)
        {
            CheckForModifiedFiles();
        }

        private void CheckForModifiedFiles()
        {
            int modifiedCount = 0;
            
            foreach (var item in _items)
            {
                try
                {
                    if (!string.IsNullOrEmpty(item.FilePath) && System.IO.File.Exists(item.FilePath))
                    {
                        var currentModTime = System.IO.File.GetLastWriteTime(item.FilePath);
                        
                        // Check if file was modified after it was loaded
                        if (_fileLoadTimes.ContainsKey(item.FilePath))
                        {
                            bool wasModified = currentModTime > _fileLoadTimes[item.FilePath];
                            item.NeedsUpdate = wasModified;
                            
                            if (wasModified)
                            {
                                modifiedCount++;
                                System.Diagnostics.Debug.WriteLine($"TableGen: File '{item.FileName}' has been modified (file: {currentModTime}, loaded: {_fileLoadTimes[item.FilePath]})");
                            }
                        }
                        else
                        {
                            // First time check - compare with stored LastModified
                            item.NeedsUpdate = currentModTime > item.LastModified;
                            if (item.NeedsUpdate) modifiedCount++;
                        }
                        
                        item.HasError = false;
                        item.ErrorMessage = null;
                    }
                    else if (!string.IsNullOrEmpty(item.FilePath))
                    {
                        item.HasError = true;
                        item.ErrorMessage = "File not found";
                        item.NeedsUpdate = false;
                    }
                }
                catch (Exception ex)
                {
                    item.HasError = true;
                    item.ErrorMessage = ex.Message;
                }
            }

            // Force refresh the grid to update row styles
            GridTables.Items.Refresh();
            UpdateStatusBar();
            
            if (modifiedCount > 0)
            {
                TxtProgress.Text = $"Found {modifiedCount} modified file(s)";
                TxtModifiedCount.Text = $"⚠ {modifiedCount} file(s) modified";
            }
            else
            {
                TxtProgress.Text = "All files up to date";
                TxtModifiedCount.Text = "";
            }
            
            System.Diagnostics.Debug.WriteLine($"TableGen: Check complete - {modifiedCount} modified files");
        }

        private void CmbBatchActions_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (CmbBatchActions.SelectedIndex <= 0) return;

            try
            {
                var selectedAction = (CmbBatchActions.SelectedItem as ComboBoxItem)?.Content?.ToString();

                switch (selectedAction)
                {
                    case "Select All":
                        foreach (var item in _items) item.IsSelected = true;
                        break;

                    case "Deselect All":
                        foreach (var item in _items) item.IsSelected = false;
                        break;

                    case "Select Modified":
                        foreach (var item in _items) item.IsSelected = item.NeedsUpdate;
                        break;

                    case "Remove Selected":
                        var toRemove = _items.Where(i => i.IsSelected).ToList();
                        foreach (var item in toRemove)
                        {
                            _items.Remove(item);
                            if (!string.IsNullOrEmpty(item.FilePath))
                                _fileLoadTimes.Remove(item.FilePath);
                        }
                        UpdateStatusBar();
                        
                        // Auto-save after removing
                        SaveItemsToStorage();
                        break;
                }

                GridTables.Items.Refresh();
            }
            finally
            {
                CmbBatchActions.SelectedIndex = 0;
            }
        }

        private void TxtSearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            var searchText = TxtSearch.Text?.ToLower() ?? "";

            if (string.IsNullOrEmpty(searchText))
            {
                GridTables.ItemsSource = _items;
            }
            else
            {
                var filtered = _items.Where(i =>
                    (i.ViewName?.ToLower().Contains(searchText) ?? false) ||
                    (i.FileName?.ToLower().Contains(searchText) ?? false) ||
                    (i.WorksheetName?.ToLower().Contains(searchText) ?? false) ||
                    (i.RegionName?.ToLower().Contains(searchText) ?? false)
                ).ToList();

                GridTables.ItemsSource = filtered;
            }
        }

        #endregion

        #region Grid Events

        private void GridTables_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (GridTables.SelectedItem is TableGenItem item)
            {
                // Open edit dialog
                var dialog = new TableGenAddDialog(_doc, _excelProcessor, item);
                dialog.Owner = this;
                dialog.Title = "Edit Table";

                if (dialog.ShowDialog() == true && dialog.Result != null)
                {
                    // Update item
                    int index = _items.IndexOf(item);
                    if (index >= 0)
                    {
                        _items[index] = dialog.Result;
                        GridTables.Items.Refresh();
                        UpdateStatusBar();
                    }
                }
            }
        }

        #endregion

        #region Footer Events

        private void BtnHelp_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "https://www.tangent.ae/support",
                    UseShellExecute = true
                });
            }
            catch { }
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            // Save items before closing
            SaveItemsToStorage();
            
            DialogResult = false;
            Close();
        }
        
        /// <summary>
        /// Save items to storage (called from multiple places)
        /// </summary>
        private void SaveItemsToStorage()
        {
            try
            {
                System.Diagnostics.Debug.WriteLine($"[TableGenWindow] SaveItemsToStorage - Saving {_items.Count} items...");
                System.Diagnostics.Debug.WriteLine($"[TableGenWindow] Storage path: {_storage.StorageFilePath}");
                
                // Log each item being saved
                foreach (var item in _items)
                {
                    System.Diagnostics.Debug.WriteLine($"[TableGenWindow]   - {item.FileName} / {item.WorksheetName} (ID: {item.UniqueId?.Substring(0, 8)}...)");
                }
                
                bool saved = _storage.SaveItems(_items);
                
                if (saved)
                {
                    System.Diagnostics.Debug.WriteLine($"[TableGenWindow] SUCCESS - Saved {_items.Count} items");
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine($"[TableGenWindow] WARNING - SaveItems returned false");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[TableGenWindow] ERROR in SaveItemsToStorage: {ex.Message}");
                System.Diagnostics.Debug.WriteLine($"[TableGenWindow] Stack trace: {ex.StackTrace}");
            }
        }

        private void BtnApply_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var selectedItems = _items.Where(i => i.IsSelected).ToList();

                if (selectedItems.Count == 0)
                {
                    MessageBox.Show("Please select at least one table to generate.", "No Selection",
                        MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                TxtProgress.Text = "Generating tables...";
                BtnApply.IsEnabled = false;
                
                System.Diagnostics.Debug.WriteLine($"\n{'=',-60}");
                System.Diagnostics.Debug.WriteLine("TABLEGEN: Starting schedule generation");
                System.Diagnostics.Debug.WriteLine($"{'=',-60}");
                System.Diagnostics.Debug.WriteLine($"Selected items: {selectedItems.Count}");

                int totalCreated = 0;
                int schedulesCreated = 0;
                double nextY = 0; // Track Y position for multiple tables in legend/drafting views

                foreach (var item in selectedItems)
                {
                    try
                    {
                        System.Diagnostics.Debug.WriteLine($"\nProcessing: {item.FileName} / {item.WorksheetName}");
                        
                        // Read Excel data
                        var rangeInfo = _excelProcessor.ReadWorksheet(
                            item.FilePath,
                            item.WorksheetName,
                            item.RegionName);

                        if (rangeInfo == null || rangeInfo.Cells == null || rangeInfo.Cells.Count == 0)
                        {
                            item.HasError = true;
                            item.ErrorMessage = "No data found in worksheet";
                            System.Diagnostics.Debug.WriteLine($"  ERROR: No data found in worksheet");
                            continue;
                        }

                        // Handle based on view type
                        switch (item.ViewType)
                        {
                            case ViewTypes.ScheduleView:
                                // Create Multi-Category Schedule using Title Section approach
                                TxtProgress.Text = $"Creating schedule: {item.ViewName ?? "Sheet NNN"}...";
                                System.Diagnostics.Debug.WriteLine($"  Creating schedule view...");
                                
                                var scheduleResult = _scheduleHandler.CreateScheduleFromExcel(
                                    rangeInfo,
                                    item.ViewName); // ViewName can be null - handler will generate "Sheet NNN"
                                
                                if (scheduleResult.Success)
                                {
                                    totalCreated += scheduleResult.RowCount;
                                    schedulesCreated++;
                                    item.ElementIds = scheduleResult.CreatedElementIds;
                                    item.ViewId = scheduleResult.ScheduleId != null ? (int)PdfExporter.Utils.ElementIdUtil.GetIntegerValue(scheduleResult.ScheduleId) : 0;
                                    item.ViewName = scheduleResult.ScheduleName; // Update with actual generated name
                                    item.LastModified = DateTime.Now;
                                    item.NeedsUpdate = false;
                                    item.HasError = false;
                                    item.ErrorMessage = null;
                                    
                                    // Update load time
                                    if (!string.IsNullOrEmpty(item.FilePath))
                                        _fileLoadTimes[item.FilePath] = DateTime.Now;
                                    
                                    TxtProgress.Text = $"Created: {scheduleResult.ScheduleName}";
                                    
                                    // Journal success message
                                    System.Diagnostics.Debug.WriteLine($"  ✓ Schedule created successfully: {scheduleResult.ScheduleName}");
                                    System.Diagnostics.Debug.WriteLine($"    Rows: {scheduleResult.RowCount}, Columns: {scheduleResult.ColumnCount}");
                                }
                                else
                                {
                                    item.HasError = true;
                                    item.ErrorMessage = scheduleResult.ErrorMessage;
                                    System.Diagnostics.Debug.WriteLine($"  ✗ Schedule creation failed: {scheduleResult.ErrorMessage}");
                                    MessageBox.Show($"Schedule creation issue for '{item.FileName}':\n{scheduleResult.ErrorMessage}",
                                        "Schedule Info", MessageBoxButton.OK, MessageBoxImage.Information);
                                }
                                break;

                            case ViewTypes.LegendView:
                            case ViewTypes.DraftingView:
                                // Create drawn table in Legend or Drafting view
                                View targetView = null;
                                
                                if (item.ViewType == ViewTypes.LegendView)
                                {
                                    TxtProgress.Text = $"Creating legend view: {item.ViewName}...";
                                    targetView = _viewHandler.GetOrCreateLegendView(item.ViewName ?? "TableGen Legend");
                                }
                                else
                                {
                                    TxtProgress.Text = $"Creating drafting view: {item.ViewName}...";
                                    targetView = _viewHandler.GetOrCreateDraftingView(item.ViewName ?? "TableGen Drafting");
                                }

                                if (targetView == null)
                                {
                                    item.HasError = true;
                                    item.ErrorMessage = "Could not create target view";
                                    continue;
                                }

                                // Generate drawing commands
                                var settings = new TableSettings
                                {
                                    ShowBorders = item.ShowBorders,
                                    ShowCellBackgrounds = item.ShowBackground,
                                    BoldHeaders = item.ShowHeaders,
                                    BorderStyle = item.BorderStyle,
                                    HeaderBackgroundColor = item.HeaderBackgroundColor,
                                    HeaderTextColor = item.HeaderTextColor
                                };

                                var commands = _commandGenerator.GenerateCommands(rangeInfo, 0, nextY, settings);

                                // Create elements in Revit
                                var viewResult = _viewHandler.CreateTables(commands, targetView);
                                
                                if (viewResult.Success)
                                {
                                    totalCreated += viewResult.CreatedElementIds.Count;
                                    item.ElementIds = viewResult.CreatedElementIds;
                                    item.ViewId = (int)PdfExporter.Utils.ElementIdUtil.GetIntegerValue(targetView.Id);
                                    item.LastModified = DateTime.Now;
                                    item.NeedsUpdate = false;
                                    item.HasError = false;

                                    // Calculate next Y position
                                    double tableHeight = (rangeInfo.RowCount + 2) * 0.25;
                                    nextY -= tableHeight;
                                    
                                    // Open the view
                                    _uiDoc.ActiveView = targetView;
                                    
                                    System.Diagnostics.Debug.WriteLine($"  ✓ View created successfully: {targetView.Name}");
                                }
                                else
                                {
                                    item.HasError = true;
                                    item.ErrorMessage = viewResult.ErrorMessage;
                                    System.Diagnostics.Debug.WriteLine($"  ✗ View creation failed: {viewResult.ErrorMessage}");
                                }
                                break;
                        }
                    }
                    catch (Exception ex)
                    {
                        item.HasError = true;
                        item.ErrorMessage = ex.Message;
                        System.Diagnostics.Debug.WriteLine($"  ✗ ERROR: {ex.Message}");
                        MessageBox.Show($"Error processing '{item.FileName}':\n{ex.Message}", "Error",
                            MessageBoxButton.OK, MessageBoxImage.Warning);
                    }
                }

                // Summary message
                System.Diagnostics.Debug.WriteLine($"\n{'=',-60}");
                System.Diagnostics.Debug.WriteLine("TABLEGEN: Generation complete");
                System.Diagnostics.Debug.WriteLine($"{'=',-60}");
                
                string summary = "";
                if (schedulesCreated > 0)
                {
                    summary += $"{schedulesCreated} schedule(s) created successfully. ";
                    System.Diagnostics.Debug.WriteLine($"Schedules created: {schedulesCreated}");
                }
                if (totalCreated > 0)
                {
                    summary += $"{totalCreated} data rows/elements created.";
                    System.Diagnostics.Debug.WriteLine($"Total elements: {totalCreated}");
                }
                    
                TxtProgress.Text = summary.Trim();
                TxtModifiedCount.Text = "";
                
                if (!string.IsNullOrEmpty(summary))
                {
                    MessageBox.Show(summary, "Complete", MessageBoxButton.OK, MessageBoxImage.Information);
                }

                GridTables.Items.Refresh();
                UpdateStatusBar();
                
                // Auto-save after apply
                SaveItemsToStorage();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"TableGen ERROR: {ex.Message}");
                MessageBox.Show($"Error generating tables:\n{ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                BtnApply.IsEnabled = true;
            }
        }

        #endregion

        #region Helper Methods

        private void UpdateStatusBar()
        {
            int total = _items.Count;
            int schedules = _items.Count(i => i.ViewType == ViewTypes.ScheduleView);
            int legends = _items.Count(i => i.ViewType == ViewTypes.LegendView);
            int drafting = _items.Count(i => i.ViewType == ViewTypes.DraftingView);
            int selected = _items.Count(i => i.IsSelected);
            int modified = _items.Count(i => i.NeedsUpdate);

            TxtStatus.Text = $"Total {total} | Schedules {schedules} | Legends {legends} | Drafting {drafting} | Selected {selected}";
            
            if (modified > 0)
            {
                TxtModifiedCount.Text = $"⚠ {modified} file(s) modified";
            }
            else
            {
                TxtModifiedCount.Text = "";
            }
        }

        #endregion
    }

    // Bool to Visibility converter for search placeholder
    public class BoolToVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            if (value is bool b && b)
                return System.Windows.Visibility.Visible;
            return System.Windows.Visibility.Collapsed;
        }

        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
    
    // NeedsUpdate to Background color converter
    public class NeedsUpdateToBackgroundConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            if (value is bool needsUpdate && needsUpdate)
                return new SolidColorBrush(System.Windows.Media.Color.FromRgb(255, 237, 204)); // Light Orange #FFEDCC
            return new SolidColorBrush(System.Windows.Media.Colors.White);
        }

        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}
