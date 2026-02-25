using Autodesk.Revit.DB;
using System;
using System.IO;
using System.Linq;
using System.Reflection;

namespace PdfExporter.Utils
{
    public static class IfcApi
    {
        /// <summary>
        /// Export IFC for a specific 3D view, using only elements visible in that view,
        /// and optionally using a JSON setup file (if supported by the installed IFC exporter).
        /// 
        /// - doc: Revit document
        /// - folder: target folder
        /// - viewId: 3D view Id whose visible elements should be exported
        /// - fileNameNoExt: desired IFC file name (without extension)
        /// - ifcSettings: custom settings object (UI.IfcExportSettings)
        /// 
        /// Returns true on success, with producedPath set to the final IFC path.
        /// </summary>
        public static bool TryExport(
            Document doc,
            string folder,
            ElementId viewId,
            string fileNameNoExt,
            PdfExporter.UI.IfcExportSettings ifcSettings,
            out string producedPath,
            out string error)
        {
            producedPath = null;
            error = null;

            try
            {
                if (doc == null)
                {
                    error = "Invalid document.";
                    return false;
                }

                if (viewId == null || viewId == ElementId.InvalidElementId)
                {
                    error = "Invalid 3D view for IFC export.";
                    return false;
                }

                // We only require that THERE IS NO ACTIVE transaction from the caller.
                // doc.IsModifiable == true means some other transaction is active.
                if (doc.IsModifiable)
                {
                    error = "Cannot export IFC while a transaction is active. Please finish or cancel all commands first.";
                    return false;
                }

                Directory.CreateDirectory(folder);

                producedPath = Path.Combine(folder, fileNameNoExt + ".ifc");
                if (producedPath.Length > 250)
                {
                    int maxNameLength = 250 - folder.Length - 5;
                    if (maxNameLength < 20)
                    {
                        fileNameNoExt = "IFC_Export";
                    }
                    else if (fileNameNoExt.Length > maxNameLength)
                    {
                        fileNameNoExt = fileNameNoExt.Substring(0, maxNameLength);
                    }

                    producedPath = Path.Combine(folder, fileNameNoExt + ".ifc");
                }

                // Delete existing file
                if (File.Exists(producedPath))
                {
                    try { File.Delete(producedPath); } catch { }
                }

                var options = new IFCExportOptions();

                // IFC Version
                if (ifcSettings.Version == PdfExporter.UI.IfcExportSettings.IfcVersion.IFC2x3)
                {
                    TrySetEnum(options, "FileVersion", "IFC2x3");
                }
                else
                {
                    TrySetEnum(options, "FileVersion", "IFC4");
                }

                // Space boundaries
                int spaceBoundary = (int)ifcSettings.SpaceBoundaries;
                TrySetInt(options, "SpaceBoundaryLevel", spaceBoundary);

                // Use a specific 3D view's visible geometry:
                //   - Set ActiveViewId
                //   - UseActiveViewGeometry = true
                TrySetElementId(options, "ActiveViewId", viewId);
                TrySetBool(options, "UseActiveViewGeometry", true);

                // Boolean options
                TrySetBool(options, "ExportBaseQuantities", ifcSettings.ExportBaseQuantities);
                TrySetBool(options, "SplitWallsAndColumns", ifcSettings.SplitWallsAndColumns);
                TrySetBool(options, "ExportInternalRevitPropertySets", ifcSettings.ExportUserDefinedPsets);
                TrySetBool(options, "ExportIFCCommonPropertySets", ifcSettings.ExportMaterialPsets);
                TrySetBool(options, "Export2DElements", ifcSettings.Use2DRoomBoundariesForVolume);
                TrySetBool(options, "ExportPartsAsBuildingElements", ifcSettings.ExportPartsAsBuildingElements);
                TrySetBool(options, "ExportBoundingBox", ifcSettings.ExportBoundingBox);
                TrySetBool(options, "ExportSolidModelRep", ifcSettings.ExportSolidModelRep);
                TrySetBool(options, "ExportSchedulesAsPsets", ifcSettings.ExportSchedulesAsPsets);
                TrySetBool(options, "ExportLinkedFiles", ifcSettings.ExportLinkedFiles);
                TrySetBool(options, "IncludeSiteElevation", ifcSettings.IncludeIfcSiteElevation);
                TrySetBool(options, "UseFamilyAndTypeNameForReference", ifcSettings.UseFamilyAndTypeNameForReference);
                TrySetBool(options, "Use2DRoomBoundariesForVolume", ifcSettings.Use2DRoomBoundariesForVolume);
                TrySetBool(options, "UseTypeNameOnlyForIfcType", ifcSettings.UseTypeNameOnlyForIfcType);
                TrySetBool(options, "UseVisibleRevitNameAsEntityName", ifcSettings.UseVisibleRevitNameAsEntityName);

                // Optional JSON setup file support
                if (!string.IsNullOrWhiteSpace(ifcSettings.JsonConfigPath) &&
                    File.Exists(ifcSettings.JsonConfigPath))
                {
                    // Try several known patterns used by various IFC exporters:
                    TrySetString(options, "ExportOptionsFile", ifcSettings.JsonConfigPath);
                    TrySetString(options, "ConfigFile", ifcSettings.JsonConfigPath);
                    TryAddOption(options, "ExportOptionsFile", ifcSettings.JsonConfigPath);
                    TryAddOption(options, "ConfigFile", ifcSettings.JsonConfigPath);
                }

                // Wrap doc.Export in a short-lived transaction so IFC exporter
                // can safely modify the document internally without triggering
                // "Modifying is forbidden..." errors.
                bool ok = false;
                try
                {
                    using (Transaction tx = new Transaction(doc, "IFC Export Wrapper"))
                    {
                        tx.Start();
                        ok = doc.Export(folder, fileNameNoExt, options);
                        // We roll back so no model changes persist:
                        tx.RollBack();
                    }
                }
                catch (Exception ex)
                {
                    error = "IFC export exception: " + ex.Message;
                    return false;
                }

                if (!ok)
                {
                    error = "IFC export failed (Export returned false).";
                    return false;
                }

                // Check if file was created
                if (!File.Exists(producedPath))
                {
                    error = "IFC file was not created at: " + producedPath;
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                error = "IFC export exception: " + ex.Message;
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

        private static void TrySetInt(object obj, string propertyName, int value)
        {
            try
            {
                var pi = obj.GetType().GetProperty(propertyName);
                if (pi != null && pi.CanWrite && pi.PropertyType == typeof(int))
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
                    var val = Enum.Parse(pi.PropertyType, enumName);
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

        private static void TrySetString(object obj, string propertyName, string value)
        {
            try
            {
                var pi = obj.GetType().GetProperty(propertyName);
                if (pi != null && pi.CanWrite && pi.PropertyType == typeof(string))
                    pi.SetValue(obj, value);
            }
            catch { }
        }

        /// <summary>
        /// Try to call IFCExportOptions.AddOption(string key, string value) if available.
        /// </summary>
        private static void TryAddOption(object obj, string key, string value)
        {
            try
            {
                var type = obj.GetType();
                var mi = type.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                             .FirstOrDefault(m =>
                                 m.Name == "AddOption" &&
                                 m.GetParameters().Length == 2 &&
                                 m.GetParameters()[0].ParameterType == typeof(string) &&
                                 m.GetParameters()[1].ParameterType == typeof(string));

                if (mi != null)
                {
                    mi.Invoke(obj, new object[] { key, value });
                }
            }
            catch { }
        }
    }
}