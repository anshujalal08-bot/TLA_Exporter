using System;
using System.Collections.Generic;

namespace PdfExporter.UI.Models
{
    /// <summary>
    /// Serializable data structure for series folder mappings
    /// Used in profiles and export results
    /// </summary>
    [Serializable]
    public class SeriesFolderMappingData
    {
        public string SeriesRange { get; set; }
        public string FolderName { get; set; }

        public SeriesFolderMappingData()
        {
            SeriesRange = string.Empty;
            FolderName = string.Empty;
        }

        public SeriesFolderMappingData(string seriesRange, string folderName)
        {
            SeriesRange = seriesRange ?? string.Empty;
            FolderName = folderName ?? string.Empty;
        }
    }

    /// <summary>
    /// Profile for series folder mappings
    /// Used to save/load series configurations
    /// </summary>
    [Serializable]
    public class SeriesFolderProfile
    {
        public string ProfilePrefix { get; set; }
        public List<SeriesFolderMappingData> Mappings { get; set; }

        public SeriesFolderProfile()
        {
            ProfilePrefix = string.Empty;
            Mappings = new List<SeriesFolderMappingData>();
        }
    }

    /// <summary>
    /// Settings for remembering last used series folder configuration
    /// </summary>
    [Serializable]
    public class SeriesFolderSettings
    {
        public string LastSelectedProfile { get; set; }
        public int LastSelectedSchemeId { get; set; }
        public string LastSelectedSchemeName { get; set; }
        public bool FollowBrowserSeries { get; set; }

        public SeriesFolderSettings()
        {
            LastSelectedProfile = string.Empty;
            LastSelectedSchemeId = 0;
            LastSelectedSchemeName = string.Empty;
            FollowBrowserSeries = true; // Default to ON
        }
    }
}