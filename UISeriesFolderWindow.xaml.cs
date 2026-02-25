using Autodesk.Revit.DB;
using Microsoft.Win32;
using PdfExporter.UI.Models;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Input;

namespace PdfExporter.UI
{
    public partial class SeriesFolderWindow : Window, INotifyPropertyChanged
    {
        private const string SERIES_PARAM_NAME = "Series Range";
        private const string PROFILE_DIR_NAME = "SeriesProfiles";
        private const string SETTINGS_FILE = "SeriesFolderSettings.xml";

        private readonly Document _doc;
        private readonly IList<ViewSheet> _sheets;
        private readonly IList<SeriesFolderMapping> _originalMappings;

        private bool _loadingProfile;
        private bool _isFollowBrowserMode;
        private double _profileSectionOpacity = 1.0;
        private List<BrowserOrganizationScheme> _browserSchemes;
        private BrowserOrganizationScheme _currentActiveScheme;
        
        // Track current profile for auto-save on switch
        private string _currentProfileName;
        private bool _suppressProfileChange;

        public ObservableCollection<SeriesFolderMapping> Mappings { get; }
        public ObservableCollection<string> SeriesNames { get; }
        public ObservableCollection<string> AvailableRanges { get; }

        public bool IsFollowBrowserMode
        {
            get => _isFollowBrowserMode;
            set
            {
                if (_isFollowBrowserMode != value)
                {
                    _isFollowBrowserMode = value;
                    OnPropertyChanged(nameof(IsFollowBrowserMode));
                    // Update opacity when mode changes
                    ProfileSectionOpacity = value ? 0.4 : 1.0;
                }
            }
        }

        public double ProfileSectionOpacity
        {
            get => _profileSectionOpacity;
            set
            {
                if (_profileSectionOpacity != value)
                {
                    _profileSectionOpacity = value;
                    OnPropertyChanged(nameof(ProfileSectionOpacity));
                }
            }
        }

        public SeriesFolderWindow(Document doc,
                                  IList<ViewSheet> sheets,
                                  IList<SeriesFolderMapping> existingMappings)
        {
            try
            {
                InitializeComponent();
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"Error initializing Series Folder window: {ex.Message}", 
                    "Initialization Error", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            try
            {
                _doc = doc;
                _sheets = sheets ?? new List<ViewSheet>();
                _originalMappings = existingMappings ?? new List<SeriesFolderMapping>();

                SeriesNames = new ObservableCollection<string>();
                AvailableRanges = new ObservableCollection<string>();
                Mappings = new ObservableCollection<SeriesFolderMapping>();

                foreach (var m in _originalMappings)
                {
                    if (m == null) continue;
                    var copy = new SeriesFolderMapping
                    {
                        SeriesRange = m.SeriesRange,
                        FolderName = m.FolderName
                    };
                    HookMapping(copy);
                    Mappings.Add(copy);
                }

                Mappings.CollectionChanged += (s, e) =>
                {
                    if (e.NewItems == null) return;
                    foreach (var obj in e.NewItems)
                        if (obj is SeriesFolderMapping m) HookMapping(m);
                };

                DataContext = this;

                SafeInitializeBrowserOrganizations();
                SafeInitializeProfiles();
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"Error setting up Series Folder: {ex.Message}\n\nStack: {ex.StackTrace}", 
                    "Setup Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void SafeInitializeBrowserOrganizations()
        {
            try
            {
                InitializeBrowserOrganizations();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error in browser organizations: {ex.Message}");
            }
        }

        private void SafeInitializeProfiles()
        {
            try
            {
                InitializeProfiles();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error in profiles: {ex.Message}");
            }
        }

        #region Public API

        public List<SeriesFolderMapping> GetMappings()
        {
            var result = new List<SeriesFolderMapping>();
            foreach (var m in Mappings)
            {
                if (m != null &&
                    m.IsValid &&
                    !string.IsNullOrWhiteSpace(m.FolderName) &&
                    !string.IsNullOrWhiteSpace(m.SeriesRange))
                {
                    result.Add(m.Clone());
                }
            }
            return result;
        }

        #endregion

        #region Window Events

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                LoadLastSelectedSettings();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error loading settings: {ex.Message}");
            }
            
            // Apply current theme
            try
            {
                ThemeManager.ApplyTheme(this);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error applying theme: {ex.Message}");
            }
        }

        private void Window_Closing(object sender, CancelEventArgs e)
        {
            try
            {
                // Auto-save current profile before closing if one is selected
                AutoSaveCurrentProfile();
                SaveLastSelectedSettings();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error saving settings on close: {ex.Message}");
            }
        }

        private void ComboBox_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            e.Handled = true;

            var scrollViewer = FindParent<System.Windows.Controls.ScrollViewer>(sender as DependencyObject);
            if (scrollViewer != null)
            {
                if (e.Delta > 0)
                    scrollViewer.LineUp();
                else
                    scrollViewer.LineDown();
            }
        }

