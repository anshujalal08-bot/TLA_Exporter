// Copyright 2026 Tangent Landscape Architecture
// Licensed under the Apache License, Version 2.0

using System;
using System.IO;
using System.Reflection;
using Newtonsoft.Json;

namespace PdfExporter
{
    /// <summary>
    /// Externalized configuration for TLA Exporter.
    /// Reads from tla_config.json next to the DLL, with sensible defaults.
    /// </summary>
    public static class AppConfig
    {
        private static ConfigData _config;
        private static readonly object _lock = new object();

        /// <summary>
        /// Server URL for ID Monitor and Update services
        /// </summary>
        public static string ServerUrl => Instance.ServerUrl;

        /// <summary>
        /// API key for server authentication
        /// </summary>
        public static string ApiKey => Instance.ApiKey;

        /// <summary>
        /// GitHub repository owner (e.g., "anshujalal08-bot")
        /// </summary>
        public static string GitHubOwner => Instance.GitHubOwner;

        /// <summary>
        /// GitHub repository name (e.g., "TLA_Exporter")
        /// </summary>
        public static string GitHubRepo => Instance.GitHubRepo;

        /// <summary>
        /// Reporting interval in seconds for ID Monitor
        /// </summary>
        public static int ReportIntervalSeconds => Instance.ReportIntervalSeconds;

        /// <summary>
        /// Whether to enable ID Monitor reporting
        /// </summary>
        public static bool EnableIdMonitor => Instance.EnableIdMonitor;

        /// <summary>
        /// Whether to check for updates on startup
        /// </summary>
        public static bool EnableAutoUpdate => Instance.EnableAutoUpdate;

        /// <summary>
        /// Whether to use GitHub for updates (true) or private server (false)
        /// </summary>
        public static bool UseGitHubUpdates => Instance.UseGitHubUpdates;

        private static ConfigData Instance
        {
            get
            {
                if (_config == null)
                {
                    lock (_lock)
                    {
                        if (_config == null)
                            _config = Load();
                    }
                }
                return _config;
            }
        }

        private static ConfigData Load()
        {
            try
            {
                string assemblyPath = Assembly.GetExecutingAssembly().Location;
                string assemblyFolder = Path.GetDirectoryName(assemblyPath);
                string configPath = Path.Combine(assemblyFolder, "tla_config.json");

                if (File.Exists(configPath))
                {
                    string json = File.ReadAllText(configPath);
                    var config = JsonConvert.DeserializeObject<ConfigData>(json);
                    if (config != null) return config;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"AppConfig load error: {ex.Message}");
            }

            // Return defaults if config file missing or invalid
            return new ConfigData();
        }

        /// <summary>
        /// Force reload configuration from disk
        /// </summary>
        public static void Reload()
        {
            lock (_lock)
            {
                _config = Load();
            }
        }

        /// <summary>
        /// Configuration data model
        /// </summary>
        private class ConfigData
        {
            [JsonProperty("serverUrl")]
            public string ServerUrl { get; set; } = "http://141.145.153.32:5000";

            [JsonProperty("apiKey")]
            public string ApiKey { get; set; } = "Tangent@2026";

            [JsonProperty("gitHubOwner")]
            public string GitHubOwner { get; set; } = "anshujalal08-bot";

            [JsonProperty("gitHubRepo")]
            public string GitHubRepo { get; set; } = "TLA_Exporter";

            [JsonProperty("reportIntervalSeconds")]
            public int ReportIntervalSeconds { get; set; } = 30;

            [JsonProperty("enableIdMonitor")]
            public bool EnableIdMonitor { get; set; } = true;

            [JsonProperty("enableAutoUpdate")]
            public bool EnableAutoUpdate { get; set; } = true;

            [JsonProperty("useGitHubUpdates")]
            public bool UseGitHubUpdates { get; set; } = true;
        }
    }
}
