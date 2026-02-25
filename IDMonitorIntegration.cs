using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Timers;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Newtonsoft.Json;

namespace TLAExporter
{
    /// <summary>
    /// Tangent ID Monitor Integration
    /// Add this class to your TLA Exporter project and call Initialize() from your IExternalApplication.OnStartup()
    /// </summary>
    public static class IDMonitorIntegration
    {
        // Configuration - Update these values if needed
        private const string CLOUD_API_URL = "http://141.145.153.32:5000";
        private const string API_KEY = "Tangent@2026";
        private const int REPORT_INTERVAL_SECONDS = 30;

        private static Timer _reportTimer;
        private static HttpClient _httpClient;
        private static UIControlledApplication _uiApp;
        private static string _revitVersion = "";
        private static string _currentProject = "";

        // Track all open documents with their versions
        private static Dictionary<string, OpenProjectInfo> _openProjects = new Dictionary<string, OpenProjectInfo>();

        private static bool _isInitialized = false;

        private class OpenProjectInfo
        {
            public string ProjectName { get; set; }
            public string RevitVersion { get; set; }
            public string DocumentPath { get; set; }
        }

        /// <summary>
        /// Initialize the ID Monitor integration
        /// Call this from your IExternalApplication.OnStartup() method
        /// </summary>
        /// <param name="application">The UIControlledApplication from Revit</param>
        public static void Initialize(UIControlledApplication application)
        {
            if (_isInitialized) return;

            try
            {
                _uiApp = application;
                _revitVersion = application.ControlledApplication.VersionName;

                // Initialize HTTP client
                _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
                _httpClient.DefaultRequestHeaders.Add("X-API-Key", API_KEY);

                // Subscribe to document events
                application.ControlledApplication.DocumentOpened += OnDocumentOpened;
                application.ControlledApplication.DocumentClosed += OnDocumentClosed;
                application.ControlledApplication.DocumentClosing += OnDocumentClosing;
                application.ViewActivated += OnViewActivated;

                // Start periodic reporting
                _reportTimer = new Timer(REPORT_INTERVAL_SECONDS * 1000);
                _reportTimer.Elapsed += OnReportTimerElapsed;
                _reportTimer.AutoReset = true;
                _reportTimer.Start();

                // Initial report
                Task.Run(() => ReportToCloudAsync());

                _isInitialized = true;
            }
            catch (Exception ex)
            {
                // Log error but don't crash Revit
                System.Diagnostics.Debug.WriteLine($"IDMonitor Init Error: {ex.Message}");
            }
        }

        /// <summary>
        /// Shutdown the ID Monitor integration
        /// Call this from your IExternalApplication.OnShutdown() method
        /// </summary>
        /// <param name="application">The UIControlledApplication from Revit</param>
        public static void Shutdown(UIControlledApplication application)
        {
            try
            {
                _reportTimer?.Stop();
                _reportTimer?.Dispose();

                if (application != null)
                {
                    application.ControlledApplication.DocumentOpened -= OnDocumentOpened;
                    application.ControlledApplication.DocumentClosed -= OnDocumentClosed;
                    application.ControlledApplication.DocumentClosing -= OnDocumentClosing;
                    application.ViewActivated -= OnViewActivated;
                }

                // Report shutdown
                _currentProject = "";
                _openProjects.Clear();
                Task.Run(() => ReportToCloudAsync()).Wait(2000);

                _httpClient?.Dispose();
                _isInitialized = false;
            }
            catch { }
        }

        /// <summary>
        /// Manually report current status (can be called from commands)
        /// </summary>
        public static void ReportNow()
        {
            Task.Run(() => ReportToCloudAsync());
        }

        /// <summary>
        /// Update project info from a command context
        /// Call this from your ExternalCommand.Execute() if needed
        /// </summary>
        /// <param name="uiapp">UIApplication from command</param>
        public static void UpdateFromCommand(UIApplication uiapp)
        {
            try
            {
                if (uiapp?.ActiveUIDocument?.Document != null)
                {
                    var doc = uiapp.ActiveUIDocument.Document;
                    _revitVersion = uiapp.Application.VersionName;
                    _currentProject = GetProjectName(doc);

                    // Add to open projects if not already tracked
                    var docPath = doc.PathName ?? doc.Title;
                    if (!string.IsNullOrEmpty(docPath) && !_openProjects.ContainsKey(docPath))
                    {
                        _openProjects[docPath] = new OpenProjectInfo
                        {
                            ProjectName = GetProjectName(doc),
                            RevitVersion = uiapp.Application.VersionName,
                            DocumentPath = docPath
                        };
                    }

                    Task.Run(() => ReportToCloudAsync());
                }
            }
            catch { }
        }

        #region Event Handlers

