using System;
using System.Collections.Generic;
using System.Windows.Media;

namespace PdfExporter.TableGen
{
    /// <summary>
    /// Generates drawing commands from Excel range data for Revit element creation.
    /// Converts Excel pixel dimensions to inches (which are then converted to feet in ViewHandler).
    /// </summary>
    public class DrawingCommandGenerator
    {
        // Excel uses 96 DPI by default
        private const double PixelsPerInch = 96.0;

        /// <summary>
        /// Generates all drawing commands from Excel range data
        /// </summary>
        /// <param name="rangeInfo">Excel range data</param>
        /// <param name="startX">Starting X position in inches</param>
        /// <param name="startY">Starting Y position in inches</param>
        /// <param name="settings">Table appearance settings</param>
        /// <returns>List of drawing commands for Revit</returns>
        public List<CellInfo> GenerateCommands(
            NamedRangeInfo rangeInfo,
            double startX,
            double startY,
            TableSettings settings)
        {
            var commands = new List<CellInfo>();

            if (rangeInfo?.Cells == null || rangeInfo.Cells.Count == 0)
                return commands;

            // Track current position
            double currentY = startY;

            // Process each row
            for (int rowIndex = 0; rowIndex < rangeInfo.Cells.Count; rowIndex++)
            {
                var row = rangeInfo.Cells[rowIndex];
                double currentX = startX;
                double rowHeight = 0;

                // First pass: calculate row height (max of all cells in row)
                foreach (var cell in row)
                {
                    double cellHeight = PixelsToInches(cell.RowHeight);
                    rowHeight = Math.Max(rowHeight, cellHeight);
                }

                // Ensure minimum row height
                if (rowHeight < 0.15) rowHeight = 0.15; // ~0.15 inches minimum

                // Second pass: create cell commands
                for (int colIndex = 0; colIndex < row.Count; colIndex++)
                {
                    var cellData = row[colIndex];
                    double cellWidth = PixelsToInches(cellData.ColumnWidth);
                    double cellHeight = rowHeight;

                    // Ensure minimum column width
                    if (cellWidth < 0.3) cellWidth = 0.3; // ~0.3 inches minimum

                    // Handle merged cells - skip continuation cells
                    if (cellData.IsMerged && cellData.MergeColSpan == 0 && cellData.MergeRowSpan == 0)
                    {
                        currentX += cellWidth;
                        continue;
                    }

                    // Handle merged cells - expand width/height for first cell
                    if (cellData.IsMerged)
                    {
                        if (cellData.MergeColSpan > 1)
                            cellWidth *= cellData.MergeColSpan;
                        if (cellData.MergeRowSpan > 1)
                            cellHeight *= cellData.MergeRowSpan;
                    }

                    // Create text cell command
                    var textCmd = CreateTextCellCommand(
                        cellData,
                        currentX, currentY,
                        cellWidth, cellHeight,
                        rowIndex == 0 && settings.BoldHeaders,
                        settings);

                    if (textCmd != null)
                        commands.Add(textCmd);

                    // Create border commands if enabled
                    if (settings.ShowBorders)
                    {
                        var borderCmds = CreateBorderCommands(
                            currentX, currentY,
                            cellWidth, cellHeight,
                            cellData,
                            settings.BorderStyle,
                            settings.BorderColor);

                        commands.AddRange(borderCmds);
                    }

                    currentX += cellWidth;
                }

                currentY -= rowHeight; // Move down (Y decreases in Revit)
            }

            // Remove duplicate border lines
            commands = RemoveDuplicateBorders(commands);

            return commands;
        }

        /// <summary>
        /// Creates a text cell command with optional background
        /// </summary>
        private CellInfo CreateTextCellCommand(
            CellData cellData,
            double x, double y,
            double width, double height,
            bool forceHeader,
            TableSettings settings)
        {
            bool showBackground = settings.ShowCellBackgrounds && cellData.HasBackground;
            Color bgColor = cellData.BackgroundColor;
            Color textColor = cellData.TextColor;

            // Apply header styling for first row
            if (forceHeader)
            {
                if (settings.HeaderBackgroundColor != Colors.Transparent)
                {
                    bgColor = settings.HeaderBackgroundColor;
                    showBackground = true;
                }
                if (settings.HeaderTextColor != Colors.Black)
                {
                    textColor = settings.HeaderTextColor;
                }
            }

            return new CellInfo
            {
                InputType = InputTypes.TextCell,
                X = x,
                Y = y,
                Width = width,
                Height = height,
                TextContent = cellData.DisplayText ?? cellData.Value ?? "",
                BackgroundColor = bgColor,
                TextColor = textColor,
                FontSize = cellData.FontSize > 0 ? cellData.FontSize : 10,
                IsBold = cellData.IsBold || forceHeader,
                IsItalic = cellData.IsItalic,
                ShowBackground = showBackground,
                HAlign = cellData.HAlign
            };
        }

