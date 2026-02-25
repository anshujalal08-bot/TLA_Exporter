using Autodesk.Revit.DB;
using PdfExporter.UI.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace PdfExporter.UI
{
    public static class TemplateEngine
    {
        public static string BuildName(string template, Document doc, ViewSheet sheet, int counter = 0)
        {
            if (string.IsNullOrWhiteSpace(template))
                return "Untitled";

            string result = template;

            // Sheet-specific
            if (sheet != null)
            {
                result = result.Replace("{SheetNumber}", sheet.SheetNumber ?? "");
                result = result.Replace("{SheetName}", sheet.Name ?? "");
                result = ReplaceParameter(result, doc, sheet);

                // Revision
                var revParam = sheet.get_Parameter(BuiltInParameter.SHEET_CURRENT_REVISION);
                result = result.Replace("{Revision}", revParam?.AsString() ?? "");
            }

            // Document-specific
            if (doc != null)
            {
                result = result.Replace("{ProjectName}", doc.Title ?? "");
                result = result.Replace("{ProjectNumber}", GetProjectNumber(doc));
            }

            // Date/Time patterns
            result = ReplaceDateTimePatterns(result);

            // Counter with padding
            var counterMatch = Regex.Match(result, @"\{Counter:(\d+)\}");
            if (counterMatch.Success)
            {
                int padding = int.Parse(counterMatch.Groups[1].Value);
                result = result.Replace(counterMatch.Value, counter.ToString().PadLeft(padding, '0'));
            }

            return Sanitize(result);
        }

        /// <summary>
        /// Build name from ComposerRowData list (used by Composer preview)
        /// </summary>
        public static string BuildNameWithComposerRows(List<ComposerRowData> rows, Document doc, ViewSheet sheet)
        {
            if (rows == null || rows.Count == 0)
                return "Untitled";

            var parts = new List<string>();

            foreach (var row in rows)
            {
                string value = ResolveToken(row.Token, doc, sheet);
                string part = (row.Prefix ?? "") + value + (row.Suffix ?? "");
                parts.Add(part);
            }

            // Combine with separators
            string result = "";
            for (int i = 0; i < parts.Count; i++)
            {
                result += parts[i];
                if (i < parts.Count - 1 && i < rows.Count)
                {
                    result += rows[i].Separator ?? "";
                }
            }

            return Sanitize(result);
        }

        public static string SampleForToken(Document doc, ViewSheet sheet, string token)
        {
            if (string.IsNullOrWhiteSpace(token))
                return "";

            // Return sample values for standard tokens
            switch (token)
            {
                case "{SheetNumber}":
                    return sheet?.SheetNumber ?? "A101";
                case "{SheetName}":
                    return sheet?.Name ?? "Floor Plan";
                case "{Revision}":
                    var revParam = sheet?.get_Parameter(BuiltInParameter.SHEET_CURRENT_REVISION);
                    return revParam?.AsString() ?? "Rev A";
                case "{ProjectNumber}":
                    return GetProjectNumber(doc) ?? "2024-001";
                case "{ProjectName}":
                    return doc?.Title ?? "Sample Project";
                case "{Date:yyyy-MM-dd}":
                    return DateTime.Now.ToString("yyyy-MM-dd");
                case "{Date:yyyyMMdd}":
                    return DateTime.Now.ToString("yyyyMMdd");
                case "{Time:HH-mm-ss}":
                    return DateTime.Now.ToString("HH-mm-ss");
                default:
                    // Parameter tokens
                    var match = Regex.Match(token, @"\{Param:(.+)\}");
                    if (match.Success)
                    {
                        string paramName = match.Groups[1].Value;
                        return GetParameterValue(sheet, paramName) ?? GetProjectParameterValue(doc, paramName) ?? "[" + paramName + "]";
                    }

                    // Counter
                    var counterMatch = Regex.Match(token, @"\{Counter:(\d+)\}");
                    if (counterMatch.Success)
                    {
                        int padding = int.Parse(counterMatch.Groups[1].Value);
                        return "1".PadLeft(padding, '0');
                    }

                    return ResolveToken(token, doc, sheet);
            }
        }

        private static string ResolveToken(string token, Document doc, ViewSheet sheet)
        {
            if (string.IsNullOrWhiteSpace(token))
                return "";

            token = token.Trim();

            // Standard tokens
            if (token == "{SheetNumber}")
                return sheet?.SheetNumber ?? "";
            if (token == "{SheetName}")
                return sheet?.Name ?? "";
            if (token == "{Revision}")
            {
                var revParam = sheet?.get_Parameter(BuiltInParameter.SHEET_CURRENT_REVISION);
                return revParam?.AsString() ?? "";
            }
            if (token == "{ProjectNumber}")
                return GetProjectNumber(doc);
            if (token == "{ProjectName}")
                return doc?.Title ?? "";

            // Date/time tokens
            if (token.StartsWith("{Date"))
            {
                var dateMatch = Regex.Match(token, @"\{Date:(.+)\}");
                if (dateMatch.Success)
                {
                    string format = dateMatch.Groups[1].Value;
                    try
                    {
                        return DateTime.Now.ToString(format);
                    }
                    catch
                    {
                        return DateTime.Now.ToString("yyyy-MM-dd");
                    }
                }
                return DateTime.Now.ToString("yyyy-MM-dd");
            }

            if (token.StartsWith("{Time"))
            {
                var timeMatch = Regex.Match(token, @"\{Time:(.+)\}");
                if (timeMatch.Success)
                {
                    string format = timeMatch.Groups[1].Value;
                    try
                    {
                        return DateTime.Now.ToString(format);
                    }
                    catch
                    {
                        return DateTime.Now.ToString("HH-mm-ss");
                    }
                }
                return DateTime.Now.ToString("HH-mm-ss");
            }

            // Counter
            var counterMatch = Regex.Match(token, @"\{Counter:(\d+)\}");
            if (counterMatch.Success)
            {
                int padding = int.Parse(counterMatch.Groups[1].Value);
                return "1".PadLeft(padding, '0');
            }

            // Parameter tokens
            var paramMatch = Regex.Match(token, @"\{Param:(.+)\}");
            if (paramMatch.Success)
            {
                string paramName = paramMatch.Groups[1].Value;
                return GetParameterValue(sheet, paramName) ?? GetProjectParameterValue(doc, paramName) ?? "";
            }

            return "";
        }

        private static string ReplaceParameter(string text, Document doc, ViewSheet sheet)
        {
            // Replace all {Param:...} patterns
            return Regex.Replace(text, @"\{Param:([^}]+)\}", match =>
            {
                string paramName = match.Groups[1].Value;
                return GetParameterValue(sheet, paramName) ?? GetProjectParameterValue(doc, paramName) ?? "";
            });
        }

        private static string GetParameterValue(Element element, string parameterName)
        {
            if (element == null || string.IsNullOrWhiteSpace(parameterName))
                return null;

            try
            {
                foreach (Parameter param in element.Parameters)
                {
                    if (param.Definition?.Name == parameterName)
                    {
                        return GetParameterValueAsString(param);
                    }
                }
            }
            catch { }

            return null;
        }

        private static string GetProjectParameterValue(Document doc, string parameterName)
        {
            if (doc?.ProjectInformation == null || string.IsNullOrWhiteSpace(parameterName))
                return null;

            try
            {
                foreach (Parameter param in doc.ProjectInformation.Parameters)
                {
                    if (param.Definition?.Name == parameterName)
                    {
                        return GetParameterValueAsString(param);
                    }
                }
            }
            catch { }

            return null;
        }

        private static string GetParameterValueAsString(Parameter param)
        {
            if (param == null || !param.HasValue)
                return "";

            try
            {
                switch (param.StorageType)
                {
                    case StorageType.String:
                        return param.AsString() ?? "";
                    case StorageType.Integer:
                        return param.AsInteger().ToString();
                    case StorageType.Double:
                        return param.AsDouble().ToString("0.##");
                    case StorageType.ElementId:
                        return param.AsElementId()?.ToString() ?? "";
                    default:
                        return param.AsValueString() ?? "";
                }
            }
            catch
            {
                return "";
            }
        }

        private static string ReplaceDateTimePatterns(string text)
        {
            // Replace date patterns
            text = Regex.Replace(text, @"\{Date:([^}]+)\}", match =>
            {
                string format = match.Groups[1].Value;
                try
                {
                    return DateTime.Now.ToString(format);
                }
                catch
                {
                    return DateTime.Now.ToString("yyyy-MM-dd");
                }
            });

            // Simple {Date} without format
            text = text.Replace("{Date}", DateTime.Now.ToString("yyyy-MM-dd"));

            // Replace time patterns
            text = Regex.Replace(text, @"\{Time:([^}]+)\}", match =>
            {
                string format = match.Groups[1].Value;
                try
                {
                    return DateTime.Now.ToString(format);
                }
                catch
                {
                    return DateTime.Now.ToString("HH-mm-ss");
                }
            });

            // Simple {Time} without format
            text = text.Replace("{Time}", DateTime.Now.ToString("HH-mm-ss"));

            return text;
        }

        public static string Sanitize(string filename)
        {
            if (string.IsNullOrWhiteSpace(filename))
                return "Untitled";

            var invalid = Path.GetInvalidFileNameChars();
            foreach (var c in invalid)
            {
                filename = filename.Replace(c, '_');
            }

            // Also replace some additional problematic characters
            filename = filename.Replace(":", "-");
            filename = filename.Replace("/", "-");
            filename = filename.Replace("\\", "-");

            return filename.Trim();
        }

        public static string NextAvailablePath(string path)
        {
            if (!File.Exists(path))
                return path;

            string dir = Path.GetDirectoryName(path);
            string name = Path.GetFileNameWithoutExtension(path);
            string ext = Path.GetExtension(path);

            int counter = 1;
            while (File.Exists(path))
            {
                path = Path.Combine(dir, $"{name} ({counter}){ext}");
                counter++;
            }

            return path;
        }

        private static string GetProjectNumber(Document doc)
        {
            try
            {
                var info = doc.ProjectInformation;
                var param = info?.get_Parameter(BuiltInParameter.PROJECT_NUMBER);
                return param?.AsString() ?? "";
            }
            catch
            {
                return "";
            }
        }
    }
}