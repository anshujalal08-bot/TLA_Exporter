// Copyright 2026 Tangent Landscape Architecture
// Licensed under the Apache License, Version 2.0

using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WpfComboBox = System.Windows.Controls.ComboBox;
using WpfTextBox = System.Windows.Controls.TextBox;
using MediaColor = System.Windows.Media.Color;

namespace PdfExporter.Commands
{
    [Transaction(TransactionMode.Manual)]
    public class ParameterStamperCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                UIDocument uiDoc = commandData.Application.ActiveUIDocument;
                if (uiDoc == null || uiDoc.Document == null)
                {
                    TaskDialog.Show("Parameter Stamper", "Please open a project first.");
                    return Result.Cancelled;
                }

                Document doc = uiDoc.Document;

                List<ViewSheet> sheets = null;
                try
                {
                    sheets = new FilteredElementCollector(doc)
                        .OfClass(typeof(ViewSheet))
                        .Cast<ViewSheet>()
                        .Where(s => s != null)
                        .OrderBy(s => s.SheetNumber)
                        .ToList();
                }
                catch (Exception ex)
                {
                    TaskDialog.Show("Parameter Stamper", "Error collecting sheets:\n" + ex.Message);
                    return Result.Failed;
                }

                if (sheets == null || sheets.Count == 0)
                {
                    TaskDialog.Show("Parameter Stamper", "No sheets found in the project.");
                    return Result.Cancelled;
                }

                List<string> writableParams = null;
                try
                {
                    writableParams = GetWritableParameters(sheets);
                }
                catch (Exception ex)
                {
                    TaskDialog.Show("Parameter Stamper", "Error reading parameters:\n" + ex.Message);
                    return Result.Failed;
                }

                if (writableParams == null || writableParams.Count == 0)
                {
                    TaskDialog.Show("Parameter Stamper", "No writable text parameters found on sheets.");
                    return Result.Cancelled;
                }

                // Build simple data for dialog (avoid passing Revit objects to WPF)
                var sheetData = new List<SheetInfo>();
                foreach (var sh in sheets)
                {
                    try
                    {
                        sheetData.Add(new SheetInfo
                        {
                            Id = sh.Id.IntegerValue,
                            Number = sh.SheetNumber ?? "",
                            Name = sh.Name ?? ""
                        });
                    }
                    catch { }
                }

                var dialog = new ParameterStamperDialog(sheetData, writableParams);
                bool? result = dialog.ShowDialog();
                if (result != true)
                    return Result.Cancelled;

                string paramName = dialog.SelectedParameter;
                string value = dialog.StampValue;
                var selectedIds = dialog.SelectedSheetIds;

                if (string.IsNullOrEmpty(paramName) || selectedIds == null || selectedIds.Count == 0)
                    return Result.Cancelled;

                // Find matching sheets
                var selectedSheets = sheets.Where(s => selectedIds.Contains(s.Id.IntegerValue)).ToList();

                int successCount = 0;
                int failCount = 0;
                var errors = new List<string>();

                using (Transaction trans = new Transaction(doc, "Parameter Stamper"))
                {
                    trans.Start();
                    foreach (var sheet in selectedSheets)
                    {
                        try
                        {
                            Parameter param = null;
                            try { param = sheet.LookupParameter(paramName); } catch { }
                            if (param == null)
                            {
                                try
                                {
                                    foreach (Parameter p in sheet.Parameters)
                                    {
                                        try { if (p.Definition != null && p.Definition.Name == paramName) { param = p; break; } } catch { }
                                    }
                                }
                                catch { }
                            }

                            if (param != null && !param.IsReadOnly)
                            {
                                bool set = false;
                                switch (param.StorageType)
                                {
                                    case StorageType.String:
                                        set = param.Set(value);
                                        break;
                                    case StorageType.Integer:
                                        // Handle Yes/No (boolean) parameters
                                        string valLower = (value ?? "").Trim().ToLower();
                                        if (valLower == "yes" || valLower == "true" || valLower == "1")
                                            set = param.Set(1);
                                        else if (valLower == "no" || valLower == "false" || valLower == "0")
                                            set = param.Set(0);
                                        else if (int.TryParse(value, out int iv))
                                            set = param.Set(iv);
                                        else
                                            set = param.Set(1); // Default to Yes for non-numeric input on integer params
                                        break;
                                    case StorageType.Double:
                                        if (double.TryParse(value, out double dv)) set = param.Set(dv);
                                        break;
                                }
                                if (set) successCount++;
                                else { failCount++; errors.Add(sheet.SheetNumber + ": Could not set value"); }
                            }
                            else
                            {
                                failCount++;
                                errors.Add(sheet.SheetNumber + ": Parameter not found or read-only");
                            }
                        }
                        catch (Exception ex)
                        {
                            failCount++;
                            errors.Add(sheet.SheetNumber + ": " + ex.Message);
                        }
                    }
                    trans.Commit();
                }

                string resultMsg = "Parameter '" + paramName + "' stamped on " + successCount + " of " + selectedSheets.Count + " sheets.";
                if (failCount > 0)
                    resultMsg += "\n\n" + failCount + " failed:\n" + string.Join("\n", errors.Take(10));

