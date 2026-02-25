using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Media;
using Color = System.Windows.Media.Color;

namespace PdfExporter.TableGen
{
    /// <summary>
    /// Handles creation of table elements in Revit views.
    /// Creates TextNotes, FilledRegions, and DetailLines from drawing commands.
    /// </summary>
    public class TableGenViewHandler
    {
        private readonly Document _doc;
        private readonly UIDocument _uiDoc;

        // Element type caches for performance
        private readonly Dictionary<string, ElementId> _textTypeCache = new Dictionary<string, ElementId>();
        private readonly Dictionary<string, GraphicsStyle> _lineStyleCache = new Dictionary<string, GraphicsStyle>();
        private FilledRegionType _solidFilledRegionType;
        private ElementId _solidFillPatternId;

        public TableGenViewHandler(Document doc, UIDocument uiDoc)
        {
            _doc = doc;
            _uiDoc = uiDoc;
        }

        #region View Management

        /// <summary>
        /// Get or create a Legend view for table placement
        /// </summary>
        public View GetOrCreateLegendView(string viewName = "TableGen Legend")
        {
            // Check for existing view
            var existingView = new FilteredElementCollector(_doc)
                .OfClass(typeof(View))
                .Cast<View>()
                .FirstOrDefault(v => v.Name == viewName && v.ViewType == ViewType.Legend && !v.IsTemplate);

            if (existingView != null)
                return existingView;

            // Find legend view family type
            var legendType = new FilteredElementCollector(_doc)
                .OfClass(typeof(ViewFamilyType))
                .Cast<ViewFamilyType>()
                .FirstOrDefault(vft => vft.ViewFamily == ViewFamily.Legend);

            if (legendType == null)
                throw new Exception("No Legend view family type found in project");

            // Create new legend view using Revit 2022 compatible method
            View newView = null;
            using (Transaction trans = new Transaction(_doc, "Create TableGen Legend View"))
            {
                trans.Start();
                
                // Use View.CreateLegend for Revit 2023+ or fallback for older versions
                try
                {
                    // Try the newer API first (Revit 2023+)
                    var createMethod = typeof(View).GetMethod("CreateLegend", 
                        System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static,
                        null, new Type[] { typeof(Document), typeof(ElementId) }, null);
                    
                    if (createMethod != null)
                    {
                        newView = createMethod.Invoke(null, new object[] { _doc, legendType.Id }) as View;
                    }
                }
                catch { }

                // Fallback: Find an existing legend and duplicate it, or create via ViewSheet
                if (newView == null)
                {
                    // Try to find any existing legend view to duplicate
                    var existingLegend = new FilteredElementCollector(_doc)
                        .OfClass(typeof(View))
                        .Cast<View>()
                        .FirstOrDefault(v => v.ViewType == ViewType.Legend && !v.IsTemplate);

                    if (existingLegend != null)
                    {
                        // Duplicate the existing legend
                        var duplicatedId = existingLegend.Duplicate(ViewDuplicateOption.Duplicate);
                        newView = _doc.GetElement(duplicatedId) as View;
                    }
                    else
                    {
                        // No legend exists - use Drafting view as fallback
                        trans.RollBack();
                        return GetOrCreateDraftingView(viewName);
                    }
                }

                if (newView != null)
                {
                    try
                    {
                        newView.Name = viewName;
                    }
                    catch
                    {
                        // Name might already exist, append timestamp
                        newView.Name = viewName + "_" + DateTime.Now.Ticks;
                    }
                }
                
                trans.Commit();
            }
            
            return newView;
        }

        /// <summary>
        /// Get or create a Drafting view for table placement
        /// </summary>
        public View GetOrCreateDraftingView(string viewName = "TableGen Drafting")
        {
            // Check for existing view
            var existingView = new FilteredElementCollector(_doc)
                .OfClass(typeof(ViewDrafting))
                .Cast<ViewDrafting>()
                .FirstOrDefault(v => v.Name == viewName && !v.IsTemplate);

            if (existingView != null)
                return existingView;

            // Find drafting view family type
            var draftingType = new FilteredElementCollector(_doc)
                .OfClass(typeof(ViewFamilyType))
                .Cast<ViewFamilyType>()
                .FirstOrDefault(vft => vft.ViewFamily == ViewFamily.Drafting);

            if (draftingType == null)
                throw new Exception("No Drafting view family type found in project");

            // Create new drafting view
            using (Transaction trans = new Transaction(_doc, "Create TableGen Drafting View"))
            {
                trans.Start();
                var newView = ViewDrafting.Create(_doc, draftingType.Id);
                newView.Name = viewName;
                trans.Commit();
                return newView;
            }
        }

