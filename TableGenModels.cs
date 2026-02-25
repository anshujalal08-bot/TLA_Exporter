using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows.Media;

namespace PdfExporter.TableGen
{
    #region Enumerations

    public enum SourceTypes
    {
        LocalFile = 0,
        GoogleDrive = 1,
        OneDrive = 2
    }

    public enum ImportTypes
    {
        Excel = 0,
        CSV = 1,
        NamedRange = 2,
        Table = 3,
        Selection = 4
    }

    public enum RangeTypes
    {
        NamedRange = 0,
        Table = 1,
        WholeSheet = 2,
        Selection = 3
    }

    public enum ViewTypes
    {
        ScheduleView = 0,
        LegendView = 1,
        DraftingView = 2
    }

    public enum BorderLineStyles
    {
        None = 0,
        Thin = 1,
        Medium = 2,
        Thick = 3,
        Dashed = 4,
        Dotted = 5,
        Double = 6
    }

    public enum InputTypes
    {
        TextCell = 1,
        BorderLine = 2
    }

    public enum HorizontalAlignment
    {
        Left,
        Center,
        Right,
        General
    }

    public enum VerticalAlignment
    {
        Top,
        Middle,
        Bottom
    }

    #endregion

    #region Data Models

    /// <summary>
    /// Represents an Excel file selection for table generation (SelectedExcel in DiRoots)
    /// </summary>
    public class TableGenItem : INotifyPropertyChanged
    {
        private bool _isSelected;
        private string _viewName;
        private string _filePath;
        private string _fileName;
        private string _worksheetName;
        private string _regionName;
        private string _rangeAddress;
        private SourceTypes _sourceType;
        private ImportTypes _importType;
        private RangeTypes _rangeType;
        private ViewTypes _viewType;
        private int _numberOfCopies;
        private double _viewScale;
        private bool _hasError;
        private string _errorMessage;
        private DateTime _lastModified;
        private bool _autoSync;
        private bool _needsUpdate;

        // Positioning (in inches)
        private double _positionX;
        private double _positionY;

        // Visual Settings
        private bool _showBorders = true;
        private bool _showHeaders = true;
        private bool _showBackground = true;
        private BorderLineStyles _borderStyle = BorderLineStyles.Thin;
        private Color _headerBackgroundColor;
        private Color _headerTextColor;

        // Revit References
        private int _viewId;
        private List<int> _elementIds = new List<int>();

        public long Id { get; set; }
        public string UniqueId { get; set; }

        public bool IsSelected
        {
            get => _isSelected;
            set { _isSelected = value; OnPropertyChanged(nameof(IsSelected)); }
        }

        public string ViewName
        {
            get => _viewName;
            set { _viewName = value; OnPropertyChanged(nameof(ViewName)); }
        }

        public string FilePath
        {
            get => _filePath;
            set
            {
                _filePath = value;
                _fileName = string.IsNullOrEmpty(value) ? "" : System.IO.Path.GetFileName(value);
                OnPropertyChanged(nameof(FilePath));
                OnPropertyChanged(nameof(FileName));
            }
        }

        public string FileName
        {
            get => _fileName;
            set { _fileName = value; OnPropertyChanged(nameof(FileName)); }
        }

        public string WorksheetName
        {
            get => _worksheetName;
            set { _worksheetName = value; OnPropertyChanged(nameof(WorksheetName)); }
        }

        public string RegionName
        {
            get => _regionName;
            set { _regionName = value; OnPropertyChanged(nameof(RegionName)); }
        }

        public string RangeAddress
        {
            get => _rangeAddress;
            set { _rangeAddress = value; OnPropertyChanged(nameof(RangeAddress)); }
        }

        public SourceTypes SourceType
        {
            get => _sourceType;
            set { _sourceType = value; OnPropertyChanged(nameof(SourceType)); }
        }

        public ImportTypes ImportType
        {
            get => _importType;
            set { _importType = value; OnPropertyChanged(nameof(ImportType)); }
        }

        public RangeTypes RangeType
        {
            get => _rangeType;
            set { _rangeType = value; OnPropertyChanged(nameof(RangeType)); }
        }

        public ViewTypes ViewType
        {
            get => _viewType;
            set { _viewType = value; OnPropertyChanged(nameof(ViewType)); }
        }

        public int NumberOfCopies
        {
            get => _numberOfCopies;
            set { _numberOfCopies = Math.Max(1, value); OnPropertyChanged(nameof(NumberOfCopies)); }
        }

        public double ViewScale
        {
            get => _viewScale;
            set { _viewScale = Math.Max(1, value); OnPropertyChanged(nameof(ViewScale)); }
        }

