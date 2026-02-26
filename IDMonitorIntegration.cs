// Copyright 2026 Tangent Landscape Architecture
// Licensed under the Apache License, Version 2.0

using System;
using System.Collections.Concurrent;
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
using PdfExporter;

namespace TLAExporter
{
    /// <summary>
    /// Tangent ID Monitor Integration
    /// Reports Revit usage to cloud dashboard.
    /// 
    /// CHANGES from original:
    ///   - Uses AppConfig for server URL and API key (no hardcoded secrets)
    ///   - Uses ConcurrentDictionary for thread safety
    ///   - Respects EnableIdMonitor config flag
    ///   - Logs errors to AppLogger
    /// </summary>
    public static class IDMonitorIntegration
    {
        private static Timer _reportTimer;
        private static HttpClient _httpClient;
        private static UIControlledApplication _uiApp;
        private static string _revitVersion = "";
        private static string _currentProject = "";

        // FIX: Thread-safe collection (was plain Dictionary)
        private static ConcurrentDictionary<string, OpenProjectInfo> _openProjects =
            new ConcurrentDictionary<string, OpenProjectInfo>();

        private static bool _isInitialized = false;

        private class OpenProjectInfo
        {
            public string ProjectName { get; set; }
            public string RevitVersion { get; set; }
            public string DocumentPath { get; set; }
        }

        /// <summary>
        /// Initialize the ID Monitor integration.
        /// Call from IExternalApplication.OnStartup().
        /// </summary>
        public static void Initialize(UIControlledApplication application)
        {
            if (_isInitialized) return;

            // FIX: Respect config flag
            if (!PdfExporter.AppConfig.EnableIdMonitor)
            {
                PdfExporter.AppLogger.Info("ID Monitor disabled by config");
                return;
            }

            try
            {
                _uiApp = application;
                _revitVersion = application.ControlledApplication.VersionName;

                // FIX: Use config for URL and API key
                _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
                _httpClient.DefaultRequestHeaders.Add("X-API-Key", PdfExporter.AppConfig.ApiKey);

                // Subscribe to document events
                application.ControlledApplication.DocumentOpened += OnDocumentOpened;
                application.ControlledApplication.DocumentClosed += OnDocumentClosed;
                application.ControlledApplication.DocumentClosing += OnDocumentClosing;
                application.ViewActivated += OnViewActivated;

                // Start periodic reporting using config interval
                _reportTimer = new Timer(PdfExporter.AppConfig.ReportIntervalSeconds * 1000);
                _reportTimer.Elapsed += OnReportTimerElapsed;
                _reportTimer.AutoReset = true;
                _reportTimer.Start();

                // Initial report
                Task.Run(() => ReportToCloudAsync());

                _isInitialized = true;
                PdfExporter.AppLogger.Info($"ID Monitor initialized (interval: {PdfExporter.AppConfig.ReportIntervalSeconds}s)");
            }
            catch (Exception ex)
            {
                PdfExporter.AppLogger.Error("IDMonitor Init Error", ex);
            }
        }

        /// <summary>
        /// Shutdown the ID Monitor integration.
        /// Call from IExternalApplication.OnShutdown().
        /// </summary>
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

                PdfExporter.AppLogger.Info("ID Monitor shutdown complete");
            }
            catch { }
        }

        /// <summary>
        /// Manually report current status
        /// </summary>
        public static void ReportNow()
        {
            Task.Run(() => ReportToCloudAsync());
        }

        /// <summary>
        /// Update project info from a command context
        /// </summary>
        public static void UpdateFromCommand(UIApplication uiapp)
        {
            try
            {
                if (uiapp?.ActiveUIDocument?.Document != null)
                {
                    var doc = uiapp.ActiveUIDocument.Document;
                    _revitVersion = uiapp.Application.VersionName;
                    _currentProject = GetProjectName(doc);

                    var docPath = doc.PathName ?? doc.Title;
                    if (!string.IsNullOrEmpty(docPath))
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

                    _openProjects[docPath] = new OpenProjectInfo
                    {
                        ProjectName = projectName,
                        RevitVersion = _revitVersion,
                        DocumentPath = docPath
                    };

                    _currentProject = projectName;
                    PdfExporter.AppLogger.Info($"Document opened: {projectName}");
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
                if (!string.IsNullOrEmpty(_closingDocumentPath))
                {
                    _openProjects.TryRemove(_closingDocumentPath, out _);
                    _closingDocumentPath = "";
                }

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

                if (title.EndsWith(".rvt", StringComparison.OrdinalIgnoreCase))
                    title = title.Substring(0, title.Length - 4);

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
                    ClientVersion = TLAUpdater.CurrentVersion,
                    LastUpdate = DateTime.UtcNow
                };

                var json = JsonConvert.SerializeObject(status);
                var content = new StringContent(json, Encoding.UTF8, "application/json");

                // FIX: Use config for server URL
                await _httpClient.PostAsync($"{PdfExporter.AppConfig.ServerUrl}/api/revit/status", content);
            }
            catch
            {
                // Silently fail — don't interrupt Revit
            }
        }

        #endregion
    }
}