                TaskDialog.Show("Parameter Stamper", resultMsg);

                try { AppLogger.Info("Parameter Stamper: '" + paramName + "' = '" + value + "' on " + successCount + "/" + selectedSheets.Count + " sheets"); } catch { }
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                try { AppLogger.Error("Parameter Stamper failed", ex); } catch { }
                message = ex.Message;
                TaskDialog.Show("Pdf Export - Error", "Parameter Stamper failed:\n\n" + ex.Message);
                return Result.Failed;
            }
        }

        private List<string> GetWritableParameters(List<ViewSheet> sheets)
        {
            var names = new HashSet<string>();

            // Check first few sheets for parameters
            foreach (var sheet in sheets.Take(3))
            {
                try
                {
                    foreach (Parameter p in sheet.Parameters)
                    {
                        try
                        {
                            if (p == null) continue;
                            if (p.IsReadOnly) continue;
                            if (p.StorageType != StorageType.String &&
                                p.StorageType != StorageType.Integer &&
                                p.StorageType != StorageType.Double) continue;
                            if (p.Definition == null) continue;
                            string n = p.Definition.Name;
                            if (!string.IsNullOrWhiteSpace(n))
                                names.Add(n);
                        }
                        catch { }
                    }
                }
                catch { }
            }

            return names.OrderBy(n => n).ToList();
        }
    }

    // Simple data class to pass to WPF (avoids Revit API objects in UI thread)
    internal class SheetInfo
    {
        public int Id { get; set; }
        public string Number { get; set; }
        public string Name { get; set; }
        public string Display { get { return Number + " - " + Name; } }
    }

    internal class ParameterStamperDialog : Window
    {
        private readonly List<SheetInfo> _allSheets;
        private System.Windows.Controls.ListBox _sheetList;
        private WpfComboBox _paramCombo;
        private WpfTextBox _valueBox;
        private TextBlock _previewText;
        private CheckBox _selectAllCheck;

        public string SelectedParameter { get; private set; }
        public string StampValue { get; private set; }
        public List<int> SelectedSheetIds { get; private set; } = new List<int>();

        public ParameterStamperDialog(List<SheetInfo> sheets, List<string> parameters)
        {
            _allSheets = sheets;
            Title = "Parameter Stamper - TLA Tools";
            Width = 550;
            Height = 600;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            try
            {
                Background = new SolidColorBrush((MediaColor)ColorConverter.ConvertFromString("#F8F9FA"));
            }
            catch
            {
                Background = Brushes.WhiteSmoke;
            }

            var stack = new StackPanel { Margin = new Thickness(20) };

            // Title
            try
            {
                var titleBrush = new SolidColorBrush((MediaColor)ColorConverter.ConvertFromString("#202124"));
                stack.Children.Add(new TextBlock
                {
                    Text = "Parameter Stamper",
                    FontSize = 18,
                    FontWeight = FontWeights.Bold,
                    Foreground = titleBrush,
                    Margin = new Thickness(0, 0, 0, 5)
                });
            }
            catch
            {
                stack.Children.Add(new TextBlock
                {
                    Text = "Parameter Stamper",
                    FontSize = 18,
                    FontWeight = FontWeights.Bold,
                    Margin = new Thickness(0, 0, 0, 5)
                });
            }

            stack.Children.Add(new TextBlock
            {
                Text = "Batch-write a value to a parameter across selected sheets",
                FontSize = 12,
                Foreground = Brushes.Gray,
                Margin = new Thickness(0, 0, 0, 20)
            });

            // Parameter dropdown
            stack.Children.Add(new TextBlock { Text = "Parameter:", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 5) });
            _paramCombo = new WpfComboBox { Height = 30, Margin = new Thickness(0, 0, 0, 15), FontSize = 13 };
            foreach (var p in parameters)
                _paramCombo.Items.Add(p);
            if (_paramCombo.Items.Count > 0)
                _paramCombo.SelectedIndex = 0;
            _paramCombo.SelectionChanged += (s, e) => UpdatePreview();
            stack.Children.Add(_paramCombo);

            // Value input
            stack.Children.Add(new TextBlock { Text = "Value to stamp:", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 5) });
            _valueBox = new WpfTextBox
            {
                Height = 30,
                Margin = new Thickness(0, 0, 0, 5),
                FontSize = 13,
                Padding = new Thickness(8, 4, 8, 4)
            };
            _valueBox.TextChanged += (s, e) => UpdatePreview();
            stack.Children.Add(_valueBox);

            // Quick value buttons
            var quickPanel = new WrapPanel { Margin = new Thickness(0, 0, 0, 15) };
            string[] quickValues = new string[]
            {
                "FOR CONSTRUCTION", "FOR REVIEW", "PRELIMINARY", "ISSUED",
                "Yes", "No",
                DateTime.Now.ToString("dd/MM/yyyy"), DateTime.Now.ToString("yyyy-MM-dd")
            };
            foreach (string qv in quickValues)
            {
                var btn = new Button
                {
                    Content = qv,
                    Padding = new Thickness(8, 3, 8, 3),
                    Margin = new Thickness(0, 3, 5, 0),
                    FontSize = 11,
                    BorderThickness = new Thickness(1),
                    Cursor = System.Windows.Input.Cursors.Hand
                };
                string val = qv;
                btn.Click += (s, e) => { _valueBox.Text = val; };
                quickPanel.Children.Add(btn);
            }
            stack.Children.Add(quickPanel);

            // Preview
            _previewText = new TextBlock
            {
                FontSize = 11,
                Foreground = Brushes.Gray,
                Margin = new Thickness(0, 0, 0, 15),
                TextWrapping = TextWrapping.Wrap
            };
            stack.Children.Add(_previewText);

            // Sheet list header
            stack.Children.Add(new TextBlock { Text = "Select sheets:", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 5) });

            // Select All checkbox BEFORE list
            _selectAllCheck = new CheckBox { Content = "Select All", IsChecked = true, Margin = new Thickness(0, 0, 0, 5) };
            _selectAllCheck.Checked += (s, e) => SelectAllSheets(true);
            _selectAllCheck.Unchecked += (s, e) => SelectAllSheets(false);
            stack.Children.Add(_selectAllCheck);

            // Sheet list - using CheckListBox pattern instead of SelectionMode.Multiple
            _sheetList = new System.Windows.Controls.ListBox
            {
                Height = 200,
                FontSize = 12,
                SelectionMode = SelectionMode.Extended
            };
            foreach (var sh in _allSheets)
            {
                var cb = new CheckBox
                {
                    Content = sh.Display,
                    Tag = sh.Id,
                    IsChecked = true,
                    Margin = new Thickness(2)
                };
                cb.Checked += (s, e) => UpdatePreview();
                cb.Unchecked += (s, e) => UpdatePreview();
                _sheetList.Items.Add(cb);
            }
            stack.Children.Add(_sheetList);

            // Buttons
            var btnPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                Margin = new Thickness(0, 15, 0, 0)
            };

            var cancelBtn = new Button { Content = "Cancel", Width = 80, Height = 35, Margin = new Thickness(0, 0, 10, 0), FontSize = 13 };
            cancelBtn.Click += (s, e) => { DialogResult = false; Close(); };

            Button stampBtn = null;
            try
            {
                stampBtn = new Button
                {
                    Content = "Stamp",
                    Width = 120,
                    Height = 35,
                    FontSize = 13,
                    FontWeight = FontWeights.SemiBold,
                    Background = new SolidColorBrush((MediaColor)ColorConverter.ConvertFromString("#1A73E8")),
                    Foreground = Brushes.White,
                    BorderThickness = new Thickness(0)
                };
            }
            catch
            {
                stampBtn = new Button
                {
                    Content = "Stamp",
                    Width = 120,
                    Height = 35,
                    FontSize = 13,
                    FontWeight = FontWeights.SemiBold
                };
            }
            stampBtn.Click += OnStampClick;

            btnPanel.Children.Add(cancelBtn);
            btnPanel.Children.Add(stampBtn);
            stack.Children.Add(btnPanel);

            Content = new ScrollViewer { Content = stack };
            UpdatePreview();
        }

        private void SelectAllSheets(bool selected)
        {
            try
            {
                foreach (var item in _sheetList.Items)
                {
                    if (item is CheckBox cb)
                        cb.IsChecked = selected;
                }
            }
            catch { }
        }

        private List<int> GetCheckedSheetIds()
        {
            var ids = new List<int>();
            try
            {
                foreach (var item in _sheetList.Items)
                {
                    if (item is CheckBox cb && cb.IsChecked == true && cb.Tag is int id)
                        ids.Add(id);
                }
            }
            catch { }
            return ids;
        }

        private void UpdatePreview()
        {
            try
            {
                string param = _paramCombo != null && _paramCombo.SelectedItem != null ? _paramCombo.SelectedItem.ToString() : "?";
                string val = _valueBox != null ? _valueBox.Text : "";
                int count = GetCheckedSheetIds().Count;
                if (_previewText != null)
                    _previewText.Text = "Preview: Set \"" + param + "\" = \"" + val + "\" on " + count + " sheets";
            }
            catch { }
        }

        private void OnStampClick(object sender, RoutedEventArgs e)
        {
            SelectedParameter = _paramCombo.SelectedItem != null ? _paramCombo.SelectedItem.ToString() : null;
            StampValue = _valueBox.Text ?? "";
            SelectedSheetIds = GetCheckedSheetIds();

            if (string.IsNullOrEmpty(SelectedParameter))
            {
                System.Windows.MessageBox.Show("Please select a parameter.", "Parameter Stamper");
                return;
            }
            if (SelectedSheetIds.Count == 0)
            {
                System.Windows.MessageBox.Show("Please select at least one sheet.", "Parameter Stamper");
                return;
            }

            var msg = "Set \"" + SelectedParameter + "\" = \"" + StampValue + "\"\non " + SelectedSheetIds.Count + " sheets?";
            if (System.Windows.MessageBox.Show(msg, "Confirm Stamp", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                DialogResult = true;
                Close();
            }
        }
    }
}