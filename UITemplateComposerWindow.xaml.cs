using Autodesk.Revit.DB;
using PdfExporter.UI.Models;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace PdfExporter.UI
{
    public partial class TemplateComposerWindow : Window
    {
        private Document _doc;
        private ViewSheet _sampleSheet;
        private ComposerMemory _memory;

        public ObservableCollection<ComposerRow> SelectedRows { get; private set; }
        public List<PickerItem> Available { get; private set; }
        public string TemplateText { get; private set; }

        public TemplateComposerWindow(Document doc, ViewSheet sampleSheet, string existingTemplate = null, ComposerMemory memory = null)
        {
            try
            {
                InitializeComponent();
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"Error initializing window: {ex.Message}", "Initialization Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            try
            {
                _doc = doc;
                _sampleSheet = sampleSheet;
                _memory = memory ?? new ComposerMemory();

                SelectedRows = new ObservableCollection<ComposerRow>();
                SelectedRows.CollectionChanged += (s, e) => SafeUpdatePreview();

                Available = SafeBuildAvailableList(doc, sampleSheet);
                SafeBuildCategorizedTree();

                // Configure the grid for single-click editing
                SafeConfigureGridForSingleClickEdit();
                
                if (GridSelected != null)
                {
                    GridSelected.ItemsSource = SelectedRows;
                }

                // If an existing template is supplied, restore the order of tokens
                if (!string.IsNullOrEmpty(existingTemplate))
                {
                    SafeLoadFromTemplate(existingTemplate);
                }

                SafeUpdatePreview();
                
                // Apply current theme - deferred
                Loaded += OnWindowLoaded;
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"Error setting up Template Composer: {ex.Message}\n\nStack: {ex.StackTrace}", 
                    "Setup Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            try
            {
                ThemeManager.ApplyTheme(this);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Theme apply error: {ex.Message}");
            }
        }

        private void SafeConfigureGridForSingleClickEdit()
        {
            try
            {
                if (GridSelected != null)
                {
                    GridSelected.PreviewMouseLeftButtonDown += GridSelected_PreviewMouseLeftButtonDown;
                    GridSelected.MouseDoubleClick += GridSelected_MouseDoubleClick;
                }
            }
            catch { }
        }

        private void GridSelected_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            try
            {
                var dep = (DependencyObject)e.OriginalSource;

                while (dep != null && !(dep is DataGridCell) && !(dep is DataGridColumnHeader))
                {
                    dep = System.Windows.Media.VisualTreeHelper.GetParent(dep);
                }

                if (dep is DataGridCell cell)
                {
                    if (!cell.IsEditing && GridSelected != null)
                    {
                        GridSelected.SelectedItem = cell.DataContext;
                        GridSelected.BeginEdit();
                        cell.Focus();
                    }
                }
            }
            catch { }
        }

        public ComposerMemory GetMemory()
        {
            var memory = new ComposerMemory();

            try
            {
                if (SelectedRows != null)
                {
                    foreach (var row in SelectedRows)
                    {
                        if (row != null && !string.IsNullOrEmpty(row.Token))
                        {
                            memory.Prefixes[row.Token] = row.Prefix ?? "";
                            memory.Suffixes[row.Token] = row.Suffix ?? "";
                            memory.Separators[row.Token] = row.Separator ?? "-";
                        }
                    }
                }
            }
            catch { }

            return memory;
        }

        private List<PickerItem> SafeBuildAvailableList(Document doc, ViewSheet sheet)
        {
            var list = new List<PickerItem>();
            
            try
            {
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                // Standard tokens (always available)
                list.Add(new PickerItem("Sheet Number", "SheetNumber", "{SheetNumber}", "Standard"));
                list.Add(new PickerItem("Sheet Name", "SheetName", "{SheetName}", "Standard"));
                list.Add(new PickerItem("Revision", "Revision", "{Revision}", "Standard"));
                list.Add(new PickerItem("Project Number", "ProjectNumber", "{ProjectNumber}", "Standard"));
                list.Add(new PickerItem("Project Name", "ProjectName", "{ProjectName}", "Standard"));
                list.Add(new PickerItem("Date (yyyy-MM-dd)", "Date", "{Date:yyyy-MM-dd}", "Standard"));
                list.Add(new PickerItem("Date (yyyyMMdd)", "DateShort", "{Date:yyyyMMdd}", "Standard"));
                list.Add(new PickerItem("Time (HH-mm-ss)", "Time", "{Time:HH-mm-ss}", "Standard"));
                list.Add(new PickerItem("Counter (3 digits)", "Counter", "{Counter:3}", "Standard"));

                // Sheet parameters - wrapped in try-catch
                if (sheet != null)
                {
                    try
                    {
                        foreach (Parameter p in sheet.Parameters)
                        {
                            try
                            {
                                if (p == null || p.Definition == null) continue;
                                string name = p.Definition.Name;
                                if (string.IsNullOrWhiteSpace(name) || !names.Add(name)) continue;

                                string category = "Sheet Parameter";
                                try
                                {
                                    if (p.IsShared)
                                        category = "Shared Parameter";
                                    else if (p.IsReadOnly)
                                        category = "Read-only Parameter";
                                }
                                catch { }

                                list.Add(new PickerItem(name, name, $"{{Param:{name}}}", category));
                            }
                            catch { continue; }
                        }
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"Error reading sheet parameters: {ex.Message}");
                    }
                }

                // Project parameters - wrapped in try-catch
                if (doc != null)
                {
                    try
                    {
                        var projectInfo = doc.ProjectInformation;
                        if (projectInfo != null)
                        {
                            foreach (Parameter p in projectInfo.Parameters)
                            {
                                try
                                {
                                    if (p == null || p.Definition == null) continue;
                                    string name = p.Definition.Name;
                                    if (string.IsNullOrWhiteSpace(name) || !names.Add(name)) continue;

                                    list.Add(new PickerItem(name, name, $"{{Param:{name}}}", "Project Parameter"));
                                }
                                catch { continue; }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"Error reading project parameters: {ex.Message}");
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error building available list: {ex.Message}");
            }

            return list;
        }

        private void SafeBuildCategorizedTree()
        {
            try
            {
                BuildCategorizedTree();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error building tree: {ex.Message}");
            }
        }

        private void BuildCategorizedTree()
        {
            if (TreeAvailable == null || Available == null) return;

            TreeAvailable.Items.Clear();

            var grouped = Available.GroupBy(p => p.Category).OrderBy(g => g.Key);

            foreach (var group in grouped)
            {
                var categoryItem = new TreeViewItem
                {
                    Header = group.Key,
                    FontWeight = FontWeights.Bold
                };

                foreach (var item in group.OrderBy(i => i.Display))
                {
                    var paramItem = new TreeViewItem
                    {
                        Header = item.Display,
                        Tag = item
                    };
                    categoryItem.Items.Add(paramItem);
                }

                categoryItem.IsExpanded = true;
                TreeAvailable.Items.Add(categoryItem);
            }
        }

        private void SearchChanged(object sender, TextChangedEventArgs e)
        {
            try
            {
                string query = TxtSearch?.Text?.Trim() ?? "";
                if (TreeAvailable == null || Available == null) return;

                TreeAvailable.Items.Clear();

                if (string.IsNullOrEmpty(query))
                {
                    BuildCategorizedTree();
                    return;
                }

                var filtered = Available.Where(i =>
                    i.Display.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    i.Category.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0).ToList();

                var grouped = filtered.GroupBy(p => p.Category).OrderBy(g => g.Key);

                foreach (var group in grouped)
                {
                    var categoryItem = new TreeViewItem
                    {
                        Header = group.Key,
                        FontWeight = FontWeights.Bold
                    };

                    foreach (var item in group.OrderBy(i => i.Display))
                    {
                        var paramItem = new TreeViewItem
                        {
                            Header = item.Display,
                            Tag = item
                        };
                        categoryItem.Items.Add(paramItem);
                    }

                    categoryItem.IsExpanded = true;
                    TreeAvailable.Items.Add(categoryItem);
                }
            }
            catch { }
        }

        private void TreeAvailable_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            try
            {
                if (TreeAvailable?.SelectedItem is TreeViewItem tvi && tvi.Tag is PickerItem item)
                {
                    AddItemToSelected(item);
                }
            }
            catch { }
        }

        private void AddItemToSelected(PickerItem item)
        {
            if (item == null || SelectedRows == null) return;

            try
            {
                // Check if already added
                if (SelectedRows.Any(r => r.Token == item.Token))
                    return;

                string prefix = "";
                string suffix = "";
                string separator = "-";

                if (_memory != null)
                {
                    if (_memory.Prefixes.ContainsKey(item.Token))
                        prefix = _memory.Prefixes[item.Token];
                    if (_memory.Suffixes.ContainsKey(item.Token))
                        suffix = _memory.Suffixes[item.Token];
                    if (_memory.Separators.ContainsKey(item.Token))
                        separator = _memory.Separators[item.Token];
                }

                var row = new ComposerRow
                {
                    DisplayName = item.Display,
                    ParameterName = item.ParameterName,
                    Token = item.Token,
                    Prefix = prefix,
                    Suffix = suffix,
                    Separator = separator,
                    SampleValue = SafeSampleForToken(item.Token)
                };

                row.PropertyChanged += (s, e) =>
                {
                    SafeUpdatePreview();
                    SafeSaveToMemory(row);
                };

                SelectedRows.Add(row);
            }
            catch { }
        }

        private string SafeSampleForToken(string token)
        {
            try
            {
                return TemplateEngine.SampleForToken(_doc, _sampleSheet, token);
            }
            catch
            {
                return "[Sample]";
            }
        }

        private void SafeSaveToMemory(ComposerRow row)
        {
            try
            {
                if (_memory != null && row != null && !string.IsNullOrEmpty(row.Token))
                {
                    _memory.Prefixes[row.Token] = row.Prefix ?? "";
                    _memory.Suffixes[row.Token] = row.Suffix ?? "";
                    _memory.Separators[row.Token] = row.Separator ?? "-";
                }
            }
            catch { }
        }

        private void MoveTop_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (GridSelected?.SelectedItem is ComposerRow row && SelectedRows != null)
                {
                    int index = SelectedRows.IndexOf(row);
                    if (index > 0)
                    {
                        SelectedRows.Move(index, 0);
                    }
                }
            }
            catch { }
        }

        private void MoveUp_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (GridSelected?.SelectedItem is ComposerRow row && SelectedRows != null)
                {
                    int index = SelectedRows.IndexOf(row);
                    if (index > 0)
                    {
                        SelectedRows.Move(index, index - 1);
                    }
                }
            }
            catch { }
        }

        private void MoveDown_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (GridSelected?.SelectedItem is ComposerRow row && SelectedRows != null)
                {
                    int index = SelectedRows.IndexOf(row);
                    if (index < SelectedRows.Count - 1)
                    {
                        SelectedRows.Move(index, index + 1);
                    }
                }
            }
            catch { }
        }

        private void MoveBottom_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (GridSelected?.SelectedItem is ComposerRow row && SelectedRows != null)
                {
                    int index = SelectedRows.IndexOf(row);
                    if (index < SelectedRows.Count - 1)
                    {
                        SelectedRows.Move(index, SelectedRows.Count - 1);
                    }
                }
            }
            catch { }
        }

        private void Remove_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (GridSelected?.SelectedItem is ComposerRow row && SelectedRows != null)
                {
                    SelectedRows.Remove(row);
                }
            }
            catch { }
        }

        private void Clear_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                SelectedRows?.Clear();
            }
            catch { }
        }

        private void GridSelected_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            try
            {
                var dep = (DependencyObject)e.OriginalSource;

                while (dep != null && !(dep is DataGridCell) && !(dep is DataGridColumnHeader))
                {
                    dep = System.Windows.Media.VisualTreeHelper.GetParent(dep);
                }

                if (dep is DataGridCell cell)
                {
                    var column = cell.Column;
                    if (column != null &&
                        (column.Header?.ToString() == "Prefix" ||
                         column.Header?.ToString() == "Suffix" ||
                         column.Header?.ToString() == "Separator"))
                    {
                        return;
                    }
                }

                if (GridSelected?.SelectedItem is ComposerRow row && dep is DataGridCell clickedCell)
                {
                    var columnHeader = clickedCell.Column?.Header?.ToString();
                    if (columnHeader == "Parameter" || columnHeader == "Sample")
                    {
                        SelectedRows?.Remove(row);
                        SafeUpdatePreview();
                        e.Handled = true;
                    }
                }
            }
            catch { }
        }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (SelectedRows == null || SelectedRows.Count == 0)
                {
                    MessageBox.Show("Please add at least one parameter to the template.", "No Parameters",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                TemplateText = ComposeTemplate();
                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                DialogResult = false;
                Close();
            }
            catch { }
        }

        private string ComposeTemplate()
        {
            if (SelectedRows == null || SelectedRows.Count == 0)
                return "";

            try
            {
                var parts = new List<string>();
                for (int i = 0; i < SelectedRows.Count; i++)
                {
                    var r = SelectedRows[i];
                    parts.Add((r.Prefix ?? "") + (r.Token ?? "") + (r.Suffix ?? ""));
                }

                string output = "";
                for (int i = 0; i < parts.Count; i++)
                {
                    output += parts[i];
                    if (i < parts.Count - 1)
                        output += SelectedRows[i].Separator ?? "-";
                }
                return output;
            }
            catch
            {
                return "";
            }
        }

        private void SafeLoadFromTemplate(string template)
        {
            try
            {
                LoadFromTemplate(template);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error loading template: {ex.Message}");
            }
        }

        private void LoadFromTemplate(string template)
        {
            if (string.IsNullOrWhiteSpace(template) || Available == null || SelectedRows == null) return;

            var tokenPattern = @"\{[^}]+\}";
            var matches = System.Text.RegularExpressions.Regex.Matches(template, tokenPattern);

            foreach (System.Text.RegularExpressions.Match match in matches)
            {
                string token = match.Value;
                var item = Available.FirstOrDefault(a => a.Token == token);
                if (item != null && !SelectedRows.Any(r => r.Token == token))
                {
                    string prefix = "";
                    string suffix = "";
                    string separator = "-";

                    if (_memory != null)
                    {
                        if (_memory.Prefixes.ContainsKey(item.Token))
                            prefix = _memory.Prefixes[item.Token];
                        if (_memory.Suffixes.ContainsKey(item.Token))
                            suffix = _memory.Suffixes[item.Token];
                        if (_memory.Separators.ContainsKey(item.Token))
                            separator = _memory.Separators[item.Token];
                    }

                    var row = new ComposerRow
                    {
                        DisplayName = item.Display,
                        ParameterName = item.ParameterName,
                        Token = item.Token,
                        Prefix = prefix,
                        Suffix = suffix,
                        Separator = separator,
                        SampleValue = SafeSampleForToken(item.Token)
                    };

                    row.PropertyChanged += (s, e) =>
                    {
                        SafeUpdatePreview();
                        SafeSaveToMemory(row);
                    };

                    SelectedRows.Add(row);
                }
            }
        }

        private void SafeUpdatePreview()
        {
            try
            {
                UpdatePreview();
            }
            catch { }
        }

        private void UpdatePreview()
        {
            if (TxtPreview == null) return;

            if (SelectedRows == null || SelectedRows.Count == 0)
            {
                TxtPreview.Text = "";
                return;
            }

            try
            {
                var composerRowDataList = new List<ComposerRowData>();
                foreach (var row in SelectedRows)
                {
                    if (row == null) continue;
                    composerRowDataList.Add(new ComposerRowData
                    {
                        DisplayName = row.DisplayName,
                        ParameterName = row.ParameterName,
                        Token = row.Token,
                        Prefix = row.Prefix,
                        Suffix = row.Suffix,
                        Separator = row.Separator
                    });
                }

                TxtPreview.Text = TemplateEngine.BuildNameWithComposerRows(composerRowDataList, _doc, _sampleSheet);
            }
            catch
            {
                TxtPreview.Text = "[Preview Error]";
            }
        }
    }

    #region Supporting Classes

    public class PickerItem
    {
        public string Display { get; set; }
        public string ParameterName { get; set; }
        public string Token { get; set; }
        public string Category { get; set; }

        public PickerItem(string display, string paramName, string token, string category)
        {
            Display = display;
            ParameterName = paramName;
            Token = token;
            Category = category;
        }

        public override string ToString()
        {
            return Display;
        }
    }

    public class ComposerRow : INotifyPropertyChanged
    {
        private string _prefix;
        private string _suffix;
        private string _separator;

        public string DisplayName { get; set; }
        public string ParameterName { get; set; }
        public string Token { get; set; }
        public string SampleValue { get; set; }

        public string Prefix
        {
            get => _prefix;
            set
            {
                if (_prefix != value)
                {
                    _prefix = value;
                    OnPropertyChanged();
                }
            }
        }

        public string Suffix
        {
            get => _suffix;
            set
            {
                if (_suffix != value)
                {
                    _suffix = value;
                    OnPropertyChanged();
                }
            }
        }

        public string Separator
        {
            get => _separator;
            set
            {
                if (_separator != value)
                {
                    _separator = value;
                    OnPropertyChanged();
                }
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string name = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    #endregion
}
