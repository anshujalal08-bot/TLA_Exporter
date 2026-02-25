using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System.Linq;

namespace PdfExporter
{
    [Transaction(TransactionMode.Manual)]
    public class AssignViewportCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData,
                              ref string message,
                              ElementSet elements)
        {
            UIDocument uidoc = commandData.Application.ActiveUIDocument;
            Document doc = uidoc.Document;

            // Collect sheets sorted by number/name
            var sheets = new FilteredElementCollector(doc)
                            .OfCategory(BuiltInCategory.OST_Sheets)
                            .OfType<ViewSheet>()
                            .OrderBy(s => s.SheetNumber)
                            .ThenBy(s => s.Name);

            // Collect views sorted by type then name
            var views = new FilteredElementCollector(doc)
                            .OfClass(typeof(View))
                            .Cast<View>()
                            .Where(v => !v.IsTemplate &&
                                        v.ViewType != ViewType.Internal &&
                                        v.ViewType != ViewType.ProjectBrowser &&
                                        v.ViewType != ViewType.DrawingSheet)
                            .OrderBy(v => v.ViewType.ToString())
                            .ThenBy(v => v.Name);

            var window = new PdfExporter.UI.AssignViewportWindow(uidoc);

            window.Sheets.Clear();
            foreach (var s in sheets)
                window.Sheets.Add(new PdfExporter.UI.ViewportSheetItem { Id = s.Id, Name = s.Name, Number = s.SheetNumber });

            window.Views.Clear();
            foreach (var v in views)
                window.Views.Add(new PdfExporter.UI.ViewportViewItem { Id = v.Id, Name = v.Name, Type = v.ViewType.ToString() });

            if (window.ShowDialog() != true) return Result.Cancelled;

            double xFeet = window.Xmm * 0.00328084;
            double yFeet = window.Ymm * 0.00328084;

            using (Transaction t = new Transaction(doc, "Place/Move Views"))
            {
                t.Start();

                foreach (var a in window.Assignments.Where(x => x.IsSelected && x.SheetId != null && x.ViewId != null))
                {
                    // Try to move existing viewport
                    var vp = new FilteredElementCollector(doc, a.SheetId)
                                .OfClass(typeof(Viewport))
                                .Cast<Viewport>()
                                .FirstOrDefault(v => v.ViewId == a.ViewId);

                    if (vp != null)
                    {
                        vp.SetBoxCenter(new XYZ(xFeet, yFeet, 0));
                    }
                    else if (Viewport.CanAddViewToSheet(doc, a.SheetId, a.ViewId))
                    {
                        Viewport.Create(doc, a.SheetId, a.ViewId, new XYZ(xFeet, yFeet, 0));
                    }
                }

                t.Commit();
            }

            TaskDialog.Show("Assign Viewport", "Done updating views/schedules/legends placement.");
            return Result.Succeeded;
        }
    }
}
