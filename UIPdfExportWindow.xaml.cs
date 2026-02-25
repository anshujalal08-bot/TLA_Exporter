using Autodesk.Revit.DB;
using Microsoft.Win32;
using PdfExporter.App;
using PdfExporter.UI.Models;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace PdfExporter.UI
{
    public partial class PdfExportWindow : Window
    {
        private readonly Document _doc;
        private readonly List<ViewSheet> _allSheets;
        private readonly List<View3D> _all3DViews;
        private readonly List<View> _allViews;  // For views mode

        private ObservableCollection<SheetItem> _sheetItems;
        private ObservableCollection<SheetItem> _filteredSheetItems;
        private ObservableCollection<ViewItem> _viewItems;  // For views mode
        private ObservableCollection<ViewItem> _filteredViewItems;  // For views mode
        private ObservableCollection<SeriesFolderMapping> _seriesMappings;
        
        private bool _isViewMode = false;  // Track current mode

        private string _namingTemplate = "{SheetNumber} - {SheetName}";
        private string _3dViewNamingTemplate = "{ProjectName}";
        private string _selectedDwgExportSetup = "<in-session export setup>";

        private int _lastClickedIndex = -1;

        private readonly Dictionary<string, List<string>> _selectionSets;
        private readonly Dictionary<string, ComposerMemory> _composerMemory;

        private View3D _selectedNwc3DView;
        private View3D _selectedIfc3DView;

        public ExportResult Result { get; private set; }

        // Constants for saved settings
        private const string LAST_PROFILE_KEY = "LastLoadedProfile";
        private const string LAST_SELECTION_SET_KEY = "LastSelectionSet";
        private const string SETTINGS_DIR = "TangentExporter";

        public PdfExportWindow(Document doc, List<ViewSheet> sheets)
        {
            InitializeComponent();

            _doc = doc;
            _allSheets = sheets ?? new List<ViewSheet>();
            _selectionSets = new Dictionary<string, List<string>>();
            _composerMemory = new Dictionary<string, ComposerMemory>();
            _seriesMappings = new ObservableCollection<SeriesFolderMapping>();

            // Load 3D views
            _all3DViews = new FilteredElementCollector(doc)
                .OfClass(typeof(View3D))
                .Cast<View3D>()
                .Where(v => v != null && !v.IsTemplate)
                .OrderBy(v => v.Name)
                .ToList();

            // Load all exportable views (Floor Plans, Ceiling Plans, Sections, Elevations, Detail Views, etc.)
            _allViews = new FilteredElementCollector(doc)
                .OfClass(typeof(View))
                .Cast<View>()
                .Where(v => v != null && 
                            !v.IsTemplate && 
                            v.CanBePrinted &&
                            !(v is ViewSheet) && 
                            !(v is ViewSchedule) &&
                            !(v is View3D) &&
                            v.ViewType != ViewType.ProjectBrowser &&
                            v.ViewType != ViewType.SystemBrowser &&
                            v.ViewType != ViewType.Undefined &&
                            v.ViewType != ViewType.Internal &&
                            v.ViewType != ViewType.DrawingSheet)
                .OrderBy(v => v.ViewType.ToString())
                .ThenBy(v => v.Name)
                .ToList();

            InitializeProfiles();
            InitializeSheets();
            InitializeViews();
            InitializeSelectionSets();
            Initialize3DViews();
            InitializeSeriesFolders();

            Loaded += Window_Loaded;

            // Load last used profile
            LoadLastUsedProfile();

            // Load last used selection set
            LoadLastUsedSelectionSet();
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            UpdateSummary();
            UpdateTemplateDisplay();
            
            // Initialize Skip Splash Screen checkbox from saved settings
            InitializeSkipSplashCheckbox();
            
            // Initialize DWG Export Setups dropdown
            InitializeDwgExportSetups();
        }

        private void InitializeDwgExportSetups()
        {
            try
            {
                if (CmbDwgExportSetup == null) return;
                
                CmbDwgExportSetup.Items.Clear();
                
                // Add default in-session setup first
                CmbDwgExportSetup.Items.Add("<in-session export setup>");
                
                // Get DWG export setups from Revit document
                if (_doc != null)
                {
                    var exportSetups = GetDwgExportSetups(_doc);
                    foreach (var setupName in exportSetups)
                    {
                        CmbDwgExportSetup.Items.Add(setupName);
                    }
                }
                
                // Select first item (in-session) by default
                CmbDwgExportSetup.SelectedIndex = 0;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error loading DWG export setups: {ex.Message}");
            }
        }

        private List<string> GetDwgExportSetups(Document doc)
        {
            var setupNames = new List<string>();
            
            try
            {
                // Get all ExportDWGSettings elements from the document
                var collector = new FilteredElementCollector(doc)
                    .OfClass(typeof(ExportDWGSettings));
                
                foreach (ExportDWGSettings setup in collector)
                {
                    if (setup != null && !string.IsNullOrEmpty(setup.Name))
                    {
                        setupNames.Add(setup.Name);
                    }
                }
                
                setupNames.Sort();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error getting DWG setups: {ex.Message}");
            }
            
            return setupNames;
        }

        private void DwgExportSetup_Changed(object sender, SelectionChangedEventArgs e)
        {
            try
            {
                if (CmbDwgExportSetup?.SelectedItem != null)
                {
                    _selectedDwgExportSetup = CmbDwgExportSetup.SelectedItem.ToString();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error changing DWG setup: {ex.Message}");
            }
        }

        private void InitializeSkipSplashCheckbox()
        {
            try
            {
                var settings = AppSettings.Load();
                ChkSkipSplash.IsChecked = settings.SkipSplashScreen;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error loading skip splash setting: {ex.Message}");
            }
        }

        private void ChkSkipSplash_Changed(object sender, RoutedEventArgs e)
        {
            try
            {
                var settings = AppSettings.Load();
                settings.SkipSplashScreen = ChkSkipSplash.IsChecked == true;
                settings.Save();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error saving skip splash setting: {ex.Message}");
            }
        }

        #region Remember Last Settings

        private void SaveLastUsedProfile(string profileName)
        {
            try
            {
                var settingsFile = GetSettingsFilePath(LAST_PROFILE_KEY);
                File.WriteAllText(settingsFile, profileName ?? string.Empty);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error saving last profile: {ex.Message}");
            }
        }

        private void LoadLastUsedProfile()
        {
            try
            {
                var settingsFile = GetSettingsFilePath(LAST_PROFILE_KEY);
                if (File.Exists(settingsFile))
                {
                    var profileName = File.ReadAllText(settingsFile).Trim();
                    if (!string.IsNullOrEmpty(profileName) && CmbProfiles.Items.Contains(profileName))
                    {
                        CmbProfiles.SelectedItem = profileName;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error loading last profile: {ex.Message}");
            }
        }

        private void SaveLastUsedSelectionSet(string setName)
        {
            try
            {
                var settingsFile = GetSettingsFilePath(LAST_SELECTION_SET_KEY);
                File.WriteAllText(settingsFile, setName ?? string.Empty);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error saving last selection set: {ex.Message}");
            }
        }

        private void LoadLastUsedSelectionSet()
        {
            try
            {
                var settingsFile = GetSettingsFilePath(LAST_SELECTION_SET_KEY);
                if (File.Exists(settingsFile))
                {
                    var setName = File.ReadAllText(settingsFile).Trim();
                    if (!string.IsNullOrEmpty(setName) && CmbSelectionSets.Items.Contains(setName))
                    {
                        CmbSelectionSets.SelectedItem = setName;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error loading last selection set: {ex.Message}");
            }
        }

        private string GetSettingsFilePath(string key)
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                SETTINGS_DIR,
                "Settings");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, $"{key}.txt");
        }

        #endregion

        #region Template Display

        private void UpdateTemplateDisplay()
        {
            // Display actual parameter values instead of tokens
            if (_sheetItems != null && _sheetItems.Count > 0)
            {
                var sampleSheet = _sheetItems.FirstOrDefault()?.Sheet;
                if (sampleSheet != null)
                {
                    var displayName = TemplateEngine.BuildName(_namingTemplate, _doc, sampleSheet, 1);
                    TxtTemplate.Text = displayName;
                    TxtTemplate.ToolTip = $"Template: {_namingTemplate}\nExample: {displayName}";
                }
                else
                {
                    TxtTemplate.Text = _namingTemplate;
                }
            }
            else
            {
                TxtTemplate.Text = _namingTemplate;
            }
        }

        #endregion

        #region Initialization

        private void InitializeProfiles()
        {
            CmbProfiles.Items.Clear();
            CmbProfiles.Items.Add("(New Profile)");

            var profilesDir = GetProfilesDirectory();
            if (Directory.Exists(profilesDir))
            {
                foreach (var file in Directory.GetFiles(profilesDir, "*.xml"))
                {
                    CmbProfiles.Items.Add(System.IO.Path.GetFileNameWithoutExtension(file));
                }
            }

            CmbProfiles.SelectedIndex = 0;
        }

        private void InitializeSheets()
        {
            _sheetItems = new ObservableCollection<SheetItem>();

            foreach (var sheet in _allSheets)
            {
                var item = new SheetItem
                {
                    Sheet = sheet,
                    Document = _doc,
                    SheetNumber = sheet.SheetNumber ?? string.Empty,
                    SheetName = sheet.Name ?? string.Empty,
                    Size = GetSheetSize(sheet),
                    IsSelected = false
                };
                _sheetItems.Add(item);
            }

            _filteredSheetItems = new ObservableCollection<SheetItem>(_sheetItems);
            SheetGrid.ItemsSource = _filteredSheetItems;

            TxtTemplate.Text = _namingTemplate;

            UpdatePreviewNames();
            UpdateSeriesFoldersOnSheets();
            UpdateCount();
            UpdateExportSummaryList();
        }

        private void InitializeViews()
        {
            _viewItems = new ObservableCollection<ViewItem>();

            foreach (var view in _allViews)
            {
                string levelName = "";
                try
                {
                    var levelParam = view.get_Parameter(BuiltInParameter.PLAN_VIEW_LEVEL);
                    if (levelParam != null && levelParam.HasValue)
                    {
                        var levelId = levelParam.AsElementId();
                        if (levelId != ElementId.InvalidElementId)
                        {
                            var level = _doc.GetElement(levelId) as Level;
                            if (level != null)
                                levelName = level.Name;
                        }
                    }
                }
                catch { }

                string scaleStr = "";
                try
                {
                    var scale = view.Scale;
                    if (scale > 0)
                        scaleStr = $"1:{scale}";
                }
                catch { }

                var item = new ViewItem
                {
                    View = view,
                    Document = _doc,
                    ViewName = view.Name ?? string.Empty,
                    ViewTypeName = GetViewTypeName(view.ViewType),
                    LevelName = levelName,
                    Scale = scaleStr,
                    ViewType = view.ViewType,
                    IsSelected = false
                };
                _viewItems.Add(item);
            }

            _filteredViewItems = new ObservableCollection<ViewItem>(_viewItems);
            ViewGrid.ItemsSource = _filteredViewItems;
        }

        private string GetViewTypeName(ViewType viewType)
        {
            switch (viewType)
            {
                case ViewType.FloorPlan: return "Floor Plan";
                case ViewType.CeilingPlan: return "Ceiling Plan";
                case ViewType.Elevation: return "Elevation";
                case ViewType.Section: return "Section";
                case ViewType.Detail: return "Detail";
                case ViewType.ThreeD: return "3D View";
                case ViewType.DraftingView: return "Drafting";
                case ViewType.Legend: return "Legend";
                case ViewType.EngineeringPlan: return "Structural Plan";
                case ViewType.AreaPlan: return "Area Plan";
                case ViewType.Rendering: return "Rendering";
                case ViewType.Walkthrough: return "Walkthrough";
                default: return viewType.ToString();
            }
        }

        private void ViewMode_Changed(object sender, RoutedEventArgs e)
        {
            if (RbSheets == null || RbViews == null) return;
            if (SheetGridContainer == null || ViewGridContainer == null) return;
            
            _isViewMode = RbViews.IsChecked == true;
            
            // Toggle visibility (using global:: to disambiguate from Visibility property)
            var visCollapsed = global::System.Windows.Visibility.Collapsed;
            var visVisible = global::System.Windows.Visibility.Visible;
            
            if (_isViewMode)
            {
                SheetGridContainer.Visibility = visCollapsed;
                ViewGridContainer.Visibility = visVisible;
            }
            else
            {
                SheetGridContainer.Visibility = visVisible;
                ViewGridContainer.Visibility = visCollapsed;
            }
            
            // Update count display
            UpdateCount();
            
            // Update export summary to reflect view mode change
            if (IsLoaded)
            {
                UpdateViewsExportList();
            }
        }

        private void ViewGrid_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            // Similar to SheetGrid click handling
            var row = ItemsControl.ContainerFromElement(ViewGrid, e.OriginalSource as DependencyObject) as DataGridRow;
            if (row == null) return;

            var item = row.Item as ViewItem;
            if (item == null) return;

            // Toggle selection
            item.IsSelected = !item.IsSelected;
            
            UpdateCount();
            
            // Update views export list
            if (IsLoaded)
            {
                UpdateViewsExportList();
            }
            
            e.Handled = true;
        }

        private void ViewGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // Update count when selection changes
            UpdateCount();
            
            // Update views export list
            if (IsLoaded)
            {
                UpdateViewsExportList();
            }
        }

        private void InitializeSelectionSets()
        {
            CmbSelectionSets.Items.Clear();
            CmbSelectionSets.Items.Add("(All Sheets)");

            var setsDir = GetSelectionSetsDirectory();
            if (Directory.Exists(setsDir))
            {
                foreach (var file in Directory.GetFiles(setsDir, "*.xml"))
                {
                    string setName = System.IO.Path.GetFileNameWithoutExtension(file);
                    try
                    {
                        var serializer = new System.Xml.Serialization.XmlSerializer(typeof(List<string>));
                        using (var reader = new StreamReader(file))
                        {
                            var sheetNumbers = (List<string>)serializer.Deserialize(reader);
                            _selectionSets[setName] = sheetNumbers;
                            CmbSelectionSets.Items.Add(setName);
                        }
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"Error loading selection set {setName}: {ex.Message}");
                    }
                }
            }

            CmbSelectionSets.SelectedIndex = 0;
        }

        private void Initialize3DViews()
        {
            // NWC 3D views
            CmbNwc3DViews.Items.Clear();
            CmbNwc3DViews.Items.Add("(Select 3D View)");
            foreach (var view in _all3DViews)
            {
                CmbNwc3DViews.Items.Add(view.Name);
            }
            CmbNwc3DViews.SelectedIndex = 0;

            // IFC 3D views
            CmbIfc3DViews.Items.Clear();
            CmbIfc3DViews.Items.Add("(Select 3D View)");
            foreach (var view in _all3DViews)
            {
                CmbIfc3DViews.Items.Add(view.Name);
            }
            CmbIfc3DViews.SelectedIndex = 0;

            // Default {3D} view if exists
            var default3D = _all3DViews.FirstOrDefault(v => v.Name == "{3D}");
            if (default3D != null)
            {
                int index = _all3DViews.IndexOf(default3D) + 1;
                if (index >= 1 && index < CmbNwc3DViews.Items.Count)
                    CmbNwc3DViews.SelectedIndex = index;
                if (index >= 1 && index < CmbIfc3DViews.Items.Count)
                    CmbIfc3DViews.SelectedIndex = index;
            }

            // 3D naming template: project name
            if (_doc != null)
            {
                string projectName = _doc.Title ?? "Model";
                if (projectName.EndsWith(".rvt", StringComparison.OrdinalIgnoreCase))
                {
                    projectName = projectName.Substring(0, projectName.Length - 4);
                }
                _3dViewNamingTemplate = projectName;
                Txt3DNameTemplate.Text = _3dViewNamingTemplate;
            }
        }

        private void InitializeSeriesFolders()
        {
            _seriesMappings.Clear();
            // Optional: pre-populate with some empty rows
            for (int i = 0; i < 5; i++)
            {
                _seriesMappings.Add(new SeriesFolderMapping());
            }
        }

        private string GetSheetSize(ViewSheet sheet)
        {
            try
            {
                var heightParam = sheet.get_Parameter(BuiltInParameter.SHEET_HEIGHT);
                var widthParam = sheet.get_Parameter(BuiltInParameter.SHEET_WIDTH);

                if (heightParam != null && heightParam.HasValue &&
                    widthParam != null && widthParam.HasValue)
                {
                    double height = heightParam.AsDouble() * 304.8; // ft -> mm
                    double width = widthParam.AsDouble() * 304.8;   // ft -> mm
                    return $"{(int)width}x{(int)height}mm";
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error getting sheet size: {ex.Message}");
            }

            return "Unknown";
        }

        #endregion

        #region Search and Selection

        private void SearchChanged(object sender, TextChangedEventArgs e)
        {
            string searchText = TxtSearch.Text?.ToLower() ?? string.Empty;
            
            if (_isViewMode)
            {
                // Filter views
                if (_viewItems == null) return;
                
                if (string.IsNullOrWhiteSpace(searchText))
                {
                    _filteredViewItems = new ObservableCollection<ViewItem>(_viewItems);
                }
                else
                {
                    var filtered = _viewItems.Where(v =>
                        (v.ViewName ?? string.Empty).ToLower().Contains(searchText) ||
                        (v.ViewTypeName ?? string.Empty).ToLower().Contains(searchText) ||
                        (v.LevelName ?? string.Empty).ToLower().Contains(searchText));
                    _filteredViewItems = new ObservableCollection<ViewItem>(filtered);
                }
                ViewGrid.ItemsSource = _filteredViewItems;
            }
            else
            {
                // Filter sheets
                if (_sheetItems == null) return;

                if (string.IsNullOrWhiteSpace(searchText))
                {
                    if (CmbSelectionSets.SelectedIndex > 0)
                    {
                        SelectionSet_Changed(CmbSelectionSets, null);
                    }
                    else
                    {
                        _filteredSheetItems = new ObservableCollection<SheetItem>(_sheetItems);
                        SheetGrid.ItemsSource = _filteredSheetItems;
                    }
                }
                else
                {
                    IEnumerable<SheetItem> filtered = _sheetItems.Where(s =>
                        (s.SheetNumber ?? string.Empty).ToLower().Contains(searchText) ||
                        (s.SheetName ?? string.Empty).ToLower().Contains(searchText) ||
                        (s.Size ?? string.Empty).ToLower().Contains(searchText) ||
                        (s.PreviewName ?? string.Empty).ToLower().Contains(searchText) ||
                        (s.SeriesFolder ?? string.Empty).ToLower().Contains(searchText));

                    if (CmbSelectionSets.SelectedIndex > 0)
                    {
                        string setName = CmbSelectionSets.SelectedItem.ToString();
                        if (_selectionSets.ContainsKey(setName))
                        {
                            var sheetNumbers = _selectionSets[setName];
                            filtered = filtered.Where(s => sheetNumbers.Contains(s.SheetNumber));
                        }
                    }

                    _filteredSheetItems = new ObservableCollection<SheetItem>(filtered);
                    SheetGrid.ItemsSource = _filteredSheetItems;
                }
            }

            UpdateCount();
        }

        private void SheetGrid_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_filteredSheetItems == null)
                return;

            var hitTestResult = e.OriginalSource as DependencyObject;
            if (hitTestResult == null)
                return;

            var row = FindVisualParent<DataGridRow>(hitTestResult);
            if (row == null)
                return;

            var item = row.Item as SheetItem;
            if (item == null)
                return;

            int currentIndex = _filteredSheetItems.IndexOf(item);
            if (currentIndex == -1)
                return;

            var checkbox = FindVisualParent<CheckBox>(hitTestResult);
            if (checkbox != null)
            {
                _lastClickedIndex = currentIndex;
                return;
            }

            if (Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift))
            {
                if (_lastClickedIndex >= 0 && _lastClickedIndex < _filteredSheetItems.Count)
                {
                    int startIndex = Math.Min(_lastClickedIndex, currentIndex);
                    int endIndex = Math.Max(_lastClickedIndex, currentIndex);
                    bool newState = !item.IsSelected;

                    for (int i = startIndex; i <= endIndex; i++)
                    {
                        if (i >= 0 && i < _filteredSheetItems.Count)
                        {
                            _filteredSheetItems[i].IsSelected = newState;
                        }
                    }

                    e.Handled = true;
                }
            }
            else if (Keyboard.IsKeyDown(Key.LeftCtrl) || Keyboard.IsKeyDown(Key.RightCtrl))
            {
                item.IsSelected = !item.IsSelected;
                _lastClickedIndex = currentIndex;
                e.Handled = true;
            }
            else
            {
                item.IsSelected = !item.IsSelected;
                _lastClickedIndex = currentIndex;
                e.Handled = true;
            }

            UpdateCount();
            UpdateExportSummaryList();
        }

        #endregion

        #region Selection Sets

        private void SelectionSet_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_sheetItems == null)
                return;

            if (CmbSelectionSets.SelectedIndex <= 0)
            {
                _filteredSheetItems = new ObservableCollection<SheetItem>(_sheetItems);
                SheetGrid.ItemsSource = _filteredSheetItems;
            }
            else
            {
                string setName = CmbSelectionSets.SelectedItem.ToString();
                if (_selectionSets.ContainsKey(setName))
                {
                    var sheetNumbers = _selectionSets[setName];
                    _filteredSheetItems = new ObservableCollection<SheetItem>(
                        _sheetItems.Where(s => sheetNumbers.Contains(s.SheetNumber)));
                    SheetGrid.ItemsSource = _filteredSheetItems;
                }

                // Remember the last selected set
                SaveLastUsedSelectionSet(setName);
            }

            UpdateCount();
        }

        private void SaveSet_Click(object sender, RoutedEventArgs e)
        {
            var selectedSheets = _sheetItems.Where(s => s.IsSelected).ToList();
            if (selectedSheets.Count == 0)
            {
                MessageBox.Show("Please select at least one sheet to save as a set.", "No Selection",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var dialog = new SaveSetDialog(_selectionSets.Keys.ToList());
            if (dialog.ShowDialog() == true)
            {
                string setName = dialog.SetName;
                if (string.IsNullOrWhiteSpace(setName))
                    return;

                setName = setName.Trim();
                var sheetNumbers = selectedSheets.Select(s => s.SheetNumber).ToList();

                _selectionSets[setName] = sheetNumbers;

                try
                {
                    var setsDir = GetSelectionSetsDirectory();
                    Directory.CreateDirectory(setsDir);

                    var filePath = System.IO.Path.Combine(setsDir, setName + ".xml");
                    var serializer = new System.Xml.Serialization.XmlSerializer(typeof(List<string>));
                    using (var writer = new StreamWriter(filePath))
                    {
                        serializer.Serialize(writer, sheetNumbers);
                    }

                    if (!CmbSelectionSets.Items.Contains(setName))
                    {
                        CmbSelectionSets.Items.Add(setName);
                    }

                    MessageBox.Show(
                        $"Selection set '{setName}' saved successfully with {sheetNumbers.Count} sheets.",
                        "Set Saved", MessageBoxButton.OK, MessageBoxImage.Information);

                    // Remember this set
                    SaveLastUsedSelectionSet(setName);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Failed to save selection set: {ex.Message}", "Error",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void DeleteSet_Click(object sender, RoutedEventArgs e)
        {
            if (CmbSelectionSets.SelectedIndex <= 0)
            {
                MessageBox.Show("Please select a set to delete.", "No Selection",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string setName = CmbSelectionSets.SelectedItem.ToString();

            var result = MessageBox.Show(
                $"Are you sure you want to delete the set '{setName}'?",
                "Confirm Delete", MessageBoxButton.YesNo, MessageBoxImage.Question);

            if (result == MessageBoxResult.Yes)
            {
                try
                {
                    _selectionSets.Remove(setName);

                    var filePath = System.IO.Path.Combine(GetSelectionSetsDirectory(), setName + ".xml");
                    if (File.Exists(filePath))
                    {
                        File.Delete(filePath);
                    }

                    CmbSelectionSets.Items.Remove(setName);
                    CmbSelectionSets.SelectedIndex = 0;

                    MessageBox.Show($"Selection set '{setName}' deleted successfully.", "Set Deleted",
                        MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Failed to delete selection set: {ex.Message}", "Error",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void ClearSetFilter_Click(object sender, RoutedEventArgs e)
        {
            CmbSelectionSets.SelectedIndex = 0;
        }

        private string GetSelectionSetsDirectory()
        {
            return System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "TangentExporter", "SelectionSets");
        }

        #endregion

        #region Series Folder Management

        private void UseSeriesFolders_Changed(object sender, RoutedEventArgs e)
        {
            // Just refresh series labels; actual mappings edited in separate window
            UpdateSeriesFoldersOnSheets();
            if (IsLoaded)
                UpdateSummary();
        }

        private void SeriesSetup_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // Open the separate series folder setup window
                var win = new SeriesFolderWindow(_doc, _allSheets, _seriesMappings);
                win.Owner = this;

                if (win.ShowDialog() == true)
                {
                    UpdateSeriesFoldersOnSheets();
                    if (IsLoaded)
                        UpdateSummary();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error opening Series Folder Setup:\n{ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private string GetSeriesFolderForSheet(string sheetNumber)
        {
            if (_seriesMappings == null || _seriesMappings.Count == 0)
                return string.Empty;

            foreach (var mapping in _seriesMappings)
            {
                if (mapping.IsValid &&
                    !string.IsNullOrWhiteSpace(mapping.FolderName) &&
                    mapping.MatchesSheet(sheetNumber))
                {
                    return mapping.FolderName;
                }
            }

            return string.Empty;
        }

        private void UpdateSeriesFoldersOnSheets()
        {
            if (_sheetItems == null)
                return;

            foreach (var item in _sheetItems)
            {
                item.SeriesFolder = GetSeriesFolderForSheet(item.SheetNumber);
            }
        }

        #endregion

        #region 3D View Selection

        private void Nwc3DView_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (CmbNwc3DViews.SelectedIndex > 0)
            {
                int index = CmbNwc3DViews.SelectedIndex - 1;
                if (index >= 0 && index < _all3DViews.Count)
                {
                    _selectedNwc3DView = _all3DViews[index];
                }
            }
            else
            {
                _selectedNwc3DView = null;
            }

            Update3DViewExportList();
        }

        private void Ifc3DView_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (CmbIfc3DViews.SelectedIndex > 0)
            {
                int index = CmbIfc3DViews.SelectedIndex - 1;
                if (index >= 0 && index < _all3DViews.Count)
                {
                    _selectedIfc3DView = _all3DViews[index];
                }
            }
            else
            {
                _selectedIfc3DView = null;
            }

            Update3DViewExportList();
        }

        #region IFC Settings Handlers

        private void IfcFileHeader_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show("File Header Information dialog will be implemented.\n\nThis allows you to set IFC file header metadata including:\n- Name\n- Source (Publisher)\n- Edition\n- Edition Date\n- Documentation Location\n- Classification Field Name", 
                "File Header Information", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void IfcProjectAddress_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show("Project Address dialog will be implemented.\n\nThis allows you to set the IFC project address information.", 
                "Project Address", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void IfcUserPsetBrowse_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "Text Files (*.txt)|*.txt|All Files (*.*)|*.*",
                Title = "Select User Defined Property Sets File"
            };
            if (dlg.ShowDialog() == true)
            {
                TxtIfcUserPsetFile.Text = dlg.FileName;
            }
        }

        private void IfcParamMappingBrowse_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "Text Files (*.txt)|*.txt|All Files (*.*)|*.*",
                Title = "Select Parameter Mapping Table File"
            };
            if (dlg.ShowDialog() == true)
            {
                TxtIfcParamMappingFile.Text = dlg.FileName;
            }
        }

        private void IfcClassification_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show("Classification Settings dialog will be implemented.\n\nThis allows you to configure IFC classification systems.", 
                "Classification Settings", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void IfcImportSettings_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "IFC Export Setup Files (*.json)|*.json|All Files (*.*)|*.*",
                Title = "Import IFC Export Settings"
            };
            if (dlg.ShowDialog() == true)
            {
                try
                {
                    string json = System.IO.File.ReadAllText(dlg.FileName);
                    // Parse and apply settings - simplified implementation
                    MessageBox.Show($"IFC settings imported from:\n{dlg.FileName}", 
                        "Import Successful", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Failed to import IFC settings:\n{ex.Message}", 
                        "Import Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void IfcExportSettings_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "IFC Export Setup Files (*.txt)|*.txt|All Files (*.*)|*.*",
                Title = "Export IFC Export Settings",
                FileName = "IFC_Export_Settings"
            };
            if (dlg.ShowDialog() == true)
            {
                try
                {
                    // Build settings as text
                    var sb = new System.Text.StringBuilder();
                    sb.AppendLine("# IFC Export Settings");
                    sb.AppendLine($"IfcVersion={CmbIfcVersion.SelectedIndex}");
                    sb.AppendLine($"FileType={CmbIfcFileType.SelectedIndex}");
                    sb.AppendLine($"Phase={CmbIfcPhase.SelectedIndex}");
                    sb.AppendLine($"SpaceBoundaries={CmbIfcSpaceBoundaries.SelectedIndex}");
                    sb.AppendLine($"ProjectOrigin={CmbIfcProjectOrigin.SelectedIndex}");
                    sb.AppendLine($"DetailLevel={CmbIfcDetailLevel.SelectedIndex}");
                    sb.AppendLine($"LinkedFiles={CmbIfcLinkedFiles.SelectedIndex}");
                    sb.AppendLine($"SplitWalls={ChkIfcSplitWalls.IsChecked}");
                    sb.AppendLine($"IncludeSteel={ChkIfcIncludeSteel.IsChecked}");
                    sb.AppendLine($"Export2DPlan={ChkIfcExport2DPlan.IsChecked}");
                    sb.AppendLine($"OnlyVisible={ChkIfcOnlyVisible.IsChecked}");
                    sb.AppendLine($"RoomsIn3D={ChkIfcRoomsIn3D.IsChecked}");
                    sb.AppendLine($"RevitPsets={ChkIfcRevitPsets.IsChecked}");
                    sb.AppendLine($"CommonPsets={ChkIfcCommonPsets.IsChecked}");
                    sb.AppendLine($"BaseQuantities={ChkIfcBaseQuantities.IsChecked}");
                    sb.AppendLine($"SchedulesAsPsets={ChkIfcSchedulesAsPsets.IsChecked}");
                    sb.AppendLine($"UserPsets={ChkIfcUserPsets.IsChecked}");
                    sb.AppendLine($"ParamMapping={ChkIfcParamMapping.IsChecked}");
                    sb.AppendLine($"PartsAsElements={ChkIfcPartsAsElements.IsChecked}");
                    sb.AppendLine($"SolidModel={ChkIfcSolidModel.IsChecked}");
                    sb.AppendLine($"ActiveView={ChkIfcActiveView.IsChecked}");
                    sb.AppendLine($"FamilyName={ChkIfcFamilyName.IsChecked}");
                    sb.AppendLine($"Room2D={ChkIfc2DRoom.IsChecked}");
                    sb.AppendLine($"SiteElevation={ChkIfcSiteElevation.IsChecked}");
                    sb.AppendLine($"StoreGUID={ChkIfcStoreGUID.IsChecked}");
                    sb.AppendLine($"BoundingBox={ChkIfcBoundingBox.IsChecked}");
                    sb.AppendLine($"Tessellation={ChkIfcTessellation.IsChecked}");
                    sb.AppendLine($"TypeNameOnly={ChkIfcTypeNameOnly.IsChecked}");
                    sb.AppendLine($"VisibleName={ChkIfcVisibleName.IsChecked}");

                    System.IO.File.WriteAllText(dlg.FileName, sb.ToString());
                    
                    MessageBox.Show($"IFC settings exported to:\n{dlg.FileName}", 
                        "Export Successful", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Failed to export IFC settings:\n{ex.Message}", 
                        "Export Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        #endregion

        private void Template3D_Changed(object sender, TextChangedEventArgs e)
        {
            _3dViewNamingTemplate = Txt3DNameTemplate.Text ?? string.Empty;
            Update3DViewExportList();
        }

        private void Composer3D_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                ComposerMemory memory = null;
                if (_composerMemory != null && _composerMemory.ContainsKey(_3dViewNamingTemplate ?? ""))
                {
                    memory = _composerMemory[_3dViewNamingTemplate];
                }

                var composer = new TemplateComposerWindow(_doc, null, _3dViewNamingTemplate, memory);
                if (composer.ShowDialog() == true)
                {
                    _3dViewNamingTemplate = composer.TemplateText;
                    Txt3DNameTemplate.Text = _3dViewNamingTemplate;
                    
                    if (_composerMemory != null && !string.IsNullOrEmpty(_3dViewNamingTemplate))
                    {
                        _composerMemory[_3dViewNamingTemplate] = composer.GetMemory();
                    }
                    Update3DViewExportList();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error opening Template Composer:\n{ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Update3DViewExportList()
        {
            var viewList = new List<Export3DViewItem>();

            if (ChkExportNwc.IsChecked == true && _selectedNwc3DView != null)
            {
                string baseName = TemplateEngine.BuildName(_3dViewNamingTemplate, _doc, null, 0);
                baseName = ValidateAndTruncateFilename(baseName, ".nwc");

                viewList.Add(new Export3DViewItem
                {
                    Format = "NWC",
                    ViewName = _selectedNwc3DView.Name,
                    OutputFileName = baseName + ".nwc"
                });
            }

            if (ChkExportIfc.IsChecked == true && _selectedIfc3DView != null)
            {
                string baseName = TemplateEngine.BuildName(_3dViewNamingTemplate, _doc, null, 0);
                baseName = ValidateAndTruncateFilename(baseName, ".ifc");

                viewList.Add(new Export3DViewItem
                {
                    Format = "IFC",
                    ViewName = _selectedIfc3DView.Name,
                    OutputFileName = baseName + ".ifc"
                });
            }

            Export3DViewListGrid.ItemsSource = viewList;

            if (Txt3DViewListHeader != null)
            {
                Txt3DViewListHeader.Text = $"3D Views for Export ({viewList.Count} views):";
            }
        }

        private string ValidateAndTruncateFilename(string filenameWithoutExtension, string extension)
        {
            const int maxFullLength = 150;

            filenameWithoutExtension = TemplateEngine.Sanitize(filenameWithoutExtension ?? string.Empty);

            string fullName = filenameWithoutExtension + extension;
            if (fullName.Length > maxFullLength)
            {
                int maxBaseLength = maxFullLength - extension.Length;
                if (maxBaseLength < 1)
                    maxBaseLength = 1;

                if (filenameWithoutExtension.Length > maxBaseLength)
                    filenameWithoutExtension = filenameWithoutExtension.Substring(0, maxBaseLength);

                filenameWithoutExtension = filenameWithoutExtension.TrimEnd(' ', '_', '-', '.');
            }

            return filenameWithoutExtension;
        }

        #endregion

        #region Profile Management

        private void Profile_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (CmbProfiles.SelectedIndex <= 0)
                return;

            var profileName = CmbProfiles.SelectedItem.ToString();
            LoadProfileByName(profileName);

            // Remember this profile
            SaveLastUsedProfile(profileName);
        }

        private void NewProfile_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new ProfileNameWindow();
            if (dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(dialog.ProfileName))
            {
                var profileName = dialog.ProfileName.Trim();
                SaveProfileAs(profileName);

                if (!CmbProfiles.Items.Contains(profileName))
                {
                    CmbProfiles.Items.Add(profileName);
                }
                CmbProfiles.SelectedItem = profileName;
            }
        }

        private void SaveProfile_Click(object sender, RoutedEventArgs e)
        {
            if (CmbProfiles.SelectedIndex <= 0)
            {
                MessageBox.Show("Please select a profile or create a new one.", "Save Profile",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var profileName = CmbProfiles.SelectedItem.ToString();
            SaveProfileAs(profileName);
            MessageBox.Show($"Profile '{profileName}' saved successfully.", "Save Profile",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void LoadProfile_Click(object sender, RoutedEventArgs e)
        {
            var ofd = new OpenFileDialog
            {
                Filter = "Profile Files (*.xml)|*.xml",
                InitialDirectory = GetProfilesDirectory()
            };

            if (ofd.ShowDialog() == true)
            {
                try
                {
                    LoadProfileFromFile(ofd.FileName);
                    var profileName = System.IO.Path.GetFileNameWithoutExtension(ofd.FileName);

                    if (!CmbProfiles.Items.Contains(profileName))
                    {
                        CmbProfiles.Items.Add(profileName);
                    }
                    CmbProfiles.SelectedItem = profileName;
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Failed to load profile: {ex.Message}", "Error",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void DeleteProfile_Click(object sender, RoutedEventArgs e)
        {
            if (CmbProfiles.SelectedIndex <= 0)
            {
                MessageBox.Show("Please select a profile to delete.", "Delete Profile",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var profileName = CmbProfiles.SelectedItem.ToString();
            var result = MessageBox.Show(
                $"Are you sure you want to delete the profile '{profileName}'?",
                "Confirm Delete",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (result != MessageBoxResult.Yes)
                return;

            try
            {
                var dir = GetProfilesDirectory();
                var filePath = System.IO.Path.Combine(dir, profileName + ".xml");
                if (File.Exists(filePath))
                    File.Delete(filePath);

                CmbProfiles.Items.Remove(profileName);
                CmbProfiles.SelectedIndex = 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to delete profile: {ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void SaveProfileAs(string profileName)
        {
            var profile = CreateProfileFromCurrentSettings();
            var dir = GetProfilesDirectory();
            Directory.CreateDirectory(dir);

            var filePath = System.IO.Path.Combine(dir, profileName + ".xml");

            var serializer = new System.Xml.Serialization.XmlSerializer(typeof(ExportProfile));
            using (var writer = new StreamWriter(filePath))
            {
                serializer.Serialize(writer, profile);
            }

            // Remember this profile
            SaveLastUsedProfile(profileName);
        }

        private void LoadProfileByName(string profileName)
        {
            var filePath = System.IO.Path.Combine(GetProfilesDirectory(), profileName + ".xml");
            if (File.Exists(filePath))
            {
                LoadProfileFromFile(filePath);
            }
        }

        private void LoadProfileFromFile(string filePath)
        {
            var serializer = new System.Xml.Serialization.XmlSerializer(typeof(ExportProfile));
            using (var reader = new StreamReader(filePath))
            {
                var profile = (ExportProfile)serializer.Deserialize(reader);
                ApplyProfile(profile);
            }
        }

        private ExportProfile CreateProfileFromCurrentSettings()
        {
            var seriesMappings = new List<SeriesFolderMappingData>();
            foreach (var mapping in _seriesMappings)
            {
                if (mapping.IsValid && !string.IsNullOrWhiteSpace(mapping.FolderName))
                {
                    seriesMappings.Add(new SeriesFolderMappingData(
                        mapping.SeriesRange,
                        mapping.FolderName));
                }
            }

            // Get the currently selected selection set name
            string currentSelectionSet = "";
            if (CmbSelectionSets.SelectedIndex > 0)
            {
                currentSelectionSet = CmbSelectionSets.SelectedItem.ToString();
            }

            return new ExportProfile
            {
                OutputFolder = TxtFolder.Text,
                FolderMode = RbSplitByFormat.IsChecked == true ? "Split" : "Same",
                UseCustomPaths = ChkCustomPaths.IsChecked == true,
                PdfFolder = TxtFolderPdf.Text,
                DwgFolder = TxtFolderDwg.Text,
                NwcFolder = TxtFolderNwc.Text,
                IfcFolder = TxtFolderIfc.Text,
                NamingTemplate = _namingTemplate,
                NamingTemplate3D = _3dViewNamingTemplate,

                UseSeriesFolders = ChkUseSeriesFolders.IsChecked == true,
                SeriesProfilePrefix = "",
                SeriesMappings = seriesMappings,

                // Save current selection set
                LastSelectionSet = currentSelectionSet,

                PdfPlacement = RbCenter.IsChecked == true ? "Center" : "Offset",
                PdfOffsetX = TxtOffsetX.Text,
                PdfOffsetY = TxtOffsetY.Text,
                PdfHiddenLine = RbVector.IsChecked == true ? "Vector" : "Raster",
                PdfRasterQuality = CmbRasterQuality.SelectedIndex,
                PdfColors = CmbColors.SelectedIndex,
                PdfZoom = RbFitToPage.IsChecked == true ? "Fit" : (TxtZoom.Text ?? "100"),
                PdfViewLinksBlue = ChkViewLinksBlue.IsChecked == true,
                PdfHideRefPlanes = ChkHideRefPlanes.IsChecked == true,
                PdfHideUnrefTags = ChkHideUnrefTags.IsChecked == true,
                PdfHideScopeBoxes = ChkHideScopeBoxes.IsChecked == true,
                PdfHideCropBounds = ChkHideCropBounds.IsChecked == true,
                PdfReplaceHalftone = ChkReplaceHalftone.IsChecked == true,
                PdfMaskCoincident = ChkMaskCoincident.IsChecked == true,
                PdfCombineFiles = RbCombineFiles.IsChecked == true,

                DwgXrefs = ChkDwgXrefs.IsChecked == true,
                DwgBindImages = ChkDwgBindImages.IsChecked == true,
                DwgCleanPcp = ChkDwgCleanPcp.IsChecked == true,

                NwcLinkedCAD = ChkNwcLinkedCAD.IsChecked == true,
                NwcLights = ChkNwcLights.IsChecked == true,
                NwcFaceting = TxtNwcFaceting.Text,
                NwcConstructionParts = ChkNwcConstructionParts.IsChecked == true,
                NwcElementIds = ChkNwcElementIds.IsChecked == true,
                NwcElementParams = CmbNwcElementParams.SelectedIndex,
                NwcElementProperties = ChkNwcElementProperties.IsChecked == true,
                NwcLinkedFiles = ChkNwcLinkedFiles.IsChecked == true,
                NwcRoomAsAttribute = ChkNwcRoomAsAttribute.IsChecked == true,
                NwcURLs = ChkNwcURLs.IsChecked == true,
                NwcCoordinates = CmbNwcCoordinates.SelectedIndex,
                NwcDivideLevels = ChkNwcDivideLevels.IsChecked == true,
                NwcRoomGeometry = ChkNwcRoomGeometry.IsChecked == true,
                NwcMissingMaterials = ChkNwcMissingMaterials.IsChecked == true,
                Nwc3DViewName = _selectedNwc3DView?.Name,

                IfcVersion = CmbIfcVersion.SelectedIndex,
                IfcSpaceBoundaries = CmbIfcSpaceBoundaries.SelectedIndex,
                IfcSplitWalls = ChkIfcSplitWalls.IsChecked == true,
                IfcSiteElevation = ChkIfcSiteElevation.IsChecked == true,
                Ifc2DRoom = ChkIfc2DRoom.IsChecked == true,
                IfcFamilyName = ChkIfcFamilyName.IsChecked == true,
                IfcPartsAsElements = ChkIfcPartsAsElements.IsChecked == true,
                IfcActiveView = ChkIfcActiveView.IsChecked == true,
                IfcBoundingBox = ChkIfcBoundingBox.IsChecked == true,
                IfcSolidModel = ChkIfcSolidModel.IsChecked == true,
                IfcSchedules = false, // Combined with SchedulesAsPsets
                IfcLinkedFiles = CmbIfcLinkedFiles.SelectedIndex > 0,
                IfcRoomsInView = ChkIfcRoomsIn3D.IsChecked == true,
                IfcSchedulesAsPsets = ChkIfcSchedulesAsPsets.IsChecked == true,
                IfcUserPsets = ChkIfcUserPsets.IsChecked == true,
                IfcMaterialPsets = false, // Removed in new IFC settings
                IfcBaseQuantities = ChkIfcBaseQuantities.IsChecked == true,
                IfcTypeNameOnly = ChkIfcTypeNameOnly.IsChecked == true,
                IfcVisibleName = ChkIfcVisibleName.IsChecked == true,
                Ifc3DViewName = _selectedIfc3DView?.Name,

                ExportPdf = ChkExportPdf.IsChecked == true,
                ExportDwg = ChkExportDwg.IsChecked == true,
                ExportNwc = ChkExportNwc.IsChecked == true,
                ExportIfc = ChkExportIfc.IsChecked == true,
                OverwriteExisting = ChkOverwriteExisting.IsChecked == true
            };
        }

        private void ApplyProfile(ExportProfile profile)
        {
            if (profile == null)
                return;

            TxtFolder.Text = profile.OutputFolder ?? string.Empty;

            if (profile.FolderMode == "Split")
                RbSplitByFormat.IsChecked = true;
            else
                RbSameFolder.IsChecked = true;

            ChkCustomPaths.IsChecked = profile.UseCustomPaths;
            TxtFolderPdf.Text = profile.PdfFolder ?? string.Empty;
            TxtFolderDwg.Text = profile.DwgFolder ?? string.Empty;
            TxtFolderNwc.Text = profile.NwcFolder ?? string.Empty;
            TxtFolderIfc.Text = profile.IfcFolder ?? string.Empty;

            _namingTemplate = profile.NamingTemplate ?? "{SheetNumber} - {SheetName}";
            UpdateTemplateDisplay();

            _3dViewNamingTemplate = profile.NamingTemplate3D ?? "{ProjectName}";
            Txt3DNameTemplate.Text = _3dViewNamingTemplate;

            ChkUseSeriesFolders.IsChecked = profile.UseSeriesFolders;

            _seriesMappings.Clear();
            if (profile.SeriesMappings != null && profile.SeriesMappings.Count > 0)
            {
                foreach (var data in profile.SeriesMappings)
                {
                    var mapping = new SeriesFolderMapping
                    {
                        SeriesRange = data.SeriesRange,
                        FolderName = data.FolderName
                    };
                    _seriesMappings.Add(mapping);
                }
            }

            while (_seriesMappings.Count < 5)
                _seriesMappings.Add(new SeriesFolderMapping());

            // Restore selection set if available
            if (!string.IsNullOrEmpty(profile.LastSelectionSet) &&
                CmbSelectionSets.Items.Contains(profile.LastSelectionSet))
            {
                CmbSelectionSets.SelectedItem = profile.LastSelectionSet;
            }

            if (profile.PdfPlacement == "Center")
                RbCenter.IsChecked = true;
            else
                RbOffset.IsChecked = true;

            TxtOffsetX.Text = profile.PdfOffsetX ?? "0";
            TxtOffsetY.Text = profile.PdfOffsetY ?? "0";

            if (profile.PdfHiddenLine == "Vector")
                RbVector.IsChecked = true;
            else
                RbRaster.IsChecked = true;

            CmbRasterQuality.SelectedIndex = profile.PdfRasterQuality;
            CmbColors.SelectedIndex = profile.PdfColors;

            if (profile.PdfZoom == "Fit")
            {
                RbFitToPage.IsChecked = true;
            }
            else
            {
                RbZoom.IsChecked = true;
                TxtZoom.Text = profile.PdfZoom ?? "100";
            }

            ChkViewLinksBlue.IsChecked = profile.PdfViewLinksBlue;
            ChkHideRefPlanes.IsChecked = profile.PdfHideRefPlanes;
            ChkHideUnrefTags.IsChecked = profile.PdfHideUnrefTags;
            ChkHideScopeBoxes.IsChecked = profile.PdfHideScopeBoxes;
            ChkHideCropBounds.IsChecked = profile.PdfHideCropBounds;
            ChkReplaceHalftone.IsChecked = profile.PdfReplaceHalftone;
            ChkMaskCoincident.IsChecked = profile.PdfMaskCoincident;

            if (profile.PdfCombineFiles)
                RbCombineFiles.IsChecked = true;
            else
                RbSeparateFiles.IsChecked = true;

            ChkDwgXrefs.IsChecked = profile.DwgXrefs;
            ChkDwgBindImages.IsChecked = profile.DwgBindImages;
            ChkDwgCleanPcp.IsChecked = profile.DwgCleanPcp;

            ChkNwcLinkedCAD.IsChecked = profile.NwcLinkedCAD;
            ChkNwcLights.IsChecked = profile.NwcLights;
            TxtNwcFaceting.Text = profile.NwcFaceting ?? "1.0";
            ChkNwcConstructionParts.IsChecked = profile.NwcConstructionParts;
            ChkNwcElementIds.IsChecked = profile.NwcElementIds;
            CmbNwcElementParams.SelectedIndex = profile.NwcElementParams;
            ChkNwcElementProperties.IsChecked = profile.NwcElementProperties;
            ChkNwcLinkedFiles.IsChecked = profile.NwcLinkedFiles;
            ChkNwcRoomAsAttribute.IsChecked = profile.NwcRoomAsAttribute;
            ChkNwcURLs.IsChecked = profile.NwcURLs;
            CmbNwcCoordinates.SelectedIndex = profile.NwcCoordinates;
            ChkNwcDivideLevels.IsChecked = profile.NwcDivideLevels;
            ChkNwcRoomGeometry.IsChecked = profile.NwcRoomGeometry;
            ChkNwcMissingMaterials.IsChecked = profile.NwcMissingMaterials;

            if (!string.IsNullOrEmpty(profile.Nwc3DViewName))
            {
                var view = _all3DViews.FirstOrDefault(v => v.Name == profile.Nwc3DViewName);
                if (view != null)
                {
                    int index = _all3DViews.IndexOf(view) + 1;
                    if (index >= 1 && index < CmbNwc3DViews.Items.Count)
                        CmbNwc3DViews.SelectedIndex = index;
                }
            }

            CmbIfcVersion.SelectedIndex = profile.IfcVersion;
            CmbIfcSpaceBoundaries.SelectedIndex = profile.IfcSpaceBoundaries;
            ChkIfcSplitWalls.IsChecked = profile.IfcSplitWalls;
            ChkIfcSiteElevation.IsChecked = profile.IfcSiteElevation;
            ChkIfc2DRoom.IsChecked = profile.Ifc2DRoom;
            ChkIfcFamilyName.IsChecked = profile.IfcFamilyName;
            ChkIfcPartsAsElements.IsChecked = profile.IfcPartsAsElements;
            ChkIfcActiveView.IsChecked = profile.IfcActiveView;
            ChkIfcBoundingBox.IsChecked = profile.IfcBoundingBox;
            ChkIfcSolidModel.IsChecked = profile.IfcSolidModel;
            // ChkIfcSchedules removed - combined with SchedulesAsPsets
            CmbIfcLinkedFiles.SelectedIndex = profile.IfcLinkedFiles ? 1 : 0;
            ChkIfcRoomsIn3D.IsChecked = profile.IfcRoomsInView;
            ChkIfcSchedulesAsPsets.IsChecked = profile.IfcSchedulesAsPsets;
            ChkIfcUserPsets.IsChecked = profile.IfcUserPsets;
            // ChkIfcMaterialPsets removed from new IFC settings
            ChkIfcBaseQuantities.IsChecked = profile.IfcBaseQuantities;
            ChkIfcTypeNameOnly.IsChecked = profile.IfcTypeNameOnly;
            ChkIfcVisibleName.IsChecked = profile.IfcVisibleName;

            if (!string.IsNullOrEmpty(profile.Ifc3DViewName))
            {
                var view = _all3DViews.FirstOrDefault(v => v.Name == profile.Ifc3DViewName);
                if (view != null)
                {
                    int index = _all3DViews.IndexOf(view) + 1;
                    if (index >= 1 && index < CmbIfc3DViews.Items.Count)
                        CmbIfc3DViews.SelectedIndex = index;
                }
            }

            ChkExportPdf.IsChecked = profile.ExportPdf;
            ChkExportDwg.IsChecked = profile.ExportDwg;
            ChkExportNwc.IsChecked = profile.ExportNwc;
            ChkExportIfc.IsChecked = profile.ExportIfc;
            ChkOverwriteExisting.IsChecked = profile.OverwriteExisting;

            UpdatePreviewNames();
            UpdateSeriesFoldersOnSheets();
            UpdateSummary();
        }

        private string GetProfilesDirectory()
        {
            return System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "TangentExporter", "Profiles");
        }

        #endregion

        #region Folder Management

        private void Browse_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new System.Windows.Forms.FolderBrowserDialog
            {
                Description = "Select output folder",
                SelectedPath = TxtFolder.Text
            };

            if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            {
                TxtFolder.Text = dialog.SelectedPath;

                if (IsLoaded)
                {
                    UpdateSummary();
                }
            }
        }

        private void BrowsePdf_Click(object sender, RoutedEventArgs e)
        {
            BrowseForFolder(TxtFolderPdf, "Select PDF output folder");
        }

        private void BrowseDwg_Click(object sender, RoutedEventArgs e)
        {
            BrowseForFolder(TxtFolderDwg, "Select DWG output folder");
        }

        private void BrowseNwc_Click(object sender, RoutedEventArgs e)
        {
            BrowseForFolder(TxtFolderNwc, "Select NWC output folder");
        }

        private void BrowseIfc_Click(object sender, RoutedEventArgs e)
        {
            BrowseForFolder(TxtFolderIfc, "Select IFC output folder");
        }

        private void BrowseForFolder(TextBox textBox, string description)
        {
            var dialog = new System.Windows.Forms.FolderBrowserDialog
            {
                Description = description,
                SelectedPath = textBox.Text
            };

            if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            {
                textBox.Text = dialog.SelectedPath;

                if (IsLoaded)
                {
                    UpdateSummary();
                }
            }
        }

        private void FolderMode_Changed(object sender, RoutedEventArgs e)
        {
            if (PerFormatFolders == null)
                return;

            var visVisible = global::System.Windows.Visibility.Visible;
            var visCollapsed = global::System.Windows.Visibility.Collapsed;

            if (RbSplitByFormat.IsChecked == true)
                PerFormatFolders.Visibility = visVisible;
            else
                PerFormatFolders.Visibility = visCollapsed;

            if (IsLoaded)
            {
                UpdateSummary();
            }
        }

        private void CustomPaths_Changed(object sender, RoutedEventArgs e)
        {
            if (CustomPathsPanel == null)
                return;

            var visVisible = global::System.Windows.Visibility.Visible;
            var visCollapsed = global::System.Windows.Visibility.Collapsed;

            if (ChkCustomPaths.IsChecked == true)
                CustomPathsPanel.Visibility = visVisible;
            else
                CustomPathsPanel.Visibility = visCollapsed;

            if (IsLoaded)
            {
                UpdateSummary();
            }
        }

        #endregion

        #region Template Management

        private void Composer_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var sampleSheet = _allSheets?.FirstOrDefault();

                ComposerMemory memory = null;
                if (_composerMemory != null && _composerMemory.ContainsKey(_namingTemplate ?? ""))
                {
                    memory = _composerMemory[_namingTemplate];
                }

                var composer = new TemplateComposerWindow(_doc, sampleSheet, _namingTemplate, memory);
                if (composer.ShowDialog() == true)
                {
                    _namingTemplate = composer.TemplateText;
                    UpdateTemplateDisplay(); // Show actual values instead of template

                    if (_composerMemory != null && !string.IsNullOrEmpty(_namingTemplate))
                    {
                        _composerMemory[_namingTemplate] = composer.GetMemory();
                    }

                    UpdatePreviewNames();

                    if (IsLoaded)
                    {
                        UpdateSummary();
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error opening Template Composer:\n{ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void TemplateHelp_Click(object sender, RoutedEventArgs e)
        {
            var helpText = @"Use the Composer to select and order parameters, and to add optional prefixes, suffixes, and separators between them. The final name is built only from parameter names and values.";

            MessageBox.Show(helpText, "Template Help", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void UpdatePreviewNames()
        {
            if (_sheetItems == null)
                return;

            int counter = 1;
            foreach (var item in _sheetItems)
            {
                item.PreviewName = TemplateEngine.BuildName(_namingTemplate, _doc, item.Sheet, counter);
                counter++;
            }
        }

        #endregion

        #region Sheet Selection

        private void All_Click(object sender, RoutedEventArgs e)
        {
            if (_isViewMode)
            {
                if (_filteredViewItems == null) return;
                foreach (var item in _filteredViewItems)
                    item.IsSelected = true;
            }
            else
            {
                if (_filteredSheetItems == null) return;
                foreach (var item in _filteredSheetItems)
                    item.IsSelected = true;
            }

            UpdateCount();
            if (IsLoaded)
            {
                UpdateExportSummaryList();
            }
        }

        private void None_Click(object sender, RoutedEventArgs e)
        {
            if (_isViewMode)
            {
                if (_filteredViewItems == null) return;
                foreach (var item in _filteredViewItems)
                    item.IsSelected = false;
            }
            else
            {
                if (_filteredSheetItems == null) return;
                foreach (var item in _filteredSheetItems)
                    item.IsSelected = false;
            }

            UpdateCount();
            if (IsLoaded)
            {
                UpdateExportSummaryList();
            }
        }

        private void SheetGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateCount();
        }

        private void SheetGrid_Loaded(object sender, RoutedEventArgs e)
        {
            UpdateCount();
        }

        private void UpdateCount()
        {
            if (TxtCount == null)
                return;

            if (_isViewMode)
            {
                if (_viewItems == null) return;
                
                int selected = _viewItems.Count(v => v.IsSelected);
                int total = _viewItems.Count;
                int visible = _filteredViewItems?.Count ?? total;
                
                TxtCount.Text = $"{selected} selected of {visible} shown ({total} total)";
            }
            else
            {
                if (_sheetItems == null) return;
                
                int selected = _sheetItems.Count(s => s.IsSelected);
                int total = _sheetItems.Count;
                int visible = _filteredSheetItems?.Count ?? total;

                TxtCount.Text = $"{selected} selected of {visible} shown ({total} total)";
            }
        }

        private T FindVisualParent<T>(DependencyObject child) where T : DependencyObject
        {
            if (child == null)
                return null;

            var parentObject = VisualTreeHelper.GetParent(child);
            if (parentObject == null)
                return null;

            if (parentObject is T parent)
                return parent;

            return FindVisualParent<T>(parentObject);
        }

        #endregion

        #region PDF Settings

        private void OffsetChecked(object sender, RoutedEventArgs e)
        {
            if (TxtOffsetX != null)
                TxtOffsetX.IsEnabled = true;
            if (TxtOffsetY != null)
                TxtOffsetY.IsEnabled = true;
        }

        private void OffsetUnchecked(object sender, RoutedEventArgs e)
        {
            if (TxtOffsetX != null)
                TxtOffsetX.IsEnabled = false;
            if (TxtOffsetY != null)
                TxtOffsetY.IsEnabled = false;
        }

        private void ZoomChecked(object sender, RoutedEventArgs e)
        {
            if (TxtZoom != null)
            {
                TxtZoom.IsEnabled = RbZoom.IsChecked == true;
            }
        }

        private void ZoomUnchecked(object sender, RoutedEventArgs e)
        {
            if (TxtZoom != null)
            {
                TxtZoom.IsEnabled = RbZoom.IsChecked == true;
            }
        }

        private void FileMode_Changed(object sender, RoutedEventArgs e)
        {
            UpdateSummary();
        }

        #endregion

        #region Tab Navigation

        private void TabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateSummary();
        }

        #endregion

        #region Export

        private void ExportFormat_Changed(object sender, RoutedEventArgs e)
        {
            if (!IsLoaded)
                return;

            UpdateSummary();
            Update3DViewExportList();
        }

        private void UpdateSummary()
        {
            if (!IsLoaded)
                return;

            UpdateExportSummaryList();
            Update3DViewExportList();
        }

        private void UpdateExportSummaryList()
        {
            if (ExportSheetListGrid == null || _sheetItems == null)
                return;

            var selectedSheets = _sheetItems.Where(s => s.IsSelected).ToList();

            var summaryList = new List<ExportSummaryItem>();
            int counter = 1;

            // Build export type string
            var exportTypes = new List<string>();
            if (ChkExportPdf.IsChecked == true) exportTypes.Add("PDF");
            if (ChkExportDwg.IsChecked == true) exportTypes.Add("DWG");
            string exportTypeStr = exportTypes.Count > 0 ? string.Join(" / ", exportTypes) : "None";

            foreach (var sheet in selectedSheets)
            {
                summaryList.Add(new ExportSummaryItem
                {
                    Index = counter,
                    ExportType = exportTypeStr,
                    SheetNumber = sheet.SheetNumber,
                    SheetName = sheet.SheetName,
                    OutputFileName = TemplateEngine.BuildName(_namingTemplate, _doc, sheet.Sheet, counter)
                });
                counter++;
            }

            ExportSheetListGrid.ItemsSource = summaryList;

            if (TxtSheetListHeader != null)
            {
                TxtSheetListHeader.Text = $"Sheets Selected for Export ({summaryList.Count} sheets):";
            }
            
            // Update Views to Export tab
            UpdateViewsExportList();
        }
        
        private void UpdateViewsExportList()
        {
            if (ExportViewListGrid == null || _viewItems == null || TabViewList == null)
                return;
            
            var selectedViews = _viewItems.Where(v => v.IsSelected).ToList();
            
            // Show/hide the Views to Export tab based on whether views are selected
            var visVisible = global::System.Windows.Visibility.Visible;
            var visCollapsed = global::System.Windows.Visibility.Collapsed;
            
            if (selectedViews.Count > 0)
            {
                TabViewList.Visibility = visVisible;
                
                var viewSummaryList = new List<ExportViewSummaryItem>();
                int counter = 1;
                
                // Build export type string for views
                var exportTypes = new List<string>();
                if (ChkExportPdf.IsChecked == true) exportTypes.Add("PDF");
                if (ChkExportDwg.IsChecked == true) exportTypes.Add("DWG");
                string exportTypeStr = exportTypes.Count > 0 ? string.Join(" / ", exportTypes) : "None";
                
                foreach (var view in selectedViews)
                {
                    // Build output filename using view name
                    string outputName = BuildViewOutputName(view);
                    
                    viewSummaryList.Add(new ExportViewSummaryItem
                    {
                        Index = counter,
                        ExportType = exportTypeStr,
                        ViewName = view.ViewName,
                        ViewTypeName = view.ViewTypeName,
                        OutputFileName = outputName
                    });
                    counter++;
                }
                
                ExportViewListGrid.ItemsSource = viewSummaryList;
                
                if (TxtViewListHeader != null)
                {
                    TxtViewListHeader.Text = $"Views Selected for Export ({viewSummaryList.Count} views):";
                }
            }
            else
            {
                TabViewList.Visibility = visCollapsed;
                ExportViewListGrid.ItemsSource = null;
            }
        }
        
        private string BuildViewOutputName(ViewItem view)
        {
            // Build output name based on view properties
            string baseName = view.ViewName ?? "View";
            
            // Clean invalid characters
            foreach (char c in Path.GetInvalidFileNameChars())
            {
                baseName = baseName.Replace(c, '_');
            }
            
            return baseName;
        }

        private void StartExport_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_namingTemplate))
            {
                MessageBox.Show("Please create a naming template using the Composer.", "Validation Error",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                MainTabControl.SelectedIndex = 0;
                return;
            }

            var selectedSheets = _sheetItems.Where(s => s.IsSelected).Select(s => s.Sheet).ToList();
            var selectedViews = _viewItems != null ? _viewItems.Where(v => v.IsSelected).Select(v => v.View).ToList() : new List<View>();

            bool needsSheetsOrViews = ChkExportPdf.IsChecked == true || ChkExportDwg.IsChecked == true;
            if (needsSheetsOrViews && selectedSheets.Count == 0 && selectedViews.Count == 0)
            {
                MessageBox.Show("Please select at least one sheet or view to export PDF/DWG.", "Validation Error",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                MainTabControl.SelectedIndex = 0;
                return;
            }

            bool anyFormatSelected =
                ChkExportPdf.IsChecked == true ||
                ChkExportDwg.IsChecked == true ||
                ChkExportNwc.IsChecked == true ||
                ChkExportIfc.IsChecked == true;

            if (!anyFormatSelected)
            {
                MessageBox.Show("Please select at least one export format.", "Validation Error",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                MainTabControl.SelectedIndex = 5;
                return;
            }

            if (ChkExportNwc.IsChecked == true && _selectedNwc3DView == null)
            {
                MessageBox.Show("Please select a 3D view for NWC export.", "Validation Error",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                MainTabControl.SelectedIndex = 3;
                return;
            }

            if (ChkExportIfc.IsChecked == true && _selectedIfc3DView == null)
            {
                MessageBox.Show("Please select a 3D view for IFC export.", "Validation Error",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                MainTabControl.SelectedIndex = 4;
                return;
            }

            if (string.IsNullOrWhiteSpace(TxtFolder.Text))
            {
                MessageBox.Show("Please select an output folder.", "Validation Error",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                MainTabControl.SelectedIndex = 0;
                return;
            }

            var seriesMappings = new List<SeriesFolderMappingData>();
            if (ChkUseSeriesFolders.IsChecked == true)
            {
                foreach (var mapping in _seriesMappings)
                {
                    if (mapping.IsValid && !string.IsNullOrWhiteSpace(mapping.FolderName))
                    {
                        seriesMappings.Add(new SeriesFolderMappingData(
                            mapping.SeriesRange,
                            mapping.FolderName));
                    }
                }
            }

            Result = new ExportResult
            {
                NamingTemplate = _namingTemplate,
                NamingTemplate3D = _3dViewNamingTemplate,
                SelectedSheets = selectedSheets,
                SelectedViews = selectedViews,
                OverwriteExisting = ChkOverwriteExisting.IsChecked == true,

                ExportPdf = ChkExportPdf.IsChecked == true,
                ExportDwg = ChkExportDwg.IsChecked == true,
                ExportNwc = ChkExportNwc.IsChecked == true,
                ExportIfc = ChkExportIfc.IsChecked == true,

                OutputFolder = TxtFolder.Text,
                UseSplitFolders = RbSplitByFormat.IsChecked == true,
                UseCustomPaths = ChkCustomPaths.IsChecked == true,

                OutputFolderPdf = GetOutputFolder("PDF", TxtFolderPdf.Text),
                OutputFolderDwg = GetOutputFolder("DWG", TxtFolderDwg.Text),
                OutputFolderNwc = GetOutputFolder("NWC", TxtFolderNwc.Text),
                OutputFolderIfc = GetOutputFolder("IFC", TxtFolderIfc.Text),

                UseSeriesFolders = ChkUseSeriesFolders.IsChecked == true,
                SeriesMappings = seriesMappings,
                SeriesProfilePrefix = "",

                PdfSettings = CreatePdfSettings(),
                DwgSettings = CreateDwgSettings(),
                NwcSettings = CreateNwcSettings(),
                IfcSettings = CreateIfcSettings(),

                Nwc3DView = _selectedNwc3DView,
                Ifc3DView = _selectedIfc3DView
            };

            DialogResult = true;
            Close();
        }

        private string GetOutputFolder(string format, string customPath)
        {
            if (RbSameFolder.IsChecked == true)
            {
                return TxtFolder.Text;
            }

            if (ChkCustomPaths.IsChecked == true && !string.IsNullOrWhiteSpace(customPath))
            {
                return customPath;
            }

            return System.IO.Path.Combine(TxtFolder.Text, format);
        }

        private PdfExportSettings CreatePdfSettings()
        {
            var settings = new PdfExportSettings
            {
                PaperPlacement = RbCenter.IsChecked == true
                    ? PdfExportSettings.PaperPlacementType.Center
                    : PdfExportSettings.PaperPlacementType.OffsetFromCorner,
                OffsetX = ParseDouble(TxtOffsetX.Text, 0),
                OffsetY = ParseDouble(TxtOffsetY.Text, 0),
                HiddenLineMode = RbVector.IsChecked == true
                    ? PdfExportSettings.HiddenLineProcessing.Vector
                    : PdfExportSettings.HiddenLineProcessing.Raster,
                RasterQuality = (PdfExportSettings.RasterQualityType)CmbRasterQuality.SelectedIndex,
                Colors = (PdfExportSettings.ColorType)CmbColors.SelectedIndex,
                ZoomMode = RbFitToPage.IsChecked == true
                    ? PdfExportSettings.ZoomType.FitToPage
                    : PdfExportSettings.ZoomType.Zoom,
                ZoomPercentage = ParseInt(TxtZoom.Text, 100),
                // ⭐ FIXED: Correct logic - checkbox checked means view links in blue
                ViewLinksInBlue = ChkViewLinksBlue.IsChecked == true,
                HideReferencePlanes = ChkHideRefPlanes.IsChecked == true,
                HideUnreferencedViewTags = ChkHideUnrefTags.IsChecked == true,
                HideScopeBoxes = ChkHideScopeBoxes.IsChecked == true,
                HideCropBoundaries = ChkHideCropBounds.IsChecked == true,
                ReplaceHalftoneWithThinLines = ChkReplaceHalftone.IsChecked == true,
                MaskCoincidentLines = ChkMaskCoincident.IsChecked == true,
                CombineFiles = RbCombineFiles.IsChecked == true
            };

            settings.Validate();
            return settings;
        }

        private DwgExportSettings CreateDwgSettings()
        {
            return new DwgExportSettings
            {
                ExportSetupName = _selectedDwgExportSetup ?? "<in-session export setup>",
                ExportViewsAndLinksAsXrefs = ChkDwgXrefs.IsChecked == true,
                BindImagesAsOle = ChkDwgBindImages.IsChecked == true,
                CleanPcpFiles = ChkDwgCleanPcp.IsChecked == true
            };
        }

        private NwcExportSettings CreateNwcSettings()
        {
            return new NwcExportSettings
            {
                ConvertLinkedCAD = ChkNwcLinkedCAD.IsChecked == true,
                ConvertLights = ChkNwcLights.IsChecked == true,
                FacetingFactor = ParseDouble(TxtNwcFaceting.Text, 1.0),
                ConvertConstructionParts = ChkNwcConstructionParts.IsChecked == true,
                ConvertElementIds = ChkNwcElementIds.IsChecked == true,
                ConvertElementParameters = (NwcExportSettings.ElementParameterMode)CmbNwcElementParams.SelectedIndex,
                ConvertElementProperties = ChkNwcElementProperties.IsChecked == true,
                ConvertLinkedFiles = ChkNwcLinkedFiles.IsChecked == true,
                ConvertRoomAsAttribute = ChkNwcRoomAsAttribute.IsChecked == true,
                ConvertURLs = ChkNwcURLs.IsChecked == true,
                Coordinates = (NwcExportSettings.CoordinateMode)CmbNwcCoordinates.SelectedIndex,
                DivideFileIntoLevels = ChkNwcDivideLevels.IsChecked == true,
                ExportRoomGeometry = ChkNwcRoomGeometry.IsChecked == true,
                TryAndFindMissingMaterials = ChkNwcMissingMaterials.IsChecked == true
            };
        }

        private IfcExportSettings CreateIfcSettings()
        {
            return new IfcExportSettings
            {
                Version = CmbIfcVersion.SelectedIndex == 0
                    ? IfcExportSettings.IfcVersion.IFC2x3
                    : IfcExportSettings.IfcVersion.IFC4,
                SpaceBoundaries = (IfcExportSettings.SpaceBoundaryLevel)CmbIfcSpaceBoundaries.SelectedIndex,
                SplitWallsAndColumns = ChkIfcSplitWalls.IsChecked == true,
                IncludeIfcSiteElevation = ChkIfcSiteElevation.IsChecked == true,
                Use2DRoomBoundariesForVolume = ChkIfc2DRoom.IsChecked == true,
                UseFamilyAndTypeNameForReference = ChkIfcFamilyName.IsChecked == true,
                ExportPartsAsBuildingElements = ChkIfcPartsAsElements.IsChecked == true,
                UseActiveViewGeometry = ChkIfcActiveView.IsChecked == true,
                ExportBoundingBox = ChkIfcBoundingBox.IsChecked == true,
                ExportSolidModelRep = ChkIfcSolidModel.IsChecked == true,
                ExportSpecificSchedules = ChkIfcSchedulesAsPsets.IsChecked == true,
                ExportLinkedFiles = CmbIfcLinkedFiles.SelectedIndex > 0,
                IncludeRoomsInView = ChkIfcRoomsIn3D.IsChecked == true,
                ExportSchedulesAsPsets = ChkIfcSchedulesAsPsets.IsChecked == true,
                ExportUserDefinedPsets = ChkIfcUserPsets.IsChecked == true,
                ExportMaterialPsets = false, // Removed from new IFC settings
                ExportBaseQuantities = ChkIfcBaseQuantities.IsChecked == true,
                UseTypeNameOnlyForIfcType = ChkIfcTypeNameOnly.IsChecked == true,
                UseVisibleRevitNameAsEntityName = ChkIfcVisibleName.IsChecked == true
            };
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private void ExportToExcel_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // Get selected sheets
                var selectedSheets = _sheetItems.Where(s => s.IsSelected).ToList();
                if (selectedSheets.Count == 0)
                {
                    MessageBox.Show("No sheets selected to export.", "Export to Excel",
                        MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                // Create save file dialog
                var saveDialog = new Microsoft.Win32.SaveFileDialog
                {
                    Filter = "CSV Files (*.csv)|*.csv|All Files (*.*)|*.*",
                    DefaultExt = "csv",
                    FileName = "Sheet_List_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"),
                    Title = "Export Sheet List to Excel"
                };

                if (saveDialog.ShowDialog() == true)
                {
                    var sb = new System.Text.StringBuilder();
                    
                    // Header row
                    sb.AppendLine("\"#\",\"Sheet Number\",\"Sheet Name\",\"Size\",\"Series\",\"Output File Name\"");

                    // Data rows
                    int index = 1;
                    foreach (var sheet in selectedSheets)
                    {
                        string outputName = TemplateEngine.BuildName(_namingTemplate, _doc, sheet.Sheet, index);
                        
                        sb.AppendLine(string.Format("\"{0}\",\"{1}\",\"{2}\",\"{3}\",\"{4}\",\"{5}\"",
                            index,
                            EscapeCsvField(sheet.SheetNumber),
                            EscapeCsvField(sheet.SheetName),
                            EscapeCsvField(sheet.Size ?? "Unknown"),
                            EscapeCsvField(sheet.SeriesFolder ?? ""),
                            EscapeCsvField(outputName)));
                        index++;
                    }

                    // Write file
                    System.IO.File.WriteAllText(saveDialog.FileName, sb.ToString(), System.Text.Encoding.UTF8);

                    // Ask to open
                    var result = MessageBox.Show(
                        $"Successfully exported {selectedSheets.Count} sheets to:\n{saveDialog.FileName}\n\nOpen the file now?",
                        "Export Complete",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Information);

                    if (result == MessageBoxResult.Yes)
                    {
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                        {
                            FileName = saveDialog.FileName,
                            UseShellExecute = true
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error exporting to Excel:\n{ex.Message}", "Export Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private string EscapeCsvField(string field)
        {
            if (string.IsNullOrEmpty(field))
                return "";
            return field.Replace("\"", "\"\"");
        }

        private double ParseDouble(string text, double defaultValue)
        {
            if (double.TryParse(text, NumberStyles.Any, CultureInfo.CurrentCulture, out double result))
                return result;
            return defaultValue;
        }

        private int ParseInt(string text, int defaultValue)
        {
            if (int.TryParse(text, NumberStyles.Integer, CultureInfo.CurrentCulture, out int result))
                return result;
            return defaultValue;
        }

        #endregion
    }
    #region Supporting Classes

    public class SheetItem : INotifyPropertyChanged
    {
        private bool _isSelected;
        private string _previewName;
        private string _seriesFolder;

        public ViewSheet Sheet { get; set; }
        public Document Document { get; set; }
        public string SheetNumber { get; set; }
        public string SheetName { get; set; }
        public string Size { get; set; }

        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected == value)
                    return;

                _isSelected = value;
                OnPropertyChanged(nameof(IsSelected));
            }
        }

        public string PreviewName
        {
            get => _previewName;
            set
            {
                if (_previewName == value)
                    return;

                _previewName = value;
                OnPropertyChanged(nameof(PreviewName));
            }
        }

        public string SeriesFolder
        {
            get => _seriesFolder;
            set
            {
                if (_seriesFolder == value)
                    return;

                _seriesFolder = value;
                OnPropertyChanged(nameof(SeriesFolder));
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
        protected void OnPropertyChanged(string propertyName)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    public class ExportResult
    {
        public string NamingTemplate { get; set; }
        public string NamingTemplate3D { get; set; }
        public List<ViewSheet> SelectedSheets { get; set; }
        public List<View> SelectedViews { get; set; }
        public bool OverwriteExisting { get; set; }

        public bool ExportPdf { get; set; }
        public bool ExportDwg { get; set; }
        public bool ExportNwc { get; set; }
        public bool ExportIfc { get; set; }

        public string OutputFolder { get; set; }
        public bool UseSplitFolders { get; set; }
        public bool UseCustomPaths { get; set; }

        public string OutputFolderPdf { get; set; }
        public string OutputFolderDwg { get; set; }
        public string OutputFolderNwc { get; set; }
        public string OutputFolderIfc { get; set; }

        public bool UseSeriesFolders { get; set; }
        public List<SeriesFolderMappingData> SeriesMappings { get; set; }
        public string SeriesProfilePrefix { get; set; }

        public PdfExportSettings PdfSettings { get; set; }
        public DwgExportSettings DwgSettings { get; set; }
        public NwcExportSettings NwcSettings { get; set; }
        public IfcExportSettings IfcSettings { get; set; }

        public View3D Nwc3DView { get; set; }
        public View3D Ifc3DView { get; set; }

        public ExportResult()
        {
            SeriesMappings = new List<SeriesFolderMappingData>();
            SeriesProfilePrefix = string.Empty;
            SelectedViews = new List<View>();
        }
    }

    public class ExportSummaryItem
    {
        public int Index { get; set; }
        public string ExportType { get; set; }
        public string SheetNumber { get; set; }
        public string SheetName { get; set; }
        public string OutputFileName { get; set; }
    }

    public class ExportViewSummaryItem
    {
        public int Index { get; set; }
        public string ExportType { get; set; }
        public string ViewName { get; set; }
        public string ViewTypeName { get; set; }
        public string OutputFileName { get; set; }
    }

    public class Export3DViewItem
    {
        public string Format { get; set; }
        public string ViewName { get; set; }
        public string OutputFileName { get; set; }
    }

    public class ComposerMemory
    {
        public Dictionary<string, string> Prefixes { get; set; }
        public Dictionary<string, string> Suffixes { get; set; }
        public Dictionary<string, string> Separators { get; set; }

        public ComposerMemory()
        {
            Prefixes = new Dictionary<string, string>();
            Suffixes = new Dictionary<string, string>();
            Separators = new Dictionary<string, string>();
        }
    }

    [Serializable]
    public class ExportProfile
    {
        public string OutputFolder { get; set; }
        public string FolderMode { get; set; }
        public bool UseCustomPaths { get; set; }
        public string PdfFolder { get; set; }
        public string DwgFolder { get; set; }
        public string NwcFolder { get; set; }
        public string IfcFolder { get; set; }
        public string NamingTemplate { get; set; }
        public string NamingTemplate3D { get; set; }

        public bool UseSeriesFolders { get; set; }
        public string SeriesProfilePrefix { get; set; }
        public List<SeriesFolderMappingData> SeriesMappings { get; set; }

        // Added for remembering selection set
        public string LastSelectionSet { get; set; }

        public string PdfPlacement { get; set; }
        public string PdfOffsetX { get; set; }
        public string PdfOffsetY { get; set; }
        public string PdfHiddenLine { get; set; }
        public int PdfRasterQuality { get; set; }
        public int PdfColors { get; set; }
        public string PdfZoom { get; set; }
        public bool PdfViewLinksBlue { get; set; }
        public bool PdfHideRefPlanes { get; set; }
        public bool PdfHideUnrefTags { get; set; }
        public bool PdfHideScopeBoxes { get; set; }
        public bool PdfHideCropBounds { get; set; }
        public bool PdfReplaceHalftone { get; set; }
        public bool PdfMaskCoincident { get; set; }
        public bool PdfCombineFiles { get; set; }

        public bool DwgXrefs { get; set; }
        public bool DwgBindImages { get; set; }
        public bool DwgCleanPcp { get; set; }

        public bool NwcLinkedCAD { get; set; }
        public bool NwcLights { get; set; }
        public string NwcFaceting { get; set; }
        public bool NwcConstructionParts { get; set; }
        public bool NwcElementIds { get; set; }
        public int NwcElementParams { get; set; }
        public bool NwcElementProperties { get; set; }
        public bool NwcLinkedFiles { get; set; }
        public bool NwcRoomAsAttribute { get; set; }
        public bool NwcURLs { get; set; }
        public int NwcCoordinates { get; set; }
        public bool NwcDivideLevels { get; set; }
        public bool NwcRoomGeometry { get; set; }
        public bool NwcMissingMaterials { get; set; }
        public string Nwc3DViewName { get; set; }

        public int IfcVersion { get; set; }
        public int IfcSpaceBoundaries { get; set; }
        public bool IfcSplitWalls { get; set; }
        public bool IfcSiteElevation { get; set; }
        public bool Ifc2DRoom { get; set; }
        public bool IfcFamilyName { get; set; }
        public bool IfcPartsAsElements { get; set; }
        public bool IfcActiveView { get; set; }
        public bool IfcBoundingBox { get; set; }
        public bool IfcSolidModel { get; set; }
        public bool IfcSchedules { get; set; }
        public bool IfcLinkedFiles { get; set; }
        public bool IfcRoomsInView { get; set; }
        public bool IfcSchedulesAsPsets { get; set; }
        public bool IfcUserPsets { get; set; }
        public bool IfcMaterialPsets { get; set; }
        public bool IfcBaseQuantities { get; set; }
        public bool IfcTypeNameOnly { get; set; }
        public bool IfcVisibleName { get; set; }
        public string Ifc3DViewName { get; set; }

        public bool ExportPdf { get; set; }
        public bool ExportDwg { get; set; }
        public bool ExportNwc { get; set; }
        public bool ExportIfc { get; set; }
        public bool OverwriteExisting { get; set; }

        public ExportProfile()
        {
            SeriesMappings = new List<SeriesFolderMappingData>();
            SeriesProfilePrefix = string.Empty;
            UseSeriesFolders = false;
            LastSelectionSet = string.Empty;
        }
    }

    /// <summary>
    /// Data class for view items in the views grid
    /// </summary>
    public class ViewItem : INotifyPropertyChanged
    {
        private bool _isSelected;
        private string _previewName;

        public View View { get; set; }
        public Document Document { get; set; }
        public string ViewName { get; set; }
        public string ViewTypeName { get; set; }
        public string LevelName { get; set; }
        public string Scale { get; set; }
        public ViewType ViewType { get; set; }

        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected == value)
                    return;

                _isSelected = value;
                OnPropertyChanged(nameof(IsSelected));
            }
        }

        public string PreviewName
        {
            get => _previewName;
            set
            {
                if (_previewName == value)
                    return;

                _previewName = value;
                OnPropertyChanged(nameof(PreviewName));
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
        protected void OnPropertyChanged(string propertyName)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    #endregion
}