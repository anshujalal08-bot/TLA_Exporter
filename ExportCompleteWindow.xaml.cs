using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;

namespace PdfExporter.UI
{
    public partial class ExportCompleteWindow : Window
    {
        private string _primaryFolder;
        private string _pdfFolder;
        private string _dwgFolder;
        private string _nwcFolder;
        private string _ifcFolder;

        public ExportCompleteWindow()
        {
            InitializeComponent();
            
            // Apply current theme
            Loaded += (s, e) => ThemeManager.ApplyTheme(this);
        }

        public void SetResults(
            int pdfCount, int dwgCount, int nwcCount, int ifcCount,
            string outputFolder,
            string pdfFolder, string dwgFolder, string nwcFolder, string ifcFolder,
            string errors,
            TimeSpan exportTime)
        {
            // Set counts
            if (pdfCount > 0)
            {
                PdfCount.Text = $"{pdfCount} file{(pdfCount > 1 ? "s" : "")} exported";
            }
            else
            {
                PdfCount.Text = "Not exported";
                PdfCount.Foreground = new SolidColorBrush(Colors.Gray);
            }

            if (dwgCount > 0)
            {
                DwgCount.Text = $"{dwgCount} file{(dwgCount > 1 ? "s" : "")} exported";
            }
            else
            {
                DwgCount.Text = "Not exported";
                DwgCount.Foreground = new SolidColorBrush(Colors.Gray);
            }

            if (nwcCount > 0)
            {
                NwcCount.Text = $"{nwcCount} file{(nwcCount > 1 ? "s" : "")} exported";
            }
            else
            {
                NwcCount.Text = "Not exported";
                NwcCount.Foreground = new SolidColorBrush(Colors.Gray);
            }

            if (ifcCount > 0)
            {
                IfcCount.Text = $"{ifcCount} file{(ifcCount > 1 ? "s" : "")} exported";
            }
            else
            {
                IfcCount.Text = "Not exported";
                IfcCount.Foreground = new SolidColorBrush(Colors.Gray);
            }

            // Calculate total
            int totalCount = pdfCount + dwgCount + nwcCount + ifcCount;

            // Set title based on results
            if (!string.IsNullOrWhiteSpace(errors))
            {
                StatusIcon.Text = "⚠️"; // Warning icon
                MainTitle.Text = "Export Completed with Warnings";
                SubTitle.Text = $"{totalCount} file{(totalCount != 1 ? "s" : "")} exported with some warnings";

                ErrorsSection.Visibility = Visibility.Visible;
                ErrorsTextBox.Text = errors;
            }
            else if (totalCount == 0)
            {
                StatusIcon.Text = "❌"; // Error icon
                MainTitle.Text = "Export Failed";
                SubTitle.Text = "No files were exported";
            }
            else
            {
                StatusIcon.Text = "📋"; // Success icon (document)
                MainTitle.Text = "Export Completed Successfully!";
                SubTitle.Text = $"{totalCount} file{(totalCount != 1 ? "s" : "")} exported successfully";
            }

            // Set folders
            _primaryFolder = outputFolder;
            _pdfFolder = pdfFolder;
            _dwgFolder = dwgFolder;
            _nwcFolder = nwcFolder;
            _ifcFolder = ifcFolder;

            // Show folder panels based on what was exported
            bool sameFolders = (pdfFolder == outputFolder || string.IsNullOrEmpty(pdfFolder)) &&
                              (dwgFolder == outputFolder || string.IsNullOrEmpty(dwgFolder)) &&
                              (nwcFolder == outputFolder || string.IsNullOrEmpty(nwcFolder)) &&
                              (ifcFolder == outputFolder || string.IsNullOrEmpty(ifcFolder));

            if (sameFolders)
            {
                // Show single main folder
                MainFolderPanel.Visibility = Visibility.Visible;
                MainFolderPath.Text = outputFolder;
            }
            else
            {
                // Show individual folders
                if (pdfCount > 0 && !string.IsNullOrWhiteSpace(pdfFolder))
                {
                    PdfFolderPanel.Visibility = Visibility.Visible;
                    PdfFolderPath.Text = pdfFolder;
                }

                if (dwgCount > 0 && !string.IsNullOrWhiteSpace(dwgFolder))
                {
                    DwgFolderPanel.Visibility = Visibility.Visible;
                    DwgFolderPath.Text = dwgFolder;
                }

                if (nwcCount > 0 && !string.IsNullOrWhiteSpace(nwcFolder))
                {
                    NwcFolderPanel.Visibility = Visibility.Visible;
                    NwcFolderPath.Text = nwcFolder;
                }

                if (ifcCount > 0 && !string.IsNullOrWhiteSpace(ifcFolder))
                {
                    IfcFolderPanel.Visibility = Visibility.Visible;
                    IfcFolderPath.Text = ifcFolder;
                }
            }

            // Export time
            ExportTime.Text = $"Export completed in {exportTime.TotalSeconds:F1} seconds";

            // Build details
            BuildDetailsText(pdfCount, dwgCount, nwcCount, ifcCount, exportTime);
        }