        private static T FindParent<T>(DependencyObject child) where T : DependencyObject
        {
            if (child == null) return null;
            var parentObject = System.Windows.Media.VisualTreeHelper.GetParent(child);
            if (parentObject == null) return null;
            if (parentObject is T parent) return parent;
            return FindParent<T>(parentObject);
        }

        #endregion

        #region Browser Organization

        private void InitializeBrowserOrganizations()
        {
            _browserSchemes = new List<BrowserOrganizationScheme>();

            try
            {
                var collector = new FilteredElementCollector(_doc)
                    .OfClass(typeof(BrowserOrganization));

                var defaultScheme = new BrowserOrganizationScheme
                {
                    Id = ElementId.InvalidElementId,
                    Name = "Default (Sheet Number)",
                    IsDefault = true,
                    IsCurrent = false
                };
                _browserSchemes.Add(defaultScheme);

                foreach (BrowserOrganization org in collector)
                {
                    _browserSchemes.Add(new BrowserOrganizationScheme
                    {
                        Id = org.Id,
                        Name = org.Name,
                        IsDefault = false,
                        IsCurrent = false
                    });
                }

                if (_browserSchemes.Count > 1)
                {
                    _currentActiveScheme = _browserSchemes[1];
                    _browserSchemes[1].IsCurrent = true;
                }
                else
                {
                    _currentActiveScheme = defaultScheme;
                    defaultScheme.IsCurrent = true;
                }

                CmbBrowserOrganization.ItemsSource = _browserSchemes;
                CmbBrowserOrganization.SelectedItem = _currentActiveScheme;
                TxtCurrentScheme.Text = $"Current: {_currentActiveScheme.Name}";
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error initializing browser organizations: {ex.Message}");

                var defaultScheme = new BrowserOrganizationScheme
                {
                    Id = ElementId.InvalidElementId,
                    Name = "Default (Sheet Number)",
                    IsDefault = true,
                    IsCurrent = true
                };
                _browserSchemes.Add(defaultScheme);
                _currentActiveScheme = defaultScheme;

                CmbBrowserOrganization.ItemsSource = _browserSchemes;
                CmbBrowserOrganization.SelectedItem = _currentActiveScheme;
                TxtCurrentScheme.Text = "Current: Default";
            }
        }

        private void CmbBrowserOrganization_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (CmbBrowserOrganization.SelectedItem is BrowserOrganizationScheme scheme)
                UpdateSeriesDataForScheme(scheme);
        }

        private void UpdateSeriesDataForScheme(BrowserOrganizationScheme scheme)
        {
            if (scheme == null) return;

            SeriesNames.Clear();
            AvailableRanges.Clear();

            foreach (var n in GetBrowserSeriesNames(_sheets, scheme))
                SeriesNames.Add(n);

            foreach (var r in GenerateAvailableRanges(_sheets, scheme))
                AvailableRanges.Add(r);

            if (ChkFollowBrowserSeries.IsChecked == true)
                AutoBuildMappingsFromBrowserSeries();
        }