        public bool HasError
        {
            get => _hasError;
            set { _hasError = value; OnPropertyChanged(nameof(HasError)); }
        }

        public string ErrorMessage
        {
            get => _errorMessage;
            set { _errorMessage = value; OnPropertyChanged(nameof(ErrorMessage)); }
        }

        public DateTime LastModified
        {
            get => _lastModified;
            set { _lastModified = value; OnPropertyChanged(nameof(LastModified)); }
        }

        public bool AutoSync
        {
            get => _autoSync;
            set { _autoSync = value; OnPropertyChanged(nameof(AutoSync)); }
        }

        public bool NeedsUpdate
        {
            get => _needsUpdate;
            set { _needsUpdate = value; OnPropertyChanged(nameof(NeedsUpdate)); }
        }

        public double PositionX
        {
            get => _positionX;
            set { _positionX = value; OnPropertyChanged(nameof(PositionX)); }
        }

        public double PositionY
        {
            get => _positionY;
            set { _positionY = value; OnPropertyChanged(nameof(PositionY)); }
        }

        public bool ShowBorders
        {
            get => _showBorders;
            set { _showBorders = value; OnPropertyChanged(nameof(ShowBorders)); }
        }

        public bool ShowHeaders
        {
            get => _showHeaders;
            set { _showHeaders = value; OnPropertyChanged(nameof(ShowHeaders)); }
        }

        public bool ShowBackground
        {
            get => _showBackground;
            set { _showBackground = value; OnPropertyChanged(nameof(ShowBackground)); }
        }

        public BorderLineStyles BorderStyle
        {
            get => _borderStyle;
            set { _borderStyle = value; OnPropertyChanged(nameof(BorderStyle)); }
        }

        public Color HeaderBackgroundColor
        {
            get => _headerBackgroundColor;
            set { _headerBackgroundColor = value; OnPropertyChanged(nameof(HeaderBackgroundColor)); }
        }

        public Color HeaderTextColor
        {
            get => _headerTextColor;
            set { _headerTextColor = value; OnPropertyChanged(nameof(HeaderTextColor)); }
        }

        public int ViewId
        {
            get => _viewId;
            set { _viewId = value; OnPropertyChanged(nameof(ViewId)); }
        }

        public List<int> ElementIds
        {
            get => _elementIds;
            set { _elementIds = value ?? new List<int>(); OnPropertyChanged(nameof(ElementIds)); }
        }

        public TableGenItem()
        {
            UniqueId = Guid.NewGuid().ToString();
            NumberOfCopies = 1;
            ViewScale = 1;
            SourceType = SourceTypes.LocalFile;
            ImportType = ImportTypes.Table;
            RangeType = RangeTypes.Table;
            ViewType = ViewTypes.LegendView;
            ShowBorders = true;
            ShowHeaders = true;
            ShowBackground = true;
            BorderStyle = BorderLineStyles.Thin;
        }

        public event PropertyChangedEventHandler PropertyChanged;
        protected void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }

    /// <summary>
    /// Information about a named range or table in Excel
    /// </summary>
    public class NamedRangeInfo
    {
        public string Name { get; set; }
        public string SheetName { get; set; }
        public string Address { get; set; }
        public int StartRow { get; set; }
        public int EndRow { get; set; }
        public int StartColumn { get; set; }
        public int EndColumn { get; set; }
        public RangeTypes RangeType { get; set; }
        public List<List<CellData>> Cells { get; set; }
        
        // Column and row dimensions from Excel (in pixels at 96 DPI)
        public List<double> ColumnWidths { get; set; }
        public List<double> RowHeights { get; set; }
        
        // Print Area settings from Excel
        public bool HasPrintArea { get; set; }
        public int PrintAreaStartRow { get; set; }
        public int PrintAreaEndRow { get; set; }
        public int PrintAreaStartCol { get; set; }
        public int PrintAreaEndCol { get; set; }
        
        // Source file path for image extraction
        public string SourceFilePath { get; set; }

        public int RowCount => EndRow - StartRow + 1;
        public int ColumnCount => EndColumn - StartColumn + 1;

        public NamedRangeInfo()
        {
            Cells = new List<List<CellData>>();
            ColumnWidths = new List<double>();
            RowHeights = new List<double>();
        }
    }

    /// <summary>
    /// Worksheet information with named ranges and tables
    /// </summary>
    public class WorksheetInfo
    {
        public string Name { get; set; }
        public List<NamedRangeInfo> NamedRanges { get; set; }
        public List<NamedRangeInfo> Tables { get; set; }

