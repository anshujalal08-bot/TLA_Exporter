using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;

namespace PdfExporter.Commands
{
    [Transaction(TransactionMode.Manual)]
    [Regeneration(RegenerationOption.Manual)]
    public class TableGenCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                UIApplication uiApp = commandData.Application;
                UIDocument uiDoc = uiApp.ActiveUIDocument;

                if (uiDoc == null)
                {
                    TaskDialog.Show("Error", "No active document. Please open a Revit project first.");
                    return Result.Cancelled;
                }

                Document doc = uiDoc.Document;

                // Create and show the TableGen window
                var tableGenWindow = new PdfExporter.UI.TableGenWindow(doc, uiDoc);
                tableGenWindow.ShowDialog();

                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                TaskDialog.Show("Error", $"TableGen failed:\n\n{ex.Message}");
                return Result.Failed;
            }
        }
    }
}