        private void BuildDetailsText(int pdfCount, int dwgCount, int nwcCount, int ifcCount, TimeSpan exportTime)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== EXPORT DETAILS ===");
            sb.AppendLine($"Date/Time: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"Duration: {exportTime.TotalSeconds:F1} seconds");
            sb.AppendLine();

            sb.AppendLine("Files Exported:");
            if (pdfCount > 0) sb.AppendLine($"  • PDF: {pdfCount} files");
            if (dwgCount > 0) sb.AppendLine($"  • DWG: {dwgCount} files");
            if (nwcCount > 0) sb.AppendLine($"  • NWC: {nwcCount} files");
            if (ifcCount > 0) sb.AppendLine($"  • IFC: {ifcCount} files");
            sb.AppendLine($"  • Total: {pdfCount + dwgCount + nwcCount + ifcCount} files");

            sb.AppendLine();
            sb.AppendLine("Output Locations:");
            if (!string.IsNullOrWhiteSpace(_pdfFolder)) sb.AppendLine($"  • PDF: {_pdfFolder}");
            if (!string.IsNullOrWhiteSpace(_dwgFolder)) sb.AppendLine($"  • DWG: {_dwgFolder}");
            if (!string.IsNullOrWhiteSpace(_nwcFolder)) sb.AppendLine($"  • NWC: {_nwcFolder}");
            if (!string.IsNullOrWhiteSpace(_ifcFolder)) sb.AppendLine($"  • IFC: {_ifcFolder}");

            DetailsTextBox.Text = sb.ToString();
        }

        private void OpenFolder(string folder)
        {
            if (!string.IsNullOrWhiteSpace(folder) && Directory.Exists(folder))
            {
                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = folder,
                        UseShellExecute = true,
                        Verb = "open"
                    });
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Failed to open folder: {ex.Message}", "Error",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void OpenPrimaryFolder_Click(object sender, RoutedEventArgs e)
        {
            OpenFolder(_primaryFolder);
        }

        private void OpenMainFolder_Click(object sender, RoutedEventArgs e)
        {
            OpenFolder(_primaryFolder);
        }

        private void OpenPdfFolder_Click(object sender, RoutedEventArgs e)
        {
            OpenFolder(_pdfFolder);
        }

        private void OpenDwgFolder_Click(object sender, RoutedEventArgs e)
        {
            OpenFolder(_dwgFolder);
        }

        private void OpenNwcFolder_Click(object sender, RoutedEventArgs e)
        {
            OpenFolder(_nwcFolder);
        }

        private void OpenIfcFolder_Click(object sender, RoutedEventArgs e)
        {
            OpenFolder(_ifcFolder);
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
            Close();
        }
    }
}