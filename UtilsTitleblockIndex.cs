using Autodesk.Revit.DB;
using System;
using System.Collections.Generic;
using System.Linq;

namespace PdfExporter.Utils
{
    public sealed class TitleblockIndex
    {
        private readonly Dictionary<long, string> _byOwnerViewId = new Dictionary<long, string>();

        private TitleblockIndex() { }

        public static TitleblockIndex Build(Document doc)
        {
            var idx = new TitleblockIndex();
            try
            {
                var tbs = new FilteredElementCollector(doc)
                  .OfCategory(BuiltInCategory.OST_TitleBlocks)
                  .WhereElementIsNotElementType()
                  .Cast<FamilyInstance>()
                  .ToList();

                foreach (var tb in tbs)
                {
                    long key = ElementIdUtil.GetIntegerValue(tb.OwnerViewId);
                    if (key < 0) continue;

                    if (_TryGetSizeLabel(tb, out string label))
                    {
                        if (!idx._byOwnerViewId.ContainsKey(key))
                            idx._byOwnerViewId[key] = label;
                    }
                }
            }
            catch { }
            return idx;
        }

        public string GetSizeString(ElementId sheetId)
        {
            long key = ElementIdUtil.GetIntegerValue(sheetId);
            if (key >= 0 && _byOwnerViewId.TryGetValue(key, out string v)) return v;
            return "";
        }

        private static bool _TryGetSizeLabel(FamilyInstance tb, out string label)
        {
            label = "";
            try
            {
                double wFt = tb.get_Parameter(BuiltInParameter.SHEET_WIDTH)?.AsDouble() ?? 0;
                double hFt = tb.get_Parameter(BuiltInParameter.SHEET_HEIGHT)?.AsDouble() ?? 0;
                if (wFt <= 0 || hFt <= 0) return false;

                double w = Math.Max(wFt, hFt) * 304.8;
                double h = Math.Min(wFt, hFt) * 304.8;

                string name = _MatchStandard(w, h);
                label = string.IsNullOrEmpty(name) ? Math.Round(w) + " x " + Math.Round(h) + " mm" : name;
                return true;
            }
            catch { return false; }
        }

        private static string _MatchStandard(double wmm, double hmm)
        {
            var iso = new (string n, double w, double h)[] {
                ("ISO A0",1189,841), ("ISO A1",841,594), ("ISO A2",594,420),
                ("ISO A3",420,297), ("ISO A4",297,210)
            };
            double IN = 25.4;
            var arch = new (string n, double w, double h)[] {
                ("Arch E",48*IN,36*IN), ("Arch E1",42*IN,30*IN), ("Arch D",36*IN,24*IN),
                ("Arch C",24*IN,18*IN), ("Arch B",18*IN,12*IN), ("Arch A",12*IN,9*IN)
            };

            if (_Try(wmm, hmm, iso, 6, out string a)) return a;
            if (_Try(wmm, hmm, arch, 6, out string b)) return b;
            return null;
        }

        private static bool _Try(double w, double h, (string n, double w, double h)[] list, double tol, out string name)
        {
            for (int i = 0; i < list.Length; i++)
            {
                var s = list[i];
                if (Math.Abs(w - s.w) <= tol && Math.Abs(h - s.h) <= tol) { name = s.n; return true; }
            }
            name = null;
            return false;
        }
    }
}