        public WorksheetInfo()
        {
            NamedRanges = new List<NamedRangeInfo>();
            Tables = new List<NamedRangeInfo>();
        }
    }

    /// <summary>
    /// Border information for a cell edge
    /// </summary>
    public class BorderInfo
    {
        public BorderLineStyles Style { get; set; } = BorderLineStyles.None;
        public Color Color { get; set; } = Colors.Black;
        public double Weight { get; set; } = 1.0;
    }

    /// <summary>
    /// Individual cell data from Excel (matches DiRoots CellData)
    /// </summary>
    public class CellData
    {
        // Position (Excel coordinates, 1-indexed)
        public int Row { get; set; }
        public int Column { get; set; }
        
        // Content
        public string Value { get; set; }
        public string Formula { get; set; }
        public string DisplayText { get; set; }

        // Dimensions (in pixels at 96 DPI)
        public double ColumnWidth { get; set; }
        public double RowHeight { get; set; }

        // Text Formatting
        public string FontName { get; set; }
        public double FontSize { get; set; }
        public bool IsBold { get; set; }
        public bool IsItalic { get; set; }
        public bool IsUnderline { get; set; }
        public HorizontalAlignment HAlign { get; set; }
        public VerticalAlignment VAlign { get; set; }
        
        // Alias for alignment (used by VisualSchedule)
        public HorizontalAlignment HorizontalAlignment => HAlign;

        // Colors
        public Color BackgroundColor { get; set; }
        public Color TextColor { get; set; }
        public bool HasBackground { get; set; }
        
        // Image support
        public bool HasImage { get; set; }
        public byte[] ImageData { get; set; }
        public string ImagePath { get; set; }

        // Borders (per edge)
        public BorderInfo TopBorder { get; set; }
        public BorderInfo RightBorder { get; set; }
        public BorderInfo BottomBorder { get; set; }
        public BorderInfo LeftBorder { get; set; }

        // Merge Info
        public bool IsMerged { get; set; }
        public int MergeRowSpan { get; set; } = 1;
        public int MergeColSpan { get; set; } = 1;

        public CellData()
        {
            FontSize = 10;
            FontName = "Arial";
            TextColor = Colors.Black;
            BackgroundColor = Colors.Transparent;
            HAlign = HorizontalAlignment.General;
            VAlign = VerticalAlignment.Middle;
            ColumnWidth = 64; // Default Excel column width in pixels
            RowHeight = 20;   // Default Excel row height in pixels
        }
    }

    /// <summary>
    /// Drawing command for creating Revit elements (CellInfo in DiRoots)
    /// Position and Size are in INCHES (converted to feet for Revit)
    /// </summary>
    public class CellInfo
    {
        // Command Type
        public InputTypes InputType { get; set; }

        // Position and Size (in inches)
        public double X { get; set; }
        public double Y { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }

        // Text Cell Properties
        public string TextContent { get; set; }
        public Color BackgroundColor { get; set; }
        public Color TextColor { get; set; }
        public double FontSize { get; set; }
        public bool IsBold { get; set; }
        public bool IsItalic { get; set; }
        public bool ShowBackground { get; set; }
        public HorizontalAlignment HAlign { get; set; }

        // Border Line Properties
        public double StartX { get; set; }
        public double StartY { get; set; }
        public double EndX { get; set; }
        public double EndY { get; set; }
        public BorderLineStyles BorderLineStyle { get; set; }
        public Color BorderColor { get; set; }

        public CellInfo()
        {
            TextColor = Colors.Black;
            BackgroundColor = Colors.Transparent;
            BorderColor = Colors.Black;
            FontSize = 10;
            HAlign = HorizontalAlignment.Center;
        }
    }

    /// <summary>
    /// Settings for table generation
    /// </summary>
    public class TableSettings
    {
        public bool ShowBorders { get; set; } = true;
        public bool ShowCellBackgrounds { get; set; } = true;
        public bool BoldHeaders { get; set; } = true;
        public BorderLineStyles BorderStyle { get; set; } = BorderLineStyles.Thin;
        public Color BorderColor { get; set; } = Colors.Black;
        public Color HeaderBackgroundColor { get; set; } = Colors.Transparent;
        public Color HeaderTextColor { get; set; } = Colors.Black;
    }

    /// <summary>
    /// Result of table creation operation
    /// </summary>
    public class TableCreationResult
    {
        public bool Success { get; set; }
        public string ErrorMessage { get; set; }
        public List<int> CreatedElementIds { get; set; } = new List<int>();
    }

    #endregion
}
