using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace PdfExporter.UI
{
    public partial class SaveSetDialog : Window
    {
        public string SetName { get; private set; }

        public SaveSetDialog(IEnumerable<string> existingSets)
        {
            InitializeComponent();

            if (existingSets != null)
            {
                foreach (var set in existingSets.OrderBy(s => s))
                {
                    CmbSetName.Items.Add(set);
                }
            }

            CmbSetName.Focus();
            
            // Apply current theme
            Loaded += (s, e) => ThemeManager.ApplyTheme(this);
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            SetName = CmbSetName.Text?.Trim();

            if (string.IsNullOrWhiteSpace(SetName))
            {
                MessageBox.Show("Please enter a set name.", "Validation Error",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                CmbSetName.Focus();
                return;
            }

            // Validate set name (no invalid characters)
            if (SetName.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0)
            {
                MessageBox.Show("Set name contains invalid characters.", "Validation Error",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                CmbSetName.Focus();
                return;
            }

            // If overwriting existing set, confirm
            if (CmbSetName.Items.Contains(SetName))
            {
                var result = MessageBox.Show(
                    $"A set named '{SetName}' already exists. Overwrite it?",
                    "Confirm Overwrite",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (result != MessageBoxResult.Yes)
                {
                    CmbSetName.Focus();
                    return;
                }
            }

            DialogResult = true;
            Close();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}