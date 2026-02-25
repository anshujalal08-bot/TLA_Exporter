using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Effects;
using MediaColor = System.Windows.Media.Color;

namespace PdfExporter.UI
{
    /// <summary>
    /// Modern professional theme manager with sleek design
    /// </summary>
    public static class ThemeManager
    {
        private static bool _isDarkTheme = false;
        private const string THEME_FILE = "theme_preference.txt";

        #region Modern Theme Colors

        public static class Light
        {
            // Backgrounds
            public static readonly MediaColor Background = (MediaColor)ColorConverter.ConvertFromString("#F8F9FA");
            public static readonly MediaColor Surface = Colors.White;
            public static readonly MediaColor SurfaceHover = (MediaColor)ColorConverter.ConvertFromString("#F1F3F4");
            public static readonly MediaColor Card = Colors.White;
            
            // Text
            public static readonly MediaColor TextPrimary = (MediaColor)ColorConverter.ConvertFromString("#202124");
            public static readonly MediaColor TextSecondary = (MediaColor)ColorConverter.ConvertFromString("#5F6368");
            public static readonly MediaColor TextMuted = (MediaColor)ColorConverter.ConvertFromString("#80868B");
            
            // Borders
            public static readonly MediaColor Border = (MediaColor)ColorConverter.ConvertFromString("#DADCE0");
            public static readonly MediaColor BorderLight = (MediaColor)ColorConverter.ConvertFromString("#E8EAED");
            
            // Accent Colors
            public static readonly MediaColor Primary = (MediaColor)ColorConverter.ConvertFromString("#1A73E8");
            public static readonly MediaColor PrimaryHover = (MediaColor)ColorConverter.ConvertFromString("#1557B0");
            public static readonly MediaColor Success = (MediaColor)ColorConverter.ConvertFromString("#34A853");
            public static readonly MediaColor Warning = (MediaColor)ColorConverter.ConvertFromString("#FBBC04");
            public static readonly MediaColor Error = (MediaColor)ColorConverter.ConvertFromString("#EA4335");
            
            // Controls
            public static readonly MediaColor ButtonBg = (MediaColor)ColorConverter.ConvertFromString("#F1F3F4");
            public static readonly MediaColor ButtonHover = (MediaColor)ColorConverter.ConvertFromString("#E8EAED");
            public static readonly MediaColor InputBg = Colors.White;
            public static readonly MediaColor Selection = (MediaColor)ColorConverter.ConvertFromString("#E8F0FE");
            public static readonly MediaColor SelectionBorder = (MediaColor)ColorConverter.ConvertFromString("#1A73E8");
            
            // DataGrid
            public static readonly MediaColor GridHeader = (MediaColor)ColorConverter.ConvertFromString("#F1F3F4");
            public static readonly MediaColor GridAlt = (MediaColor)ColorConverter.ConvertFromString("#FAFBFC");
            public static readonly MediaColor GridRowHover = (MediaColor)ColorConverter.ConvertFromString("#F1F3F4");
            
            // Header/Toolbar
            public static readonly MediaColor HeaderBg = (MediaColor)ColorConverter.ConvertFromString("#FFFFFF");
            public static readonly MediaColor HeaderBorder = (MediaColor)ColorConverter.ConvertFromString("#E0E0E0");
        }

        public static class Dark
        {
            // Backgrounds - Dark blue/grey (not pure black)
            public static readonly MediaColor Background = (MediaColor)ColorConverter.ConvertFromString("#1E2433");
            public static readonly MediaColor Surface = (MediaColor)ColorConverter.ConvertFromString("#2A3142");
            public static readonly MediaColor SurfaceHover = (MediaColor)ColorConverter.ConvertFromString("#363F54");
            public static readonly MediaColor Card = (MediaColor)ColorConverter.ConvertFromString("#2F3847");
            
            // Text - High contrast for readability
            public static readonly MediaColor TextPrimary = (MediaColor)ColorConverter.ConvertFromString("#FFFFFF");
            public static readonly MediaColor TextSecondary = (MediaColor)ColorConverter.ConvertFromString("#B8C0CC");
            public static readonly MediaColor TextMuted = (MediaColor)ColorConverter.ConvertFromString("#8891A0");
            
