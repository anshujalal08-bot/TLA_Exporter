using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace PdfExporter.UI
{
    public partial class AssignViewportWindow : Window
    {
        public ObservableCollection<ViewportSheetItem> Sheets { get; set; }
        public ObservableCollection<ViewportViewItem> Views { get; set; }
        public ObservableCollection<ViewportAssignmentItem> Assignments { get; set; }
        public ObservableCollection<ViewportPlacedItem> PlacedOnSheet { get; set; } = new ObservableCollection<ViewportPlacedItem>();

        private UIDocument _uidoc;
        private Document _doc;
        private bool _isBulkMode = false;

        public double Xmm => double.TryParse(XBox.Text, out double vx) ? vx : 0;
        public double Ymm => double.TryParse(YBox.Text, out double vy) ? vy : 0;

        public AssignViewportWindow(UIDocument uidoc)
        {
            InitializeComponent();
            _uidoc = uidoc;
            _doc = uidoc.Document;

            Sheets = new ObservableCollection<ViewportSheetItem>();
            Views = new ObservableCollection<ViewportViewItem>();
            Assignments = new ObservableCollection<ViewportAssignmentItem>();

            // Start with 3 empty assignment rows
            for (int i = 0; i < 3; i++)
                Assignments.Add(new ViewportAssignmentItem());

            DataContext = this;

            SheetsComboSource.ItemsSource = Sheets;
            ViewsComboSource.ItemsSource = Views;
            ViewsOnSheetList.ItemsSource = PlacedOnSheet;

            // Setup selection changed events for bulk mode
            BulkSheetListBox.SelectionChanged += BulkSheetListBox_SelectionChanged;
            BulkViewListBox.SelectionChanged += BulkViewListBox_SelectionChanged;
        }

        #region Mode Switching

        private void BulkMode_Changed(object sender, RoutedEventArgs e)
        {
            _isBulkMode = ChkBulkMode.IsChecked == true;
            UpdateModeUI();
        }

        private void UpdateModeUI()
        {
            if (_isBulkMode)
            {
                // Show Bulk Mode UI
                ModeIndicator.Visibility = System.Windows.Visibility.Visible;
                StandardModePanel.Visibility = System.Windows.Visibility.Collapsed;
                StandardRightPanel.Visibility = System.Windows.Visibility.Collapsed;
                BulkSheetsPanel.Visibility = System.Windows.Visibility.Visible;
                BulkViewsPanel.Visibility = System.Windows.Visibility.Visible;
                MapButtonPanel.Visibility = System.Windows.Visibility.Visible;

                // Populate bulk lists
                BulkSheetListBox.ItemsSource = Sheets;
                BulkViewListBox.ItemsSource = Views;
            }
            else
            {
                // Show Standard Mode UI
                ModeIndicator.Visibility = System.Windows.Visibility.Collapsed;
                StandardModePanel.Visibility = System.Windows.Visibility.Visible;
                StandardRightPanel.Visibility = System.Windows.Visibility.Visible;
                BulkSheetsPanel.Visibility = System.Windows.Visibility.Collapsed;
                BulkViewsPanel.Visibility = System.Windows.Visibility.Collapsed;
                MapButtonPanel.Visibility = System.Windows.Visibility.Collapsed;
            }
        }

        #endregion

        #region Bulk Mode Events

        private void BulkSheetListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            int count = BulkSheetListBox.SelectedItems.Count;
            TxtSheetsSelected.Text = $"{count} sheet{(count != 1 ? "s" : "")} selected";
        }

        private void BulkViewListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            int count = BulkViewListBox.SelectedItems.Count;
            TxtViewsSelected.Text = $"{count} view{(count != 1 ? "s" : "")} selected";
        }

        private void OnMapClick(object sender, RoutedEventArgs e)
        {
            var selectedSheets = BulkSheetListBox.SelectedItems.Cast<ViewportSheetItem>().ToList();
            var selectedViews = BulkViewListBox.SelectedItems.Cast<ViewportViewItem>().ToList();

            if (selectedSheets.Count == 0 || selectedViews.Count == 0)
            {
                MessageBox.Show("Please select at least one sheet and one view to create mappings.",
                    "Map Views to Sheets", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            // Create 1:1 mappings (pair sheets with views in order)
            int mappingCount = Math.Min(selectedSheets.Count, selectedViews.Count);
            
            // Clear existing assignments and create new ones
            Assignments.Clear();
            
            for (int i = 0; i < mappingCount; i++)
            {
                Assignments.Add(new ViewportAssignmentItem
                {
                    IsSelected = true,
                    SheetId = selectedSheets[i].Id,
                    ViewId = selectedViews[i].Id
                });
            }

            // If there are more views than sheets, add remaining views without sheets
            for (int i = mappingCount; i < selectedViews.Count; i++)
            {
                Assignments.Add(new ViewportAssignmentItem
                {
                    IsSelected = true,
                    SheetId = null,
                    ViewId = selectedViews[i].Id
                });
            }

            // If there are more sheets than views, add remaining sheets without views
            for (int i = mappingCount; i < selectedSheets.Count; i++)
            {
                Assignments.Add(new ViewportAssignmentItem
                {
                    IsSelected = true,
                    SheetId = selectedSheets[i].Id,
                    ViewId = null
                });
            }

            // Switch to standard mode to show mappings
            ChkBulkMode.IsChecked = false;
            _isBulkMode = false;
            UpdateModeUI();

            // Refresh the grid
            AssignmentsGrid.Items.Refresh();

            MessageBox.Show($"Created {mappingCount} mapping{(mappingCount != 1 ? "s" : "")}.\n\n" +
                          $"Selected: {selectedSheets.Count} sheets, {selectedViews.Count} views\n" +
                          $"Note: Review the assignments and adjust if needed.",
                "Mappings Created", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        #endregion

        #region Standard Mode Events

        private void OnAddRowClick(object sender, RoutedEventArgs e)
        {
            Assignments.Add(new ViewportAssignmentItem());
        }

        private void OnRemoveRowClick(object sender, RoutedEventArgs e)
        {
            var selectedItems = Assignments.Where(a => a.IsSelected).ToList();
            if (selectedItems.Count == 0)
            {
                // Remove the last row if none selected
                if (Assignments.Count > 0)
                    Assignments.RemoveAt(Assignments.Count - 1);
            }
            else
            {
                foreach (var item in selectedItems)
                {
                    Assignments.Remove(item);
                }
            }

            // Ensure at least one row remains
            if (Assignments.Count == 0)
                Assignments.Add(new ViewportAssignmentItem());
        }

        private void OnPlaceClick(object sender, RoutedEventArgs e)
        {
            // Validate that at least one assignment is selected
            var validAssignments = Assignments.Where(a => a.IsSelected && a.SheetId != null && a.ViewId != null).ToList();
            
            if (validAssignments.Count == 0)
            {
                MessageBox.Show("Please select at least one assignment with both sheet and view specified.", 
                    "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // Validate X and Y values
            if (!double.TryParse(XBox.Text, out _) || !double.TryParse(YBox.Text, out _))
            {
                MessageBox.Show("Please enter valid X and Y coordinates in millimeters.", 
                    "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            DialogResult = true;
            Close();
        }

        private void OnCancelClick(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private void AssignmentsGrid_PreparingCellForEdit(object sender, DataGridPreparingCellForEditEventArgs e)
        {
            // Auto-open dropdown when editing combo box cells
            if (e.EditingElement is System.Windows.Controls.ComboBox combo)
                combo.IsDropDownOpen = true;
        }

        private void OnSheetSelected(object sender, SelectionChangedEventArgs e)
        {
            PlacedOnSheet.Clear();

            if (SheetListBox.SelectedItem is ViewportSheetItem selSheet)
            {
                // 1. Viewports: normal views, legends, drafting views
                var viewports = new FilteredElementCollector(_doc, selSheet.Id)
                                .OfClass(typeof(Viewport))
                                .Cast<Viewport>();

                foreach (var vp in viewports)
                {
                    var view = _doc.GetElement(vp.ViewId) as View;
                    if (view != null)
                    {
                        PlacedOnSheet.Add(new ViewportPlacedItem
                        {
                            Id = vp.ViewId,
                            DisplayName = $"{view.ViewType}: {view.Name}",
                            Category = view.ViewType.ToString(),
                            Center = vp.GetBoxCenter()
                        });
                    }
                }

                // 2. Schedules: via ScheduleSheetInstance
                var schedules = new FilteredElementCollector(_doc, selSheet.Id)
                                .OfClass(typeof(ScheduleSheetInstance))
                                .Cast<ScheduleSheetInstance>()
                                .Where(s => !s.IsTitleblockRevisionSchedule);

                foreach (var sched in schedules)
                {
                    var viewSchedule = _doc.GetElement(sched.ScheduleId) as ViewSchedule;
                    PlacedOnSheet.Add(new ViewportPlacedItem
                    {
                        Id = sched.Id,
                        DisplayName = $"Schedule: {viewSchedule?.Name}",
                        Category = "Schedule",
                        Center = sched.Point
                    });
                }
            }
        }

        private void OnCheckPositionClick(object sender, RoutedEventArgs e)
        {
            if (ViewsOnSheetList.SelectedItem is ViewportPlacedItem item)
            {
                // Convert feet to mm
                double xmm = item.Center.X * 304.8;
                double ymm = item.Center.Y * 304.8;

                CurrentXBlock.Text = xmm.ToString("F1");
                CurrentYBlock.Text = ymm.ToString("F1");

                // Also populate the input boxes for convenience
                XBox.Text = xmm.ToString("F1");
                YBox.Text = ymm.ToString("F1");
            }
            else
            {
                MessageBox.Show("Please select a placed item from the 'Placed on Selected Sheet' list.", 
                    "Check Position", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        #endregion
    }
}
