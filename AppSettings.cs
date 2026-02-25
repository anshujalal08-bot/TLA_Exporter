using System;
using System.IO;
using System.Xml.Serialization;

namespace PdfExporter.App
{
    /// <summary>
    /// Application-wide settings that persist between sessions
    /// </summary>
    [Serializable]
    public class AppSettings
    {
        private static readonly string SettingsFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "TangentExporter");

        private static readonly string SettingsFile = Path.Combine(SettingsFolder, "AppSettings.xml");

        /// <summary>
        /// Skip showing the splash screen on startup
        /// </summary>
        public bool SkipSplashScreen { get; set; } = false;

        /// <summary>
        /// Default constructor
        /// </summary>
        public AppSettings()
        {
            SkipSplashScreen = false;
        }

        /// <summary>
        /// Load settings from disk, or return default settings if file doesn't exist
        /// </summary>
        public static AppSettings Load()
        {
            try
            {
                if (!File.Exists(SettingsFile))
                    return new AppSettings();

                var serializer = new XmlSerializer(typeof(AppSettings));
                using (var reader = new StreamReader(SettingsFile))
                {
                    return (AppSettings)serializer.Deserialize(reader);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to load app settings: {ex.Message}");
                return new AppSettings();
            }
        }

        /// <summary>
        /// Save settings to disk
        /// </summary>
        public void Save()
        {
            try
            {
                Directory.CreateDirectory(SettingsFolder);

                var serializer = new XmlSerializer(typeof(AppSettings));
                using (var writer = new StreamWriter(SettingsFile))
                {
                    serializer.Serialize(writer, this);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to save app settings: {ex.Message}");
            }
        }

        /// <summary>
        /// Get the singleton instance (for quick access)
        /// </summary>
        private static AppSettings _instance;
        public static AppSettings Instance
        {
            get
            {
                if (_instance == null)
                    _instance = Load();
                return _instance;
            }
        }

        /// <summary>
        /// Save the singleton instance
        /// </summary>
        public static void SaveInstance()
        {
            Instance.Save();
        }

        /// <summary>
        /// Reload settings from disk
        /// </summary>
        public static void Reload()
        {
            _instance = Load();
        }
    }
}
