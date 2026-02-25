using System.Windows;

namespace PdfExporter.UI
{
    public partial class ProfileNameWindow : Window
    {
        public string ProfileName { get; private set; }

        public ProfileNameWindow()
        {
            InitializeComponent();
            TxtProfileName.Focus();
            
            // Apply current theme
            Loaded += (s, e) => ThemeManager.ApplyTheme(this);
        }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            ProfileName = TxtProfileName.Text?.Trim();

            if (string.IsNullOrWhiteSpace(ProfileName))
            {
                MessageBox.Show("Please enter a profile name.", "Validation Error",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                TxtProfileName.Focus();
                return;
            }

            // Validate profile name (no invalid characters)
            if (ProfileName.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0)
            {
                MessageBox.Show("Profile name contains invalid characters.", "Validation Error",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                TxtProfileName.Focus();
                return;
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