        /// <summary>
        /// Creates border line commands for a cell
        /// </summary>
        private List<CellInfo> CreateBorderCommands(
            double x, double y,
            double width, double height,
            CellData cellData,
            BorderLineStyles defaultStyle,
            Color defaultColor)
        {
            var commands = new List<CellInfo>();

            // Top border
            var topStyle = cellData.TopBorder?.Style ?? defaultStyle;
            if (topStyle != BorderLineStyles.None)
            {
                commands.Add(new CellInfo
                {
                    InputType = InputTypes.BorderLine,
                    StartX = x,
                    StartY = y,
                    EndX = x + width,
                    EndY = y,
                    BorderLineStyle = topStyle,
                    BorderColor = cellData.TopBorder?.Color ?? defaultColor
                });
            }

            // Right border
            var rightStyle = cellData.RightBorder?.Style ?? defaultStyle;
            if (rightStyle != BorderLineStyles.None)
            {
                commands.Add(new CellInfo
                {
                    InputType = InputTypes.BorderLine,
                    StartX = x + width,
                    StartY = y,
                    EndX = x + width,
                    EndY = y - height,
                    BorderLineStyle = rightStyle,
                    BorderColor = cellData.RightBorder?.Color ?? defaultColor
                });
            }

            // Bottom border
            var bottomStyle = cellData.BottomBorder?.Style ?? defaultStyle;
            if (bottomStyle != BorderLineStyles.None)
            {
                commands.Add(new CellInfo
                {
                    InputType = InputTypes.BorderLine,
                    StartX = x,
                    StartY = y - height,
                    EndX = x + width,
                    EndY = y - height,
                    BorderLineStyle = bottomStyle,
                    BorderColor = cellData.BottomBorder?.Color ?? defaultColor
                });
            }

            // Left border
            var leftStyle = cellData.LeftBorder?.Style ?? defaultStyle;
            if (leftStyle != BorderLineStyles.None)
            {
                commands.Add(new CellInfo
                {
                    InputType = InputTypes.BorderLine,
                    StartX = x,
                    StartY = y,
                    EndX = x,
                    EndY = y - height,
                    BorderLineStyle = leftStyle,
                    BorderColor = cellData.LeftBorder?.Color ?? defaultColor
                });
            }

            return commands;
        }

        /// <summary>
        /// Removes duplicate border lines that overlap
        /// </summary>
        private List<CellInfo> RemoveDuplicateBorders(List<CellInfo> commands)
        {
            var textCommands = new List<CellInfo>();
            var borderCommands = new List<CellInfo>();

            foreach (var cmd in commands)
            {
                if (cmd.InputType == InputTypes.BorderLine)
                    borderCommands.Add(cmd);
                else
                    textCommands.Add(cmd);
            }

            // Remove duplicate borders using a hash set
            var uniqueBorders = new List<CellInfo>();
            var seenLines = new HashSet<string>();

            foreach (var cmd in borderCommands)
            {
                // Normalize line direction (always left-to-right or top-to-bottom)
                double minX = Math.Min(cmd.StartX, cmd.EndX);
                double maxX = Math.Max(cmd.StartX, cmd.EndX);
                double minY = Math.Min(cmd.StartY, cmd.EndY);
                double maxY = Math.Max(cmd.StartY, cmd.EndY);

                // Create a key with rounded values to handle floating point imprecision
                string key = $"{Math.Round(minX, 4)}_{Math.Round(minY, 4)}_{Math.Round(maxX, 4)}_{Math.Round(maxY, 4)}";

                if (!seenLines.Contains(key))
                {
                    seenLines.Add(key);
                    uniqueBorders.Add(cmd);
                }
            }

            // Combine text commands and unique border commands
            textCommands.AddRange(uniqueBorders);
            return textCommands;
        }

        /// <summary>
        /// Converts Excel pixels to inches (96 DPI)
        /// </summary>
        private double PixelsToInches(double pixels)
        {
            return pixels / PixelsPerInch;
        }
    }
}
