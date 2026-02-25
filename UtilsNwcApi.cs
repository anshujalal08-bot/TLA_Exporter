using Autodesk.Revit.DB;
using System;
using System.IO;

namespace PdfExporter.Utils
{
    public static class NwcApi
    {
        /// <summary>
        /// Exports a single 3D view to Navisworks (NWC) using only the elements
        /// visible in that view.
        /// 
        /// - folder: output directory
        /// - viewId: Id of the 3D view to export
        /// - fileNameNoExt: desired NWC file name (without extension)
        /// - nwcSettings: custom settings object (NwcExportSettings)
        /// 
        /// Returns true on success, with producedPath set to the final NWC path.
        /// </summary>
        public static bool TryExport(
            Document doc,
            string folder,
            ElementId viewId,
            string fileNameNoExt,
            PdfExporter.UI.NwcExportSettings nwcSettings,
            out string producedPath,
            out string error)
        {
            producedPath = null;
            error = null;

            try
            {
                if (doc == null || viewId == null || viewId == ElementId.InvalidElementId)
                {
                    error = "Invalid document or view";
                    return false;
                }

                // Revit requirement: document must not be modifiable for export
                if (doc.IsModifiable)
                {
                    error = "Document has active modifications. Cannot export.";
                    return false;
                }

                Directory.CreateDirectory(folder);

                var options = new NavisworksExportOptions();

                // Apply settings (reflection safe)
                TrySetBool(options, "ExportLinks", nwcSettings.ConvertLinkedFiles);
                TrySetBool(options, "ConvertElementProperties", nwcSettings.ConvertElementProperties);
                TrySetBool(options, "ExportRoomAsAttribute", nwcSettings.ConvertRoomAsAttribute);
                TrySetBool(options, "ExportRoomGeometry", nwcSettings.ExportRoomGeometry);
                TrySetBool(options, "ConvertLights", nwcSettings.ConvertLights);
                TrySetBool(options, "ConvertLinkedCADFormats", nwcSettings.ConvertLinkedCAD);
                TrySetBool(options, "ConvertElementIds", nwcSettings.ConvertElementIds);
                TrySetBool(options, "ConvertConstructionParts", nwcSettings.ConvertConstructionParts);
                TrySetBool(options, "ExportUrls", nwcSettings.ConvertURLs);
                TrySetBool(options, "DivideFileIntoLevels", nwcSettings.DivideFileIntoLevels);
                TrySetBool(options, "FindMissingMaterials", nwcSettings.TryAndFindMissingMaterials);
                TrySetDouble(options, "FacetingFactor", nwcSettings.FacetingFactor);

                // Coordinates
                if (nwcSettings.Coordinates == PdfExporter.UI.NwcExportSettings.CoordinateMode.Shared)
                    TrySetEnum(options, "Coordinates", "Shared");
                else
                    TrySetEnum(options, "Coordinates", "Internal");

                // Parameter export mode
                string paramMode = "All";
                switch (nwcSettings.ConvertElementParameters)
                {
                    case PdfExporter.UI.NwcExportSettings.ElementParameterMode.All:
                        paramMode = "All";
                        break;
                    case PdfExporter.UI.NwcExportSettings.ElementParameterMode.Element:
                        paramMode = "Elements";
                        break;
                    case PdfExporter.UI.NwcExportSettings.ElementParameterMode.None:
                        paramMode = "None";
                        break;
                }
                TrySetEnum(options, "Parameters", paramMode);

                // CRITICAL FIX: limit export to the given 3D view
                //  - ExportScope = View
                //  - ViewId = viewId
                TrySetEnum(options, "ExportScope", "View");
                TrySetElementId(options, "ViewId", viewId);

                producedPath = Path.Combine(folder, fileNameNoExt + ".nwc");

                // Delete old file if exists
                if (File.Exists(producedPath))
                {
                    try { File.Delete(producedPath); } catch { }
                }

                // Export using the configured options (view-based)
                // In Revit API, this will respect ExportScope=View and ViewId.
                doc.Export(folder, fileNameNoExt, options);

                // Validate that the file was generated
                if (!File.Exists(producedPath))
                {
                    error = "NWC file was not created";
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        // --------------------------
        // Reflection helpers
        // --------------------------

        private static void TrySetBool(object obj, string propertyName, bool value)
        {
            try
            {
                var pi = obj.GetType().GetProperty(propertyName);
                if (pi != null && pi.CanWrite && pi.PropertyType == typeof(bool))
                    pi.SetValue(obj, value);
            }
            catch { }
        }

        private static void TrySetDouble(object obj, string propertyName, double value)
        {
            try
            {
                var pi = obj.GetType().GetProperty(propertyName);
                if (pi != null && pi.CanWrite && pi.PropertyType == typeof(double))
                    pi.SetValue(obj, value);
            }
            catch { }
        }

        private static void TrySetEnum(object obj, string propertyName, string enumName)
        {
            try
            {
                var pi = obj.GetType().GetProperty(propertyName);
                if (pi != null && pi.CanWrite && pi.PropertyType.IsEnum)
                {
                    object val = Enum.Parse(pi.PropertyType, enumName);
                    pi.SetValue(obj, val);
                }
            }
            catch { }
        }

        private static void TrySetElementId(object obj, string propertyName, ElementId value)
        {
            try
            {
                var pi = obj.GetType().GetProperty(propertyName);
                if (pi != null && pi.CanWrite && pi.PropertyType == typeof(ElementId))
                    pi.SetValue(obj, value);
            }
            catch { }
        }
    }
}