            // Borders
            public static readonly MediaColor Border = (MediaColor)ColorConverter.ConvertFromString("#404A5C");
            public static readonly MediaColor BorderLight = (MediaColor)ColorConverter.ConvertFromString("#363F54");
            
            // Accent Colors
            public static readonly MediaColor Primary = (MediaColor)ColorConverter.ConvertFromString("#5B9FE3");
            public static readonly MediaColor PrimaryHover = (MediaColor)ColorConverter.ConvertFromString("#7DB4EA");
            public static readonly MediaColor Success = (MediaColor)ColorConverter.ConvertFromString("#4CAF50");
            public static readonly MediaColor Warning = (MediaColor)ColorConverter.ConvertFromString("#FFC107");
            public static readonly MediaColor Error = (MediaColor)ColorConverter.ConvertFromString("#F44336");
            
            // Controls
            public static readonly MediaColor ButtonBg = (MediaColor)ColorConverter.ConvertFromString("#363F54");
            public static readonly MediaColor ButtonHover = (MediaColor)ColorConverter.ConvertFromString("#454F66");
            public static readonly MediaColor InputBg = (MediaColor)ColorConverter.ConvertFromString("#252D3B");
            public static readonly MediaColor Selection = (MediaColor)ColorConverter.ConvertFromString("#3D5A80");
            public static readonly MediaColor SelectionBorder = (MediaColor)ColorConverter.ConvertFromString("#5B9FE3");
            
            // DataGrid
            public static readonly MediaColor GridHeader = (MediaColor)ColorConverter.ConvertFromString("#252D3B");
            public static readonly MediaColor GridAlt = (MediaColor)ColorConverter.ConvertFromString("#232B38");
            public static readonly MediaColor GridRowHover = (MediaColor)ColorConverter.ConvertFromString("#3D4758");
            
            // Header/Toolbar
            public static readonly MediaColor HeaderBg = (MediaColor)ColorConverter.ConvertFromString("#252D3B");
            public static readonly MediaColor HeaderBorder = (MediaColor)ColorConverter.ConvertFromString("#404A5C");
        }

        #endregion

        #region Properties

        public static bool IsDarkTheme
        {
            get => _isDarkTheme;
            set { _isDarkTheme = value; SaveThemePreference(); }
        }

        // Background colors
        public static MediaColor Background => _isDarkTheme ? Dark.Background : Light.Background;
        public static MediaColor Surface => _isDarkTheme ? Dark.Surface : Light.Surface;
        public static MediaColor SurfaceHover => _isDarkTheme ? Dark.SurfaceHover : Light.SurfaceHover;
        public static MediaColor Card => _isDarkTheme ? Dark.Card : Light.Card;
        
        // Text colors
        public static MediaColor TextPrimary => _isDarkTheme ? Dark.TextPrimary : Light.TextPrimary;
        public static MediaColor TextSecondary => _isDarkTheme ? Dark.TextSecondary : Light.TextSecondary;
        public static MediaColor TextMuted => _isDarkTheme ? Dark.TextMuted : Light.TextMuted;
        
        // Border colors
        public static MediaColor Border => _isDarkTheme ? Dark.Border : Light.Border;
        public static MediaColor BorderLight => _isDarkTheme ? Dark.BorderLight : Light.BorderLight;
        
        // Accent colors
        public static MediaColor Primary => _isDarkTheme ? Dark.Primary : Light.Primary;
        public static MediaColor PrimaryHover => _isDarkTheme ? Dark.PrimaryHover : Light.PrimaryHover;
        public static MediaColor Success => _isDarkTheme ? Dark.Success : Light.Success;
        
        // Control colors
        public static MediaColor ButtonBg => _isDarkTheme ? Dark.ButtonBg : Light.ButtonBg;
        public static MediaColor ButtonHover => _isDarkTheme ? Dark.ButtonHover : Light.ButtonHover;
        public static MediaColor InputBg => _isDarkTheme ? Dark.InputBg : Light.InputBg;
        public static MediaColor Selection => _isDarkTheme ? Dark.Selection : Light.Selection;
        