        private string GetFolderPathFromBrowserOrganization(BrowserOrganization org, ViewSheet sheet)
        {
            if (org == null || sheet == null)
                return null;

            try
            {
                IList<FolderItemInfo> folderItems = org.GetFolderItems(sheet.Id);
                if (folderItems != null && folderItems.Count > 0)
                    return folderItems[folderItems.Count - 1].Name;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error getting folder path: {ex.Message}");
            }
            return null;
        }

        #endregion

        #region Browser Series & Range Calculation

        private IEnumerable<string> GetBrowserSeriesNames(IList<ViewSheet> sheets, BrowserOrganizationScheme scheme = null)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (scheme != null && !scheme.IsDefault && scheme.Id != ElementId.InvalidElementId)
            {
                try
                {
                    var browserOrg = _doc.GetElement(scheme.Id) as BrowserOrganization;
                    if (browserOrg != null)
                    {
                        foreach (var sheet in sheets)
                        {
                            string folder = GetFolderPathFromBrowserOrganization(browserOrg, sheet);
                            if (!string.IsNullOrWhiteSpace(folder))
                                set.Add(folder.Trim());
                        }

                        if (set.Count > 0)
                            return set.OrderBy(s => s);
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Error getting series from browser org: {ex.Message}");
                }
            }

            foreach (var s in sheets)
            {
                string series = GetSeriesParamValue(s);
                if (!string.IsNullOrWhiteSpace(series))
                    set.Add(series.Trim());
            }

            return set.OrderBy(s => s);
        }

        private IEnumerable<string> GenerateAvailableRanges(IList<ViewSheet> sheets, BrowserOrganizationScheme scheme = null)
        {
            var ranges = new List<string>();

            var groupedByPrefix = sheets
                .Select(s => s.SheetNumber ?? string.Empty)
                .Where(sn => !string.IsNullOrWhiteSpace(sn))
                .Select(sn =>
                {
                    var m = Regex.Match(sn.Trim(), @"^([A-Za-z]*)(\d+)");
                    if (!m.Success) return null;

                    var prefix = m.Groups[1].Value;
                    var numStr = m.Groups[2].Value;
                    if (!int.TryParse(numStr, out int n)) return null;

                    return new { Prefix = prefix, Number = n, Original = numStr };
                })
                .Where(x => x != null)
                .GroupBy(x => x.Prefix);

            foreach (var g in groupedByPrefix.OrderBy(g => g.Key))
            {
                var list = g.OrderBy(x => x.Number).ToList();
                if (list.Count == 0) continue;

                int min = list.First().Number;
                int max = list.Last().Number;

                string fmt = list.First().Original.Length >= 3 ? "000" : "0";
                string prefix = g.Key;

                ranges.Add($"{prefix}{min.ToString(fmt)}-{prefix}{max.ToString(fmt)}");

                var seriesGroups = list.GroupBy(x => x.Number / 100 * 100);
                foreach (var sg in seriesGroups.OrderBy(x => x.Key))
                {
                    var sub = sg.OrderBy(x => x.Number).ToList();
                    int smin = sub.First().Number;
                    int smax = sub.Last().Number;
                    if (smin == min && smax == max) continue;

                    string r = $"{prefix}{smin.ToString(fmt)}-{prefix}{smax.ToString(fmt)}";
                    if (!ranges.Contains(r)) ranges.Add(r);
                }
            }

            var seriesGrouped = GetSeriesGroupedSheets(sheets, scheme);
            foreach (var grp in seriesGrouped.OrderBy(x => x.Key))
            {
                var r = ComputeSheetNumberRange(grp.ToList());
                if (!string.IsNullOrWhiteSpace(r) && !ranges.Contains(r))
                    ranges.Add(r);
            }

            return ranges.Distinct().OrderBy(r => r);
        }

