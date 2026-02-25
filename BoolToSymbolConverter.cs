using System;
using System.Globalization;
using System.Windows.Data;

namespace PdfExporter.UI
{
    /// <summary>
    /// Converter for displaying checkmark or cross symbol instead of True/False
    /// </summary>
    public class BoolToSymbolConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is bool boolValue)
            {
                return boolValue ? "✓" : "✘";
            }
            return "✘";
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is string str)
            {
                return str == "✓";
            }
            return false;
        }
    }
}