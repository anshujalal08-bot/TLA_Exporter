using Autodesk.Revit.DB;

namespace PdfExporter.UI
{
    // PDF export settings
    public sealed class PdfExportSettings
    {
        // Paper Placement
        public enum PaperPlacementType { Center, OffsetFromCorner }
        public PaperPlacementType PaperPlacement { get; set; } = PaperPlacementType.Center;
        public double OffsetX { get; set; } = 0.0; // mm
        public double OffsetY { get; set; } = 0.0; // mm

        // Hidden Line Views
        public enum HiddenLineProcessing { Vector, Raster }
        public HiddenLineProcessing HiddenLineMode { get; set; } = HiddenLineProcessing.Vector;

        // Appearance
        public enum RasterQualityType { Low, Medium, High }
        public RasterQualityType RasterQuality { get; set; } = RasterQualityType.High;

        public enum ColorType { Color, Grayscale, BlackAndWhite }
        public ColorType Colors { get; set; } = ColorType.Color;

        // Zoom
        public enum ZoomType { FitToPage, Zoom }
        public ZoomType ZoomMode { get; set; } = ZoomType.FitToPage;
        public int ZoomPercentage { get; set; } = 100; // 1-1000

        // Options
        public bool ViewLinksInBlue { get; set; } = false;
        public bool HideReferencePlanes { get; set; } = true;
        public bool HideUnreferencedViewTags { get; set; } = true;
        public bool HideScopeBoxes { get; set; } = false;
        public bool HideCropBoundaries { get; set; } = false;
        public bool ReplaceHalftoneWithThinLines { get; set; } = false;
        public bool MaskCoincidentLines { get; set; } = false;

        // File mode
        public bool CombineFiles { get; set; } = false;

        // Backward compatibility properties (used in window)
        public bool PlacementCenter
        {
            get => PaperPlacement == PaperPlacementType.Center;
            set => PaperPlacement = value ? PaperPlacementType.Center : PaperPlacementType.OffsetFromCorner;
        }

        public bool UseVectorProcessing
        {
            get => HiddenLineMode == HiddenLineProcessing.Vector;
            set => HiddenLineMode = value ? HiddenLineProcessing.Vector : HiddenLineProcessing.Raster;
        }

        public int RasterQualityIndex
        {
            get => (int)RasterQuality;
            set => RasterQuality = (RasterQualityType)value;
        }

        public int ColorMode
        {
            get => (int)Colors;
            set => Colors = (ColorType)value;
        }

        public bool FitToPage
        {
            get => ZoomMode == ZoomType.FitToPage;
            set => ZoomMode = value ? ZoomType.FitToPage : ZoomType.Zoom;
        }

        public void Validate()
        {
            if (ZoomPercentage < 1) ZoomPercentage = 1;
            if (ZoomPercentage > 1000) ZoomPercentage = 1000;

            if (double.IsNaN(OffsetX) || double.IsInfinity(OffsetX)) OffsetX = 0;
            if (double.IsNaN(OffsetY) || double.IsInfinity(OffsetY)) OffsetY = 0;
        }
    }

    // DWG export settings
    public sealed class DwgExportSettings
    {
        public string ExportSetupName { get; set; } = "<in-session export setup>";
        public bool ExportViewsAndLinksAsXrefs { get; set; } = true;
        public bool BindImagesAsOle { get; set; } = false;
        public bool CleanPcpFiles { get; set; } = true;

        // Backward compatibility properties
        public bool ExportAsXrefs
        {
            get => ExportViewsAndLinksAsXrefs;
            set => ExportViewsAndLinksAsXrefs = value;
        }

        public bool BindImagesAsOLE
        {
            get => BindImagesAsOle;
            set => BindImagesAsOle = value;
        }
    }

    // NWC export settings
    public sealed class NwcExportSettings
    {
        public bool ConvertLinkedCAD { get; set; } = true;
        public bool ConvertLights { get; set; } = false;
        public double FacetingFactor { get; set; } = 1.0;
        public bool ConvertConstructionParts { get; set; } = false;
        public bool ConvertElementIds { get; set; } = true;

        public enum ElementParameterMode { All, Element, None }
        public ElementParameterMode ConvertElementParameters { get; set; } = ElementParameterMode.All;

        public bool ConvertElementProperties { get; set; } = true;
        public bool ConvertLinkedFiles { get; set; } = true;
        public bool ConvertRoomAsAttribute { get; set; } = true;
        public bool ConvertURLs { get; set; } = false;

        public enum CoordinateMode { Shared, Internal }
        public CoordinateMode Coordinates { get; set; } = CoordinateMode.Shared;

        public bool DivideFileIntoLevels { get; set; } = false;
        public bool ExportRoomGeometry { get; set; } = false;
        public bool TryAndFindMissingMaterials { get; set; } = true;