        private IEnumerable<IGrouping<string, ViewSheet>> GetSeriesGroupedSheets(
            IList<ViewSheet> sheets,
            BrowserOrganizationScheme scheme)
        {
            if (scheme != null && !scheme.IsDefault && scheme.Id != ElementId.InvalidElementId)
            {
                try
                {
                    var browserOrg = _doc.GetElement(scheme.Id) as BrowserOrganization;
                    if (browserOrg != null)
                    {
                        var grouped = sheets.GroupBy(s =>
                        {
                            string folder = GetFolderPathFromBrowserOrganization(browserOrg, s);
                            return (folder ?? string.Empty).Trim();
                        });

                        var valid = grouped.Where(g => !string.IsNullOrWhiteSpace(g.Key)).ToList();
                        if (valid.Count > 0) return valid;
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Error grouping by browser org: {ex.Message}");
                }
            }

            return sheets
                .GroupBy(s => (GetSeriesParamValue(s) ?? string.Empty).Trim())
                .Where(g => !string.IsNullOrWhiteSpace(g.Key));
        }

        private string GetSeriesParamValue(ViewSheet sheet)
        {
            if (sheet == null) return null;

            try
            {
                Parameter p = sheet.LookupParameter(SERIES_PARAM_NAME);
                if (p != null && p.HasValue)
                {
                    string v = p.AsString();
                    if (!string.IsNullOrWhiteSpace(v))
                        return v;
                }

                string sn = sheet.SheetNumber ?? string.Empty;
                var m = Regex.Match(sn.Trim(), @"^([A-Za-z]*)(\d+)");
                if (m.Success && int.TryParse(m.Groups[2].Value, out int num))
                {
                    int seriesNum = (num / 100) * 100;
                    return m.Groups[1].Value + seriesNum.ToString("000");
                }
            }
            catch { }

            return null;
        }

        private void HookMapping(SeriesFolderMapping mapping)
        {
            if (mapping == null) return;
            mapping.PropertyChanged += Mapping_PropertyChanged;
        }

        private void Mapping_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (_loadingProfile) return;

            if (e.PropertyName == nameof(SeriesFolderMapping.FolderName) &&
                sender is SeriesFolderMapping mapping &&
                ChkFollowBrowserSeries.IsChecked == true)
            {
                UpdateSeriesRangeForMapping(mapping);
            }
        }

        private void ChkFollowBrowserSeries_Checked(object sender, RoutedEventArgs e)
        {
            IsFollowBrowserMode = true;
            AutoBuildMappingsFromBrowserSeries();
        }

        private void ChkFollowBrowserSeries_Unchecked(object sender, RoutedEventArgs e)
        {
            IsFollowBrowserMode = false;
        }

        private void AutoBuildMappingsFromBrowserSeries()
        {
            Mappings.Clear();

            var selectedScheme = CmbBrowserOrganization.SelectedItem as BrowserOrganizationScheme;
            var grouped = GetSeriesGroupedSheets(_sheets, selectedScheme);

            foreach (var grp in grouped.OrderBy(x => x.Key))
            {
                string seriesName = grp.Key;
                string range = ComputeSheetNumberRange(grp.ToList());

                var m = new SeriesFolderMapping
                {
                    FolderName = seriesName,
                    SeriesRange = range
                };
                HookMapping(m);
                Mappings.Add(m);
            }
        }

        private string ComputeSheetNumberRange(IList<ViewSheet> sheets)
        {
            if (sheets == null || sheets.Count == 0)
                return string.Empty;

            var parsed = new List<(string prefix, int number, string orig)>();

            foreach (var s in sheets)
            {
                string sn = s.SheetNumber ?? string.Empty;
                var m = Regex.Match(sn.Trim(), @"^([A-Za-z]*)(\d+)");
                if (m.Success && int.TryParse(m.Groups[2].Value, out int n))
                    parsed.Add((m.Groups[1].Value, n, m.Groups[2].Value));
            }

            if (parsed.Count == 0)
            {
                var ordered = sheets.OrderBy(s => s.SheetNumber ?? string.Empty).ToList();
                return $"{ordered.First().SheetNumber}-{ordered.Last().SheetNumber}";
            }

            var ord = parsed.OrderBy(x => x.prefix).ThenBy(x => x.number).ToList();
            var first = ord.First();
            var last = ord.Last();

            string fmt = first.orig.Length >= 3 ? "000" : "0";
            string prefix = first.prefix;

            return $"{prefix}{first.number.ToString(fmt)}-{prefix}{last.number.ToString(fmt)}";
        }

