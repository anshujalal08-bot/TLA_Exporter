using Autodesk.Revit.DB;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace PdfExporter.UI.Models
{
    /// <summary>
    /// Data model for composer rows stored in profiles
    /// </summary>
    public class ComposerRowData
    {
        public string DisplayName { get; set; }
        public string ParameterName { get; set; }
        public string Token { get; set; }
        public string Prefix { get; set; }
        public string Suffix { get; set; }
        public string Separator { get; set; }
    }

    /// <summary>
    /// Data model for sheet rows in the main grid
    /// </summary>
    public class SheetRowData : INotifyPropertyChanged
    {
        private bool _isSelected;
        private string _previewName;
        private string _seriesFolder;

        public ElementId Id { get; set; }
        public string SheetNumber { get; set; }
        public string SheetName { get; set; }
        public string Size { get; set; }
        
        public string SeriesFolder
        {
            get => _seriesFolder;
            set
            {
                if (_seriesFolder != value)
                {
                    _seriesFolder = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected != value)
                {
                    _isSelected = value;
                    OnPropertyChanged();
                }
            }
        }

        public string PreviewName
        {
            get => _previewName;
            set
            {
                if (_previewName != value)
                {
                    _previewName = value;
                    OnPropertyChanged();
                }
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string name = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    /// <summary>
    /// Data model for view rows in the views grid
    /// </summary>
    public class ViewRowData : INotifyPropertyChanged
    {
        private bool _isSelected;
        private string _previewName;

        public ElementId Id { get; set; }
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
                if (_isSelected != value)
                {
                    _isSelected = value;
                    OnPropertyChanged();
                }
            }
        }

        public string PreviewName
        {
            get => _previewName;
            set
            {
                if (_previewName != value)
                {
                    _previewName = value;
                    OnPropertyChanged();
                }
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string name = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    /// <summary>
    /// Data model for export list items
    /// </summary>
    public class ExportListItem
    {
        public int Index { get; set; }
        public string SheetNumber { get; set; }
        public string SheetName { get; set; }
        public string OutputFileName { get; set; }
    }

    /// <summary>
    /// Sheet selection memory
    /// </summary>
    public static class SheetSelectionMemory
    {
        private static HashSet<string> _selectedSheetNumbers = new HashSet<string>();

        public static void SaveSelection(IEnumerable<string> sheetNumbers)
        {
            _selectedSheetNumbers.Clear();
            foreach (var num in sheetNumbers)
                _selectedSheetNumbers.Add(num);
        }

        public static bool IsSelected(string sheetNumber)
        {
            return _selectedSheetNumbers.Contains(sheetNumber);
        }

        public static void Clear()
        {
            _selectedSheetNumbers.Clear();
        }
    }
    
    /// <summary>
    /// View selection memory
    /// </summary>
    public static class ViewSelectionMemory
    {
        private static HashSet<string> _selectedViewNames = new HashSet<string>();

        public static void SaveSelection(IEnumerable<string> viewNames)
        {
            _selectedViewNames.Clear();
            foreach (var name in viewNames)
                _selectedViewNames.Add(name);
        }

        public static bool IsSelected(string viewName)
        {
            return _selectedViewNames.Contains(viewName);
        }

        public static void Clear()
        {
            _selectedViewNames.Clear();
        }
    }
}