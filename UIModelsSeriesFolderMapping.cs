using System;
using System.ComponentModel;
using System.Text.RegularExpressions;

namespace PdfExporter.UI.Models
{
    public class SeriesFolderMapping : INotifyPropertyChanged
    {
        private string _seriesRange;
        private string _folderName;

        public string SeriesRange
        {
            get => _seriesRange;
            set
            {
                if (_seriesRange == value) return;
                _seriesRange = value;
                OnPropertyChanged(nameof(SeriesRange));
                OnPropertyChanged(nameof(IsValid));
            }
        }

        public string FolderName
        {
            get => _folderName;
            set
            {
                if (_folderName == value) return;
                _folderName = value;
                OnPropertyChanged(nameof(FolderName));
            }
        }

        public bool IsValid => !string.IsNullOrWhiteSpace(SeriesRange);

        /// <summary>
        /// Checks if a sheet number matches this mapping's range.
        /// Supports formats like:
        /// - "A001-A105" (range from A001 to A105)
        /// - "A100-A199" (range)
        /// - "A*" or "A" (prefix match)
        /// - "A001" (exact match)
        /// </summary>
        public bool MatchesSheet(string sheetNumber)
        {
            if (string.IsNullOrWhiteSpace(SeriesRange) || string.IsNullOrWhiteSpace(sheetNumber))
                return false;

            string range = SeriesRange.Trim();
            string sheet = sheetNumber.Trim();

            // Check for range format (e.g., "A001-A105")
            if (range.Contains("-"))
            {
                var parts = range.Split(new[] { '-' }, 2);
                if (parts.Length == 2)
                {
                    string startRange = parts[0].Trim();
                    string endRange = parts[1].Trim();

                    // Extract prefix and numeric parts
                    string startPrefix, endPrefix;
                    int startNum, endNum;
                    
                    if (TryParseSheetNumber(startRange, out startPrefix, out startNum) &&
                        TryParseSheetNumber(endRange, out endPrefix, out endNum))
                    {
                        string sheetPrefix;
                        int sheetNum;
                        
                        if (TryParseSheetNumber(sheet, out sheetPrefix, out sheetNum))
                        {
                            // Check if prefix matches (case insensitive)
                            if (string.Equals(sheetPrefix, startPrefix, StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(sheetPrefix, endPrefix, StringComparison.OrdinalIgnoreCase))
                            {
                                // Check if number is in range
                                return sheetNum >= startNum && sheetNum <= endNum;
                            }
                        }
                    }
                    
                    // Fallback: simple string comparison
                    return string.Compare(sheet, startRange, StringComparison.OrdinalIgnoreCase) >= 0 &&
                           string.Compare(sheet, endRange, StringComparison.OrdinalIgnoreCase) <= 0;
                }
            }

            // Prefix match (e.g., "A*" or just "A")
            string prefix = range.TrimEnd('*', '?');
            return sheet.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Parses a sheet number into prefix and numeric parts.
        /// E.g., "A001" -> ("A", 1), "AB123" -> ("AB", 123)
        /// </summary>
        private bool TryParseSheetNumber(string sheetNumber, out string prefix, out int number)
        {
            prefix = "";
            number = 0;

            if (string.IsNullOrWhiteSpace(sheetNumber))
                return false;

            // Find where letters end and numbers begin
            var match = Regex.Match(sheetNumber, @"^([A-Za-z]*)(\d+)");
            if (match.Success)
            {
                prefix = match.Groups[1].Value;
                return int.TryParse(match.Groups[2].Value, out number);
            }

            return false;
        }

        public SeriesFolderMapping Clone()
        {
            return new SeriesFolderMapping
            {
                SeriesRange = this.SeriesRange,
                FolderName = this.FolderName
            };
        }

        public event PropertyChangedEventHandler PropertyChanged;
        protected void OnPropertyChanged(string name)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}