        private void UpdateSeriesRangeForMapping(SeriesFolderMapping mapping)
        {
            if (ChkFollowBrowserSeries.IsChecked != true) return;

            string seriesName = mapping.FolderName;
            if (string.IsNullOrWhiteSpace(seriesName)) return;

            var selectedScheme = CmbBrowserOrganization.SelectedItem as BrowserOrganizationScheme;
            var grouped = GetSeriesGroupedSheets(_sheets, selectedScheme);

            var grp = grouped.FirstOrDefault(g =>
                string.Equals(g.Key, seriesName.Trim(), StringComparison.OrdinalIgnoreCase));

            if (grp != null)
                mapping.SeriesRange = ComputeSheetNumberRange(grp.ToList());
        }

        #endregion

        #region Settings / Profiles

        private string GetSettingsFilePath()
        {
            string dir = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "TangentExporter");

            Directory.CreateDirectory(dir);
            return System.IO.Path.Combine(dir, SETTINGS_FILE);
        }

        private void SaveLastSelectedSettings()
        {
            try
            {
                var settings = new SeriesFolderSettings();

                if (CmbProfiles.SelectedIndex > 0)
                    settings.LastSelectedProfile = CmbProfiles.SelectedItem.ToString();

                if (CmbBrowserOrganization.SelectedItem is BrowserOrganizationScheme scheme)
                {
                    settings.LastSelectedSchemeId = (int)PdfExporter.Utils.ElementIdUtil.GetIntegerValue(scheme.Id);
                    settings.LastSelectedSchemeName = scheme.Name;
                }

                // Save the Follow Browser Series state
                settings.FollowBrowserSeries = ChkFollowBrowserSeries.IsChecked == true;

                var serializer = new System.Xml.Serialization.XmlSerializer(typeof(SeriesFolderSettings));
                using (var writer = new StreamWriter(GetSettingsFilePath()))
                    serializer.Serialize(writer, settings);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to save settings: {ex.Message}");
            }
        }

        private void LoadLastSelectedSettings()
        {
            try
            {
                string settingsPath = GetSettingsFilePath();
                if (!File.Exists(settingsPath))
                    return;

                var serializer = new System.Xml.Serialization.XmlSerializer(typeof(SeriesFolderSettings));
                using (var reader = new StreamReader(settingsPath))
                {
                    var settings = (SeriesFolderSettings)serializer.Deserialize(reader);

                    if (settings.LastSelectedSchemeId != 0)
                    {
                        var scheme = _browserSchemes
                            .FirstOrDefault(s => (int)PdfExporter.Utils.ElementIdUtil.GetIntegerValue(s.Id) == settings.LastSelectedSchemeId);

                        if (scheme == null && !string.IsNullOrWhiteSpace(settings.LastSelectedSchemeName))
                            scheme = _browserSchemes.FirstOrDefault(s => s.Name == settings.LastSelectedSchemeName);

                        if (scheme != null)
                            CmbBrowserOrganization.SelectedItem = scheme;
                    }

                    // Restore Follow Browser Series state
                    ChkFollowBrowserSeries.IsChecked = settings.FollowBrowserSeries;
                    IsFollowBrowserMode = settings.FollowBrowserSeries;

                    // Only load profile if Follow Browser Series is OFF
                    if (!settings.FollowBrowserSeries && !string.IsNullOrWhiteSpace(settings.LastSelectedProfile))
                    {
                        _suppressProfileChange = true;
                        foreach (var item in CmbProfiles.Items)
                        {
                            if (item.ToString() == settings.LastSelectedProfile)
                            {
                                CmbProfiles.SelectedItem = item;
                                _currentProfileName = settings.LastSelectedProfile;
                                LoadProfile(settings.LastSelectedProfile);
                                break;
                            }
                        }
                        _suppressProfileChange = false;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to load settings: {ex.Message}");
            }
        }

        private string GetProfilesDirectory()
        {
            return System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "TangentExporter",
                PROFILE_DIR_NAME);
        }

        private void InitializeProfiles()
        {
            CmbProfiles.Items.Clear();
            CmbProfiles.Items.Add("(New Profile)");

            var dir = GetProfilesDirectory();
            if (Directory.Exists(dir))
            {
                foreach (var file in Directory.GetFiles(dir, "*.xml"))
                    CmbProfiles.Items.Add(Path.GetFileNameWithoutExtension(file));
            }

            CmbProfiles.SelectedIndex = 0;
        }

        private void CmbProfiles_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            // Skip if suppressed or in Follow Browser mode
            if (_suppressProfileChange || IsFollowBrowserMode)
                return;

            if (CmbProfiles.SelectedIndex <= 0)
            {
                _currentProfileName = null;
                return;
            }

            var newProfileName = CmbProfiles.SelectedItem.ToString();

            // Auto-save current profile before switching (if different)
            if (!string.IsNullOrWhiteSpace(_currentProfileName) && 
                _currentProfileName != newProfileName &&
                _currentProfileName != "(New Profile)")
            {
                SaveProfileAs(_currentProfileName);
            }

            // Load the new profile
            _currentProfileName = newProfileName;
            LoadProfile(newProfileName);
        }

        /// <summary>
        /// Auto-save current profile if one is selected
        /// </summary>
        private void AutoSaveCurrentProfile()
        {
            if (IsFollowBrowserMode)
                return;

            if (!string.IsNullOrWhiteSpace(_currentProfileName) && _currentProfileName != "(New Profile)")
            {
                SaveProfileAs(_currentProfileName);
            }
        }

        private void NewProfile_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new ProfileNameWindow();
            if (dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(dialog.ProfileName))
            {
                var profileName = dialog.ProfileName.Trim();
                SaveProfileAs(profileName);

                if (!CmbProfiles.Items.Contains(profileName))
                    CmbProfiles.Items.Add(profileName);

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

            var name = CmbProfiles.SelectedItem.ToString();
            SaveProfileAs(name);
            MessageBox.Show($"Series profile '{name}' saved.", "Save Profile",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void LoadProfile_Click(object sender, RoutedEventArgs e)
        {
            LoadProfileFromDialog();
        }

        public void LoadProfileFromDialog()
        {
            var ofd = new OpenFileDialog
            {
                Filter = "Series Profile Files (*.xml)|*.xml",
                InitialDirectory = GetProfilesDirectory()
            };

            if (ofd.ShowDialog() == true)
            {
                try
                {
                    var serializer = new System.Xml.Serialization.XmlSerializer(typeof(SeriesFolderProfile));
                    using (var reader = new StreamReader(ofd.FileName))
                    {
                        var profile = (SeriesFolderProfile)serializer.Deserialize(reader);
                        ApplyProfile(profile);
                    }

                    var profileName = Path.GetFileNameWithoutExtension(ofd.FileName);
                    if (!CmbProfiles.Items.Contains(profileName))
                        CmbProfiles.Items.Add(profileName);

                    CmbProfiles.SelectedItem = profileName;
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Failed to load series profile: {ex.Message}", "Error",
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

            var name = CmbProfiles.SelectedItem.ToString();
            var res = MessageBox.Show(
                $"Are you sure you want to delete the series profile '{name}'?",
                "Confirm Delete", MessageBoxButton.YesNo, MessageBoxImage.Question);

            if (res != MessageBoxResult.Yes)
                return;

            try
            {
                var dir = GetProfilesDirectory();
                var filePath = Path.Combine(dir, name + ".xml");
                if (File.Exists(filePath))
                    File.Delete(filePath);

                CmbProfiles.Items.Remove(name);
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
            // Save ALL mappings - including empty rows and partial data
            var profile = new SeriesFolderProfile
            {
                ProfilePrefix = "",
                Mappings = new List<SeriesFolderMappingData>()
            };

            // Save ALL rows, even if partially filled - preserves row count
            foreach (var m in Mappings)
            {
                if (m == null) continue;
                profile.Mappings.Add(new SeriesFolderMappingData(
                    m.SeriesRange ?? string.Empty, 
                    m.FolderName ?? string.Empty
                ));
            }

            var dir = GetProfilesDirectory();
            Directory.CreateDirectory(dir);

            var filePath = Path.Combine(dir, profileName + ".xml");
            var serializer = new System.Xml.Serialization.XmlSerializer(typeof(SeriesFolderProfile));
            using (var writer = new StreamWriter(filePath))
                serializer.Serialize(writer, profile);
            
            System.Diagnostics.Debug.WriteLine($"Saved profile '{profileName}' with {profile.Mappings.Count} mappings");
        }

        private void LoadProfile(string profileName)
        {
            try
            {
                var dir = GetProfilesDirectory();
                var filePath = Path.Combine(dir, profileName + ".xml");
                if (!File.Exists(filePath))
                    return;

                var serializer = new System.Xml.Serialization.XmlSerializer(typeof(SeriesFolderProfile));
                using (var reader = new StreamReader(filePath))
                {
                    var profile = (SeriesFolderProfile)serializer.Deserialize(reader);
                    ApplyProfile(profile);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to load series profile: {ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ApplyProfile(SeriesFolderProfile profile)
        {
            if (profile == null)
                return;

            _loadingProfile = true;
            try
            {
                // Clear existing mappings
                Mappings.Clear();
                
                if (profile.Mappings != null)
                {
                    foreach (var m in profile.Mappings)
                    {
                        if (m == null) continue;

                        // Add custom values to dropdown lists if not present
                        if (!string.IsNullOrWhiteSpace(m.FolderName) && !SeriesNames.Contains(m.FolderName))
                            SeriesNames.Add(m.FolderName);
                        
                        if (!string.IsNullOrWhiteSpace(m.SeriesRange) && !AvailableRanges.Contains(m.SeriesRange))
                            AvailableRanges.Add(m.SeriesRange);

                        // Create mapping with exact values from profile (even if empty)
                        var mapping = new SeriesFolderMapping
                        {
                            SeriesRange = m.SeriesRange ?? string.Empty,
                            FolderName = m.FolderName ?? string.Empty
                        };
                        HookMapping(mapping);
                        Mappings.Add(mapping);
                    }
                }
            }
            finally
            {
                _loadingProfile = false;
            }
            
            // Refresh the grid to show updated values
            GridMappings.Items.Refresh();

            // Only auto-build from browser if Follow Browser is checked
            if (ChkFollowBrowserSeries.IsChecked == true)
                AutoBuildMappingsFromBrowserSeries();
            
            System.Diagnostics.Debug.WriteLine($"Applied profile with {Mappings.Count} mappings");
        }

        #endregion

        #region Buttons / OK / Cancel

        private void Add_Click(object sender, RoutedEventArgs e)
        {
            var m = new SeriesFolderMapping();
            HookMapping(m);
            Mappings.Add(m);
        }

        private void Remove_Click(object sender, RoutedEventArgs e)
        {
            if (GridMappings.SelectedItem is SeriesFolderMapping selected)
                Mappings.Remove(selected);
            else if (Mappings.Count > 0)
                Mappings.RemoveAt(Mappings.Count - 1);
        }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            // Auto-save current profile before OK
            AutoSaveCurrentProfile();
            
            _originalMappings.Clear();
            foreach (var m in Mappings)
            {
                if (m != null &&
                    m.IsValid &&
                    !string.IsNullOrWhiteSpace(m.FolderName) &&
                    !string.IsNullOrWhiteSpace(m.SeriesRange))
                {
                    _originalMappings.Add(m.Clone());
                }
            }

            DialogResult = true;
            Close();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        #endregion

        #region INotifyPropertyChanged

        public event PropertyChangedEventHandler PropertyChanged;
        protected void OnPropertyChanged(string prop)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));

        #endregion
    }

    public class BrowserOrganizationScheme
    {
        public ElementId Id { get; set; }
        public string Name { get; set; }
        public bool IsDefault { get; set; }
        public bool IsCurrent { get; set; }

        public BrowserOrganizationScheme()
        {
            Id = ElementId.InvalidElementId;
            Name = "Default";
            IsDefault = true;
            IsCurrent = false;
        }
    }
}