        /// <summary>
        /// Get all Legend views in the document
        /// </summary>
        public List<View> GetLegendViews()
        {
            return new FilteredElementCollector(_doc)
                .OfClass(typeof(View))
                .Cast<View>()
                .Where(v => v.ViewType == ViewType.Legend && !v.IsTemplate)
                .OrderBy(v => v.Name)
                .ToList();
        }

        /// <summary>
        /// Get all Drafting views in the document
        /// </summary>
        public List<ViewDrafting> GetDraftingViews()
        {
            return new FilteredElementCollector(_doc)
                .OfClass(typeof(ViewDrafting))
                .Cast<ViewDrafting>()
                .Where(v => !v.IsTemplate)
                .OrderBy(v => v.Name)
                .ToList();
        }

        #endregion

        #region Table Creation

        /// <summary>
        /// Main entry point - creates tables in a Legend/Drafting View
        /// </summary>
        public TableCreationResult CreateTables(
            List<CellInfo> drawingCommands,
            View targetView,
            IProgress<int> progress = null,
            CancellationToken cancellationToken = default)
        {
            var result = new TableCreationResult();

            if (targetView == null || drawingCommands == null || !drawingCommands.Any())
            {
                result.Success = false;
                result.ErrorMessage = "Invalid view or no commands";
                return result;
            }

            // Cache element types
            CacheElementTypes();

            // Sort commands: backgrounds first, then text, then borders
            var sortedCommands = drawingCommands
                .OrderBy(c => c.InputType == InputTypes.TextCell && c.ShowBackground ? 0 : 
                              c.InputType == InputTypes.TextCell ? 1 : 2)
                .ThenBy(c => c.Y)
                .ThenBy(c => c.X)
                .ToList();

            int totalCommands = sortedCommands.Count;
            int processedCount = 0;

            using (Transaction trans = new Transaction(_doc, "Create Tables"))
            {
                trans.Start();

                try
                {
                    foreach (var command in sortedCommands)
                    {
                        // Check cancellation every 10 items
                        if (processedCount % 10 == 0)
                        {
                            if (cancellationToken.IsCancellationRequested)
                            {
                                trans.RollBack();
                                result.Success = false;
                                result.ErrorMessage = "Operation cancelled";
                                return result;
                            }
                            progress?.Report((processedCount * 100) / totalCommands);
                        }

                        ElementId elementId = ElementId.InvalidElementId;

                        try
                        {
                            if (command.InputType == InputTypes.TextCell)
                            {
                                elementId = CreateTextCell(command, targetView);
                            }
                            else if (command.InputType == InputTypes.BorderLine)
                            {
                                elementId = CreateBorderLine(command, targetView);
                            }
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"Error creating element: {ex.Message}");
                        }

                        if (elementId != null && elementId != ElementId.InvalidElementId)
                        {
                            result.CreatedElementIds.Add((int)PdfExporter.Utils.ElementIdUtil.GetIntegerValue(elementId));
                        }

                        processedCount++;
                    }

                    trans.Commit();
                    result.Success = true;
                }
                catch (Exception ex)
                {
                    trans.RollBack();
                    result.Success = false;
                    result.ErrorMessage = ex.Message;
                }
            }

            progress?.Report(100);
            return result;
        }