        // Backward compatibility properties
        public int ElementParametersMode
        {
            get => (int)ConvertElementParameters;
            set => ConvertElementParameters = (ElementParameterMode)value;
        }

        public int CoordinatesMode
        {
            get => (int)Coordinates;
            set => Coordinates = (CoordinateMode)value;
        }

        public bool FindMissingMaterials
        {
            get => TryAndFindMissingMaterials;
            set => TryAndFindMissingMaterials = value;
        }
    }

    // IFC export settings
    public sealed class IfcExportSettings
    {
        public enum IfcVersion { IFC2x3, IFC4 }
        public IfcVersion Version { get; set; } = IfcVersion.IFC4;

        public enum SpaceBoundaryLevel { None, FirstLevel, SecondLevel }
        public SpaceBoundaryLevel SpaceBoundaries { get; set; } = SpaceBoundaryLevel.None;

        public bool SplitWallsAndColumns { get; set; } = false;
        public bool IncludeIfcSiteElevation { get; set; } = false;
        public bool Use2DRoomBoundariesForVolume { get; set; } = false;
        public bool UseFamilyAndTypeNameForReference { get; set; } = false;
        public bool ExportPartsAsBuildingElements { get; set; } = false;
        public bool UseActiveViewGeometry { get; set; } = false;
        public bool ExportSpecificSchedules { get; set; } = false;
        public bool ExportLinkedFiles { get; set; } = false;
        public bool IncludeRoomsInView { get; set; } = false;
        public bool ExportBoundingBox { get; set; } = false;
        public bool ExportSolidModelRep { get; set; } = false;
        public bool ExportSchedulesAsPsets { get; set; } = false;
        public bool ExportUserDefinedPsets { get; set; } = false;
        public bool ExportMaterialPsets { get; set; } = false;
        public bool ExportBaseQuantities { get; set; } = false;
        public bool UseTypeNameOnlyForIfcType { get; set; } = false;
        public bool UseVisibleRevitNameAsEntityName { get; set; } = false;

        // NEW: optional JSON setup file path for IFC exporter
        // (This will be passed to IFCExportOptions via reflection if supported.)
        public string JsonConfigPath { get; set; } = string.Empty;

        // Backward compatibility properties
        public string IfcVersionString
        {
            get => Version.ToString();
            set => Version = value == "IFC2x3" ? IfcVersion.IFC2x3 : IfcVersion.IFC4;
        }

        public int SpaceBoundariesIndex
        {
            get => (int)SpaceBoundaries;
            set => SpaceBoundaries = (SpaceBoundaryLevel)value;
        }

        public bool SplitWallsByLevel
        {
            get => SplitWallsAndColumns;
            set => SplitWallsAndColumns = value;
        }

        public bool IncludeSiteElevation
        {
            get => IncludeIfcSiteElevation;
            set => IncludeIfcSiteElevation = value;
        }

        public bool Use2DRoomBoundaries
        {
            get => Use2DRoomBoundariesForVolume;
            set => Use2DRoomBoundariesForVolume = value;
        }

        public bool UseFamilyAndTypeName
        {
            get => UseFamilyAndTypeNameForReference;
            set => UseFamilyAndTypeNameForReference = value;
        }

        public bool ExportPartsAsElements
        {
            get => ExportPartsAsBuildingElements;
            set => ExportPartsAsBuildingElements = value;
        }

        public bool ExportSchedules
        {
            get => ExportSpecificSchedules;
            set => ExportSpecificSchedules = value;
        }

        public bool ExportSolidModel
        {
            get => ExportSolidModelRep;
            set => ExportSolidModelRep = value;
        }

        public bool UseTypeNameOnly
        {
            get => UseTypeNameOnlyForIfcType;
            set => UseTypeNameOnlyForIfcType = value;
        }

        public bool UseVisibleRevitName
        {
            get => UseVisibleRevitNameAsEntityName;
            set => UseVisibleRevitNameAsEntityName = value;
        }
    }

    // Combined export settings
    public sealed class ExportSettings
    {
        public enum FolderMode { SameFolder, SplitByFormat }
        public FolderMode FolderSaveMode { get; set; } = FolderMode.SameFolder;

        public string OutputFolder { get; set; }
        public string OutputFolderPdf { get; set; }
        public string OutputFolderDwg { get; set; }
        public string OutputFolderNwc { get; set; }
        public string OutputFolderIfc { get; set; }

        public string NamingTemplate { get; set; }
        public bool OverwriteExisting { get; set; }

        public bool ExportPdf { get; set; }
        public bool ExportDwg { get; set; }
        public bool ExportNwc { get; set; }
        public bool ExportIfc { get; set; }

        public PdfExportSettings PdfSettings { get; set; }
        public DwgExportSettings DwgSettings { get; set; }
        public NwcExportSettings NwcSettings { get; set; }
        public IfcExportSettings IfcSettings { get; set; }

        public System.Collections.Generic.IList<ViewSheet> SelectedSheets { get; set; }
    }
}