        private static void OnDocumentOpened(object sender, Autodesk.Revit.DB.Events.DocumentOpenedEventArgs e)
        {
            try
            {
                var doc = e.Document;
                if (doc != null && !doc.IsFamilyDocument)
                {
                    var projectName = GetProjectName(doc);
                    var docPath = doc.PathName ?? doc.Title;

                    // Track this document
                    _openProjects[docPath] = new OpenProjectInfo
                    {
                        ProjectName = projectName,
                        RevitVersion = _revitVersion,
                        DocumentPath = docPath
                    };

                    _currentProject = projectName;
                    Task.Run(() => ReportToCloudAsync());
                }
            }
            catch { }
        }

        private static string _closingDocumentPath = "";

        private static void OnDocumentClosing(object sender, Autodesk.Revit.DB.Events.DocumentClosingEventArgs e)
        {
            try
            {
                var doc = e.Document;
                if (doc != null)
                {
                    _closingDocumentPath = doc.PathName ?? doc.Title;
                }
            }
            catch { }
        }

        private static void OnDocumentClosed(object sender, Autodesk.Revit.DB.Events.DocumentClosedEventArgs e)
        {
            try
            {
                // Remove the closing document from tracking
                if (!string.IsNullOrEmpty(_closingDocumentPath))
                {
                    _openProjects.Remove(_closingDocumentPath);
                    _closingDocumentPath = "";
                }

                // Update current project to the most recent remaining
                if (_openProjects.Count > 0)
                {
                    _currentProject = _openProjects.Values.Last().ProjectName;
                }
                else
                {
                    _currentProject = "";
                }

                Task.Run(() => ReportToCloudAsync());
            }
            catch { }
        }

        private static void OnViewActivated(object sender, Autodesk.Revit.UI.Events.ViewActivatedEventArgs e)
        {
            try
            {
                var doc = e.Document;
                if (doc != null && !doc.IsFamilyDocument)
                {
                    var newProject = GetProjectName(doc);
                    var docPath = doc.PathName ?? doc.Title;

                    // Make sure this document is tracked
                    if (!_openProjects.ContainsKey(docPath))
                    {
                        _openProjects[docPath] = new OpenProjectInfo
                        {
                            ProjectName = newProject,
                            RevitVersion = _revitVersion,
                            DocumentPath = docPath
                        };
                    }

                    if (newProject != _currentProject)
                    {
                        _currentProject = newProject;
                        Task.Run(() => ReportToCloudAsync());
                    }
                }
            }
            catch { }
        }

        private static void OnReportTimerElapsed(object sender, ElapsedEventArgs e)
        {
            Task.Run(() => ReportToCloudAsync());
        }

        #endregion

        #region Helper Methods

        private static string GetProjectName(Document doc)
        {
            try
            {
                if (doc == null) return "";

                var title = doc.Title ?? "";

                // Remove file extension
                if (title.EndsWith(".rvt", StringComparison.OrdinalIgnoreCase))
                    title = title.Substring(0, title.Length - 4);

                // Remove "_detached" suffix
                if (title.EndsWith("_detached", StringComparison.OrdinalIgnoreCase))
                    title = title.Substring(0, title.Length - 9);

                return title;
            }
            catch
            {
                return "";
            }
        }

        private static string GetWindowsDisplayName()
        {
            try
            {
                var userName = Environment.UserName;

                // Convert "anshu.jalaludeen" to "Anshu Jalaludeen"
                if (userName.Contains("."))
                {
                    var parts = userName.Split('.');
                    return string.Join(" ", parts.Select(p =>
                        char.ToUpper(p[0]) + (p.Length > 1 ? p.Substring(1).ToLower() : "")));
                }

                return userName;
            }
            catch
            {
                return Environment.UserName;
            }
        }

        private static async Task ReportToCloudAsync()
        {
            if (_httpClient == null) return;

            try
            {
                // Build list of open projects with their Revit versions
                var openProjectsList = _openProjects.Values.Select(p => new
                {
                    ProjectName = p.ProjectName,
                    RevitVersion = p.RevitVersion
                }).ToList();

                var status = new
                {
                    WindowsUser = Environment.UserName,
                    WindowsDisplayName = GetWindowsDisplayName(),
                    MachineName = Environment.MachineName,
                    RevitVersion = _revitVersion,
                    CurrentProject = _currentProject,
                    OpenProjects = openProjectsList,
                    RevitSessionCount = _openProjects.Count,
                    ClientType = "TLAExporter",
                    ClientVersion = "1.0.0",
                    LastUpdate = DateTime.UtcNow
                };

                var json = JsonConvert.SerializeObject(status);
                var content = new StringContent(json, Encoding.UTF8, "application/json");

                await _httpClient.PostAsync($"{CLOUD_API_URL}/api/revit/status", content);
            }
            catch
            {
                // Silently fail - don't interrupt Revit
            }
        }

        #endregion
    }
}
