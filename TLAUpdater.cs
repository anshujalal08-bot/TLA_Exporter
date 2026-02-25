using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Threading.Tasks;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using WinForms = System.Windows.Forms;

namespace PdfExporter
{
    /// <summary>
    /// Auto-update service for TLA Exporter Revit Plugin
    /// </summary>
    public class TLAUpdater
    {
        // =============================================
        // CONFIGURATION - UPDATE THESE FOR NEW RELEASES
        // =============================================
        public const string CurrentVersion = "2.0";
        public const string AppName = "TLA_Exporter";
        
        // Server configuration
        private const string ServerUrl = "http://141.145.153.32:5000";
        private const string ApiKey = "Tangent@2026";

        /// <summary>
        /// Check for updates - returns update info if available
        /// </summary>
        public static UpdateInfo CheckForUpdate()
        {
            try
            {
                var url = $"{ServerUrl}/api/update/check?currentVersion={CurrentVersion}&appName={AppName}";
                
                var request = (HttpWebRequest)WebRequest.Create(url);
                request.Method = "GET";
                request.Timeout = 15000; // 15 seconds
                request.Headers.Add("X-API-Key", ApiKey);

                using (var response = (HttpWebResponse)request.GetResponse())
                using (var stream = response.GetResponseStream())
                {
                    if (stream == null) return null;
                    
                    var serializer = new DataContractJsonSerializer(typeof(UpdateInfo));
                    return (UpdateInfo)serializer.ReadObject(stream);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"TLA Update check failed: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Check for updates asynchronously
        /// </summary>
        public static Task<UpdateInfo> CheckForUpdateAsync()
        {
            return Task.Run(() => CheckForUpdate());
        }

        /// <summary>
        /// Download the installer
        /// </summary>
        public static bool DownloadInstaller(Action<int> progressCallback = null)
        {
            try
            {
                // Create temp folder
                var tempPath = Path.Combine(Path.GetTempPath(), "TLA_Exporter_Update");
                Directory.CreateDirectory(tempPath);
                var installerPath = Path.Combine(tempPath, "TLA_Exporter_Setup.exe");

                var url = $"{ServerUrl}/api/update/download?appName={AppName}";
                
                using (var client = new WebClient())
                {
                    client.Headers.Add("X-API-Key", ApiKey);
                    
                    if (progressCallback != null)
                    {
                        client.DownloadProgressChanged += (s, e) => progressCallback(e.ProgressPercentage);
                    }
                    
                    // Synchronous download
                    client.DownloadFile(url, installerPath);
                }

                // Show message
                WinForms.MessageBox.Show(
                    "Download complete!\n\n" +
                    "IMPORTANT: Please CLOSE REVIT now.\n" +
                    "The installer will start after you click OK.",
                    "TLA Exporter Update",
                    WinForms.MessageBoxButtons.OK,
                    WinForms.MessageBoxIcon.Information);

                // Run installer
                Process.Start(new ProcessStartInfo
                {
                    FileName = installerPath,
                    Arguments = "/SILENT",
                    UseShellExecute = true
                });

                return true;
            }
            catch (Exception ex)
            {
                WinForms.MessageBox.Show($"Update failed: {ex.Message}", "TLA Exporter Update Error",
                    WinForms.MessageBoxButtons.OK, WinForms.MessageBoxIcon.Error);
                return false;
            }
        }

        /// <summary>
        /// Check and prompt user for update
        /// </summary>
        public static void CheckAndPromptUpdate()
        {
            try
            {
                var updateInfo = CheckForUpdate();

                if (updateInfo != null && updateInfo.UpdateAvailable)
                {
                    var message = $"🎉 A new version of TLA Exporter is available!\n\n" +
                                  $"Current version: {CurrentVersion}\n" +
                                  $"New version: {updateInfo.LatestVersion}\n\n" +
                                  $"What's New:\n{updateInfo.ReleaseNotes}\n\n" +
                                  $"Do you want to update now?";

                    var result = WinForms.MessageBox.Show(message, "TLA Exporter Update Available",
                        WinForms.MessageBoxButtons.YesNo, WinForms.MessageBoxIcon.Information);

                    if (result == WinForms.DialogResult.Yes)
                    {
                        DownloadInstaller();
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"TLA Update error: {ex.Message}");
            }
        }

        /// <summary>
        /// Check and prompt user for update asynchronously (non-blocking)
        /// </summary>
        public static void CheckAndPromptUpdateAsync()
        {
            Task.Run(() => CheckAndPromptUpdate());
        }

        /// <summary>
        /// Check if update is available (silent, no UI)
        /// </summary>
        public static bool HasUpdate()
        {
            try
            {
                var updateInfo = CheckForUpdate();
                return updateInfo?.UpdateAvailable ?? false;
            }
            catch
            {
                return false;
            }
        }
    }

    /// <summary>
    /// Update information from server
    /// </summary>
    [DataContract]
    public class UpdateInfo
    {
        [DataMember(Name = "appName")]
        public string AppName { get; set; }

        [DataMember(Name = "updateAvailable")]
        public bool UpdateAvailable { get; set; }

        [DataMember(Name = "latestVersion")]
        public string LatestVersion { get; set; }

        [DataMember(Name = "currentVersion")]
        public string CurrentVersion { get; set; }

        [DataMember(Name = "releaseNotes")]
        public string ReleaseNotes { get; set; }

        [DataMember(Name = "downloadUrl")]
        public string DownloadUrl { get; set; }
    }
}