        // Grid colors
        public static MediaColor GridHeader => _isDarkTheme ? Dark.GridHeader : Light.GridHeader;
        public static MediaColor GridAlt => _isDarkTheme ? Dark.GridAlt : Light.GridAlt;
        public static MediaColor GridRowHover => _isDarkTheme ? Dark.GridRowHover : Light.GridRowHover;
        
        // Header colors
        public static MediaColor HeaderBg => _isDarkTheme ? Dark.HeaderBg : Light.HeaderBg;
        public static MediaColor HeaderBorder => _isDarkTheme ? Dark.HeaderBorder : Light.HeaderBorder;

        #endregion

        #region Preference Management

        public static void LoadThemePreference()
        {
            try
            {
                string path = GetThemeFilePath();
                if (File.Exists(path))
                    _isDarkTheme = File.ReadAllText(path).Trim().ToLower() == "dark";
            }
            catch { }
        }

        private static void SaveThemePreference()
        {
            try
            {
                string path = GetThemeFilePath();
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, _isDarkTheme ? "dark" : "light");
            }
            catch { }
        }

        private static string GetThemeFilePath()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "TangentExporter", "Settings", THEME_FILE);
        }

        #endregion

        #region Theme Application

        public static void ApplyTheme(Window window)
        {
            if (window == null) return;

            try
            {
                // Reset visited elements tracking
                _visitedElements.Clear();
                
                window.Background = new SolidColorBrush(Background);
                window.Foreground = new SolidColorBrush(TextPrimary);

                ApplyToVisualTree(window);
                
                // Clear again after initial apply
                _visitedElements.Clear();

                // Re-apply after layout (deferred)
                window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,
                    new Action(() => 
                    {
                        try
                        {
                            _visitedElements.Clear();
                            ApplyToVisualTree(window);
                            _visitedElements.Clear();
                        }
                        catch { }
                    }));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error applying theme: {ex.Message}");
            }
        }

        public static void ToggleTheme(Window window)
        {
            try
            {
                IsDarkTheme = !IsDarkTheme;
                ApplyTheme(window);
            }
            catch { }
        }

        private static HashSet<int> _visitedElements = new HashSet<int>();
        
        private static void ApplyToVisualTree(DependencyObject parent)
        {
            if (parent == null) return;

            try
            {
                // Prevent infinite recursion by tracking visited elements
                int hash = parent.GetHashCode();
                if (_visitedElements.Contains(hash))
                    return;
                _visitedElements.Add(hash);
                
                // Limit recursion depth
                if (_visitedElements.Count > 5000)
                {
                    _visitedElements.Clear();
                    return;
                }
                
                ApplyToControl(parent);

                // Traverse visual tree only
                int count = VisualTreeHelper.GetChildrenCount(parent);
                for (int i = 0; i < count; i++)
                {
                    try
                    {
                        var child = VisualTreeHelper.GetChild(parent, i);
                        ApplyToVisualTree(child);
                    }
                    catch { continue; }
                }
            }
            catch { }
        }

        private static void ApplyToControl(DependencyObject element)
        {
            if (element == null) return;
            
            try
            {
                var textBrush = new SolidColorBrush(TextPrimary);
                var textSecondaryBrush = new SolidColorBrush(TextSecondary);
                var textMutedBrush = new SolidColorBrush(TextMuted);
                var bgBrush = new SolidColorBrush(Surface);
                var borderBrush = new SolidColorBrush(Border);
                var inputBgBrush = new SolidColorBrush(InputBg);

                if (element is TextBlock tb)
                {
                    // Keep status colors (green, red, orange)
                    if (tb.Foreground is SolidColorBrush scb)
                    {
                        var c = scb.Color;
                        var hex = c.ToString().ToUpper();
                        
                        // Keep success/error/warning colors
                        if (c == Colors.Green || c == Colors.Red || c == Colors.Orange ||
                            c == Light.Success || c == Dark.Success ||
                            c == Light.Error || c == Dark.Error ||
                            hex.Contains("107C10") || hex.Contains("D32F2F") || hex.Contains("FF9800"))
                            return;
                        
                        // Handle secondary text colors (grays)
                        if (hex.Contains("5F6368") || hex.Contains("80868B") || hex.Contains("666666") ||
                            hex.Contains("7F8C8D") || hex.Contains("95A5A6") || hex.Contains("2C3E50") ||
                            hex.Contains("555555") || hex.Contains("555"))
                        {
                            tb.Foreground = textSecondaryBrush;
                            return;
                        }
                        
                        // Handle muted text colors
                        if (hex.Contains("DADCE0") || hex.Contains("999") || hex.Contains("AAA") || hex.Contains("BBB"))
                        {
                            tb.Foreground = textMutedBrush;
                            return;
                        }
                    }
                    tb.Foreground = textBrush;
                }
                else if (element is Label lbl)
                {
                    if (lbl.Foreground is SolidColorBrush scb)
                    {
                        var hex = scb.Color.ToString().ToUpper();
                        if (hex.Contains("5F6368") || hex.Contains("80868B") || hex.Contains("666") ||
                            hex.Contains("7F8C8D") || hex.Contains("95A5A6") || hex.Contains("2C3E50") ||
                            hex.Contains("555"))
                        {
                            lbl.Foreground = textSecondaryBrush;
                            return;
                        }
                    }
                    lbl.Foreground = textBrush;
                }
                else if (element is TextBox txt)
                {
                    StyleTextBox(txt);
                }
                else if (element is ComboBox cmb)
                {
                    StyleComboBox(cmb);
                }
                else if (element is DataGrid dg)
                {
                    StyleDataGrid(dg);
                }
                else if (element is TabControl tc)
                {
                    StyleTabControl(tc);
                }
                else if (element is TabItem ti)
                {
                    StyleTabItem(ti);
                }
                else if (element is GroupBox grp)
                {
                    StyleGroupBox(grp);
                }
                else if (element is CheckBox chk)
                {
                    chk.Foreground = textBrush;
                }
                else if (element is RadioButton rb)
                {
                    rb.Foreground = textBrush;
                }
            else if (element is ListBox lb)
            {
                StyleListBox(lb);
            }
            else if (element is TreeView tv)
            {
                tv.Background = bgBrush;
                tv.Foreground = textBrush;
                tv.BorderBrush = borderBrush;
            }
            else if (element is Button btn)
            {
                StyleButton(btn);
            }
            else if (element is ScrollViewer sv)
            {
                // ScrollViewers inside tabs should use Surface color
                sv.Background = new SolidColorBrush(Surface);
            }
            else if (element is Border border)
            {
                StyleBorder(border);
            }
            else if (element is Grid grid)
            {
                StyleGrid(grid);
            }
            else if (element is StackPanel sp)
            {
                StylePanel(sp);
            }
            else if (element is DockPanel dp)
            {
                StylePanel(dp);
            }
            else if (element is WrapPanel wp)
            {
                StylePanel(wp);
            }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error applying control style: {ex.Message}");
            }
        }

        #endregion

        #region Control Styling

        private static void StyleTextBox(TextBox txt)
        {
            // Check for read-only style (lighter background)
            if (txt.IsReadOnly)
            {
                txt.Background = new SolidColorBrush(SurfaceHover);
            }
            else
            {
                txt.Background = new SolidColorBrush(InputBg);
            }
            txt.Foreground = new SolidColorBrush(TextPrimary);
            txt.BorderBrush = new SolidColorBrush(Border);
            txt.CaretBrush = new SolidColorBrush(TextPrimary);
            txt.SelectionBrush = new SolidColorBrush(Primary);
        }

        private static void StyleComboBox(ComboBox cmb)
        {
            var textBrush = new SolidColorBrush(TextPrimary);
            var bgBrush = new SolidColorBrush(InputBg);
            var dropdownBg = new SolidColorBrush(Surface);
            var borderBrush = new SolidColorBrush(Border);
            var hoverBrush = new SolidColorBrush(SurfaceHover);
            var selectionBrush = new SolidColorBrush(Selection);

            cmb.Background = bgBrush;
            cmb.Foreground = textBrush;
            cmb.BorderBrush = borderBrush;

            // Create comprehensive style for dropdown items
            var itemStyle = new Style(typeof(ComboBoxItem));
            itemStyle.Setters.Add(new Setter(ComboBoxItem.ForegroundProperty, textBrush));
            itemStyle.Setters.Add(new Setter(ComboBoxItem.BackgroundProperty, dropdownBg));
            itemStyle.Setters.Add(new Setter(ComboBoxItem.PaddingProperty, new Thickness(12, 8, 12, 8)));
            itemStyle.Setters.Add(new Setter(ComboBoxItem.BorderThicknessProperty, new Thickness(0)));
            itemStyle.Setters.Add(new Setter(ComboBoxItem.BorderBrushProperty, Brushes.Transparent));

            var hoverTrigger = new Trigger { Property = ComboBoxItem.IsMouseOverProperty, Value = true };
            hoverTrigger.Setters.Add(new Setter(ComboBoxItem.BackgroundProperty, hoverBrush));
            hoverTrigger.Setters.Add(new Setter(ComboBoxItem.ForegroundProperty, textBrush));
            itemStyle.Triggers.Add(hoverTrigger);

            var selectTrigger = new Trigger { Property = ComboBoxItem.IsSelectedProperty, Value = true };
            selectTrigger.Setters.Add(new Setter(ComboBoxItem.BackgroundProperty, selectionBrush));
            selectTrigger.Setters.Add(new Setter(ComboBoxItem.ForegroundProperty, textBrush));
            itemStyle.Triggers.Add(selectTrigger);

            var highlightTrigger = new Trigger { Property = ComboBoxItem.IsHighlightedProperty, Value = true };
            highlightTrigger.Setters.Add(new Setter(ComboBoxItem.BackgroundProperty, hoverBrush));
            highlightTrigger.Setters.Add(new Setter(ComboBoxItem.ForegroundProperty, textBrush));
            itemStyle.Triggers.Add(highlightTrigger);

            cmb.ItemContainerStyle = itemStyle;

            // Style existing items
            foreach (var item in cmb.Items)
            {
                if (item is ComboBoxItem cbi)
                {
                    cbi.Foreground = textBrush;
                    cbi.Background = dropdownBg;
                }
            }

            // Try to style the popup
            cmb.ApplyTemplate();
            try
            {
                if (cmb.Template?.FindName("PART_Popup", cmb) is Popup popup)
                {
                    if (popup.Child is Border popupBorder)
                    {
                        popupBorder.Background = dropdownBg;
                        popupBorder.BorderBrush = borderBrush;
                    }
                }
                
                // Style the toggle button area
                if (cmb.Template?.FindName("toggleButton", cmb) is ToggleButton toggleBtn)
                {
                    toggleBtn.Background = bgBrush;
                    toggleBtn.Foreground = textBrush;
                }
            }
            catch { }

            // Force update of items host
            cmb.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() =>
            {
                try
                {
                    var itemsPresenter = FindVisualChild<ItemsPresenter>(cmb);
                    if (itemsPresenter != null)
                    {
                        var stackPanel = FindVisualChild<StackPanel>(itemsPresenter);
                        if (stackPanel != null)
                        {
                            stackPanel.Background = dropdownBg;
                        }
                    }
                }
                catch { }
            }));
        }

        private static T FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T found)
                    return found;
                var result = FindVisualChild<T>(child);
                if (result != null)
                    return result;
            }
            return null;
        }

        private static void StyleDataGrid(DataGrid dg)
        {
            var textBrush = new SolidColorBrush(TextPrimary);
            var bgBrush = new SolidColorBrush(Surface);
            var altBrush = new SolidColorBrush(GridAlt);
            var headerBrush = new SolidColorBrush(GridHeader);
            var borderBrush = new SolidColorBrush(Border);
            var hoverBrush = new SolidColorBrush(GridRowHover);
            var selectionBrush = new SolidColorBrush(Selection);

            dg.Background = bgBrush;
            dg.Foreground = textBrush;
            dg.RowBackground = bgBrush;
            dg.AlternatingRowBackground = altBrush;
            dg.BorderBrush = borderBrush;
            dg.HorizontalGridLinesBrush = new SolidColorBrush(BorderLight);
            dg.VerticalGridLinesBrush = new SolidColorBrush(BorderLight);
            dg.GridLinesVisibility = DataGridGridLinesVisibility.Horizontal;

            // Column header style
            var headerStyle = new Style(typeof(DataGridColumnHeader));
            headerStyle.Setters.Add(new Setter(DataGridColumnHeader.BackgroundProperty, headerBrush));
            headerStyle.Setters.Add(new Setter(DataGridColumnHeader.ForegroundProperty, textBrush));
            headerStyle.Setters.Add(new Setter(DataGridColumnHeader.BorderBrushProperty, borderBrush));
            headerStyle.Setters.Add(new Setter(DataGridColumnHeader.BorderThicknessProperty, new Thickness(0, 0, 0, 1)));
            headerStyle.Setters.Add(new Setter(DataGridColumnHeader.PaddingProperty, new Thickness(12, 10, 12, 10)));
            headerStyle.Setters.Add(new Setter(DataGridColumnHeader.FontWeightProperty, FontWeights.SemiBold));
            headerStyle.Setters.Add(new Setter(DataGridColumnHeader.FontSizeProperty, 12.0));
            dg.ColumnHeaderStyle = headerStyle;

            // Cell style
            var cellStyle = new Style(typeof(DataGridCell));
            cellStyle.Setters.Add(new Setter(DataGridCell.ForegroundProperty, textBrush));
            cellStyle.Setters.Add(new Setter(DataGridCell.BackgroundProperty, Brushes.Transparent));
            cellStyle.Setters.Add(new Setter(DataGridCell.BorderThicknessProperty, new Thickness(0)));
            cellStyle.Setters.Add(new Setter(DataGridCell.PaddingProperty, new Thickness(12, 8, 12, 8)));
            cellStyle.Setters.Add(new Setter(DataGridCell.FocusVisualStyleProperty, null));

            var cellSelectTrigger = new Trigger { Property = DataGridCell.IsSelectedProperty, Value = true };
            cellSelectTrigger.Setters.Add(new Setter(DataGridCell.BackgroundProperty, selectionBrush));
            cellSelectTrigger.Setters.Add(new Setter(DataGridCell.ForegroundProperty, textBrush));
            cellStyle.Triggers.Add(cellSelectTrigger);
            dg.CellStyle = cellStyle;

            // Row style
            var rowStyle = new Style(typeof(DataGridRow));
            rowStyle.Setters.Add(new Setter(DataGridRow.ForegroundProperty, textBrush));

            var rowHoverTrigger = new Trigger { Property = DataGridRow.IsMouseOverProperty, Value = true };
            rowHoverTrigger.Setters.Add(new Setter(DataGridRow.BackgroundProperty, hoverBrush));
            rowStyle.Triggers.Add(rowHoverTrigger);

            var rowSelectTrigger = new Trigger { Property = DataGridRow.IsSelectedProperty, Value = true };
            rowSelectTrigger.Setters.Add(new Setter(DataGridRow.BackgroundProperty, selectionBrush));
            rowSelectTrigger.Setters.Add(new Setter(DataGridRow.ForegroundProperty, textBrush));
            rowStyle.Triggers.Add(rowSelectTrigger);

            dg.RowStyle = rowStyle;

            // Row header style
            var rowHeaderStyle = new Style(typeof(DataGridRowHeader));
            rowHeaderStyle.Setters.Add(new Setter(DataGridRowHeader.BackgroundProperty, headerBrush));
            rowHeaderStyle.Setters.Add(new Setter(DataGridRowHeader.BorderBrushProperty, borderBrush));
            rowHeaderStyle.Setters.Add(new Setter(DataGridRowHeader.WidthProperty, 0.0));
            dg.RowHeaderStyle = rowHeaderStyle;
        }

        private static void StyleTabControl(TabControl tc)
        {
            tc.Background = new SolidColorBrush(Background);
            tc.BorderBrush = new SolidColorBrush(Border);
            
            // Style the content area
            tc.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() =>
            {
                try
                {
                    // Find and style the content presenter area
                    var contentPanel = FindVisualChild<ContentPresenter>(tc);
                    if (contentPanel != null)
                    {
                        var parent = VisualTreeHelper.GetParent(contentPanel);
                        if (parent is Border contentBorder)
                        {
                            contentBorder.Background = new SolidColorBrush(Surface);
                        }
                    }
                }
                catch { }
            }));
        }

        private static void StyleTabItem(TabItem ti)
        {
            var textBrush = new SolidColorBrush(TextPrimary);
            var selectedBg = new SolidColorBrush(Surface);
            var unselectedBg = new SolidColorBrush(ButtonBg);
            
            ti.Foreground = textBrush;
            ti.Background = ti.IsSelected ? selectedBg : unselectedBg;
            ti.BorderBrush = new SolidColorBrush(Border);
        }

        private static void StyleGroupBox(GroupBox grp)
        {
            grp.Foreground = new SolidColorBrush(TextPrimary);
            grp.BorderBrush = new SolidColorBrush(Border);
            grp.Background = new SolidColorBrush(Surface);
        }

        private static void StyleListBox(ListBox lb)
        {
            var textBrush = new SolidColorBrush(TextPrimary);
            var bgBrush = new SolidColorBrush(Surface);
            var hoverBrush = new SolidColorBrush(SurfaceHover);
            var selectionBrush = new SolidColorBrush(Selection);

            lb.Background = bgBrush;
            lb.Foreground = textBrush;
            lb.BorderBrush = new SolidColorBrush(Border);

            var itemStyle = new Style(typeof(ListBoxItem));
            itemStyle.Setters.Add(new Setter(ListBoxItem.ForegroundProperty, textBrush));
            itemStyle.Setters.Add(new Setter(ListBoxItem.BackgroundProperty, bgBrush));
            itemStyle.Setters.Add(new Setter(ListBoxItem.PaddingProperty, new Thickness(12, 8, 12, 8)));

            var hoverTrigger = new Trigger { Property = ListBoxItem.IsMouseOverProperty, Value = true };
            hoverTrigger.Setters.Add(new Setter(ListBoxItem.BackgroundProperty, hoverBrush));
            itemStyle.Triggers.Add(hoverTrigger);

            var selectTrigger = new Trigger { Property = ListBoxItem.IsSelectedProperty, Value = true };
            selectTrigger.Setters.Add(new Setter(ListBoxItem.BackgroundProperty, selectionBrush));
            itemStyle.Triggers.Add(selectTrigger);

            lb.ItemContainerStyle = itemStyle;
        }

        private static void StyleButton(Button btn)
        {
            // Skip primary/accent buttons
            if (btn.Background is SolidColorBrush scb)
            {
                string hex = scb.Color.ToString();
                // Skip blue, green, or other accent colors
                if (hex.Contains("1A73E8") || hex.Contains("58A6FF") || 
                    hex.Contains("0078D4") || hex.Contains("217346") ||
                    hex.Contains("34A853") || hex.Contains("3FB950") ||
                    hex.Contains("005A9E") || hex.Contains("1D6340"))
                    return;
            }

            btn.Background = new SolidColorBrush(ButtonBg);
            btn.Foreground = new SolidColorBrush(TextPrimary);
            btn.BorderBrush = new SolidColorBrush(Border);
        }

        private static void StyleBorder(Border border)
        {
            if (border.Background is SolidColorBrush bb)
            {
                var c = bb.Color;
                var hex = c.ToString().ToUpper();
                
                // Check for light theme backgrounds that should be converted
                if (c == Colors.White || 
                    c == Light.Surface || c == Light.Background || c == Light.Card ||
                    c == Dark.Surface || c == Dark.Background || c == Dark.Card ||
                    hex.Contains("F8F9FA") || hex.Contains("F1F3F4") || hex.Contains("F9F9F9") ||
                    hex.Contains("FFFFFF") || hex.Contains("FAFBFC") || hex.Contains("F5F5F5") ||
                    hex.Contains("E8EAED") || hex.Contains("E0E0E0") || hex.Contains("EEEEEE") ||
                    hex.Contains("F0F0F0") || hex.Contains("E6E6E6"))
                {
                    border.Background = new SolidColorBrush(Surface);
                }
            }
            
            // Also update border brush if needed
            if (border.BorderBrush is SolidColorBrush borderBrush)
            {
                var c = borderBrush.Color;
                var hex = c.ToString().ToUpper();
                if (hex.Contains("DADCE0") || hex.Contains("E8EAED") || hex.Contains("E0E0E0") ||
                    hex.Contains("D0D0D0") || hex.Contains("CCCCCC") || hex.Contains("C0C0C0"))
                {
                    border.BorderBrush = new SolidColorBrush(Border);
                }
            }
        }

        private static void StyleGrid(Grid grid)
        {
            // In dark theme, set background for grids that have light or no background
            if (grid.Background == null || grid.Background == Brushes.Transparent)
            {
                // Only set background for grids with margin (likely content containers)
                if (grid.Margin.Left > 0 || grid.Margin.Top > 0 || grid.Margin.Right > 0 || grid.Margin.Bottom > 0)
                {
                    grid.Background = new SolidColorBrush(Surface);
                }
            }
            else if (grid.Background is SolidColorBrush gb)
            {
                var c = gb.Color;
                var hex = c.ToString().ToUpper();
                if (c == Colors.White || c == Light.Background || c == Dark.Background ||
                    c == Colors.Transparent ||
                    hex.Contains("F8F9FA") || hex.Contains("FFFFFF") || hex.Contains("F1F3F4") ||
                    hex.Contains("F9F9F9") || hex.Contains("F5F5F5") || hex.Contains("FAFAFA"))
                {
                    grid.Background = new SolidColorBrush(Surface);
                }
            }
        }

        private static void StylePanel(Panel panel)
        {
            if (panel.Background == null || panel.Background == Brushes.Transparent)
            {
                // Don't set background for panels without margin (structural panels)
                return;
            }
            
            if (panel.Background is SolidColorBrush pb)
            {
                var c = pb.Color;
                var hex = c.ToString().ToUpper();
                if (c == Colors.White || c == Light.Background || c == Dark.Background ||
                    hex.Contains("F8F9FA") || hex.Contains("FFFFFF") || hex.Contains("F1F3F4") ||
                    hex.Contains("F9F9F9") || hex.Contains("F5F5F5") || hex.Contains("FAFAFA") ||
                    hex.Contains("E8EAED") || hex.Contains("F0F0F0") || hex.Contains("E6E6E6"))
                {
                    panel.Background = new SolidColorBrush(Surface);
                }
            }
        }

        #endregion

        #region Helper Methods

        public static Brush GetBrush(string type)
        {
            switch (type.ToLower())
            {
                case "background": return new SolidColorBrush(Background);
                case "surface": return new SolidColorBrush(Surface);
                case "text": return new SolidColorBrush(TextPrimary);
                case "border": return new SolidColorBrush(Border);
                case "primary": return new SolidColorBrush(Primary);
                case "accent": return new SolidColorBrush(Primary);
                default: return Brushes.Transparent;
            }
        }

        public static MediaColor GetColor(string type)
        {
            switch (type.ToLower())
            {
                case "background": return Background;
                case "surface": return Surface;
                case "text": return TextPrimary;
                case "border": return Border;
                case "primary": return Primary;
                case "accent": return Primary;
                default: return Colors.Transparent;
            }
        }

        #endregion
    }
}