        /// <summary>
        /// Creates a text cell with optional background filled region
        /// </summary>
        private ElementId CreateTextCell(CellInfo cell, View view)
        {
            // Convert from inches to feet (Revit internal units)
            double x = cell.X / 12.0;
            double y = cell.Y / 12.0;
            double width = cell.Width / 12.0;
            double height = cell.Height / 12.0;

            ElementId textNoteId = ElementId.InvalidElementId;

            // Create background FilledRegion first (so it's behind text)
            if (cell.ShowBackground && cell.BackgroundColor != Colors.Transparent)
            {
                CreateCellBackground(x, y, width, height, cell.BackgroundColor, view);
            }

            // Create TextNote
            if (!string.IsNullOrEmpty(cell.TextContent))
            {
                ElementId textTypeId = GetOrCreateTextNoteType(cell.FontSize, cell.IsBold, cell.IsItalic);

                // Calculate center position
                XYZ position = new XYZ(
                    x + width / 2,
                    y - height / 2,  // Y is inverted in Revit
                    0);

                try
                {
                    var options = new TextNoteOptions(textTypeId)
                    {
                        HorizontalAlignment = ConvertAlignment(cell.HAlign)
                    };

                    TextNote textNote = TextNote.Create(_doc, view.Id, position, cell.TextContent, options);

                    if (textNote != null)
                    {
                        textNoteId = textNote.Id;

                        // Apply text color override if not black
                        if (cell.TextColor != Colors.Black && cell.TextColor != Colors.Transparent)
                        {
                            ApplyColorOverride(view, textNote.Id, cell.TextColor);
                        }
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Error creating TextNote: {ex.Message}");
                }
            }

            return textNoteId;
        }

        /// <summary>
        /// Creates a filled region for cell background
        /// </summary>
        private ElementId CreateCellBackground(
            double x, double y,
            double width, double height,
            Color backgroundColor,
            View view)
        {
            if (_solidFilledRegionType == null)
                return ElementId.InvalidElementId;

            try
            {
                // Create rectangular boundary (counter-clockwise for Revit)
                XYZ[] corners = new XYZ[]
                {
                    new XYZ(x, y, 0),                      // Top-left
                    new XYZ(x, y - height, 0),             // Bottom-left
                    new XYZ(x + width, y - height, 0),     // Bottom-right
                    new XYZ(x + width, y, 0)               // Top-right
                };

                CurveLoop curveLoop = new CurveLoop();
                for (int i = 0; i < 4; i++)
                {
                    int next = (i + 1) % 4;
                    Line line = Line.CreateBound(corners[i], corners[next]);
                    curveLoop.Append(line);
                }

                List<CurveLoop> curveLoops = new List<CurveLoop> { curveLoop };

                FilledRegion filledRegion = FilledRegion.Create(_doc, _solidFilledRegionType.Id, view.Id, curveLoops);

                // Apply color override
                if (filledRegion != null)
                {
                    OverrideGraphicSettings ogs = new OverrideGraphicSettings();
                    Autodesk.Revit.DB.Color revitColor = ToRevitColor(backgroundColor);

                    if (_solidFillPatternId != null && _solidFillPatternId != ElementId.InvalidElementId)
                    {
                        ogs.SetSurfaceForegroundPatternId(_solidFillPatternId);
                        ogs.SetSurfaceForegroundPatternColor(revitColor);
                    }

                    view.SetElementOverrides(filledRegion.Id, ogs);
                    return filledRegion.Id;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error creating FilledRegion: {ex.Message}");
            }

            return ElementId.InvalidElementId;
        }

        /// <summary>
        /// Creates a border line
        /// </summary>
        private ElementId CreateBorderLine(CellInfo cell, View view)
        {
            if (cell.BorderLineStyle == BorderLineStyles.None)
                return ElementId.InvalidElementId;

            // Convert from inches to feet
            double startX = cell.StartX / 12.0;
            double startY = cell.StartY / 12.0;
            double endX = cell.EndX / 12.0;
            double endY = cell.EndY / 12.0;

            XYZ startPoint = new XYZ(startX, startY, 0);
            XYZ endPoint = new XYZ(endX, endY, 0);

            // Skip zero-length lines
            if (startPoint.DistanceTo(endPoint) < 0.001)
                return ElementId.InvalidElementId;

            try
            {
                Line line = Line.CreateBound(startPoint, endPoint);
                DetailCurve detailCurve = _doc.Create.NewDetailCurve(view, line);

                if (detailCurve != null)
                {
                    // Apply line style
                    GraphicsStyle lineStyle = GetLineStyle(cell.BorderLineStyle);
                    if (lineStyle != null)
                    {
                        detailCurve.LineStyle = lineStyle;
                    }

                    // Apply color override if not black
                    if (cell.BorderColor != Colors.Black && cell.BorderColor != Colors.Transparent)
                    {
                        ApplyColorOverride(view, detailCurve.Id, cell.BorderColor);
                    }

                    return detailCurve.Id;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error creating DetailCurve: {ex.Message}");
            }

            return ElementId.InvalidElementId;
        }

        #endregion

        #region Element Type Caching

        /// <summary>
        /// Cache commonly used element types for performance
        /// </summary>
        private void CacheElementTypes()
        {
            // Get solid filled region type
            if (_solidFilledRegionType == null)
            {
                _solidFilledRegionType = new FilteredElementCollector(_doc)
                    .OfClass(typeof(FilledRegionType))
                    .Cast<FilledRegionType>()
                    .FirstOrDefault();
            }

            // Get solid fill pattern
            if (_solidFillPatternId == null || _solidFillPatternId == ElementId.InvalidElementId)
            {
                var solidPattern = new FilteredElementCollector(_doc)
                    .OfClass(typeof(FillPatternElement))
                    .Cast<FillPatternElement>()
                    .FirstOrDefault(fp => fp.GetFillPattern().IsSolidFill);

                _solidFillPatternId = solidPattern?.Id ?? ElementId.InvalidElementId;
            }
        }

        /// <summary>
        /// Gets or creates a TextNoteType with specified properties
        /// </summary>
        private ElementId GetOrCreateTextNoteType(double fontSize, bool bold, bool italic)
        {
            string key = $"{fontSize:F1}_{bold}_{italic}";

            if (_textTypeCache.TryGetValue(key, out ElementId cachedId))
                return cachedId;

            // Find best matching existing type
            var existingTypes = new FilteredElementCollector(_doc)
                .OfClass(typeof(TextNoteType))
                .Cast<TextNoteType>()
                .ToList();

            // Look for exact match first
            TextNoteType matchingType = existingTypes.FirstOrDefault();

            // Try to find one with similar properties
            foreach (var type in existingTypes)
            {
                try
                {
                    var textSizeParam = type.get_Parameter(BuiltInParameter.TEXT_SIZE);
                    if (textSizeParam != null)
                    {
                        // Text size in Revit is stored in feet
                        double typeFontSize = textSizeParam.AsDouble() * 12 * 72; // Convert to points
                        if (Math.Abs(typeFontSize - fontSize) < 1)
                        {
                            matchingType = type;
                            break;
                        }
                    }
                }
                catch { }
            }

            if (matchingType != null)
            {
                _textTypeCache[key] = matchingType.Id;
                return matchingType.Id;
            }

            // Return first available type
            var defaultType = existingTypes.FirstOrDefault();
            if (defaultType != null)
            {
                _textTypeCache[key] = defaultType.Id;
                return defaultType.Id;
            }

            return ElementId.InvalidElementId;
        }

        /// <summary>
        /// Gets line style for border
        /// </summary>
        private GraphicsStyle GetLineStyle(BorderLineStyles style)
        {
            string key = style.ToString();

            if (_lineStyleCache.TryGetValue(key, out GraphicsStyle cachedStyle))
                return cachedStyle;

            string styleName;
            switch (style)
            {
                case BorderLineStyles.Thin:
                    styleName = "Thin Lines";
                    break;
                case BorderLineStyles.Medium:
                    styleName = "Medium Lines";
                    break;
                case BorderLineStyles.Thick:
                    styleName = "Wide Lines";
                    break;
                default:
                    styleName = "Thin Lines";
                    break;
            }

            try
            {
                var category = _doc.Settings.Categories.get_Item(BuiltInCategory.OST_Lines);
                if (category?.SubCategories != null)
                {
                    var subCat = category.SubCategories.Cast<Category>()
                        .FirstOrDefault(c => c.Name.Contains(styleName.Split(' ')[0]));

                    if (subCat != null)
                    {
                        var lineStyle = subCat.GetGraphicsStyle(GraphicsStyleType.Projection);
                        _lineStyleCache[key] = lineStyle;
                        return lineStyle;
                    }
                }
            }
            catch { }

            return null;
        }

        #endregion

        #region Helper Methods

        /// <summary>
        /// Apply color override to an element in view
        /// </summary>
        private void ApplyColorOverride(View view, ElementId elementId, Color color)
        {
            try
            {
                OverrideGraphicSettings ogs = new OverrideGraphicSettings();
                Autodesk.Revit.DB.Color revitColor = ToRevitColor(color);

                ogs.SetProjectionLineColor(revitColor);
                ogs.SetSurfaceForegroundPatternColor(revitColor);

                view.SetElementOverrides(elementId, ogs);
            }
            catch { }
        }

        /// <summary>
        /// Convert WPF Color to Revit Color
        /// </summary>
        private Autodesk.Revit.DB.Color ToRevitColor(Color wpfColor)
        {
            return new Autodesk.Revit.DB.Color(wpfColor.R, wpfColor.G, wpfColor.B);
        }

        /// <summary>
        /// Convert HorizontalAlignment to Revit HorizontalTextAlignment
        /// </summary>
        private HorizontalTextAlignment ConvertAlignment(HorizontalAlignment align)
        {
            switch (align)
            {
                case HorizontalAlignment.Left:
                    return HorizontalTextAlignment.Left;
                case HorizontalAlignment.Right:
                    return HorizontalTextAlignment.Right;
                case HorizontalAlignment.Center:
                default:
                    return HorizontalTextAlignment.Center;
            }
        }

        #endregion
    }
}
