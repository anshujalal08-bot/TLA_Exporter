using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;

namespace PdfExporter.Commands
{
    /// <summary>
    /// Command to manually check for TLA Exporter updates
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class CheckUpdatesCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                // Check for updates
                var updateInfo = TLAUpdater.CheckForUpdate();

                if (updateInfo == null)
                {
                    var errorDialog = new TaskDialog("TLA Exporter")
                    {
                        MainInstruction = "Unable to check for updates",
                        MainContent = $"Please check your internet connection and try again.\n\nCurrent version: {TLAUpdater.CurrentVersion}",
                        MainIcon = TaskDialogIcon.TaskDialogIconWarning
                    };
                    errorDialog.Show();
                }
                else if (updateInfo.UpdateAvailable)
                {
                    var updateDialog = new TaskDialog("TLA Exporter Update Available")
                    {
                        MainInstruction = "A new version is available!",
                        MainContent = $"Current version: {TLAUpdater.CurrentVersion}\n" +
                                      $"New version: {updateInfo.LatestVersion}\n\n" +
                                      $"What's New:\n{updateInfo.ReleaseNotes}",
                        MainIcon = TaskDialogIcon.TaskDialogIconNone,
                        CommonButtons = TaskDialogCommonButtons.Yes | TaskDialogCommonButtons.No,
                        DefaultButton = TaskDialogResult.Yes,
                        FooterText = "Click Yes to download and install the update."
                    };

                    var result = updateDialog.Show();

                    if (result == TaskDialogResult.Yes)
                    {
                        TLAUpdater.DownloadInstaller();
                    }
                }
                else
                {
                    var upToDateDialog = new TaskDialog("TLA Exporter")
                    {
                        MainInstruction = "You have the latest version!",
                        MainContent = $"Current version: {TLAUpdater.CurrentVersion}",
                        MainIcon = TaskDialogIcon.TaskDialogIconNone
                    };
                    upToDateDialog.Show();
                }

                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                return Result.Failed;
            }
        }
    }
}
