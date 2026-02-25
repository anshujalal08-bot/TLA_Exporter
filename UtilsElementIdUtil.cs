using Autodesk.Revit.DB;
using System;
using System.Reflection;

namespace PdfExporter.Utils
{
    public static class ElementIdUtil
    {
        private static readonly PropertyInfo ValueProp =
            typeof(ElementId).GetProperty("Value", BindingFlags.Public | BindingFlags.Instance);

        private static readonly PropertyInfo IntegerValueProp =
            typeof(ElementId).GetProperty("IntegerValue", BindingFlags.Public | BindingFlags.Instance);

        public static long GetIntegerValue(ElementId elementId)
        {
            if (elementId == null || elementId == ElementId.InvalidElementId)
                return -1;

            try
            {
                if (ValueProp != null)
                {
                    var v = ValueProp.GetValue(elementId);
                    if (v is int i) return i;
                    if (v is long l) return l;
                }

                if (IntegerValueProp != null)
                {
                    var v = IntegerValueProp.GetValue(elementId);
                    if (v is int i) return i;
                    if (v is long l) return l;
                }
            }
            catch { }

            try
            {
                var s = elementId.ToString();
                if (long.TryParse(s, out long n)) return n;
            }
            catch { }

            return -1;
        }

        public static string ToStableString(ElementId elementId)
        {
            long n = GetIntegerValue(elementId);
            return n >= 0 ? n.ToString() : (elementId?.ToString() ?? "");
        }
    }
}