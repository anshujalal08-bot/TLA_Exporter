using Autodesk.Revit.DB;

namespace PdfExporter.UI
{
    /// <summary>
    /// Represents an assignment of a view to a sheet
    /// </summary>
    public class ViewportAssignmentItem
    {
        public bool IsSelected { get; set; }
        public ElementId SheetId { get; set; }
        public ElementId ViewId { get; set; }
    }

    /// <summary>
    /// Represents a sheet in the viewport assignment list
    /// </summary>
    public class ViewportSheetItem
    {
        public ElementId Id { get; set; }
        public string Name { get; set; }
        public string Number { get; set; }
        public string DisplayName => $"{Number} - {Name}";
    }

    /// <summary>
    /// Represents a view in the viewport assignment list
    /// </summary>
    public class ViewportViewItem
    {
        public ElementId Id { get; set; }
        public string Name { get; set; }
        public string Type { get; set; }
        public string DisplayName => $"{Type}: {Name}";
    }

    /// <summary>
    /// Represents an item already placed on a sheet
    /// </summary>
    public class ViewportPlacedItem
    {
        public ElementId Id { get; set; }
        public string DisplayName { get; set; }
        public string Category { get; set; }
        public XYZ Center { get; set; }
    }
}
